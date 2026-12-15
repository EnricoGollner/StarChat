using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

/// <summary>O que gera notificação do sistema: nada, só menções e conversas diretas, ou todas as mensagens.</summary>
public enum NotificationMode { Off, Important, All }

/// <summary>Notificação a exibir. A <paramref name="Tag"/> é igual em todas as abas, para o navegador mostrar uma só.</summary>
public sealed record ChatNotification(string Title, string Body, string Tag, long ConversationId);

/// <summary>
/// Decide quais mensagens viram notificação do sistema. As da sala Geral chegam pelo barramento, com o conteúdo;
/// as das demais conversas são percebidas pelo aumento de não lidas na lista de conversas (que não traz o texto).
/// </summary>
public sealed class ChatNotifications
{
    /// <summary>Tamanho máximo do texto da mensagem exibido na notificação.</summary>
    public const int MaxBodyLength = 120;

    private readonly Dictionary<long, (int Unread, int Mentions)> _unread = [];
    private bool _unreadReady;

    public NotificationMode Mode { get; set; } = NotificationMode.Off;

    /// <summary>Notificação de uma mensagem da sala Geral, ou null quando ela não deve notificar (enviada pelo próprio usuário, sem menção no modo importante etc.).</summary>
    public ChatNotification? ForGeneralMessage(long messageId, string? authorId, string authorName, IReadOnlyCollection<string> mentionedUserIds,
        string preview, string currentUserId, string conversationName, bool muted = false)
    {
        if (muted || Mode == NotificationMode.Off || currentUserId.Length == 0 || authorId == currentUserId)
            return null;

        bool mentioned = mentionedUserIds.Contains(currentUserId);
        if (Mode == NotificationMode.Important && !mentioned)
            return null;

        string title = mentioned ? $"{authorName} mencionou você em {conversationName}" : $"{authorName} em {conversationName}";
        return new(title, Truncate(preview), $"message-{messageId}", ConversationDTO.GeneralId);
    }

    /// <summary>
    /// Compara a lista de conversas com a anterior e devolve uma notificação por conversa (fora a Geral) com mensagens novas.
    /// A primeira lista só serve de referência: o que já estava não lido ao abrir o chat não notifica.
    /// </summary>
    public IReadOnlyList<ChatNotification> ForConversations(IReadOnlyList<ConversationDTO> conversations)
    {
        bool baseline = !_unreadReady;
        _unreadReady = true;
        List<ChatNotification> notifications = [];

        foreach (var conversation in conversations)
        {
            bool known = _unread.TryGetValue(conversation.Id, out var previous);
            _unread[conversation.Id] = (conversation.UnreadCount, conversation.MentionCount);

            if (baseline || conversation.Id == ConversationDTO.GeneralId || Mode == NotificationMode.Off || conversation.Muted
                || conversation.UnreadCount <= (known ? previous.Unread : 0))
                continue;

            bool mentioned = conversation.MentionCount > (known ? previous.Mentions : 0);
            bool direct = conversation.Kind == ConversationKind.Direct;
            if (Mode == NotificationMode.Important && !mentioned && !direct)
                continue;

            string body = mentioned ? "Você foi mencionado"
                : conversation.UnreadCount == 1 ? (direct ? "Nova mensagem direta" : "Nova mensagem")
                : $"{conversation.UnreadCount} mensagens não lidas";
            notifications.Add(new(conversation.Name, body, $"conversation-{conversation.Id}-{conversation.UnreadCount}", conversation.Id));
        }

        var current = conversations.Select(c => c.Id).ToHashSet();
        foreach (long id in _unread.Keys.Where(id => !current.Contains(id)).ToList())
            _unread.Remove(id);

        return notifications;
    }

    public static string ToStorageValue(NotificationMode mode) => mode switch
    {
        NotificationMode.All => "all",
        NotificationMode.Important => "important",
        _ => "off",
    };

    public static NotificationMode FromStorageValue(string? value) => value switch
    {
        "all" => NotificationMode.All,
        "important" => NotificationMode.Important,
        _ => NotificationMode.Off,
    };

    private static string Truncate(string text)
    {
        text = text.Trim();
        return text.Length <= MaxBodyLength ? text : text[..(MaxBodyLength - 1)].TrimEnd() + "…";
    }
}
