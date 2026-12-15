using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Entities;
using System.Net;
using System.Net.Http.Headers;

namespace StarChat.Blazor.Services;

/// <summary>Foto de perfil: envio, remoção e endereços (com renovação) guardados em <see cref="Avatars"/>.</summary>
public partial class ChatService
{
    /// <summary>Fotos de perfil conhecidas por este circuito.</summary>
    public AvatarCache Avatars { get; }

    /// <summary>Endereço atual da foto do usuário, ou null se ele não tiver foto (ou a API não responder).</summary>
    public Task<string?> GetAvatarUrlAsync(string userId) => Avatars.GetAsync(userId, () => FetchAvatarAsync(userId));

    /// <summary>Envia a nova foto do usuário logado e já a exibe neste circuito.</summary>
    public async Task<Result> UploadAvatarAsync(string userId, string fileName, string contentType, byte[] content)
    {
        const string fallback = "Não foi possível salvar a foto.";
        try
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return Result.Fail("Usuário não autenticado.");

            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(content);
            file.Headers.ContentType = new MediaTypeHeaderValue(AvatarContentType(fileName, contentType));
            form.Add(file, "file", fileName);

            using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Put, "profile/avatar", token, form);
            if (!response.IsSuccessStatusCode)
                return Result.Fail(response.StatusCode == HttpStatusCode.TooManyRequests
                    ? "Muitas tentativas. Aguarde um minuto e tente de novo."
                    : await ReadErrorOrDefaultAsync(response, fallback));

            var body = await response.Content.ReadFromJsonAsync<APIResponse<PressignedURL>>();
            if (body?.Data == null)
                return Result.Fail("Resposta inválida vinda do servidor.");

            RememberAvatar(userId, body.Data);
            PublishAvatarChanged(userId);
            return Result.Ok();
        }
        catch (Exception)
        {
            return Result.Fail(fallback);
        }
    }

    /// <summary>Remove a foto do usuário logado; ele volta a aparecer com as iniciais.</summary>
    public async Task<Result> RemoveAvatarAsync(string userId)
    {
        const string fallback = "Não foi possível remover a foto.";
        try
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return Result.Fail("Usuário não autenticado.");

            using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Delete, "profile/avatar", token);
            if (!response.IsSuccessStatusCode)
                return Result.Fail(await ReadErrorOrDefaultAsync(response, fallback));

            Avatars.Set(userId, null);
            PublishAvatarChanged(userId);
            return Result.Ok();
        }
        catch (Exception)
        {
            return Result.Fail(fallback);
        }
    }

    /// <summary>Avisa os demais circuitos de que a foto do usuário mudou (por exemplo, removida por um administrador).</summary>
    public void NotifyAvatarChanged(string userId) => _eventBus.PublishAvatarChanged(userId);

    /// <summary>
    /// Usuário cuja troca de foto este circuito está publicando. O barramento chama os assinantes na thread de quem publica,
    /// então o próprio circuito recebe o aviso durante a publicação e o ignora: ele já guardou o endereço novo.
    /// </summary>
    private string? _avatarPublishing;

    private void PublishAvatarChanged(string userId)
    {
        _avatarPublishing = userId;
        try
        {
            _eventBus.PublishAvatarChanged(userId);
        }
        finally
        {
            _avatarPublishing = null;
        }
    }

    /// <summary>
    /// Outro circuito alterou a foto do usuário: o endereço guardado é descartado e quem a exibe busca a versão atual.
    /// O circuito que fez a alteração já tem o endereço novo e não precisa buscar de novo.
    /// </summary>
    private void HandleAvatarChanged(string userId)
    {
        if (_avatarPublishing != userId)
            Avatars.Refresh(userId);
    }

    /// <summary>
    /// Tipo enviado à API. Alguns navegadores não informam o tipo de arquivos .jfif; nesse caso ele é deduzido da extensão
    /// (a API confere os bytes de qualquer forma).
    /// </summary>
    public static string AvatarContentType(string fileName, string contentType) =>
        !string.IsNullOrWhiteSpace(contentType) && contentType != "application/octet-stream" ? contentType
            : Path.GetExtension(fileName).Equals(".png", StringComparison.OrdinalIgnoreCase) ? "image/png" : "image/jpeg";

    /// <summary>Guarda a foto vinda de uma resposta da API (endereço já adaptado ao esquema da página).</summary>
    public void RememberAvatar(string? userId, PressignedURL? avatar)
    {
        if (!string.IsNullOrEmpty(userId))
            Avatars.Set(userId, avatar == null ? null : AdaptUrlToPageScheme(avatar));
    }

    /// <summary>Pede à API um endereço novo da foto. 404 significa que o usuário não tem foto (sucesso com null).</summary>
    private async Task<(bool Success, PressignedURL? Avatar)> FetchAvatarAsync(string userId)
    {
        try
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return (false, null);

            using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, $"profile/{Uri.EscapeDataString(userId)}/avatar", token);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return (true, null);
            if (!response.IsSuccessStatusCode)
                return (false, null);

            var body = await response.Content.ReadFromJsonAsync<APIResponse<PressignedURL>>();
            return body?.Data == null ? (false, null) : (true, AdaptUrlToPageScheme(body.Data));
        }
        catch (Exception)
        {
            return (false, null);
        }
    }
}
