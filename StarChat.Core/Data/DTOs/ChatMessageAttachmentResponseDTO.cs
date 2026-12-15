using StarChat.Core.Entities;

namespace StarChat.Core.Data.DTOs
{
    public class ChatMessageAttachmentResponseDTO
    {
        public long Id { get; set; }
        public string Name { get; set; } = null!;
        public string ContentType { get; set; } = null!;
        public long Size { get; set; }
        public string StorageKey { get; set; } = null!;
        /// <summary>Miniatura da imagem; null quando não há (anexos antigos), caso em que vale <see cref="PresignedURL"/>.</summary>
        public PressignedURL? ThumbnailURL { get; set; }
        /// <summary>Duração em milissegundos; só para áudio.</summary>
        public int? DurationMs { get; set; }
        /// <summary>Picos da forma de onda (64 bytes de 0 a 255) em base64; só para áudio.</summary>
        public string? Waveform { get; set; }
        public PressignedURL PresignedURL { get; set; } = null!;
    }
}