using StarChat.Blazor.Data.Entity;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

/// <summary>Registros de chamadas não atendidas na linha do tempo da conversa direta.</summary>
public partial class Chat
{
    /// <summary>Texto do registro do ponto de vista de quem lê: o autor da mensagem é sempre quem ligou.</summary>
    private static string CallLogText(ChatMessage message, CallOutcome outcome, bool isMine) => (outcome, isMine) switch
    {
        (CallOutcome.Declined, true) => "Chamada recusada",
        (CallOutcome.Declined, false) => $"Você recusou a chamada de {message.DisplayName}",
        (_, true) => "Chamada não atendida",
        _ => $"Chamada perdida de {message.DisplayName}",
    };

    /// <summary>Quem recebeu pode ligar de volta pelo registro, como pelo botão "Ligar" da conversa.</summary>
    private bool CanCallBack(ChatMessage message, bool isMine) =>
        !isMine && IsConnected && !_switchingConversation && ActiveConversation is { Kind: ConversationKind.Direct, Blocked: false } active
        && active.Id == message.ConversationId;
}
