namespace StarChat.API.Data.Entities.Chat
{
    public sealed class ChatMessageReaction
    {
        public long MessageId { get; set; }
        public string UserId { get; set; } = null!;
        public string Emoji { get; set; } = null!;
    }
}
