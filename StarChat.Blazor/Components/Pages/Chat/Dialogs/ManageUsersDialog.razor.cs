using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;
using System.Security.Claims;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    /// <summary>Lista os usuários e permite ao administrador editar o nome, promover/rebaixar, desconectar, banir/desbanir e excluir.</summary>
    public partial class ManageUsersDialog
    {
        [CascadingParameter]
        IMudDialogInstance MudDialog { get; set; } = null!;

        [Inject]
        UserAdminService UserAdminService { get; set; } = null!;

        [Inject]
        ChatService ChatService { get; set; } = null!;

        [Inject]
        ISnackbar Snackbar { get; set; } = null!;

        [Inject]
        IDialogService DialogService { get; set; } = null!;

        [Inject]
        AuthenticationStateProvider AuthStateProvider { get; set; } = null!;

        [Inject]
        NavigationManager Navigation { get; set; } = null!;

        private List<UserSummaryDTO> _users = [];
        private bool _loading = true;
        private string? _busyId;
        private string _search = string.Empty;
        private string _selfId = string.Empty;

        private IEnumerable<UserSummaryDTO> Filtered =>
            string.IsNullOrWhiteSpace(_search)
                ? _users
                : _users.Where(u => u.DisplayName.Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase)
                                   || u.UserName.Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase));

        private bool IsSelfMaster => _users.Any(u => u.Id == _selfId && u.IsMaster);

        /// <summary>Só o administrador principal altera outros administradores; o principal e a própria conta ficam de fora.</summary>
        private bool CanManage(UserSummaryDTO user) =>
            user.Id != _selfId && !user.IsMaster && (!user.IsAdmin || IsSelfMaster);

        protected override async Task OnInitializedAsync()
        {
            AuthenticationState authState = await AuthStateProvider.GetAuthenticationStateAsync();
            _selfId = authState.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;

            var result = await UserAdminService.ListUsersAsync();
            if (result.Success)
            {
                _users = [.. result.Data!];
                foreach (UserSummaryDTO user in _users)
                    ChatService.RememberAvatar(user.Id, user.Avatar);
            }
            else
                Snackbar.Add(result.Errors[0], Severity.Error);

            _loading = false;
        }

        private Task Promote(UserSummaryDTO user) =>
            Run(user, () => UserAdminService.PromoteToAdminAsync(user.Id), () =>
            {
                user.IsAdmin = true;
                return $"{user.DisplayName} agora é administrador.";
            }, NotifyRolesChanged);

        private Task Demote(UserSummaryDTO user) =>
            Run(user, () => UserAdminService.DemoteFromAdminAsync(user.Id), () =>
            {
                user.IsAdmin = false;
                return $"{user.DisplayName} não é mais administrador.";
            }, NotifyRolesChanged);

        private async Task Edit(UserSummaryDTO user)
        {
            var dialog = await DialogService.ShowAsync<EditUserDialog>(
                "Editar usuário",
                new DialogParameters { [nameof(EditUserDialog.User)] = user },
                new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, MaxWidth = MaxWidth.ExtraSmall, FullWidth = true });

            DialogResult? result = await dialog.Result;
            if (result == null || result.Canceled || result.Data is not UpdateUserDTO updated) return;

            user.UserName = updated.UserName;
            user.DisplayName = updated.DisplayName;
            _users = [.. _users.OrderBy(u => u.UserName)];
            await NotifyUserChanged(user.Id);
            Snackbar.Add("Usuário alterado.", Severity.Success);
        }

        private async Task ResetPassword(UserSummaryDTO user)
        {
            var dialog = await DialogService.ShowAsync<ResetUserPasswordDialog>(
                "Alterar senha",
                new DialogParameters { [nameof(ResetUserPasswordDialog.User)] = user },
                new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, MaxWidth = MaxWidth.ExtraSmall, FullWidth = true });

            DialogResult? result = await dialog.Result;
            if (result != null && !result.Canceled)
                Snackbar.Add($"Senha de {user.DisplayName} alterada.", Severity.Success);
        }

        private async Task GenerateResetLink(UserSummaryDTO user)
        {
            _busyId = user.Id;
            var result = await UserAdminService.CreatePasswordResetLinkAsync(user.Id);
            _busyId = null;

            if (!result.Success)
            {
                Snackbar.Add(result.Errors[0], Severity.Error);
                return;
            }

            string url = $"{Navigation.BaseUri}redefinir-senha?token={Uri.EscapeDataString(result.Data!.Token)}";
            await DialogService.ShowAsync<PasswordResetLinkDialog>(
                "Link de redefinição de senha",
                new DialogParameters
                {
                    [nameof(PasswordResetLinkDialog.UserDisplayName)] = user.DisplayName,
                    [nameof(PasswordResetLinkDialog.UserName)] = user.UserName,
                    [nameof(PasswordResetLinkDialog.ResetUrl)] = url,
                    [nameof(PasswordResetLinkDialog.ExpiresAtUtc)] = result.Data.ExpiresAt,
                },
                new DialogOptions { CloseOnEscapeKey = true, CloseButton = true, MaxWidth = MaxWidth.Small, FullWidth = true });
        }

        private async Task Disconnect(UserSummaryDTO user)
        {
            if (!await Confirm("Desconectar usuário",
                $"As sessões de {user.DisplayName} serão encerradas. A pessoa poderá entrar novamente.", "Desconectar"))
                return;

            await Run(user, () => ChatService.DisconnectUserAsync(user.Id), () => $"{user.DisplayName} foi desconectado.");
        }

        private async Task Ban(UserSummaryDTO user)
        {
            if (!await Confirm("Banir usuário", $"{user.DisplayName} será desconectado e não poderá mais entrar no chat. Você pode remover o banimento depois.", "Banir"))
                return;

            await Run(user, () => UserAdminService.BanUserAsync(user.Id), () =>
            {
                user.IsBanned = true;
                return $"{user.DisplayName} foi banido.";
            }, NotifyUserChanged);
        }

        private Task Unban(UserSummaryDTO user) =>
            Run(user, () => UserAdminService.UnbanUserAsync(user.Id), () =>
            {
                user.IsBanned = false;
                return $"O banimento de {user.DisplayName} foi removido.";
            });

        private async Task Delete(UserSummaryDTO user)
        {
            if (!await Confirm("Excluir usuário", $"A conta de {user.DisplayName} será excluída permanentemente. As mensagens e os anexos ficarão no chat com o rótulo ‘Usuário excluído’. Deseja continuar?", "Excluir"))
                return;

            await Run(user, () => UserAdminService.DeleteUserAsync(user.Id), () =>
            {
                _users.Remove(user);
                return $"{user.DisplayName} foi excluído.";
            }, NotifyUserChanged);
        }

        private async Task RemoveAvatar(UserSummaryDTO user)
        {
            if (!await Confirm("Remover foto", $"A foto de perfil de {user.DisplayName} será removida e ele voltará a aparecer com as iniciais.", "Remover"))
                return;

            await Run(user, () => UserAdminService.RemoveAvatarAsync(user.Id), () =>
            {
                user.Avatar = null;
                ChatService.Avatars.Set(user.Id, null);
                ChatService.NotifyAvatarChanged(user.Id);
                return $"A foto de {user.DisplayName} foi removida.";
            });
        }

        /// <summary>Executa a ação na API; em caso de sucesso atualiza a lista, avisa os demais circuitos (para refletir ao vivo) e mostra a mensagem.</summary>
        private async Task Run(UserSummaryDTO user, Func<Task<Result>> action, Func<string> onSuccess, Func<string, Task>? notify = null)
        {
            _busyId = user.Id;

            var result = await action();
            if (result.Success)
            {
                string message = onSuccess();
                if (notify != null)
                    await notify(user.Id);

                Snackbar.Add(message, Severity.Success);
            }
            else
                Snackbar.Add(result.Errors[0], Severity.Error);

            _busyId = null;
        }

        private async Task<bool> Confirm(string title, string message, string yesText) =>
            await DialogService.ShowMessageBox(title, message, yesText: yesText, cancelText: "Cancelar") == true;

        /// <summary>Faz a tela do usuário afetado se atualizar na hora. Se falhar, a mudança já valeu na API.</summary>
        private async Task NotifyRolesChanged(string userId)
        {
            try
            {
                await ChatService.NotifyRolesChangedAsync(userId);
            }
            catch
            {
                // Sem o aviso, o usuário só vê a mudança ao recarregar a página.
            }
        }

        /// <summary>Desconecta (banido/excluído) ou atualiza o nome de exibição (editado) do usuário para todos. Se falhar, a mudança já valeu na API.</summary>
        private async Task NotifyUserChanged(string userId)
        {
            try
            {
                await ChatService.NotifyUserChangedAsync(userId);
            }
            catch
            {
                // Sem o aviso, o efeito aparece só quando o usuário fizer a próxima requisição ou recarregar.
            }
        }

        private void Close() => MudDialog.Close();
    }
}
