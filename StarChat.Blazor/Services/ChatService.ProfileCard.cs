using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Core.Entities;
using System.Net;
using System.Net.Http.Headers;

namespace StarChat.Blazor.Services;

/// <summary>Cartão de perfil: capa e cor de destaque do perfil de cada usuário.</summary>
public partial class ChatService
{
    /// <summary>Cartão de perfil de um usuário, com os endereços das imagens já adaptados ao esquema da página. Null se a API não responder ou o usuário não existir.</summary>
    public async Task<ProfileCardDTO?> GetProfileCardAsync(string userId)
    {
        try
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return null;

            using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, $"profile/{Uri.EscapeDataString(userId)}", token);
            if (!response.IsSuccessStatusCode)
                return null;

            var body = await response.Content.ReadFromJsonAsync<APIResponse<ProfileCardDTO>>();
            if (body?.Data is not { } card)
                return null;

            if (card.Avatar != null)
                card.Avatar = AdaptUrlToPageScheme(card.Avatar);
            if (card.Banner != null)
                card.Banner = AdaptUrlToPageScheme(card.Banner);
            RememberAvatar(card.Id, card.Avatar);
            return card;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Envia a capa do perfil do usuário logado. Devolve o endereço da imagem salva.</summary>
    public async Task<Result<PressignedURL>> UploadBannerAsync(string fileName, string contentType, byte[] content)
    {
        const string fallback = "Não foi possível salvar a imagem.";
        try
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return Result<PressignedURL>.Fail("Usuário não autenticado.");

            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(content);
            file.Headers.ContentType = new MediaTypeHeaderValue(AvatarContentType(fileName, contentType));
            form.Add(file, "file", fileName);

            using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Put, "profile/banner", token, form);
            if (!response.IsSuccessStatusCode)
                return Result<PressignedURL>.Fail(response.StatusCode == HttpStatusCode.TooManyRequests
                    ? "Muitas tentativas. Aguarde um minuto e tente de novo."
                    : await ReadErrorOrDefaultAsync(response, fallback));

            var body = await response.Content.ReadFromJsonAsync<APIResponse<PressignedURL>>();
            return body?.Data == null ? Result<PressignedURL>.Fail("Resposta inválida vinda do servidor.") : Result<PressignedURL>.Ok(AdaptUrlToPageScheme(body.Data));
        }
        catch (Exception)
        {
            return Result<PressignedURL>.Fail(fallback);
        }
    }

    public Task<Result> RemoveBannerAsync() =>
        SendProfileRequestAsync(HttpMethod.Delete, "profile/banner", null, "Não foi possível remover a imagem.");

    /// <summary>Define a cor de destaque do perfil (#RRGGBB); null remove a cor.</summary>
    public Task<Result> SetAccentColorAsync(string? color) =>
        SendProfileRequestAsync(HttpMethod.Put, "profile/accent-color", JsonContent.Create(new UpdateAccentColorDTO { AccentColor = color }), "Não foi possível salvar a cor.");

    private async Task<Result> SendProfileRequestAsync(HttpMethod method, string url, HttpContent? content, string fallback)
    {
        try
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return Result.Fail("Usuário não autenticado.");

            using var response = await _httpClient.SendAuthorizedAsync(method, url, token, content);
            return response.IsSuccessStatusCode ? Result.Ok() : Result.Fail(await ReadErrorOrDefaultAsync(response, fallback));
        }
        catch (Exception)
        {
            return Result.Fail(fallback);
        }
    }
}
