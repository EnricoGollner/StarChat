using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;
using StarChat.Blazor.Data.Entity;
using StarChat.Core;

namespace StarChat.Blazor.Components.Pages.Chat.Dialogs
{
    public partial class AttachmentUploadDialog
    {
        [CascadingParameter]
        public IMudDialogInstance MudDialog { get; set; } = default!;

        /// <summary>Arquivos já adicionados à mensagem; o diálogo parte deles e respeita o limite total.</summary>
        [Parameter]
        public IReadOnlyList<UploadAttachment> Initial { get; set; } = [];

        /// <summary>Descrições dos arquivos recusados na última seleção (texto puro, renderizado com encoding pelo Razor).</summary>
        private readonly List<string> _invalidFiles = [];
        /// <summary>Indica se a última seleção ultrapassou o limite de <see cref="AttachmentRules.MaxFiles"/> arquivos.</summary>
        private bool _limitReached;
        private bool HasError => _invalidFiles.Count != 0 || _limitReached;
        private const string DefaultDragClass = "relative rounded-lg border-2 border-dashed pa-4 mt-4 mud-width-full mud-height-full";
        private string _dragClass = DefaultDragClass;
        private readonly List<UploadAttachment> _selectedAttachments = [];
        private MudFileUpload<IReadOnlyList<IBrowserFile>>? _attachmentUpload;

        protected override void OnInitialized() => _selectedAttachments.AddRange(Initial);

        private Task OpenFilePickerAsync()
            => _attachmentUpload?.OpenFilePickerAsync() ?? Task.CompletedTask;

        private async Task OnFilesChanged(InputFileChangeEventArgs e)
        {
            ClearError();
            ClearDragClass();

            var existingFileNames = new HashSet<string>(
                _selectedAttachments.Select(f => f.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (IBrowserFile file in e.GetMultipleFiles(int.MaxValue))
            {
                if (existingFileNames.Contains(file.Name))
                    continue;

                if (_selectedAttachments.Count >= AttachmentRules.MaxFiles)
                {
                    _limitReached = true;
                    break;
                }

                string? invalidReason = GetInvalidFileReason(file);
                if (invalidReason != null)
                {
                    _invalidFiles.Add(invalidReason);
                    continue;
                }

                using var stream = file.OpenReadStream(AttachmentRules.MaxFileSizeBytes);
                using var ms = new MemoryStream();

                await stream.CopyToAsync(ms);

                _selectedAttachments.Add(new UploadAttachment
                {
                    Name = file.Name,
                    ContentType = AttachmentRules.IsSourceCodeExtension(Path.GetExtension(file.Name))
                        ? AttachmentRules.SourceCodeContentType
                        : file.ContentType,
                    Bytes = ms.ToArray()
                });

                existingFileNames.Add(file.Name);
            }
        }

        private void ClearError()
        {
            _invalidFiles.Clear();
            _limitReached = false;
        }

        private static string? GetInvalidFileReason(IBrowserFile file)
        {
            var reasons = new List<string>();

            if (file.Size > AttachmentRules.MaxFileSizeBytes)
                reasons.Add($"maior que {AttachmentRules.MaxFileSizeMb} MB");

            var extension = Path.GetExtension(file.Name);
            if (!AttachmentRules.IsExtensionAllowed(extension))
                reasons.Add("extensão não permitida");
            else if (!AttachmentRules.IsContentTypeAllowed(extension, file.ContentType))
                reasons.Add("tipo MIME não permitido");

            return reasons.Count > 0
                ? $"{file.Name} ({string.Join(", ", reasons)})"
                : null;
        }

        private void RemoveAttachment(UploadAttachment attachment)
        {
            _selectedAttachments.Remove(attachment);
        }

        private async Task ClearAttachmentsList()
        {
            ClearError();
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
