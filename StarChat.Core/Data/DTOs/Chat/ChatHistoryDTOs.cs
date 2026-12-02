using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Chat
{
    public sealed class ChatSearchQueryDTO
    {
        [StringLength(200)]
        public string? Text { get; set; }
        [StringLength(50)]
        public string? Author { get; set; }
        public DateTimeOffset? From { get; set; }
        public DateTimeOffset? Until { get; set; }
        public ChatAttachmentFilter? Attachment { get; set; }
        [Range(1, long.MaxValue)]
        public long? Before { get; set; }
    }

    public enum ChatAttachmentFilter { Any, Image, Audio, Video, Pdf, Other }

    public sealed record ChatSearchResultDTO(long Id, string? Text, string DisplayName, DateTime SentAt, List<string> AttachmentNames);
    public sealed record ChatSearchPageDTO(List<ChatSearchResultDTO> Messages, long? NextBefore);

    public sealed record EditChatMessageDTO([Required, StringLength(1000)] string Text);
    public sealed record SetChatReactionDTO([Required] string Emoji, bool Active);
    public sealed record ChatReactionDTO(string Emoji, string UserId);
    public sealed record ChatMessageUpdateDTO(long Id, string? Text, DateTime? EditedAt, long Revision, List<ChatReactionDTO> Reactions);

    public static class ChatReactions
    {
        public static IReadOnlyList<string> Options { get; } =
            Array.AsReadOnly<string>(["👍", "❤️", "😂", "😮", "😢", "🎉"]);
    }
}
