using StarChat.Core.Data.DTOs.Chat;
using StarChat.Data;

namespace StarChat.API.Data.Entities.Chat;

public sealed class ChatConversation
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Descrição ou tópico da sala, exibido no topo da conversa. Conversas diretas não têm.</summary>
    public string? Description { get; set; }
    public ConversationKind Kind { get; set; }
    public string? OwnerId { get; set; }
    public string? DirectKey { get; set; }
    public List<ChatConversationMember> Members { get; set; } = [];
    public List<ChatMessage> Messages { get; set; } = [];
}

public sealed class ChatConversationMember
{
    public long ConversationId { get; set; }
    public string UserId { get; set; } = null!;
    public ApplicationUser User { get; set; } = null!;
    public long LastReadMessageId { get; set; }
}

public sealed class ChatMessageMention
{
    public long MessageId { get; set; }
    public string UserId { get; set; } = null!;
}
