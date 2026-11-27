using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    /// <summary>Exibe o link de uso único gerado pelo administrador principal para redefinição de senha.</summary>
    public partial class PasswordResetLinkDialog
    {
        [CascadingParameter]
        IMudDialogInstance MudDialog { get; set; } = null!;

        [Inject]
        IJSRuntime JSRuntime { get; set; } = null!;

        [Inject]
        ISnackbar Snackbar { get; set; } = null!;

        [Parameter]
        public string UserDisplayName { get; set; } = string.Empty;

        [Parameter]
        public string UserName { get; set; } = string.Empty;

        [Parameter]
        public string ResetUrl { get; set; } = string.Empty;

        [Parameter]
        public DateTime ExpiresAtUtc { get; set; }

        private string ExpirationText
        {
            get
            {
                int minutes = Math.Max(1, (int)Math.Ceiling((ExpiresAtUtc - DateTime.UtcNow).TotalMinutes));
                return minutes == 1 ? "1 minuto" : $"{minutes} minutos";
            }
        }

        private async Task CopyLink()
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("navigator.clipboard.writeText", ResetUrl);
                Snackbar.Add("Link copiado para a área de transferência.", Severity.Success);
            }
            catch
            {
                Snackbar.Add("Não foi possível copiar automaticamente. Selecione e copie o link manualmente.", Severity.Warning);
            }
        }

        private void Close() => MudDialog.Close();
    }
}
