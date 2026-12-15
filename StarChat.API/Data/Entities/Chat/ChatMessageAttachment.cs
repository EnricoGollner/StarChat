using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace StarChat.API.Data.Entities.Chat
{
    public class ChatMessageAttachment
    {
        [Key]
        [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
        public long Id { get; set; }

        public string FileName { get; set; } = null!;
        public string ContentType { get; set; } = null!;
        public long Size { get; set; }

        public string StorageKey { get; set; } = null!;

        /// <summary>Chave da miniatura no storage; null em imagens menores que a miniatura e em anexos anteriores a ela (usa-se o original).</summary>
        public string? ThumbnailKey { get; set; }

        /// <summary>Duração em milissegundos; só para áudio.</summary>
        public int? DurationMs { get; set; }

        /// <summary>Picos da forma de onda (64 bytes de 0 a 255) em base64; só para áudio.</summary>
        [MaxLength(128)]
        public string? Waveform { get; set; }

        public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

        [Required]
        public long ChatMessageId { get; set; }

        [ForeignKey(nameof(ChatMessageId))]
        public ChatMessage ChatMessage { get; set; } = null!;
    }
}
