using Microsoft.Extensions.Options;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StarChat.API.Services.Gifs
{
    public partial class GiphyCatalogService(HttpClient http, IOptions<GiphySettings> options, ILogger<GiphyCatalogService> logger) : IGifCatalogService
    {
        public const string UnavailableMessage = "O catálogo de GIFs não está disponível.";
        public const string NotFoundMessage = "GIF não encontrado.";

        private static readonly Uri BaseAddress = new("https://api.giphy.com/");

        [GeneratedRegex("^[A-Za-z0-9]{1,40}$")]
        private static partial Regex IdPattern();

        private GiphySettings Settings => options.Value;

        public async Task<Result<GifPageDTO>> SearchAsync(string? query, int offset, int limit, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(Settings.ApiKey))
                return Result<GifPageDTO>.Fail(UnavailableMessage);

            query = query?.Trim();
            string common = $"api_key={Uri.EscapeDataString(Settings.ApiKey)}&limit={limit}&offset={offset}&rating={Uri.EscapeDataString(Settings.Rating)}";
            string path = string.IsNullOrEmpty(query)
                ? $"v1/gifs/trending?{common}"
                : $"v1/gifs/search?{common}&lang={Uri.EscapeDataString(Settings.Language)}&q={Uri.EscapeDataString(query[..Math.Min(query.Length, 50)])}";

            try
            {
                using JsonDocument document = await GetJsonAsync(path, cancellationToken);
                JsonElement root = document.RootElement;

                var items = new List<GifDTO>();
                foreach (JsonElement item in root.GetProperty("data").EnumerateArray())
                {
                    if (!TryGetImage(item, ["fixed_width", "fixed_height"], out JsonElement preview, out string previewUrl) ||
                        !IsGiphyUrl(previewUrl))
                        continue;

                    items.Add(new GifDTO(
                        item.GetProperty("id").GetString()!,
                        item.TryGetProperty("title", out var title) ? title.GetString() ?? string.Empty : string.Empty,
                        previewUrl,
                        ReadInt(preview, "width"),
                        ReadInt(preview, "height")));
                }

                JsonElement pagination = root.GetProperty("pagination");
                int next = pagination.GetProperty("offset").GetInt32() + pagination.GetProperty("count").GetInt32();
                int total = pagination.GetProperty("total_count").GetInt32();
                return Result<GifPageDTO>.Ok(new GifPageDTO(items, next < total && items.Count > 0 ? next : null));
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or TaskCanceledException)
            {
                if (exception is TaskCanceledException && cancellationToken.IsCancellationRequested) throw;
                logger.LogWarning(exception, "Falha ao consultar o catálogo de GIFs.");
                return Result<GifPageDTO>.Fail(UnavailableMessage);
            }
        }

        public async Task<Result<byte[]>> DownloadAsync(string gifId, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(Settings.ApiKey))
                return Result<byte[]>.Fail(UnavailableMessage);
            if (!IdPattern().IsMatch(gifId))
                return Result<byte[]>.Fail(NotFoundMessage);

            try
            {
                using JsonDocument document = await GetJsonAsync(
                    $"v1/gifs/{gifId}?api_key={Uri.EscapeDataString(Settings.ApiKey)}", cancellationToken);

                // Só baixamos o endereço que o próprio GIPHY informa, e apenas se for do domínio dele.
                if (!TryGetImage(document.RootElement.GetProperty("data"), ["downsized_medium", "downsized", "fixed_width"], out _, out string url) ||
                    !IsGiphyUrl(url))
                    return Result<byte[]>.Fail(NotFoundMessage);

                using HttpResponseMessage response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength > AttachmentRules.MaxFileSizeBytes)
                    return Result<byte[]>.Fail("O GIF é grande demais.");

                await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                using var buffer = new MemoryStream();
                byte[] chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
                {
                    buffer.Write(chunk, 0, read);
                    if (buffer.Length > AttachmentRules.MaxFileSizeBytes)
                        return Result<byte[]>.Fail("O GIF é grande demais.");
                }

                byte[] bytes = buffer.ToArray();
                return IsGif(bytes) ? Result<byte[]>.Ok(bytes) : Result<byte[]>.Fail(NotFoundMessage);
            }
            catch (Exception exception) when (exception is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException or TaskCanceledException)
            {
                if (exception is TaskCanceledException && cancellationToken.IsCancellationRequested) throw;
                logger.LogWarning(exception, "Falha ao baixar o GIF {GifId}.", gifId);
                return Result<byte[]>.Fail(UnavailableMessage);
            }
        }

        private async Task<JsonDocument> GetJsonAsync(string path, CancellationToken cancellationToken)
        {
            using HttpResponseMessage response = await http.GetAsync(new Uri(BaseAddress, path), cancellationToken);
            response.EnsureSuccessStatusCode();
            return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        }

        private static bool TryGetImage(JsonElement gif, string[] renditions, out JsonElement image, out string url)
        {
            image = default;
            url = string.Empty;
            if (!gif.TryGetProperty("images", out JsonElement images)) return false;

            foreach (string name in renditions)
            {
                if (images.TryGetProperty(name, out image) &&
                    image.TryGetProperty("url", out JsonElement value) &&
                    value.GetString() is { Length: > 0 } found)
                {
                    url = found;
                    return true;
                }
            }
            return false;
        }

        private static int ReadInt(JsonElement element, string name) =>
            element.TryGetProperty(name, out JsonElement value) && int.TryParse(value.GetString(), out int number) ? number : 0;

        private static bool IsGiphyUrl(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps &&
            (uri.Host == "giphy.com" || uri.Host.EndsWith(".giphy.com", StringComparison.OrdinalIgnoreCase));

        private static bool IsGif(byte[] bytes) =>
            bytes.AsSpan().StartsWith("GIF87a"u8) || bytes.AsSpan().StartsWith("GIF89a"u8);
    }
}
