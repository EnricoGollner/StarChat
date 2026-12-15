using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Data.Entity;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

public partial class Chat
{
    private readonly ChatNotifications _notifications = new();

    /// <summary>Resultado de <c>starChatNotifications.getState</c>.</summary>
    private sealed class BrowserNotificationState
    {
        public string? Mode { get; set; }
        public string? Permission { get; set; }
    }

    private string NotificationIcon => _notifications.Mode switch
    {
        NotificationMode.All => Icons.Material.Filled.NotificationsActive,
        NotificationMode.Important => Icons.Material.Filled.Notifications,
        _ => Icons.Material.Filled.NotificationsOff,
    };

    private string NotificationLabel => _notifications.Mode switch
    {
        NotificationMode.All => "Notificações: todas as mensagens",
        NotificationMode.Important => "Notificações: menções e diretas",
        _ => "Notificações desativadas",
    };

    /// <summary>Lê a preferência salva no navegador. Se a permissão foi revogada, as notificações ficam desativadas.</summary>
    private async Task LoadNotificationPreferenceAsync()
    {
        if (currentUser.Id.Length == 0) return;

        try
        {
            var state = await JSRuntime.InvokeAsync<BrowserNotificationState>("starChatNotifications.getState", currentUser.Id);
            _notifications.Mode = state.Permission == "granted" ? ChatNotifications.FromStorageValue(state.Mode) : NotificationMode.Off;
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or OperationCanceledException)
        {
            // Sem acesso ao navegador (pré-renderização ou circuito encerrado), as notificações continuam desativadas.
        }
    }

    private async Task SetNotificationModeAsync(NotificationMode mode)
    {
        if (currentUser.Id.Length == 0) return;

        try
        {
            if (mode == NotificationMode.Off)
            {
                await JSRuntime.InvokeVoidAsync("starChatNotifications.disable", currentUser.Id);
                _notifications.Mode = NotificationMode.Off;
                Snackbar.Add("Notificações desativadas.", Severity.Normal);
                return;
            }

            string permission = await JSRuntime.InvokeAsync<string>("starChatNotifications.enable", currentUser.Id,
                ChatNotifications.ToStorageValue(mode));
            switch (permission)
            {
                case "granted":
                    _notifications.Mode = mode;
                    Snackbar.Add(mode == NotificationMode.All
                        ? "Você será notificado de todas as mensagens quando o chat estiver em segundo plano."
                        : "Você será notificado de menções e mensagens diretas quando o chat estiver em segundo plano.", Severity.Success);
                    break;
                case "denied":
                    Snackbar.Add("O navegador bloqueou as notificações deste site. Libere-as nas configurações do site e tente de novo.", Severity.Warning);
                    break;
                case "unsupported":
                    Snackbar.Add("Este navegador não permite notificações aqui. Use o endereço https:// do chat.", Severity.Warning);
                    break;
                default:
                    Snackbar.Add("A permissão para notificações não foi concedida.", Severity.Info);
                    break;
            }
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            Snackbar.Add("Não foi possível alterar as notificações.", Severity.Error);
        }
    }

    private Task NotifyGeneralMessageAsync(ChatMessage message)
    {
        string conversationName = _conversations.Find(c => c.Id == ConversationDTO.GeneralId)?.Name ?? "Geral";
        string preview = ReplyPreview(message.Text is { } text ? ConversationText.DisplayText(text) : null, message.IsSticker,
            message.Attachments.Count, message.Attachments.FirstOrDefault()?.ContentType);

        return ShowNotificationAsync(_notifications.ForGeneralMessage(message.Id, message.UserId, message.DisplayName,
            message.MentionedUserIds, preview, currentUser.Id, conversationName,
            IsConversationMuted(ConversationDTO.GeneralId)));
    }

    private async Task NotifyConversationsAsync()
    {
        foreach (var notification in _notifications.ForConversations(_conversations))
            await ShowNotificationAsync(notification);
    }

    /// <summary>O navegador só exibe com a aba em segundo plano; um clique abre a conversa.</summary>
    private async Task ShowNotificationAsync(ChatNotification? notification)
    {
        // Não perturbe silencia as notificações do navegador.
        if (notification == null || CurrentStatus == StarChat.Core.Data.DTOs.Authentication.UserStatus.DoNotDisturb) return;

        try
        {
            await JSRuntime.InvokeVoidAsync("starChatNotifications.show", _visibilityRef, notification.Title, notification.Body,
                notification.Tag, notification.ConversationId);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
        {
            // O aviso no título da aba continua valendo.
        }
    }

    [JSInvokable]
    public Task OpenNotifiedConversation(long conversationId) => InvokeAsync(async () =>
    {
        if (_historyReady && CanSeeConversation(conversationId))
            await SwitchConversationAsync(conversationId);
    });
}
