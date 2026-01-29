namespace StarChat.Core.Data.DTOs
{
    public class ChatMessageResponseDTO
    {
        public long Id { get; set; }
        public string Content { get; set; } = string.Empty;
        public DateTime SentAt { get; set; }
        public List<ChatAttachmentResponseDTO> Attachments { get; set; } = [];
        public string UserId { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
    }
}
