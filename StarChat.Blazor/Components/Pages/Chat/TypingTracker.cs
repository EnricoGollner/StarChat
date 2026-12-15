namespace StarChat.Blazor.Components.Pages.Chat;

/// <summary>
/// Quem está digitando em cada conversa, do ponto de vista de um circuito. Cada aviso vale por <see cref="Timeout"/>:
/// quem digita renova o aviso a cada <see cref="TypingSender.Interval"/>, então um aviso que deixa de chegar
/// (aba fechada, conexão perdida) some sozinho.
/// </summary>
public sealed class TypingTracker
{
    /// <summary>Tempo que um aviso de "digitando" continua valendo sem ser renovado.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);

    private readonly Dictionary<(long ConversationId, string UserId), (string DisplayName, DateTime ExpiresAt)> _entries = [];

    /// <summary>Há algum aviso guardado (que ainda precisa expirar).</summary>
    public bool HasEntries => _entries.Count > 0;

    /// <summary>Registra (ou renova) o aviso do usuário na conversa; com <paramref name="typing"/> falso, remove o aviso.</summary>
    public void Update(long conversationId, string userId, string displayName, bool typing, DateTime now)
    {
        if (typing)
            _entries[(conversationId, userId)] = (displayName, now + Timeout);
        else
            _entries.Remove((conversationId, userId));
    }

    /// <summary>Remove os avisos vencidos. Devolve se algum foi removido.</summary>
    public bool Prune(DateTime now)
    {
        var expired = _entries.Where(e => e.Value.ExpiresAt <= now).Select(e => e.Key).ToList();
        foreach (var key in expired)
            _entries.Remove(key);
        return expired.Count > 0;
    }

    /// <summary>Remove os avisos das conversas que não estão em <paramref name="allowed"/> (ex.: o acesso à sala foi removido).</summary>
    public void Retain(IReadOnlySet<long> allowed)
    {
        foreach (var key in _entries.Keys.Where(k => !allowed.Contains(k.ConversationId)).ToList())
            _entries.Remove(key);
    }

    /// <summary>Nomes de quem está digitando na conversa, em ordem alfabética.</summary>
    public IReadOnlyList<string> Names(long conversationId, DateTime now) => _entries
        .Where(e => e.Key.ConversationId == conversationId && e.Value.ExpiresAt > now)
        .Select(e => e.Value.DisplayName)
        .Order(StringComparer.CurrentCultureIgnoreCase)
        .ToList();

    /// <summary>Texto exibido acima do campo de mensagem, ou null quando ninguém está digitando.</summary>
    public static string? Describe(IReadOnlyList<string> names) => names.Count switch
    {
        0 => null,
        1 => $"{names[0]} está digitando…",
        2 => $"{names[0]} e {names[1]} estão digitando…",
        3 => $"{names[0]}, {names[1]} e {names[2]} estão digitando…",
        _ => "Várias pessoas estão digitando…",
    };
}

/// <summary>
/// Controla quando o circuito avisa que o usuário está digitando: no máximo um aviso a cada <see cref="Interval"/>
/// por conversa, para não publicar a cada tecla.
/// </summary>
public sealed class TypingSender
{
    /// <summary>Intervalo mínimo entre dois avisos de "digitando" na mesma conversa (menor que <see cref="TypingTracker.Timeout"/>).</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(3);

    private long? _conversationId;
    private DateTime _sentAt;

    /// <summary>Registra uma tecla digitada. Devolve se o aviso deve ser publicado agora.</summary>
    public bool Start(long conversationId, DateTime now)
    {
        if (_conversationId == conversationId && now - _sentAt < Interval)
            return false;

        _conversationId = conversationId;
        _sentAt = now;
        return true;
    }

    /// <summary>Encerra o aviso atual. Devolve a conversa em que o usuário estava digitando, ou null se não havia aviso.</summary>
    public long? Stop()
    {
        long? conversationId = _conversationId;
        _conversationId = null;
        return conversationId;
    }
}
