using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Data.Entity;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    public partial class MediaViewerDialog
    {
        [CascadingParameter]
        IMudDialogInstance MudDialog { get; set; } = null!;

        [Inject]
        IJSRuntime JSRuntime { get; set; } = null!;

        [Parameter]
        public List<ChatMessageAttachment> Attachments { get; set; } = null!;

        [Parameter]
        public int InitialIndex { get; set; } = 0;

        /// <summary>Renova a URL pré-assinada de um anexo cuja imagem não carregou (ex.: expirou com o visualizador aberto).</summary>
        [Parameter]
        public EventCallback<ChatMessageAttachment> OnImageError { get; set; }

        private int SelectedIndex { get; set; } = 0;
        private bool IsZoomed { get; set; } = false;
        private double ZoomLevel { get; set; } = 1.0;
        private double PanX { get; set; } = 0;
        private double PanY { get; set; } = 0;
        private ElementReference thumbnailsContainerRef;

        protected override void OnInitialized()
        {
            SelectedIndex = InitialIndex;
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (!firstRender && thumbnailsContainerRef.Context != null)
            {
                await ScrollToActiveThumbnail();
            }
        }

        private void Previous()
        {
            if (SelectedIndex > 0)
            {
                SelectedIndex--;
                ResetZoom();
                StateHasChanged();
            }
        }

        private void Next()
        {
            if (SelectedIndex < Attachments.Count - 1)
            {
                SelectedIndex++;
                ResetZoom();
                StateHasChanged();
            }
        }

        private void GoToImage(int index)
        {
            if (index >= 0 && index < Attachments.Count)
            {
                SelectedIndex = index;
                ResetZoom();
                StateHasChanged();
            }
        }

        private void ToggleZoom()
        {
            if (IsZoomed)
            {
                ResetZoom();
            }
            else
            {
                ZoomLevel = 2.0;
                IsZoomed = true;
            }
            StateHasChanged();
        }

        private void ResetZoom()
        {
            ZoomLevel = 1.0;
            PanX = 0;
            PanY = 0;
            IsZoomed = false;
        }

        private void HandleWheel(WheelEventArgs e)
        {
            if (e.CtrlKey || e.MetaKey)
            {
                // Zoom com Ctrl + Scroll
                if (e.DeltaY < 0 && ZoomLevel < 5.0)
                {
                    ZoomLevel += 0.2;
                    IsZoomed = true;
                }
                else if (e.DeltaY > 0 && ZoomLevel > 1.0)
                {
                    ZoomLevel -= 0.2;
                    if (ZoomLevel <= 1.0)
                    {
                        ResetZoom();
                    }
                }
                StateHasChanged();
            }
        }

        private void HandleImageClick()
        {
            if (IsZoomed)
            {
                ResetZoom();
                StateHasChanged();
            }
        }

        private async Task DownloadCurrentImage()
        {
            if (SelectedIndex >= 0 && SelectedIndex < Attachments.Count)
            {
                var attachment = Attachments[SelectedIndex];

                // O download é feito pelo servidor com a URL atual; se ela já expirou, renova antes.
                if (attachment.PresignedURL.ExpirationDate < DateTime.UtcNow)
                    await OnImageError.InvokeAsync(attachment);

                try
                {
                    var imageBytes = await new HttpClient().GetByteArrayAsync(attachment.PresignedURL.URL);

                    var base64 = Convert.ToBase64String(imageBytes);
                    var contentType = attachment.ContentType ?? "image/jpeg";

                    await JSRuntime.InvokeVoidAsync("downloadImageFromBase64",
                        base64,
                        attachment.Name,
                        contentType);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Erro ao baixar: {ex.Message}");
                }
            }
        }

        private async Task ScrollToActiveThumbnail()
        {
            try
            {
                await JSRuntime.InvokeVoidAsync("scrollToActiveThumbnail", SelectedIndex);
            }
            catch
            {
                // Ignora erros de JS
            }
        }

        private string GetThumbnailClass(int index)
        {
            return SelectedIndex == index ? "thumbnail-active" : "thumbnail-inactive";
        }
    }
}