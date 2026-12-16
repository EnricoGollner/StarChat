using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.JSInterop;

namespace StarChat.Blazor.Components.Pages.Authentication
{
    /// <summary>
    /// Página de entrada e cadastro. As duas rotas usam o mesmo componente para o painel do céu poder varrer de um lado
    /// para o outro ao trocar de formulário, sem recriar a página.
    /// </summary>
    public partial class AuthPage : IAsyncDisposable
    {
        private const string RegisterPath = "cadastro";

        [Inject]
        private NavigationManager Navigation { get; set; } = null!;
        [Inject]
        private IJSRuntime JS { get; set; } = null!;

        private ElementReference _canvas;
        private LoginForm _loginForm = null!;
        private RegisterForm _registerForm = null!;
        private IJSObjectReference? _module;
        private IJSObjectReference? _sky;

        private bool _isRegister;
        /// <summary>Só anima a varredura depois da primeira troca; ao abrir a página o painel já aparece no lugar.</summary>
        private bool _animate;
        private bool _modeChanged;

        private string Mode => _isRegister ? "register" : "login";

        protected override void OnInitialized()
        {
            _isRegister = IsRegisterUri(Navigation.Uri);
            // A troca entre "/" e "/cadastro" reaproveita esta instância sem novos parâmetros, então o modo vem da navegação.
            Navigation.LocationChanged += OnLocationChanged;
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (firstRender)
            {
                await MountSkyAsync();
                return;
            }

            if (!_modeChanged)
                return;

            _modeChanged = false;
            await InvokeSkyAsync("setMode", Mode);
            if (_isRegister)
            {
                _loginForm.ResetValidation();
                await _registerForm.FocusAsync();
            }
            else
            {
                _registerForm.ResetValidation();
                await _loginForm.FocusAsync();
            }
        }

        private void ShowRegister() => Navigation.NavigateTo($"/{RegisterPath}");

        private void ShowLogin() => Navigation.NavigateTo("/");

        private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
        {
            bool isRegister = IsRegisterUri(e.Location);
            if (isRegister == _isRegister)
                return;

            _isRegister = isRegister;
            _animate = true;
            _modeChanged = true;
            _ = InvokeAsync(StateHasChanged);
        }

        private bool IsRegisterUri(string uri) =>
            Navigation.ToBaseRelativePath(uri).StartsWith(RegisterPath, StringComparison.OrdinalIgnoreCase);

        /// <summary>Liga a animação de estrelas e constelações do painel (wwwroot/js/authSky.js).</summary>
        private async Task MountSkyAsync()
        {
            try
            {
                _module = await JS.InvokeAsync<IJSObjectReference>("import", "./js/authSky.js");
                _sky = await _module.InvokeAsync<IJSObjectReference>("mount", _canvas, Mode);
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
            {
                // Sem o script o painel continua com o fundo do céu; só as estrelas animadas não aparecem.
            }
        }

        private async Task InvokeSkyAsync(string method, params object[] args)
        {
            if (_sky is null)
                return;

            try
            {
                await _sky.InvokeVoidAsync(method, args);
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or TaskCanceledException)
            {
                // Circuito desconectado: não há mais o que animar.
            }
        }

        public async ValueTask DisposeAsync()
        {
            Navigation.LocationChanged -= OnLocationChanged;
            await InvokeSkyAsync("destroy");

            try
            {
                if (_sky is not null)
                    await _sky.DisposeAsync();
                if (_module is not null)
                    await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // O navegador já fechou o circuito.
            }
        }
    }
}
