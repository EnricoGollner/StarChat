using Microsoft.AspNetCore.Components;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Authentication
{
    public partial class Login
    {
        [Inject]
        private AuthService AuthService { get; set; } = null!;
        [Inject]
        private NavigationManager Navigation { get; set; } = null!;
        [Inject]
        private ISnackbar Snackbar { get; set; } = null!;

        private bool _loading = false;
        private List<string> errors = [];

        private MudForm form = null!;
        private MudTextField<string> userNameTextField = null!;
        private LoginDTO model = new();

        private bool showPassword;

        InputType PasswordInput => showPassword
            ? InputType.Text
            : InputType.Password;
        string PasswordIcon => showPassword
            ? Icons.Material.Filled.Visibility
            : Icons.Material.Filled.VisibilityOff;

        void TogglePassword() => showPassword = !showPassword;

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (firstRender)
                await userNameTextField.FocusAsync();
        }

        private async Task LoginUser()
        {
            errors.Clear();
            await form.Validate();

            if (form.IsValid)
            {
                _loading = true;
                var result = await AuthService.AuthenticateAsync(model);
                if (!result.Success)
                {
                    errors = result.Errors.ToList();
                    _loading = false;
                    return;
                }

                _loading = false;
                Navigation.NavigateTo("/chat");
            }
        }
    }
}