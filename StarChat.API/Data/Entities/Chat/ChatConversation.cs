using StarChat.Core.Data.DTOs.Chat;
using StarChat.Data;

namespace StarChat.API.Data.Entities.Chat;

public sealed class ChatConversation
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>Descrição ou tópico da sala, exibido no topo da conversa. Conversas diretas não têm.</summary>
    public string? Description { get; set; }
    /// <summary>Chave do ícone da sala (ver <see cref="RoomAppearance.Icons"/>); null usa o ícone padrão do tipo.</summary>
    public string? Icon { get; set; }
    /// <summary>Cor de destaque da sala (#RRGGBB); null usa a cor padrão.</summary>
    public string? Color { get; set; }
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
    /// <summary>Conversa silenciada por este usuário: sem notificação nem som, mas o contador de não lidas continua.</summary>
    public bool Muted { get; set; }
}

public sealed class ChatMessageMention
{
    public long MessageId { get; set; }
    public string UserId { get; set; } = null!;
}

/// <summary>Até onde o usuário leu as respostas de um fio; base das não lidas por fio.</summary>
public sealed class ChatThreadRead
{
    public string UserId { get; set; } = null!;
    public long RootMessageId { get; set; }
    public long LastReadMessageId { get; set; }
}
