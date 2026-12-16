using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using System.Net;

namespace StarChat.Blazor.Services;

/// <summary>Status de presença do usuário (online, ausente, não perturbe, invisível) e o texto de status.</summary>
public partial class ChatService
{
    /// <summary>Salva o status na API e, depois da confirmação, atualiza a presença em todos os circuitos do usuário.</summary>
    public async Task<Result> SetStatusAsync(UserStatus status, string? statusText)
    {
        const string fallback = "Não foi possível alterar o status.";
        try
        {
            string? token = await GetValidTokenAsync();
            if (token == null || _joinedUserId == null)
                return Result.Fail("Usuário não autenticado.");

            using var response = await _httpClient.SendAuthorizedAsync(HttpMethod.Put, "profile/status", token,
                JsonContent.Create(new UpdateStatusDTO { Status = status, StatusText = statusText }));
            if (!response.IsSuccessStatusCode)
                return Result.Fail(response.StatusCode == HttpStatusCode.TooManyRequests
                    ? "Muitas tentativas. Aguarde um minuto e tente de novo."
                    : await ReadErrorOrDefaultAsync(response, fallback));

            var body = await response.Content.ReadFromJsonAsync<APIResponse<UpdateStatusDTO>>();
            UpdateStatusDTO saved = body?.Data ?? new UpdateStatusDTO { Status = status, StatusText = statusText };
            _eventBus.SetStatus(_joinedUserId, saved.Status, saved.StatusText);
            _voice.SetUserStatus(_joinedUserId, saved.Status);
            return Result.Ok();
        }
        catch (Exception)
        {
            return Result.Fail(fallback);
        }
    }

    /// <summary>Informa que esta aba ficou parada (ou voltou a ser usada); quando todas as abas do usuário estão paradas, ele aparece como ausente.</summary>
    public void SetIdle(bool idle) => _eventBus.SetSessionIdle(_sessionId, idle);

    /// <summary>Status atual do usuário logado, como aparece na presença (online quando ele não está no chat).</summary>
    public UserDTO? CurrentPresence => _joinedUserId == null ? null : _eventBus.GetOnlineUsers().FirstOrDefault(u => u.Id == _joinedUserId);

    /// <summary>Última vez (UTC) que o usuário saiu do chat, se conhecida.</summary>
    public DateTime? GetLastSeen(string userId) => _eventBus.GetLastSeen(userId);
}
