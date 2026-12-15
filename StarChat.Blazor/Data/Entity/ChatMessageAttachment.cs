using StarChat.Core.Entities;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StarChat.Blazor.Data.Entity
{
    public class ChatMessageAttachment
    {
        public long Id { get; set; }
        public long ConversationId { get; set; } = StarChat.Core.Data.DTOs.Chat.ConversationDTO.GeneralId;
        public string Name { get; set; } = null!;
        public string ContentType { get; set; } = null!;
        public long Size { get; set; }
        public string StorageKey { get; set; } = null!;
        public int? DurationMs { get; set; }
        public string? Waveform { get; set; }
        public PressignedURL PresignedURL { get; set; } = null!;
        /// <summary>Miniatura da imagem; null usa o original.</summary>
        public PressignedURL? ThumbnailURL { get; set; }
        /// <summary>Endereço para exibir no histórico e na galeria: a miniatura, se houver, ou o original.</summary>
        public string PreviewURL => ThumbnailURL?.URL ?? PresignedURL.URL;
    }
}
