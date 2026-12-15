using MudBlazor;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

public partial class Chat
{
    /// <summary>Conversa silenciada pelo usuário: sem notificação do navegador nem som, mas com contador de não lidas.</summary>
    private bool IsConversationMuted(long conversationId) => _conversations.Find(c => c.Id == conversationId)?.Muted == true;

    private async Task ToggleMutedAsync(ConversationDTO conversation)
    {
        bool muted = !conversation.Muted;
        var result = await ChatService.SetMutedAsync(conversation.Id, muted);
        Snackbar.Add(result.Success
            ? (muted ? $"\"{conversation.Name}\" silenciada. O contador de não lidas continua." : $"\"{conversation.Name}\" reativada.")
            : result.Errors[0], result.Success ? Severity.Success : Severity.Error);
    }
}
