using StarChat.Blazor.Data.Enums;
using System.ComponentModel.DataAnnotations;

namespace StarChat.Blazor.Models
{
    public class ChatMessage
    {
        public long Id { get; set; }

        [Required]
        [MaxLength(1000)]
        public string Content { get; set; } = string.Empty;

        [Required]
        public DateTime SentAt { get; set; } = DateTime.UtcNow;

        [Required]
        public MessageType Type { get; set; } = MessageType.Text;

        public string UserId { get; set; } = null!;

        public string UserName { get; set; } = null!;
    }
}
