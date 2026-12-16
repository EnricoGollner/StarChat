using System.Text.RegularExpressions;
using Microsoft.JSInterop;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Services
{
    /// <summary>Onde a aparência do app fica guardada na conta do usuário (implementado pelo <see cref="ChatService"/>, que fala com a API).</summary>
    public interface IAppearanceStore
    {
        /// <summary>Aparência guardada na conta, ou null se a API não responder ou não houver usuário logado.</summary>
        Task<AppAppearanceDTO?> GetAppearanceAsync();

        Task<Result> SaveAppearanceAsync(AppAppearanceDTO appearance);
    }

    /// <summary>
    /// Aparência do app escolhida pelo usuário (cor de destaque e tema). Fica na conta (vale em qualquer dispositivo) e tem uma
    /// cópia no navegador: no <c>localStorage</c>, lida depois da primeira renderização, e num cookie, lido pelo servidor antes
    /// dela para a página já abrir com as cores certas. O layout escuta <see cref="Changed"/> para reaplicar o tema.
    /// </summary>
    public sealed partial class AppThemeState(IJSRuntime js, IAppearanceStore store) : IDisposable
    {
        /// <summary>Cor padrão do app.</summary>
        public const string DefaultAccent = "#F4775A";

        /// <summary>Cookie com a cópia da aparência, no formato <c>modo.l|d.rrggbb</c> (o "l" ou "d" é o tema do sistema na última visita).</summary>
        public const string CookieName = "starchat.appearance";

        private DotNetObjectReference<AppThemeState>? _reference;
        private bool _systemIsLight;
        private bool _loadedFromAccount;

        /// <summary>Cor escolhida (#rrggbb) ou null para a padrão.</summary>
        public string? Accent { get; private set; }

        public AppThemeMode Mode { get; private set; } = AppThemeMode.Dark;

        /// <summary>O tema em uso é o claro (já resolvido o modo "do sistema").</summary>
        public bool IsLight => Mode == AppThemeMode.Light || (Mode == AppThemeMode.System && _systemIsLight);

        public event Action? Changed;

        /// <summary>Valores iniciais vindos do cookie, antes da primeira renderização (sem avisar ninguém).</summary>
        public void InitializeFromCookie(string? cookie)
        {
            if (TryParseCookie(cookie, out AppThemeMode mode, out bool systemIsLight, out string? accent))
                (Mode, _systemIsLight, Accent) = (mode, systemIsLight, accent);
        }

        /// <summary>Lê a cópia guardada no navegador; só funciona depois da primeira renderização. Se a conta já foi lida, ela vale.</summary>
        public async Task LoadAsync()
        {
            try
            {
                string? stored = await js.InvokeAsync<string?>("starChatTheme.get");
                string? mode = await js.InvokeAsync<string?>("starChatTheme.getMode");
                _systemIsLight = await js.InvokeAsync<bool>("starChatTheme.systemIsLight");
                _reference ??= DotNetObjectReference.Create(this);
                await js.InvokeVoidAsync("starChatTheme.watchSystem", _reference);

                if (!_loadedFromAccount)
                {
                    Accent = ValidColor(stored);
                    Mode = ParseMode(mode);
                }
                await ApplyAsync();
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException) { }
        }

        /// <summary>
        /// Usa a aparência guardada na conta (chamado ao entrar no chat). Se a conta ainda não tem uma, grava nela a escolhida
        /// neste navegador, para quem já tinha escolhido antes de a aparência ir para a conta.
        /// </summary>
        public async Task LoadFromAccountAsync()
        {
            AppAppearanceDTO? saved = await store.GetAppearanceAsync();
            if (saved == null)
                return;

            _loadedFromAccount = true;
            if (saved.Theme == null && saved.Accent == null)
            {
                if (Mode != AppThemeMode.Dark || Accent != null)
                    await SaveToAccountAsync();
                return;
            }

            AppThemeMode mode = saved.Theme ?? AppThemeMode.Dark;
            string? accent = ValidColor(saved.Accent);
            if (mode == Mode && accent == Accent)
                return;

            (Mode, Accent) = (mode, accent);
            await ApplyAsync();
            await StoreInBrowserAsync();
        }

        /// <summary>Define (ou limpa, com null) a cor e guarda na conta e no navegador.</summary>
        public async Task<Result> SetAccentAsync(string? color)
        {
            string? valid = ValidColor(color);
            if (valid == Accent)
                return Result.Ok();

            Accent = valid;
            Changed?.Invoke();
            await StoreInBrowserAsync();
            return await SaveToAccountAsync();
        }

        /// <summary>Define o tema e guarda na conta e no navegador.</summary>
        public async Task<Result> SetModeAsync(AppThemeMode mode)
        {
            if (mode == Mode)
                return Result.Ok();

            Mode = mode;
            await ApplyAsync();
            await StoreInBrowserAsync();
            return await SaveToAccountAsync();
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

        /// <summary>Lê o cookie <see cref="CookieName"/> (gravado pelo appTheme.js). Falha se o valor não estiver no formato.</summary>
        public static bool TryParseCookie(string? cookie, out AppThemeMode mode, out bool systemIsLight, out string? accent)
        {
            (mode, systemIsLight, accent) = (AppThemeMode.Dark, false, null);
            string[] parts = cookie?.Split('.') ?? [];
            if (parts.Length != 3 || parts[0] is not ("dark" or "light" or "system") || parts[1] is not ("l" or "d"))
                return false;

            accent = parts[2].Length == 0 ? null : ValidColor("#" + parts[2]);
            if (parts[2].Length > 0 && accent == null)
                return false;

            mode = ParseMode(parts[0]);
            systemIsLight = parts[1] == "l";
            return true;
        }

        /// <summary>O cookie indica tema claro (já resolvido o modo "do sistema" pela última visita). Usado para marcar o &lt;html&gt; no servidor.</summary>
        public static bool CookieIsLight(string? cookie) =>
            TryParseCookie(cookie, out AppThemeMode mode, out bool systemIsLight, out _)
            && (mode == AppThemeMode.Light || (mode == AppThemeMode.System && systemIsLight));

        private Task<Result> SaveToAccountAsync() =>
            store.SaveAppearanceAsync(new AppAppearanceDTO { Theme = Mode, Accent = Accent });

        private async Task StoreInBrowserAsync()
        {
            await InvokeAsync("starChatTheme.set", Accent);
            await InvokeAsync("starChatTheme.setMode", ModeName(Mode));
        }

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
