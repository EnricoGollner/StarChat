using StarChat.Core;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Entities;

namespace StarChat.Blazor.Services;

/// <summary>Chamada de voz 1:1 deste circuito.</summary>
public partial class ChatService
{
    /// <summary>Uma chamada desta aba (ou tocando para este usuário) mudou.</summary>
    public event Action<CallInfo>? OnCallChanged;
    /// <summary>Sinal do WebRTC destinado a esta aba: id da chamada e conteúdo.</summary>
    public event Action<Guid, string>? OnCallSignal;

    /// <summary>
    /// Token de quem ligou, guardado ao ligar: o registro da chamada não atendida precisa sair mesmo quando a aba fecha enquanto toca,
    /// e aí o armazenamento do navegador já não responde. A chamada toca no máximo 30 s, menos que a validade do token.
    /// </summary>
    private string? _callToken;

    private void HandleCallChanged(CallInfo call)
    {
        // Só a aba que ligou registra a chamada não atendida: uma única gravação, mesmo com várias abas de cada lado.
        if (call.CallerSessionId == _sessionId && call.State == CallState.Ended)
        {
            if (call.Unanswered is { } outcome && Interlocked.Exchange(ref _callToken, null) is { } token)
                _ = RecordCallAsync(call, outcome, token);
            else
                _callToken = null;
        }

        if (call.CallerSessionId == _sessionId || (_joinedUserId != null && call.CalleeId == _joinedUserId))
            OnCallChanged?.Invoke(call);
    }

    /// <summary>Grava na conversa direta a chamada não atendida (a API gera o texto) e avisa as abas das duas pessoas.</summary>
    private async Task RecordCallAsync(CallInfo call, CallOutcome outcome, string token)
    {
        using var body = JsonContent.Create(new RecordCallDTO(call.Id, outcome));
        var result = await RequestChatDataAsync<ChatMessageResponseDTO>(HttpMethod.Post, $"conversations/{call.ConversationId}/calls", token,
            "Não foi possível registrar a chamada.", body);
        if (result.Success)
            PublishSavedMessage(result.Data!);
    }

    private void HandleCallSignal(Guid target, Guid callId, string payload)
    {
        if (target == _sessionId)
            OnCallSignal?.Invoke(callId, payload);
    }

    /// <summary>A chamada foi atendida ou iniciada nesta aba.</summary>
    public bool IsMyCall(CallInfo call) => call.CallerSessionId == _sessionId || call.CalleeSessionId == _sessionId;

    public bool IsEndedByMe(CallInfo call) => call.EndedBy == _sessionId;

    public CallInfo? RingingCall => _joinedUserId == null ? null : _calls.RingingFor(_joinedUserId);

    /// <summary>Liga para a outra pessoa de uma conversa direta. A lista de conversas da API confirma quem é e se há bloqueio.</summary>
    public async Task<Result<CallInfo>> StartCallAsync(long conversationId)
    {
        if (CurrentPresence is not { } me)
            return Result<CallInfo>.Fail("Entre no chat para ligar.");
        if (CurrentVoiceRoom != null)
            return Result<CallInfo>.Fail("Saia do canal de voz para ligar.");

        var conversations = await GetConversationsAsync();
        if (!conversations.Success)
            return Result<CallInfo>.Fail(conversations.Errors[0]);

        var direct = conversations.Data!.FirstOrDefault(c => c.Id == conversationId && c.Kind == ConversationKind.Direct);
        if (direct?.DirectUserId is not { } peerId || direct.Blocked)
            return Result<CallInfo>.Fail("Não é possível ligar para esta pessoa.");

        UserDTO? peer = _eventBus.GetOnlineUsers().FirstOrDefault(u => u.Id == peerId && u.Status != UserStatus.Invisible);
        if (peer == null)
            return Result<CallInfo>.Fail($"{direct.Name} não está disponível.");
        if (peer.Status == UserStatus.DoNotDisturb)
            return Result<CallInfo>.Fail($"{peer.DisplayName} está em Não perturbe.");

        _callToken = await GetValidTokenAsync();
        CallInfo? call = _calls.Start(_sessionId, me.Id, me.DisplayName, peerId, peer.DisplayName, conversationId);
        if (call == null)
            _callToken = null;
        return call != null ? Result<CallInfo>.Ok(call) : Result<CallInfo>.Fail($"{peer.DisplayName} está em outra chamada, ou você já está em uma.");
    }

    /// <summary>Atender tira esta aba do canal de voz em que estiver: o microfone fica com a chamada.</summary>
    public bool AcceptCall(Guid callId)
    {
        if (_joinedUserId == null || !_calls.Accept(callId, _sessionId, _joinedUserId))
            return false;

        _voice.Leave(_sessionId);
        return true;
    }

    public void EndCall(Guid callId, CallEndReason reason = CallEndReason.HungUp) => _calls.End(callId, _sessionId, _joinedUserId, reason);

    public void SendCallSignal(Guid callId, string payload) => _calls.Send(callId, _sessionId, payload);
}
