using System.ComponentModel.DataAnnotations;

namespace StarChat.Core.Data.DTOs.Chat;

/// <summary>Fio de respostas de uma mensagem: a mensagem raiz e as respostas, da mais antiga à mais recente.</summary>
public sealed record ChatThreadDTO(ChatMessageResponseDTO Root, List<ChatMessageResponseDTO> Replies, bool HasMore);

/// <summary>Resumo de um fio. <paramref name="UnreadCount"/> é sempre 0 para quem não participa do fio.</summary>
public sealed record ThreadSummaryDTO(long RootId, int ReplyCount, int UnreadCount, DateTime LastReplyAt);

public sealed record ReadThreadDTO([Range(1, long.MaxValue)] long MessageId);

public static class ThreadRules
{
    public const int PageSize = 200;
}
