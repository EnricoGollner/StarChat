using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.API.Services.LinkPreview
{
    public interface ILinkPreviewService
    {
        /// <summary>Preview do link, ou null se desligado, URL/destino não permitido, falha ou sem metadados.</summary>
        Task<LinkPreviewDTO?> GetAsync(string? url, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Busca título e imagem Open Graph. Defesas contra SSRF: DNS resolvido e validado na conexão (sem rebinding),
    /// redirecionamentos seguidos manualmente e revalidados, só http/https, portas permitidas, limites de tempo e
    /// tamanho, e imagem baixada/validada aqui (nunca hotlink).
    /// </summary>
    public sealed class LinkPreviewService : ILinkPreviewService, IDisposable
    {
        private sealed record Entry(LinkPreviewDTO? Preview);

        private readonly LinkPreviewOptions _options;
        private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = 200 });
        private readonly ILogger<LinkPreviewService> _logger;
        private readonly HttpClient _client;
        private readonly SemaphoreSlim _gate;

        public LinkPreviewService(IOptions<LinkPreviewOptions> options, ILogger<LinkPreviewService> logger)
        {
            _options = options.Value;
            _logger = logger;
            _gate = new SemaphoreSlim(Math.Max(1, _options.MaxConcurrent));
            var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
                ConnectTimeout = TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds)),
                ConnectCallback = ConnectAsync
            };
            _client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
        }

        public void Dispose() { _cache.Dispose(); _client.Dispose(); _gate.Dispose(); }

        public async Task<LinkPreviewDTO?> GetAsync(string? url, CancellationToken cancellationToken)
        {
            if (_options.Mode == LinkPreviewMode.Off || !UrlSafety.TryParse(url, _options, out var uri))
                return null;

            string key = "linkpreview:" + uri.GetLeftPart(UriPartial.Query);
            if (_cache.TryGetValue(key, out Entry? cached)) return cached!.Preview;

            // Espera curta: com o limite de requisições simultâneas atingido, não enfileira (204 para o cliente).
            if (!await _gate.WaitAsync(TimeSpan.FromMilliseconds(250), cancellationToken)) return null;
            try
            {
                if (_cache.TryGetValue(key, out cached)) return cached!.Preview;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, _options.TimeoutSeconds)));

                LinkPreviewDTO? preview = null;
                try { preview = await BuildAsync(uri, timeout.Token); }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    _logger.LogDebug(ex, "Falha ao montar preview de link.");
                }
                // Falhas também ficam em cache (curto) para não martelar destinos lentos ou bloqueados.
                var ttl = TimeSpan.FromMinutes(preview is null ? Math.Min(5, Math.Max(1, _options.CacheMinutes)) : Math.Max(1, _options.CacheMinutes));
                _cache.Set(key, new Entry(preview), new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl, Size = 1 });
                return preview;
            }
            finally { _gate.Release(); }
        }

        private async Task<LinkPreviewDTO?> BuildAsync(Uri uri, CancellationToken ct)
        {
            var page = await FetchAsync(uri, "text/html,application/xhtml+xml", _options.MaxHtmlBytes, truncate: true, ct);
            if (page is null || page.Value.Type is not ("text/html" or "application/xhtml+xml")) return null;

            var data = OpenGraphParser.Parse(Encoding.UTF8.GetString(page.Value.Bytes));
            if (data.Title is null) return null;

            string? image = null;
            if (data.Image is not null && Uri.TryCreate(page.Value.FinalUri, data.Image, out var imageUri)
                && UrlSafety.IsAllowedUri(imageUri, _options))
            {
                var img = await FetchAsync(imageUri, "image/*", _options.MaxImageBytes, truncate: false, ct);
                if (img is not null && SniffImage(img.Value.Bytes) is { } mime)
                    image = $"data:{mime};base64,{Convert.ToBase64String(img.Value.Bytes)}";
            }
            return new LinkPreviewDTO(page.Value.FinalUri.AbsoluteUri, data.Title, data.Description, data.SiteName, image);
        }

        /// <summary>Tipo pelo conteúdo (não pelo cabeçalho). SVG é recusado de propósito.</summary>
        public static string? SniffImage(byte[] b)
        {
            if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
            if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
            if (b.Length >= 6 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F' && b[3] == '8') return "image/gif";
            if (b.Length >= 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return "image/webp";
            return null;
        }

        private async Task<(byte[] Bytes, string Type, Uri FinalUri)?> FetchAsync(Uri uri, string accept, int maxBytes, bool truncate, CancellationToken ct)
        {
            for (int hop = 0; hop <= _options.MaxRedirects; hop++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                request.Headers.TryAddWithoutValidation("Accept", accept);
                request.Headers.TryAddWithoutValidation("User-Agent", "StarChatLinkPreview/1.0");
                using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

                if ((int)response.StatusCode is >= 300 and < 400)
                {
                    var location = response.Headers.Location;
                    if (location is null) return null;
                    var next = location.IsAbsoluteUri ? location : new Uri(uri, location);
                    if (!UrlSafety.IsAllowedUri(next, _options)) return null;
                    uri = next;
                    continue;
                }
                if (!response.IsSuccessStatusCode) return null;
                if (!truncate && response.Content.Headers.ContentLength > maxBytes) return null;

                string type = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() ?? "";
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var buffer = new MemoryStream();
                var chunk = new byte[8192];
                int read;
                while ((read = await stream.ReadAsync(chunk, ct)) > 0)
                {
                    if (buffer.Length + read > maxBytes)
                    {
                        if (!truncate) return null;
                        buffer.Write(chunk, 0, (int)(maxBytes - buffer.Length));
                        break;
                    }
                    buffer.Write(chunk, 0, read);
                }
                return (buffer.ToArray(), type, uri);
            }
            return null; // redirecionamentos demais
        }

        // Resolve e valida o DNS no momento de conectar e conecta no IP validado: elimina DNS rebinding.
        private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
            var allowed = addresses.Where(a => UrlSafety.IsAllowedAddress(a, _options.Mode)).ToArray();
            // Qualquer endereço proibido na resposta DNS invalida o host (evita misturar IP interno e público).
            if (allowed.Length == 0 || allowed.Length != addresses.Length)
                throw new HttpRequestException("Destino não permitido.");

            Exception? last = null;
            foreach (var address in allowed)
            {
                var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (Exception ex) when (ex is SocketException)
                {
                    socket.Dispose();
                    last = ex;
                }
            }
            throw new HttpRequestException("Não foi possível conectar.", last);
        }
    }

    public static class LinkPreviewServiceCollectionExtensions
    {
        /// <summary>Registra a pré-visualização de links (seção "LinkPreview"; desligada por padrão).</summary>
        public static IServiceCollection AddLinkPreview(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<LinkPreviewOptions>(configuration.GetSection("LinkPreview"));
            services.AddSingleton<ILinkPreviewService, LinkPreviewService>();
            return services;
        }
    }
}
