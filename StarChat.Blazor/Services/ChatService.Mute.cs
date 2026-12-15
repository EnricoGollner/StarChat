using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Services;

/// <summary>Silenciar conversas: preferência por usuário, guardada na API.</summary>
public partial class ChatService
{
    /// <summary>
    /// Silencia ou reativa a conversa para o usuário. Só os circuitos dele relêem a lista (o silêncio não interessa a mais ninguém).
    /// </summary>
    public async Task<Result> SetMutedAsync(long id, bool muted)
    {
        var result = await PutConversationAsync($"conversations/{id}/mute", new SetMuteDTO(muted),
            muted ? "Não foi possível silenciar a conversa." : "Não foi possível reativar a conversa.");
        if (result.Success && _joinedUserId is { } userId)
            _eventBus.PublishConversationRead(userId);
        return result;
    }
}
