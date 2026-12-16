using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Authentication
{
    /// <summary>Formulário de cadastro, exibido pela <see cref="AuthPage"/>.</summary>
    public partial class RegisterForm
    {
        [Inject]
        private AuthService AuthService { get; set; } = null!;
        [Inject]
        private NavigationManager Navigation { get; set; } = null!;

        [Inject]
        private ISnackbar Snackbar { get; set; } = null!;

        /// <summary>Indica se este formulário é o visível na página; só ele recebe o foco ao abrir.</summary>
        [Parameter]
        public bool Active { get; set; }

        private bool _loading = false;
        private List<string> errors = [];

        private MudForm form = null!;
        private MudTextField<string> userNameTextField = null!;
        private RegisterDTO model = new();

        private bool showPassword;
        private bool showConfirmPassword;

        InputType PasswordInput => showPassword ? InputType.Text : InputType.Password;
        InputType ConfirmPasswordInput => showConfirmPassword ? InputType.Text : InputType.Password;

        string PasswordIcon => showPassword
            ? Icons.Material.Filled.Visibility
            : Icons.Material.Filled.VisibilityOff;
        string ConfirmPasswordIcon => showConfirmPassword
            ? Icons.Material.Filled.Visibility
            : Icons.Material.Filled.VisibilityOff;

        void TogglePassword() => showPassword = !showPassword;

        void ToggleConfirmPassword() => showConfirmPassword = !showConfirmPassword;

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (firstRender && Active)
                await FocusAsync();
        }

        /// <summary>Limpa os avisos de validação; usado quando o formulário sai de vista, para não voltar com erros de campos que só perderam o foco.</summary>
        public void ResetValidation() => form.ResetValidation();

        /// <summary>Coloca o foco no nome de usuário.</summary>
        public async Task FocusAsync()
        {
            try
            {
                await userNameTextField.FocusAsync();
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
            {
                // Circuito desconectado antes de aplicar o foco.
            }
        }

        private async Task RegisterUser()
        {
            errors.Clear();
            await form.Validate();

            if (form.IsValid)
            {
                _loading = true;
                var result = await AuthService.RegisterUser(model);
                if (!result.Success)
                {
                    errors = result.Errors.ToList();
                    _loading = false;
                    return;
                }
                Snackbar.Add(result.Data!, Severity.Success);

                await LoginUser();
            }
        }

        private async Task LoginUser()
        {
            var result = await AuthService.AuthenticateAsync(new()
            {
                UserName = model.UserName,
                Password = model.Password
            });

            if (!result.Success)
            {
                Snackbar.Add("Erro ao autenticar usuário.", Severity.Error);
                _loading = false;
                Navigation.NavigateTo("/");
                return;
            }

            _loading = false;
            Navigation.NavigateTo("/chat");
        }
    }
}