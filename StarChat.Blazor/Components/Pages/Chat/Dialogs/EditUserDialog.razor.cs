using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    /// <summary>Edita o nome de usuário (login) e o nome de exibição de outro usuário (ação do administrador). Fecha devolvendo os nomes novos quando a API aceita.</summary>
    public partial class EditUserDialog
    {
        [CascadingParameter]
        IMudDialogInstance MudDialog { get; set; } = null!;

        [Inject]
        UserAdminService UserAdminService { get; set; } = null!;

        [Parameter]
        public UserSummaryDTO User { get; set; } = null!;

        private MudTextField<string> _field = null!;
        private string _userName = string.Empty;
        private string _displayName = string.Empty;
        private bool _saving;
        private List<string> _errors = [];

        protected override void OnInitialized()
        {
            _userName = User.UserName;
            _displayName = User.DisplayName;
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (firstRender)
                await _field.SelectAsync();
        }

        private async Task HandleKeyDown(KeyboardEventArgs e)
        {
            if (e.Key == "Enter")
                await Save();
        }

        private async Task Save()
        {
            if (_saving || string.IsNullOrWhiteSpace(_userName) || string.IsNullOrWhiteSpace(_displayName)) return;

            _errors.Clear();
            _saving = true;

            var result = await UserAdminService.UpdateUserAsync(User.Id, _userName, _displayName);
            _saving = false;

            if (!result.Success)
            {
                _errors = [.. result.Errors];
                return;
            }

            MudDialog.Close(DialogResult.Ok(new UpdateUserDTO { UserName = UserNameRules.Normalize(_userName), DisplayName = UserNameRules.Normalize(_displayName) }));
        }

        private void Cancel() => MudDialog.Cancel();
    }
}
