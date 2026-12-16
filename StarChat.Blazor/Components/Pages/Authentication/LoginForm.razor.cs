using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Authentication
{
    /// <summary>Formulário de entrada, exibido pela <see cref="AuthPage"/>.</summary>
    public partial class LoginForm
    {
        [Inject]
        private AuthService AuthService { get; set; } = null!;
        [Inject]
        private NavigationManager Navigation { get; set; } = null!;
        [Inject]
        private ISnackbar Snackbar { get; set; } = null!;

        [Inject]
        private ProtectedLocalStorage Storage { get; set; } = null!;

        /// <summary>Indica se este formulário é o visível na página; só ele recebe o foco ao abrir.</summary>
        [Parameter]
        public bool Active { get; set; }

        private const string RememberKey = "RememberedCredentials";
        private bool rememberMe;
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
            if (!firstRender)
                return;

            // Sessão guardada no navegador (refresh token ainda válido): entra direto, sem pedir a senha.
            if (await AuthService.TryRestoreSessionAsync())
            {
                Navigation.NavigateTo("/chat");
                return;
            }

            await LoadRememberedCredentialsAsync();
            if (Active)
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

        /// <summary>Preenche o formulário com as credenciais salvas no armazenamento protegido do navegador.</summary>
        private async Task LoadRememberedCredentialsAsync()
        {
            try
            {
                var result = await Storage.GetAsync<RememberedCredentials>(RememberKey);
                if (!result.Success || result.Value is null)
                    return;

                model.UserName = result.Value.UserName;
                model.Password = result.Value.Password;
                rememberMe = true;
                StateHasChanged();
            }
            catch (Exception)
            {
                // Dados corrompidos ou indisponíveis: segue com o formulário vazio.
            }
        }

        private async Task SaveOrClearRememberedCredentialsAsync()
        {
            try
            {
                if (rememberMe)
                    await Storage.SetAsync(RememberKey, new RememberedCredentials(model.UserName, model.Password));
                else
                    await Storage.DeleteAsync(RememberKey);
            }
            catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException or TaskCanceledException)
            {
                // Circuito desconectado durante o login.
            }
        }

        private sealed record RememberedCredentials(string UserName, string Password);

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

                await SaveOrClearRememberedCredentialsAsync();
                _loading = false;
                Navigation.NavigateTo("/chat");
            }
        }
    }
}