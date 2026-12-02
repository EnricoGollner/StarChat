namespace StarChat.Core.Data.DTOs
{
    using Chat;

    public class ChatMessageResponseDTO
    {
        public const string DeletedUserDisplayName = "Usuário excluído";

        public long Id { get; set; }
        public string? Text { get; set; }
        public bool IsSticker { get; set; }
        public ChatMessageReferenceDTO? ReplyTo { get; set; }
        public DateTime SentAt { get; set; }
        public DateTime? EditedAt { get; set; }
        public long Revision { get; set; }
        public List<ChatReactionDTO> Reactions { get; set; } = [];
        public List<ChatMessageAttachmentResponseDTO> Attachments { get; set; } = [];
        public string? UserId { get; set; }
        public string DisplayName { get; set; } = string.Empty;
    }
}
