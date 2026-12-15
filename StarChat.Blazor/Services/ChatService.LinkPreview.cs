using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using System.Net.Http.Json;

namespace StarChat.Blazor.Services;

/// <summary>Pré-visualização de links: a API decide se está ligada e faz a busca com proteção anti-SSRF.</summary>
public partial class ChatService
{
    private readonly Dictionary<string, LinkPreviewDTO?> _linkPreviews = new(StringComparer.Ordinal);

    /// <summary>Preview do link, ou null (desligado, não permitido ou sem metadados). Resultado guardado por circuito (até 100 entradas).</summary>
    public async Task<LinkPreviewDTO?> GetLinkPreviewAsync(string url)
    {
        if (_linkPreviews.TryGetValue(url, out var cached)) return cached;
        LinkPreviewDTO? preview = null;
        try
        {
            if (await GetValidTokenAsync() is { } token)
            {
                using var result = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, $"link-preview?url={Uri.EscapeDataString(url)}", token);
                if (result.StatusCode == System.Net.HttpStatusCode.OK)
                    preview = (await result.Content.ReadFromJsonAsync<APIResponse<LinkPreviewDTO>>())?.Data;
            }
        }
        catch (Exception)
        {
            // Preview é opcional: qualquer falha apenas não mostra o cartão.
        }
        if (_linkPreviews.Count >= 100) _linkPreviews.Clear();
        _linkPreviews[url] = preview;
        return preview;
    }
}
