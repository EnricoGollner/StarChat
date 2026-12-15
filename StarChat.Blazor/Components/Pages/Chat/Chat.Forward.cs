using MudBlazor;
using StarChat.Blazor.Components.Pages.Chat.Dialogs;
using StarChat.Blazor.Data.Entity;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

public partial class Chat
{
    private bool _forwarding;

    /// <summary>Escolhe a conversa de destino (sala ou conversa direta) e encaminha a mensagem.</summary>
    private async Task ForwardMessageAsync(ChatMessage message)
    {
        if (_forwarding) return;

        _forwarding = true;
        try
        {
            var dialog = await DialogService.ShowAsync<ConversationPickerDialog>("Encaminhar mensagem", new DialogParameters
            {
                [nameof(ConversationPickerDialog.Mode)] = ConversationPickerDialog.Purpose.Forward,
                [nameof(ConversationPickerDialog.ConversationId)] = message.ConversationId,
                [nameof(ConversationPickerDialog.Conversations)] = _conversations
            }, new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, FullWidth = true, MaxWidth = MaxWidth.Small });

            if (await TrackConversationDialogAsync(dialog) is not { Canceled: false, Data: long target })
                return;

            var result = await ChatService.ForwardMessageAsync(message.ConversationId, message.Id, target);
            Snackbar.Add(result.Success ? "Mensagem encaminhada." : result.Errors[0], result.Success ? Severity.Success : Severity.Error);
        }
        finally
        {
            _forwarding = false;
        }
    }
}
