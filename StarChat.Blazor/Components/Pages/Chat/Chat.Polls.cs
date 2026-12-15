using MudBlazor;
using StarChat.Blazor.Components.Pages.Chat.Dialogs;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

public partial class Chat
{
    /// <summary>Abre o formulário de nova enquete na conversa ativa; a mensagem criada chega pelo fluxo normal de mensagens.</summary>
    private async Task OpenCreatePollAsync()
    {
        if (!CanEditAttachments) return;

        var dialog = await DialogService.ShowAsync<CreatePollDialog>("Nova enquete", new DialogParameters
        {
            [nameof(CreatePollDialog.ConversationId)] = _activeConversationId
        }, new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, FullWidth = true, MaxWidth = MaxWidth.Small });

        await TrackConversationDialogAsync(dialog);
    }

    /// <summary>Atualiza a enquete exibida quando alguém vota ou a encerra.</summary>
    private void OnPollUpdated(PollUpdateDTO update) => _ = InvokeAsync(() =>
    {
        bool changed = false;
        foreach (var message in LoadedMessages.Where(m => m.Id == update.MessageId && m.ConversationId == update.ConversationId && m.Poll != null))
        {
            message.Poll = update.Poll;
            changed = true;
        }

        if (changed)
            StateHasChanged();
    });
}
