using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Components.Pages.Chat;

public partial class Chat
{
    private readonly TypingTracker _typing = new();
    private readonly TypingSender _typingSender = new();
    /// <summary>Expira os avisos de "digitando" que deixaram de ser renovados; só existe enquanto há avisos.</summary>
    private Timer? _typingTimer;

    private string? TypingText => TypingTracker.Describe(_typing.Names(_activeConversationId, DateTime.UtcNow));

    private bool IsSomeoneTyping(long conversationId) => _typing.Names(conversationId, DateTime.UtcNow).Count > 0;

    /// <summary>Conversa que o usuário pode ver: a Geral ou uma da lista devolvida pela API com o token dele.</summary>
    private bool CanSeeConversation(long conversationId) =>
        conversationId == ConversationDTO.GeneralId || _conversations.Any(c => c.Id == conversationId);

    /// <summary>
    /// O barramento avisa todos os circuitos, inclusive de quem não participa da conversa:
    /// o aviso só é guardado quando a conversa está na lista do usuário.
    /// </summary>
    private void OnTypingChanged(long conversationId, string userId, string displayName, bool typing) => InvokeAsync(() =>
    {
        if (!_historyReady || !CanSeeConversation(conversationId)) return;

        _typing.Update(conversationId, userId, displayName, typing, DateTime.UtcNow);
        if (_typing.HasEntries)
            _typingTimer ??= new Timer(_ => _ = InvokeAsync(ExpireTyping), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        StateHasChanged();
    });

    private void ExpireTyping()
    {
        if (_typing.Prune(DateTime.UtcNow) && _historyReady)
            StateHasChanged();
        if (!_typing.HasEntries)
            DisposeTypingTimer();
    }

    private void DisposeTypingTimer()
    {
        _typingTimer?.Dispose();
        _typingTimer = null;
    }

    /// <summary>
    /// Cada alteração do texto (teclado físico ou virtual, colar, ditado) conta como digitação; esvaziar o campo encerra o aviso.
    /// Não usa o keydown: teclados virtuais e IME enviam a tecla como "Unidentified".
    /// </summary>
    private void OnComposerTextChanged()
    {
        if (string.IsNullOrEmpty(messageInput))
            StopTyping();
        else if (IsConnected && _typingSender.Start(_activeConversationId, DateTime.UtcNow))
            ChatService.NotifyTyping(_activeConversationId, true);
    }

    /// <summary>Avisa que o usuário parou de digitar (mensagem enviada, troca de conversa ou saída da tela).</summary>
    private void StopTyping()
    {
        if (_typingSender.Stop() is { } conversationId)
            ChatService.NotifyTyping(conversationId, false);
    }
}
