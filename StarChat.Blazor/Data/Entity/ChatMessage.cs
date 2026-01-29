using StarChat.Core.Data.DTOs.Chat;
using System.ComponentModel.DataAnnotations;

namespace StarChat.Blazor.Data.Entity
{
    public class ChatMessage
    {
        public long Id { get; set; }

        [Required]
        [MaxLength(1000)]
        public string Content { get; set; } = string.Empty;

        public ICollection<ChatMessageAttachment> Attachments { get; set; } = [];

        [Required]
        public DateTime SentAt { get; set; } = DateTime.UtcNow;

        public string UserId { get; set; } = null!;

        public string UserName { get; set; } = null!;
    }
}
