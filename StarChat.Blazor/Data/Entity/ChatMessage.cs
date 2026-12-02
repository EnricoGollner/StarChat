using StarChat.Core.Data.DTOs.Chat;
using System.ComponentModel.DataAnnotations;

namespace StarChat.Blazor.Data.Entity
{
    public class ChatMessage
    {
        public long Id { get; set; }
        public long ConversationId { get; set; } = ConversationDTO.GeneralId;
        public DateTime? PinnedAt { get; set; }
        public List<string> MentionedUserIds { get; set; } = [];

        [MaxLength(1000)]
        public string? Text { get; set; }

        public bool IsSticker { get; set; }

        public ChatMessageReferenceDTO? ReplyTo { get; set; }

        public List<ChatMessageAttachment> Attachments { get; set; } = [];

        [Required]
        public DateTime SentAt { get; set; } = DateTime.UtcNow;
        public DateTime? EditedAt { get; set; }
        public long Revision { get; set; }
        public List<ChatReactionDTO> Reactions { get; set; } = [];

        public string? UserId { get; set; }

        public string DisplayName { get; set; } = null!;
    }
}
