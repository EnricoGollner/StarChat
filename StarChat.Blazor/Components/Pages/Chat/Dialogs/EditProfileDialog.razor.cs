using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using MudBlazor;
using StarChat.Blazor.Services;
using StarChat.Core;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    /// <summary>Edita o nome de usuário (login) e o nome de exibição do usuário logado. Fecha devolvendo os nomes novos quando a API aceita.</summary>
    public partial class EditProfileDialog
    {
        [CascadingParameter]
        IMudDialogInstance MudDialog { get; set; } = null!;

        [Inject]
        AuthService AuthService { get; set; } = null!;

        [Inject]
        ChatService ChatService { get; set; } = null!;

        [Inject]
        AppThemeState ThemeState { get; set; } = null!;

        [Inject]
        ISnackbar Snackbar { get; set; } = null!;

        [Parameter]
        public string CurrentUserId { get; set; } = string.Empty;

        [Parameter]
        public string CurrentUserName { get; set; } = string.Empty;

        [Parameter]
        public string CurrentDisplayName { get; set; } = string.Empty;

        private MudTextField<string> _field = null!;
        private string _userName = string.Empty;
        private string _displayName = string.Empty;
        private bool _saving;
        private List<string> _errors = [];
        private MudFileUpload<IBrowserFile>? _photoUpload;
        private bool _hasPhoto;
        private bool _photoBusy;
        private string? _photoError;

        private MudFileUpload<IBrowserFile>? _bannerUpload;
        private string? _bannerUrl;
        private string? _accentColor;
        private bool _bannerBusy;
        private string? _bannerError;

        protected override async Task OnInitializedAsync()
        {
            _userName = CurrentUserName;
            _displayName = CurrentDisplayName;
            if (CurrentUserId.Length > 0)
                _hasPhoto = await ChatService.GetAvatarUrlAsync(CurrentUserId) != null;

            if (CurrentUserId.Length > 0 && await ChatService.GetProfileCardAsync(CurrentUserId) is { } card)
            {
                _bannerUrl = card.Banner?.URL;
                _accentColor = card.AccentColor;
            }
        }

        /// <summary>Envia a capa escolhida na hora; o tamanho é conferido antes, para não transferir um arquivo que a API recusaria.</summary>
        private async Task UploadBanner(IBrowserFile? file)
        {
            if (file == null || _bannerBusy)
                return;

            _bannerError = null;
            if (file.Size > AttachmentRules.MaxAvatarSizeBytes)
            {
                _bannerError = $"A imagem precisa ter até {AttachmentRules.MaxAvatarSizeBytes / (1024 * 1024)} MB.";
                await ClearBannerInput();
                return;
            }

            _bannerBusy = true;
            try
            {
                using var buffer = new MemoryStream();
                await using (Stream stream = file.OpenReadStream(AttachmentRules.MaxAvatarSizeBytes))
                    await stream.CopyToAsync(buffer);

                var result = await ChatService.UploadBannerAsync(file.Name, file.ContentType, buffer.ToArray());
                if (!result.Success)
                {
                    _bannerError = result.Errors[0];
                    return;
                }

                _bannerUrl = result.Data!.URL;
                Snackbar.Add("Capa do perfil atualizada.", Severity.Success);
            }
            catch (IOException)
            {
                _bannerError = "Não foi possível ler a imagem escolhida.";
            }
            finally
            {
                _bannerBusy = false;
                await ClearBannerInput();
            }
        }

        private async Task RemoveBanner()
        {
            if (_bannerBusy)
                return;

            _bannerError = null;
            _bannerBusy = true;
            var result = await ChatService.RemoveBannerAsync();
            _bannerBusy = false;

            if (!result.Success)
            {
                _bannerError = result.Errors[0];
                return;
            }

            _bannerUrl = null;
        }

        /// <summary>Troca o tema do app na hora; se a conta não aceitar, a escolha vale só neste navegador e o usuário é avisado.</summary>
        private async Task SetThemeMode(AppThemeMode mode) => WarnIfNotSaved(await ThemeState.SetModeAsync(mode));

        private async Task SetAppAccent(string? color) => WarnIfNotSaved(await ThemeState.SetAccentAsync(color));

        private void WarnIfNotSaved(Result result)
        {
            if (!result.Success)
                Snackbar.Add($"{result.Errors[0]} A escolha vale só neste navegador por enquanto.", Severity.Warning);
        }

        private Task SetAccentColor(ChangeEventArgs e) => SaveAccentColor(e.Value as string);

        private Task ClearAccentColor() => SaveAccentColor(null);

        private async Task SaveAccentColor(string? color)
        {
            if (_bannerBusy)
                return;

            _bannerError = null;
            _bannerBusy = true;
            var result = await ChatService.SetAccentColorAsync(color);
            _bannerBusy = false;

            if (!result.Success)
            {
                _bannerError = result.Errors[0];
                return;
            }

            _accentColor = color?.ToUpperInvariant();
        }

        private Task ClearBannerInput() => _bannerUpload?.ClearAsync() ?? Task.CompletedTask;

        /// <summary>Envia a foto escolhida na hora; o tamanho é conferido antes, para não transferir um arquivo que a API recusaria.</summary>
        private async Task UploadPhoto(IBrowserFile? file)
        {
            if (file == null || _photoBusy)
                return;

            _photoError = null;
            if (file.Size > AttachmentRules.MaxAvatarSizeBytes)
            {
                _photoError = $"A foto precisa ter até {AttachmentRules.MaxAvatarSizeBytes / (1024 * 1024)} MB.";
                await ClearPhotoInput();
                return;
            }

            _photoBusy = true;
            try
            {
                using var buffer = new MemoryStream();
                await using (Stream stream = file.OpenReadStream(AttachmentRules.MaxAvatarSizeBytes))
                    await stream.CopyToAsync(buffer);

                var result = await ChatService.UploadAvatarAsync(CurrentUserId, file.Name, file.ContentType, buffer.ToArray());
                if (!result.Success)
                {
                    _photoError = result.Errors[0];
                    return;
                }

                _hasPhoto = true;
                Snackbar.Add("Foto de perfil atualizada.", Severity.Success);
            }
            catch (IOException)
            {
                _photoError = "Não foi possível ler a foto escolhida.";
            }
            finally
            {
                _photoBusy = false;
                await ClearPhotoInput();
            }
        }

        private async Task RemovePhoto()
        {
            if (_photoBusy)
                return;

            _photoError = null;
            _photoBusy = true;
            var result = await ChatService.RemoveAvatarAsync(CurrentUserId);
            _photoBusy = false;

            if (!result.Success)
            {
                _photoError = result.Errors[0];
                return;
            }

            _hasPhoto = false;
            Snackbar.Add("Foto de perfil removida.", Severity.Success);
        }

        /// <summary>Limpa a seleção para que escolher o mesmo arquivo de novo dispare o envio.</summary>
        private Task ClearPhotoInput() => _photoUpload?.ClearAsync() ?? Task.CompletedTask;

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
            if (_saving || string.IsNullOrWhiteSpace(_userName) || string.IsNullOrWhiteSpace(_displayName)) return;

            _errors.Clear();
            _saving = true;

            var result = await AuthService.UpdateProfileAsync(_userName, _displayName);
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
