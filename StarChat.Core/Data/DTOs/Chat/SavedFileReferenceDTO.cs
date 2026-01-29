namespace StarChat.Core.Data.DTOs.Chat
{
    public class SavedFileReferenceDTO
    {
        public string FileName { get; set; } = string.Empty;
        public string S3Key { get; set; } = string.Empty;
        public string S3Url { get; set; } = string.Empty;
    }
}
