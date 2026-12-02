namespace StarChat.Core.Data.DTOs.Chat
{
    public sealed record ChatMessageReferenceDTO(
        long Id, string? UserId, string DisplayName, string? Text, bool IsSticker,
        int AttachmentCount, string? FirstAttachmentContentType)
    {
        public long Revision { get; init; }
    }
}
