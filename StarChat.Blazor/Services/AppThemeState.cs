using System.Text.RegularExpressions;
using Microsoft.JSInterop;

namespace StarChat.Blazor.Services
{
    /// <summary>Tema escolhido pelo usuário. Os valores são gravados no navegador por nome; o escuro é o padrão.</summary>
    public enum AppThemeMode { Dark, Light, System }

    /// <summary>
    /// Aparência do app escolhida pelo usuário (cor de destaque e tema), guardada no navegador (<c>localStorage</c>). Vale só
    /// naquele dispositivo. O layout escuta <see cref="Changed"/> para reaplicar o tema.
    /// </summary>
    public sealed partial class AppThemeState(IJSRuntime js) : IDisposable
    {
        /// <summary>Cor padrão do app.</summary>
        public const string DefaultAccent = "#F4775A";

        private DotNetObjectReference<AppThemeState>? _reference;
        private bool _systemIsLight;

        /// <summary>Cor escolhida (#RRGGBB) ou null para a padrão.</summary>
        public string? Accent { get; private set; }

        public AppThemeMode Mode { get; private set; } = AppThemeMode.Dark;

        /// <summary>O tema em uso é o claro (já resolvido o modo "do sistema").</summary>
        public bool IsLight => Mode == AppThemeMode.Light || (Mode == AppThemeMode.System && _systemIsLight);

        public event Action? Changed;

        /// <summary>Lê a aparência guardada no navegador; só funciona depois da primeira renderização.</summary>
        public async Task LoadAsync()
        {
            try
            {
                string? stored = await js.InvokeAsync<string?>("starChatTheme.get");
                string? mode = await js.InvokeAsync<string?>("starChatTheme.getMode");
                _systemIsLight = await js.InvokeAsync<bool>("starChatTheme.systemIsLight");
                _reference ??= DotNetObjectReference.Create(this);
                await js.InvokeVoidAsync("starChatTheme.watchSystem", _reference);

                Accent = ValidColor(stored);
                Mode = ParseMode(mode);
                await ApplyAsync();
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException) { }
        }

        /// <summary>Define (ou limpa, com null) a cor e guarda no navegador.</summary>
        public async Task SetAccentAsync(string? color)
        {
            string? valid = ValidColor(color);
            if (valid == Accent)
                return;

            Accent = valid;
            Changed?.Invoke();
            await InvokeAsync("starChatTheme.set", Accent);
        }

        public async Task SetModeAsync(AppThemeMode mode)
        {
            if (mode == Mode)
                return;

            Mode = mode;
            await ApplyAsync();
            await InvokeAsync("starChatTheme.setMode", ModeName(mode));
        }

        [JSInvokable]
        public async Task OnSystemThemeChanged(bool light)
        {
            _systemIsLight = light;
            if (Mode == AppThemeMode.System)
                await ApplyAsync();
        }

        /// <summary>Nome gravado no navegador; "dark" é o padrão e não é gravado.</summary>
        public static string ModeName(AppThemeMode mode) => mode switch
        {
            AppThemeMode.Light => "light",
            AppThemeMode.System => "system",
            _ => "dark",
        };

        public static AppThemeMode ParseMode(string? name) => name switch
        {
            "light" => AppThemeMode.Light,
            "system" => AppThemeMode.System,
            _ => AppThemeMode.Dark,
        };

        public static string? ValidColor(string? color) =>
            color != null && HexColor().IsMatch(color) ? color.ToLowerInvariant() : null;

        private async Task ApplyAsync()
        {
            Changed?.Invoke();
            await InvokeAsync("starChatTheme.applyTheme", IsLight);
        }

        private async Task InvokeAsync(string identifier, params object?[] args)
        {
            try { await js.InvokeVoidAsync(identifier, args); }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException) { }
        }

        public void Dispose() => _reference?.Dispose();

        [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
        private static partial Regex HexColor();
    }
}
