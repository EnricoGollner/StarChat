using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Chat;

public partial class Chat
{
    /// <summary>Minutos sem atividade até o usuário aparecer como ausente.</summary>
    private const int IdleMinutes = 5;

    private string _statusText = string.Empty;
    private bool _savingStatus;
    private DotNetObjectReference<Chat>? _presenceRef;

    private UserStatus CurrentStatus => ChatService.CurrentPresence?.Status ?? UserStatus.Online;

    /// <summary>O status do usuário vem do cadastro: carrega o texto e começa a observar a inatividade.</summary>
    private async Task InitializeStatusAsync()
    {
        _statusText = ChatService.CurrentPresence?.StatusText ?? string.Empty;
        try
        {
            _presenceRef = DotNetObjectReference.Create(this);
            await JSRuntime.InvokeVoidAsync("starChatPresence.start", _presenceRef, IdleMinutes);
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or OperationCanceledException)
        {
            // Sem acesso ao navegador, o usuário simplesmente não fica ausente por inatividade.
        }
    }

    [JSInvokable]
    public Task OnIdleChanged(bool idle)
    {
        ChatService.SetIdle(idle);
        return Task.CompletedTask;
    }

    private async Task SetStatusAsync(UserStatus status)
    {
        if (_savingStatus)
            return;

        _savingStatus = true;
        try
        {
            var result = await ChatService.SetStatusAsync(status, NormalizedStatusText);
            if (!result.Success)
                Snackbar.Add(string.Join("\n", result.Errors), Severity.Error);
        }
        finally
        {
            _savingStatus = false;
        }
    }

    /// <summary>Salva o texto de status mantendo o status atual (o ausente automático volta a ser online). Não faz nada se o texto não mudou.</summary>
    private Task SaveStatusTextAsync() => NormalizedStatusText == ChatService.CurrentPresence?.StatusText ? Task.CompletedTask : SetStatusAsync(ChatService.CurrentPresence is { } me && me.Status != UserStatus.Away ? me.Status : UserStatus.Online);

    private string? NormalizedStatusText => string.IsNullOrWhiteSpace(_statusText) ? null : _statusText.Trim();

    private Task HandleStatusTextKeyDown(KeyboardEventArgs e) => e.Key == "Enter" ? SaveStatusTextAsync() : Task.CompletedTask;

    private async Task DisposePresenceAsync()
    {
        try
        {
            await JSRuntime.InvokeVoidAsync("starChatPresence.stop");
        }
        catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or OperationCanceledException)
        {
            // O navegador pode já ter encerrado o circuito.
        }

        _presenceRef?.Dispose();
    }

    /// <summary>Abre o cartão de perfil de um usuário da lista de conectados.</summary>
    private Task ShowProfileCardAsync(UserDTO user) => ShowProfileCardAsync(user.Id, user.DisplayName, user.IsAdmin);

    /// <summary>Abre o cartão de perfil a partir do id e do nome (ex.: avatar de uma mensagem); descobre se é admin pela lista de conectados.</summary>
    private Task ShowProfileCardAsync(string userId, string displayName, bool? isAdmin = null) => DialogService.ShowAsync<StarChat.Blazor.Components.Pages.Chat.Dialogs.ProfileCardDialog>(
        string.Empty,
        new DialogParameters
        {
            [nameof(Dialogs.ProfileCardDialog.UserId)] = userId,
            [nameof(Dialogs.ProfileCardDialog.DisplayName)] = displayName,
            [nameof(Dialogs.ProfileCardDialog.IsAdmin)] = isAdmin ?? ChatService.ConnectedUsers.Any(u => u.Id == userId && u.IsAdmin),
        },
        new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, MaxWidth = MaxWidth.ExtraSmall, FullWidth = true, NoHeader = true });

    private Task HandleProfileKeyDown(KeyboardEventArgs e, UserDTO user) => e.Key is "Enter" or " " ? ShowProfileCardAsync(user) : Task.CompletedTask;

    private static string StatusLabel(UserStatus status) => status switch
    {
        UserStatus.Away => "Ausente",
        UserStatus.DoNotDisturb => "Não perturbe",
        UserStatus.Invisible => "Invisível",
        _ => "Online",
    };

    private static string StatusClass(UserStatus status) => status switch
    {
        UserStatus.Away => "status-away",
        UserStatus.DoNotDisturb => "status-dnd",
        UserStatus.Invisible => "status-invisible",
        _ => "status-online",
    };
}
