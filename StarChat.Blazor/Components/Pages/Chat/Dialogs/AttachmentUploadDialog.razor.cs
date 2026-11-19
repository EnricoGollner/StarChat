using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using StarChat.Blazor.Data.Entity;
using System.Text;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    public partial class AttachmentUploadDialog
    {
        [CascadingParameter]
        public IMudDialogInstance MudDialog { get; set; } = default!;

        /// <summary>Arquivos já adicionados à mensagem; o diálogo parte deles e respeita o limite total.</summary>
        [Parameter]
        public IReadOnlyList<UploadAttachment> Initial { get; set; } = [];

        public const int MaxFiles = 10;

        string? errorMessage;
        private const string DefaultDragClass = "relative rounded-lg border-2 border-dashed pa-4 mt-4 mud-width-full mud-height-full";
        private string _dragClass = DefaultDragClass;
        private readonly List<UploadAttachment> _selectedAttachments = [];
        private MudFileUpload<IReadOnlyList<IBrowserFile>>? _attachmentUpload;

        private const long MaxFileSize = 10_485_760; // 10 MB

        protected override void OnInitialized() => _selectedAttachments.AddRange(Initial);

        private Task OpenFilePickerAsync()
            => _attachmentUpload?.OpenFilePickerAsync() ?? Task.CompletedTask;

        private static readonly HashSet<string> _allowedTypes = [
            "image/png",
            "image/jpeg",
            "image/pjpeg",
            "image/jfif",
            "image/svg+xml",
            "application/pdf",
            "application/zip",
            "application/vnd.rar",
            "application/x-rar-compressed",
            "application/octet-stream"
        ];
        private static readonly HashSet<string> _allowedExtensions = [
            ".png", ".jpg", ".jpeg", ".jfif", ".svg", ".pdf", ".zip", ".rar"
        ];

        private async Task OnFilesChanged(InputFileChangeEventArgs e)
        {
            errorMessage = null;
            ClearDragClass();

            var existingFileNames = new HashSet<string>(
                _selectedAttachments.Select(f => f.Name),
                StringComparer.OrdinalIgnoreCase);

            List<string> invalidFiles = [];
            bool limitReached = false;

            foreach (IBrowserFile file in e.GetMultipleFiles(int.MaxValue))
            {
                if (existingFileNames.Contains(file.Name))
                    continue;

                if (_selectedAttachments.Count >= MaxFiles)
                {
                    limitReached = true;
                    break;
                }

                if (!IsValidFile(file))
                {
                    invalidFiles.Add(GetInvalidFileReason(file));
                    continue;
                }

                using var stream = file.OpenReadStream(10_485_760);
                using var ms = new MemoryStream();

                await stream.CopyToAsync(ms);

                _selectedAttachments.Add(new UploadAttachment
                {
                    Name = file.Name,
                    ContentType = file.ContentType,
                    Bytes = ms.ToArray()
                });

                existingFileNames.Add(file.Name);
            }

            if (invalidFiles.Count != 0)
                errorMessage = BuildErrorMessage(invalidFiles);

            if (limitReached)
                errorMessage += $"{(errorMessage == null ? "" : "<br/>")}<strong>Limite de {MaxFiles} arquivos por mensagem:</strong> os que passaram do limite não foram adicionados.";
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

        private void RemoveAttachment(UploadAttachment attachment)
        {
            _selectedAttachments.Remove(attachment);
        }

        private async Task ClearAttachmentsList()
        {
            errorMessage = null;
            await (_attachmentUpload?.ClearAsync() ?? Task.CompletedTask);
            _selectedAttachments.Clear();
            ClearDragClass();
        }

        private void CloseDialog() => MudDialog.Close(DialogResult.Ok(_selectedAttachments));

        private void SetDragClass()
            => _dragClass = $"{DefaultDragClass} mud-border-primary";

        private void ClearDragClass()
            => _dragClass = DefaultDragClass;
    }
}