using Microsoft.AspNetCore.Components;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Authentication
{
    public partial class ResetPassword
    {
        [Inject]
        private AuthService AuthService { get; set; } = null!;

        [Inject]
        private NavigationManager Navigation { get; set; } = null!;

        [SupplyParameterFromQuery(Name = "token")]
        public string? Token { get; set; }

        private MudForm _form = null!;
        private readonly CompletePasswordResetDTO _model = new();
        private List<string> _errors = [];
        private bool _tokenFromQuery;
        private bool _showPassword;
        private bool _loading;
        private bool _completed;

        private InputType PasswordInput => _showPassword ? InputType.Text : InputType.Password;
        private string PasswordIcon => _showPassword ? Icons.Material.Filled.Visibility : Icons.Material.Filled.VisibilityOff;

        protected override void OnParametersSet()
        {
            if (!string.IsNullOrWhiteSpace(Token))
            {
                _model.Token = Token;
                _tokenFromQuery = true;
            }
        }

        private void TogglePassword() => _showPassword = !_showPassword;

        private async Task SubmitAsync()
        {
            if (_loading) return;

            await _form.Validate();
            if (!_form.IsValid) return;

            _errors.Clear();
            if (_model.NewPassword != _model.ConfirmPassword)
            {
                _errors = ["As senhas não conferem."];
                return;
            }

            _loading = true;
            var result = await AuthService.CompletePasswordResetAsync(_model);
            _loading = false;

            if (!result.Success)
            {
                _errors = [.. result.Errors];
                return;
            }

            _completed = true;
        }

        private void GoToLogin() => Navigation.NavigateTo("/");
    }
}
