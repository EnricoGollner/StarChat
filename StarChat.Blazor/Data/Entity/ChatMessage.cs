using StarChat.Core.Data.DTOs.Chat;
using System.ComponentModel.DataAnnotations;

namespace StarChat.Blazor.Data.Entity
{
    public class ChatMessage
    {
        public long Id { get; set; }

        [MaxLength(1000)]
        public string? Text { get; set; }

        public bool IsSticker { get; set; }

        public ChatMessageReferenceDTO? ReplyTo { get; set; }

        public List<ChatMessageAttachment> Attachments { get; set; } = [];

        [Required]
        public DateTime SentAt { get; set; } = DateTime.UtcNow;

        public string UserId { get; set; } = null!;

        public string DisplayName { get; set; } = null!;
    }
}
