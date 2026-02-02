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
        public PressignedURL PresignedURL { get; set; } = null!;
    }
}