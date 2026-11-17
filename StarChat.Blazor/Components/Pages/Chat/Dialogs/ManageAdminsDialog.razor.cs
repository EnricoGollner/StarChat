using Microsoft.AspNetCore.Components;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    public partial class ManageAdminsDialog
    {
        [CascadingParameter]
        IMudDialogInstance MudDialog { get; set; } = null!;

        [Inject]
        UserAdminService UserAdminService { get; set; } = null!;

        [Inject]
        ChatService ChatService { get; set; } = null!;

        [Inject]
        ISnackbar Snackbar { get; set; } = null!;

        private List<UserSummaryDTO> _users = [];
        private bool _loading = true;
        private string? _busyId;

        protected override async Task OnInitializedAsync()
        {
            var result = await UserAdminService.ListUsersAsync();
            if (result.Success)
                _users = [.. result.Data!];
            else
                Snackbar.Add(result.Errors[0], Severity.Error);

            _loading = false;
        }

        private async Task Promote(UserSummaryDTO user)
        {
            _busyId = user.Id;

            var result = await UserAdminService.PromoteToAdminAsync(user.Id);
            if (result.Success)
            {
                user.IsAdmin = true;
                await NotifyRolesChanged(user);
                Snackbar.Add($"{user.UserName} agora é administrador.", Severity.Success);
            }
            else
                Snackbar.Add(result.Errors[0], Severity.Error);

            _busyId = null;
        }

        private async Task Demote(UserSummaryDTO user)
        {
            _busyId = user.Id;

            var result = await UserAdminService.DemoteFromAdminAsync(user.Id);
            if (result.Success)
            {
                user.IsAdmin = false;
                await NotifyRolesChanged(user);
                Snackbar.Add($"{user.UserName} não é mais administrador.", Severity.Success);
            }
            else
                Snackbar.Add(result.Errors[0], Severity.Error);

            _busyId = null;
        }

        /// <summary>Faz a tela do usuário afetado se atualizar na hora. Se falhar, a mudança já valeu na API.</summary>
        private async Task NotifyRolesChanged(UserSummaryDTO user)
        {
            try
            {
                await ChatService.NotifyRolesChangedAsync(user.Id);
            }
            catch
            {
                // Sem o aviso, o usuário só vê a mudança ao recarregar a página.
            }
        }

        private void Close() => MudDialog.Close();
    }
}
