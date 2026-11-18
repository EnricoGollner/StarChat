using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using StarChat.Blazor.Services;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    /// <summary>Troca o nome do usuário logado. Fecha devolvendo o novo nome quando a API aceita.</summary>
    public partial class ChangeUserNameDialog
    {
        [CascadingParameter]
        IMudDialogInstance MudDialog { get; set; } = null!;

        [Inject]
        AuthService AuthService { get; set; } = null!;

        [Parameter]
        public string CurrentUserName { get; set; } = string.Empty;

        private MudTextField<string> _field = null!;
        private string _userName = string.Empty;
        private bool _saving;
        private List<string> _errors = [];

        protected override void OnInitialized() => _userName = CurrentUserName;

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

            var result = await AuthService.ChangeUserNameAsync(_userName);
            _saving = false;

            if (!result.Success)
            {
                _errors = [.. result.Errors];
                return;
            }

            MudDialog.Close(DialogResult.Ok(result.Data!));
        }

        private void Cancel() => MudDialog.Cancel();
    }
}
