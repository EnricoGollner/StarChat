using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Services;

/// <summary>Convites por código para salas restritas (a API valida permissões, validade e limite de usos).</summary>
public partial class ChatService
{
    public Task<Result<List<RoomInviteDTO>>> GetRoomInvitesAsync(long roomId) =>
        GetConversationDataAsync<List<RoomInviteDTO>>($"conversations/{roomId}/invites", "Não foi possível carregar os convites.");

    public async Task<Result<RoomInviteDTO>> CreateRoomInviteAsync(long roomId, CreateRoomInviteDTO request)
    {
        using var content = JsonContent.Create(request);
        return await RequestChatDataAsync<RoomInviteDTO>(HttpMethod.Post, $"conversations/{roomId}/invites",
            await GetValidTokenAsync(), "Não foi possível gerar o convite.", content);
    }

    public Task<Result> RevokeRoomInviteAsync(long roomId, long inviteId) =>
        SendConversationAsync<object?>(HttpMethod.Delete, $"conversations/{roomId}/invites/{inviteId}", null, "Não foi possível revogar o convite.");

    /// <summary>Entra na sala pelo código ou link; avisa os circuitos do usuário e do dono para relerem a lista.</summary>
    public async Task<Result<long>> JoinRoomByInviteAsync(string code)
    {
        using var content = JsonContent.Create(new JoinRoomDTO(code));
        var result = await RequestChatDataAsync<long>(HttpMethod.Post, "conversations/join", await GetValidTokenAsync(),
            "Não foi possível entrar na sala.", content);
        if (result.Success && result.Data > 0)
            _eventBus.PublishConversationChanged(result.Data, false);
        return result;
    }
}
