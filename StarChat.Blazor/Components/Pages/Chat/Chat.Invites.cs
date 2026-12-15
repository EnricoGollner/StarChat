using Microsoft.AspNetCore.WebUtilities;
using MudBlazor;
using StarChat.Blazor.Components.Pages.Chat.Dialogs;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

public partial class Chat
{
    private async Task ManageInvitesAsync(ConversationDTO room)
    {
        var dialog = await DialogService.ShowAsync<RoomInviteDialog>("Convites da sala", new DialogParameters
        {
            [nameof(RoomInviteDialog.ConversationId)] = room.Id
        }, new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, FullWidth = true, MaxWidth = MaxWidth.Medium });
        await TrackConversationDialogAsync(dialog);
    }

    private async Task JoinRoomByCodeAsync()
    {
        var dialog = await DialogService.ShowAsync<JoinRoomDialog>("Entrar com convite", new DialogParameters(),
            new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, FullWidth = true, MaxWidth = MaxWidth.Small });
        if (await TrackConversationDialogAsync(dialog) is { Canceled: false, Data: long id })
            await OpenJoinedRoomAsync(id);
    }

    private async Task OpenJoinedRoomAsync(long id)
    {
        await RefreshConversationsAsync();
        await SwitchConversationAsync(id);
        Snackbar.Add("Você entrou na sala.", Severity.Success);
    }

    /// <summary>Link de convite (<c>/chat?convite=CODIGO</c>): entra na sala e limpa o endereço para o código não ficar no histórico.</summary>
    private async Task ConsumeInviteLinkAsync()
    {
        var query = QueryHelpers.ParseQuery(new Uri(Navigation.Uri).Query);
        if (!query.TryGetValue("convite", out var values) || values.ToString() is not { Length: > 0 } code)
            return;

        Navigation.NavigateTo("/chat", replace: true);
        var result = await ChatService.JoinRoomByInviteAsync(code);
        if (result.Success)
            await OpenJoinedRoomAsync(result.Data);
        else
            Snackbar.Add(result.Errors[0], Severity.Error);
    }
}
