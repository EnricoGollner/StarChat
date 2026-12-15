namespace StarChat.Blazor.Services;

public partial class ChatService
{
    /// <summary>Outro usuário começou ou parou de digitar: id da conversa, id e nome do usuário e se está digitando.</summary>
    public event Action<long, string, string, bool>? OnTypingChanged;

    /// <summary>Os avisos do próprio usuário (de qualquer aba) são ignorados.</summary>
    private void HandleTypingChanged(long conversationId, string userId, string displayName, bool typing)
    {
        if (_joinedUserId != null && userId != _joinedUserId)
            OnTypingChanged?.Invoke(conversationId, userId, displayName, typing);
    }

    /// <summary>Avisa os demais circuitos de que o usuário deste circuito está (ou deixou de estar) digitando na conversa.</summary>
    public void NotifyTyping(long conversationId, bool typing)
    {
        if (_joinedUserId != null)
            _eventBus.PublishTyping(_sessionId, conversationId, typing);
    }
}
