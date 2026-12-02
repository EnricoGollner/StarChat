using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using StarChat.Blazor.Data.Entity;
using StarChat.Core;

namespace StarChat.Blazor.Components.Pages.Chat
{
    public partial class Chat
    {
        public sealed record ClipboardImage(string ContentType, long Size, string Preview);

        private ElementReference _composerInput;
        private IJSObjectReference? _imagePasteModule;
        private DotNetObjectReference<Chat>? _imagePasteReference;
        private readonly Dictionary<UploadAttachment, string> _pastedImagePreviews = [];
        private bool _pastingImages;
        private bool _editingAttachments;
        private bool _disposed;
        private int _pastedImageNumber;

        private async Task InitializeImagePasteAsync()
        {
            try
            {
                var module = await JSRuntime.InvokeAsync<IJSObjectReference>("import",
                    new Uri(new Uri(Navigation.BaseUri), "js/chatImagePaste.js").AbsoluteUri);
                if (_disposed)
                {
                    await module.DisposeAsync();
                    return;
                }

                _imagePasteModule = module;
                _imagePasteReference = DotNetObjectReference.Create(this);
                await module.InvokeVoidAsync("bindImagePaste", _composerInput, _imagePasteReference, AttachmentRules.MaxFiles);
                await module.InvokeVoidAsync("bindImageDrop", _composerInput, _imagePasteReference, AttachmentRules.MaxFiles);
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
            {
                if (!_disposed && ex is JSException)
                    Snackbar.Add("Não foi possível habilitar a colagem e o arraste de imagens.", Severity.Warning);
            }
        }

        [JSInvokable]
        public async Task<List<string>> AddPastedImagesAsync(IJSObjectReference batch, ClipboardImage[] images, bool hasMoreImages)
        {
            var acceptedPreviews = new List<string>();
            if (_disposed) return acceptedPreviews;

            if (!CanEditAttachments)
            {
                Snackbar.Add("Aguarde para adicionar imagens à mensagem.", Severity.Warning);
                return acceptedPreviews;
            }

            _pastingImages = true;
            StateHasChanged();
            try
            {
                for (int index = 0; index < Math.Min(images.Length, AttachmentRules.MaxFiles); index++)
                {
                    if (_disposed || _banned) break;
                    if (selectedFiles.Count >= AttachmentRules.MaxFiles)
                    {
                        hasMoreImages = true;
                        break;
                    }

                    ClipboardImage image = images[index];
                    string? extension = image.ContentType switch
                    {
                        "image/png" => ".png",
                        "image/jpeg" or "image/jpg" => ".jpg",
                        "image/jfif" or "image/pjpeg" => ".jfif",
                        "image/svg+xml" => ".svg",
                        "image/gif" => ".gif",
                        _ => null
                    };
                    if (extension == null || !AttachmentRules.IsContentTypeAllowed(extension, image.ContentType))
                    {
                        Snackbar.Add("Formato de imagem não aceito. Use PNG, JPEG, JFIF, GIF ou SVG.", Severity.Warning);
                        continue;
                    }

                    if (image.Size <= 0 || image.Size > AttachmentRules.MaxFileSizeBytes)
                    {
                        Snackbar.Add($"A imagem deve ter conteúdo e até {AttachmentRules.MaxFileSizeMb} MB.", Severity.Warning);
                        continue;
                    }

                    try
                    {
                        await using var reference = await batch.InvokeAsync<IJSStreamReference>("open", index);
                        await using var stream = await reference.OpenReadStreamAsync(AttachmentRules.MaxFileSizeBytes);
                        using var buffer = new MemoryStream((int)image.Size);
                        await stream.CopyToAsync(buffer);
                        if (_disposed || _banned) break;
                        if (selectedFiles.Count >= AttachmentRules.MaxFiles)
                        {
                            hasMoreImages = true;
                            break;
                        }

                        var attachment = new UploadAttachment
                        {
                            Name = $"imagem-colada-{++_pastedImageNumber}{extension}",
                            ContentType = image.ContentType,
                            Bytes = buffer.ToArray()
                        };
                        selectedFiles.Add(attachment);
                        _pastedImagePreviews.Add(attachment, image.Preview);
                        acceptedPreviews.Add(image.Preview);
                    }
                    catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException or IOException)
                    {
                        if (!_disposed)
                            Snackbar.Add("Não foi possível ler a imagem colada.", Severity.Error);
                    }
                }

                if (hasMoreImages && !_disposed)
                    Snackbar.Add($"Limite de {AttachmentRules.MaxFiles} arquivos por mensagem.", Severity.Warning);

                return acceptedPreviews;
            }
            finally
            {
                _pastingImages = false;
                if (!_disposed)
                    StateHasChanged();
            }
        }

        private async Task RemoveDraftAttachmentAsync(UploadAttachment file)
        {
            if (!CanEditAttachments) return;

            selectedFiles.Remove(file);
            await ReleaseRemovedImagePreviewsAsync();
        }

        private async Task ReleaseRemovedImagePreviewsAsync()
        {
            var retainedFiles = selectedFiles.Concat(_conversationDrafts.Values.SelectMany(draft => draft.Files)).ToHashSet();
            var removed = _pastedImagePreviews.Keys.Where(file => !retainedFiles.Contains(file)).ToArray();
            if (removed.Length == 0) return;

            string[] previews = removed.Select(file => _pastedImagePreviews[file]).ToArray();
            foreach (var file in removed)
                _pastedImagePreviews.Remove(file);

            await RevokeImagePreviewsAsync(previews);
        }

        private async Task RevokeImagePreviewsAsync(string[] previews)
        {
            if (_imagePasteModule == null || previews.Length == 0) return;

            try
            {
                await _imagePasteModule.InvokeVoidAsync("revokePreviews", (object)previews);
            }
            catch (Exception ex) when (ex is JSException or JSDisconnectedException or OperationCanceledException)
            {
                // A limpeza da prévia não interfere no rascunho nem no envio.
            }
        }

        private async ValueTask DisposeImagePasteAsync()
        {
            _disposed = true;
            _imagePasteReference?.Dispose();
            await RevokeImagePreviewsAsync(_pastedImagePreviews.Values.ToArray());
            _pastedImagePreviews.Clear();

            if (_imagePasteModule == null) return;

            try
            {
                await _imagePasteModule.InvokeVoidAsync("unbindImageDrop");
                await _imagePasteModule.DisposeAsync();
            }
            catch (Exception ex) when (ex is JSDisconnectedException or JSException)
            {
                // O navegador já saiu do circuito.
            }
        }
    }
}
