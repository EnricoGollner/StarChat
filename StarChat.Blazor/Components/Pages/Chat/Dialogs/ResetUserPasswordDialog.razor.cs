using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    /// <summary>Permite ao administrador principal definir diretamente uma nova senha para outro usuário.</summary>
    public partial class ResetUserPasswordDialog
    {
        [CascadingParameter]
        IMudDialogInstance MudDialog { get; set; } = null!;

        [Inject]
        ChatService ChatService { get; set; } = null!;

        [Parameter]
        public UserSummaryDTO User { get; set; } = null!;

        private string _newPassword = string.Empty;
        private string _confirmPassword = string.Empty;
        private bool _showPassword;
        private bool _saving;
        private List<string> _errors = [];

        private InputType PasswordInput => _showPassword ? InputType.Text : InputType.Password;
        private string PasswordIcon => _showPassword ? Icons.Material.Filled.Visibility : Icons.Material.Filled.VisibilityOff;

        private void TogglePassword() => _showPassword = !_showPassword;

        private async Task HandleKeyDown(KeyboardEventArgs e)
        {
            if (e.Key == "Enter")
                await Save();
        }

        private async Task Save()
        {
            if (_saving || string.IsNullOrWhiteSpace(_newPassword) || string.IsNullOrWhiteSpace(_confirmPassword))
                return;

            _errors.Clear();
            if (_newPassword != _confirmPassword)
            {
                _errors = ["As senhas não conferem."];
                return;
            }

            _saving = true;
            var result = await ChatService.ResetUserPasswordAsync(User.Id, _newPassword, _confirmPassword);
            _saving = false;

            if (!result.Success)
            {
                _errors = [.. result.Errors];
                return;
            }

            MudDialog.Close(DialogResult.Ok(true));
        }

        private void Cancel() => MudDialog.Cancel();
    }
}
