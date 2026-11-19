using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    /// <summary>Edita o nome de outro usuário (ação do administrador). Fecha devolvendo o nome novo quando a API aceita.</summary>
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
        private bool _saving;
        private List<string> _errors = [];

        protected override void OnInitialized() => _userName = User.UserName;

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
            if (_saving || string.IsNullOrWhiteSpace(_userName)) return;

            _errors.Clear();
            _saving = true;

            var result = await UserAdminService.RenameUserAsync(User.Id, _userName);
            _saving = false;

            if (!result.Success)
            {
                _errors = [.. result.Errors];
                return;
            }

            MudDialog.Close(DialogResult.Ok(UserNameRules.Normalize(_userName)));
        }

        private void Cancel() => MudDialog.Cancel();
    }
}
