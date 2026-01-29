namespace StarChat.Core.Data.DTOs
{
    public class ChatAttachmentResponseDTO
    {
        public long Id { get; set; }
        public string FileName { get; set; } = null!;
        public string ContentType { get; set; } = null!;
        public long Size { get; set; }
        public string StorageKey { get; set; } = null!;
        public string PresignedURL { get; set; } = null!;
    }
}