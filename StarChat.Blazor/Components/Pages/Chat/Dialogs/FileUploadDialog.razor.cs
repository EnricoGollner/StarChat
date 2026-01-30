using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using StarChat.Core.Data.DTOs.Chat;
using System.Text;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    public partial class FileUploadDialog
    {
        [CascadingParameter]
        public IMudDialogInstance MudDialog { get; set; } = default!;

        string? errorMessage;

        private const string DefaultDragClass = "relative rounded-lg border-2 border-dashed pa-4 mt-4 mud-width-full mud-height-full";
        private string _dragClass = DefaultDragClass;
        private readonly List<IBrowserFile> _selectedFiles = [];
        private MudFileUpload<IReadOnlyList<IBrowserFile>>? _fileUpload;
        private bool _isProcessing = false;
        private const long MaxFileSize = 10 * 1024 * 1024; // 10 MB

        private Task OpenFilePickerAsync()
            => _fileUpload?.OpenFilePickerAsync() ?? Task.CompletedTask;

        private static readonly HashSet<string> _allowedTypes = new()
    {
        "image/png",
        "image/jpeg",
        "image/svg+xml",
        "application/pdf",
        "application/zip",
        "application/vnd.rar",
        "application/x-rar-compressed",
        "application/octet-stream"
    };
        private static readonly HashSet<string> _allowedExtensions = new()
    {
        ".png", ".jpg", ".jpeg", ".svg", ".pdf", ".zip", ".rar"
    };

        private async Task OnFilesChanged(InputFileChangeEventArgs e)
        {
            errorMessage = null;
            ClearDragClass();

            var existingFileNames = _selectedFiles
                .Select(f => f.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var newFiles = e.GetMultipleFiles()
                .Where(f => !existingFileNames.Contains(f.Name))
                .ToList();

            var validFiles = new List<IBrowserFile>();
            var invalidFiles = new List<string>();

            foreach (var file in newFiles)
            {
                if (IsValidFile(file))
                {
                    validFiles.Add(file);
                    continue;
                }
                invalidFiles.Add(GetInvalidFileReason(file));
            }

            if (validFiles.Any())
                _selectedFiles.AddRange(validFiles);

            if (invalidFiles.Any())
                errorMessage = BuildErrorMessage(invalidFiles);
        }

        private string BuildErrorMessage(List<string> invalidFiles)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<strong>Arquivo(s) inválido(s):</strong>");

            sb.AppendLine("<ul style='margin: 8px 0; padding-left: 20px;'>");
            foreach (var file in invalidFiles)
            {
                sb.AppendLine($"<li>{file}</li>");
            }
            sb.AppendLine("</ul>");

            sb.AppendLine("<strong>Tipos permitidos:</strong> PNG, JPG, SVG, PDF, ZIP, RAR");
            sb.AppendLine("<strong>Tamanho máximo:</strong> 10 MB");

            return sb.ToString();
        }

        private string GetInvalidFileReason(IBrowserFile file)
        {
            var reasons = new List<string>();

            if (file.Size > MaxFileSize)
                reasons.Add("maior que 10 MB");

            var extension = Path.GetExtension(file.Name).ToLowerInvariant();
            if (!_allowedExtensions.Contains(extension))
                reasons.Add("extensão não permitida");
            else if (!_allowedTypes.Contains(file.ContentType))
                reasons.Add("tipo MIME não permitido");

            return reasons.Any()
                ? $"{file.Name} ({string.Join(", ", reasons)})"
                : file.Name;
        }

        bool IsValidFile(IBrowserFile file)
        {
            var extension = Path.GetExtension(file.Name).ToLowerInvariant();

            return _allowedTypes.Contains(file.ContentType)
                   && _allowedExtensions.Contains(extension) && file.Size <= MaxFileSize;
        }

        private void RemoveFile(string fileName)
        {
            _selectedFiles.RemoveAll(f => f.Name == fileName);
        }

        private async Task ClearFilesList()
        {
            errorMessage = null;
            await (_fileUpload?.ClearAsync() ?? Task.CompletedTask);
            _selectedFiles.Clear();
            ClearDragClass();
        }

        private async Task ConvertFilesAndClose()
        {
            if (!_selectedFiles.Any()) return;

            _isProcessing = true;
            StateHasChanged();

            try
            {
                List<ChatAttachmentDTO> chatMessageFiles = [];

                foreach (IBrowserFile file in _selectedFiles)
                {
                    await using var stream = file.OpenReadStream(10_485_760); // 10 MB
                    using var ms = new MemoryStream();
                    await stream.CopyToAsync(ms);

                    chatMessageFiles.Add(new ChatAttachmentDTO
                    {
                        FileName = file.Name,
                        ContentType = file.ContentType,
                        Size = file.Size,
                        Base64Data = Convert.ToBase64String(ms.ToArray())
                    });
                }

                MudDialog.Close(DialogResult.Ok(chatMessageFiles));
            }
            catch (IOException)
            {
                errorMessage = "Um ou mais arquivos excedem o tamanho máximo permitido (10MB).";
                _isProcessing = false;
            }
            catch (Exception ex)
            {
                errorMessage = $"Erro ao processar arquivos: {ex.Message}";
                _isProcessing = false;
            }
        }

        private void SetDragClass()
            => _dragClass = $"{DefaultDragClass} mud-border-primary";

        private void ClearDragClass()
            => _dragClass = DefaultDragClass;
    }
}