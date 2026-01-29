namespace StarChat.Core.Data.DTOs.Chat
{
    public class ChatMessageSendRequestDTO
    {
        public string Content { get; set; } = string.Empty;
        public List<ChatAttachmentDTO> Attachments { get; set; } = [];
    }
}
