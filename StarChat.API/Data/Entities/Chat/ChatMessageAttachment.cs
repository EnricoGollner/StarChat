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

        public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

        [Required]
        public long ChatMessageId { get; set; }

        [ForeignKey(nameof(ChatMessageId))]
        public ChatMessage ChatMessage { get; set; } = null!;
    }
}
