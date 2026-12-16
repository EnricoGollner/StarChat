using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Services;

/// <summary>Aparência do app (tema e cor) guardada na conta do usuário logado; usada pelo <see cref="AppThemeState"/>.</summary>
public partial class ChatService : IAppearanceStore
{
    public async Task<AppAppearanceDTO?> GetAppearanceAsync()
    {
        try
        {
            string? token = await GetValidTokenAsync();
            if (token == null)
                return null;

            using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Get, "profile/appearance", token);
            if (!response.IsSuccessStatusCode)
                return null;

            var body = await response.Content.ReadFromJsonAsync<APIResponse<AppAppearanceDTO>>();
            return body?.Data;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public Task<Result> SaveAppearanceAsync(AppAppearanceDTO appearance) =>
        SendProfileRequestAsync(HttpMethod.Put, "profile/appearance", JsonContent.Create(appearance), "Não foi possível salvar a aparência na sua conta.");
}
