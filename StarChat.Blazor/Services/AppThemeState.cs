using System.Text.RegularExpressions;
using Microsoft.JSInterop;

namespace StarChat.Blazor.Services
{
    /// <summary>
    /// Cor de destaque do app escolhida pelo usuário, guardada no navegador (<c>localStorage</c>). Vale só naquele dispositivo.
    /// O layout escuta <see cref="Changed"/> para reaplicar o tema.
    /// </summary>
    public sealed partial class AppThemeState(IJSRuntime js)
    {
        /// <summary>Cor padrão do app.</summary>
        public const string DefaultAccent = "#F4775A";

        /// <summary>Cor escolhida (#RRGGBB) ou null para a padrão.</summary>
        public string? Accent { get; private set; }

        public event Action? Changed;

        /// <summary>Lê a cor guardada no navegador; só funciona depois da primeira renderização.</summary>
        public async Task LoadAsync()
        {
            try
            {
                string? stored = await js.InvokeAsync<string?>("starChatTheme.get");
                Apply(stored);
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException) { }
        }

        /// <summary>Define (ou limpa, com null) a cor e guarda no navegador.</summary>
        public async Task SetAccentAsync(string? color)
        {
            Apply(color);
            try { await js.InvokeVoidAsync("starChatTheme.set", Accent); }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException) { }
        }

        private void Apply(string? color)
        {
            string? valid = color != null && HexColor().IsMatch(color) ? color.ToLowerInvariant() : null;
            if (valid == Accent)
                return;
            Accent = valid;
            Changed?.Invoke();
        }

        [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
        private static partial Regex HexColor();
    }
}
