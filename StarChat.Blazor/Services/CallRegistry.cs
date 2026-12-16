using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Services;

public enum CallState { Ringing, Active, Ended }

public enum CallEndReason { None, HungUp, Declined, Canceled, Unanswered, Failed, Disconnected }

/// <param name="CalleeSessionId">Aba que atendeu; null enquanto a chamada está tocando.</param>
/// <param name="EndedBy">Sessão que encerrou, para ela não exibir aviso sobre a própria ação.</param>
/// <param name="ConversationId">Conversa direta de onde partiu a ligação, onde fica o registro se ninguém atender.</param>
public sealed record CallInfo(Guid Id, Guid CallerSessionId, string CallerId, string CallerName, string CalleeId, string CalleeName,
    CallState State = CallState.Ringing, Guid? CalleeSessionId = null, CallEndReason Reason = CallEndReason.None, Guid? EndedBy = null,
    long ConversationId = 0)
{
    /// <summary>
    /// Como a chamada fica registrada na conversa: recusada, ou perdida (cancelada, sem resposta no prazo ou a aba de quem ligou
    /// fechou). Null enquanto não termina ou quando foi atendida.
    /// </summary>
    public CallOutcome? Unanswered => State != CallState.Ended || CalleeSessionId != null || Reason == CallEndReason.None ? null
        : Reason == CallEndReason.Declined ? CallOutcome.Declined : CallOutcome.Missed;
}

/// <summary>
/// Chamadas de voz 1:1 em memória (singleton, como o <see cref="ChatEventBus"/>). O servidor só faz a sinalização do WebRTC
/// (SDP e candidatos ICE); o áudio vai direto entre os navegadores. Quem chama já validou a conversa direta na API.
/// </summary>
public class CallRegistry(ILogger<CallRegistry> logger)
{
    /// <summary>Limite de um sinal; uma oferta só de áudio tem poucos KB.</summary>
    public const int MaxSignalLength = 20_000;

    private readonly Dictionary<Guid, CallInfo> _calls = [];
    private readonly Lock _lock = new();

    /// <summary>Uma chamada começou a tocar, foi atendida ou terminou.</summary>
    public event Action<CallInfo>? Changed;
    /// <summary>Sinal do WebRTC: sessão de destino, id da chamada e conteúdo.</summary>
    public event Action<Guid, Guid, string>? Signal;

    /// <summary>Começa a tocar. Retorna null se um dos dois já está em uma chamada (ou se for para si mesmo).</summary>
    public CallInfo? Start(Guid callerSessionId, string callerId, string callerName, string calleeId, string calleeName, long conversationId = 0)
    {
        CallInfo call;
        lock (_lock)
        {
            if (callerId == calleeId || _calls.Values.Any(c => Involves(c, callerId) || Involves(c, calleeId)))
                return null;

            call = new(Guid.NewGuid(), callerSessionId, callerId, callerName, calleeId, calleeName, ConversationId: conversationId);
            _calls[call.Id] = call;
        }

        Publish(call);
        return call;
    }

    /// <summary>Atende em uma aba do destinatário; a primeira que atender fica com a chamada.</summary>
    public bool Accept(Guid callId, Guid sessionId, string userId)
    {
        CallInfo call;
        lock (_lock)
        {
            if (!_calls.TryGetValue(callId, out var current) || current.State != CallState.Ringing || current.CalleeId != userId)
                return false;

            call = current with { State = CallState.Active, CalleeSessionId = sessionId };
            _calls[callId] = call;
        }

        Publish(call);
        return true;
    }

    /// <summary>
    /// Desliga, cancela ou recusa. Só as duas sessões da chamada podem encerrá-la; enquanto toca, qualquer aba do
    /// destinatário pode recusar.
    /// </summary>
    public bool End(Guid callId, Guid sessionId, string? userId, CallEndReason reason = CallEndReason.HungUp)
    {
        CallInfo call;
        lock (_lock)
        {
            if (!_calls.TryGetValue(callId, out var current))
                return false;

            bool declining = current.State == CallState.Ringing && current.CalleeId == userId;
            if (!declining && current.CallerSessionId != sessionId && current.CalleeSessionId != sessionId)
                return false;

            if (current.State == CallState.Ringing && reason == CallEndReason.HungUp)
                reason = declining ? CallEndReason.Declined : CallEndReason.Canceled;

            call = current with { State = CallState.Ended, Reason = reason, EndedBy = sessionId };
            _calls.Remove(callId);
        }

        Publish(call);
        return true;
    }

    /// <summary>Encerra o que a aba estava fazendo (saiu do chat ou fechou).</summary>
    public void DropSession(Guid sessionId) =>
        EndWhere(c => c.CallerSessionId == sessionId || c.CalleeSessionId == sessionId, sessionId);

    /// <summary>Encerra a chamada entre duas pessoas (ex.: uma bloqueou a outra).</summary>
    public void EndBetween(string firstUserId, string secondUserId) =>
        EndWhere(c => Involves(c, firstUserId) && Involves(c, secondUserId), null);

    /// <summary>A chamada que está tocando para o usuário, para uma aba aberta depois do aviso.</summary>
    public CallInfo? RingingFor(string userId)
    {
        lock (_lock)
            return _calls.Values.FirstOrDefault(c => c.State == CallState.Ringing && c.CalleeId == userId);
    }

    /// <summary>A aba fez uma ligação ou atendeu uma (tocando ou em andamento).</summary>
    public bool HasSession(Guid sessionId)
    {
        lock (_lock)
            return _calls.Values.Any(c => c.CallerSessionId == sessionId || c.CalleeSessionId == sessionId);
    }

    /// <summary>Entrega o sinal à outra ponta. Só vale em chamada atendida e vindo de uma das duas sessões.</summary>
    public bool Send(Guid callId, Guid fromSessionId, string payload)
    {
        if (payload.Length > MaxSignalLength)
            return false;

        Guid target;
        lock (_lock)
        {
            if (!_calls.TryGetValue(callId, out var call) || call.CalleeSessionId is not { } callee)
                return false;

            if (fromSessionId == call.CallerSessionId)
                target = callee;
            else if (fromSessionId == callee)
                target = call.CallerSessionId;
            else
                return false;
        }

        Raise(Signal, h => h(target, callId, payload));
        return true;
    }

    private static bool Involves(CallInfo call, string userId) => call.CallerId == userId || call.CalleeId == userId;

    private void EndWhere(Func<CallInfo, bool> predicate, Guid? endedBy)
    {
        List<CallInfo> ended;
        lock (_lock)
        {
            ended = _calls.Values.Where(predicate)
                .Select(c => c with { State = CallState.Ended, Reason = CallEndReason.Disconnected, EndedBy = endedBy }).ToList();
            ended.ForEach(c => _calls.Remove(c.Id));
        }

        ended.ForEach(Publish);
    }

    private void Publish(CallInfo call) => Raise(Changed, h => h(call));

    /// <summary>A falha de um assinante (circuito já encerrado) não impede os demais.</summary>
    private void Raise<THandler>(THandler? handler, Action<THandler> invoke) where THandler : Delegate
    {
        if (handler == null)
            return;

        foreach (THandler subscriber in handler.GetInvocationList().Cast<THandler>())
        {
            try
            {
                invoke(subscriber);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Falha em um assinante das chamadas de voz.");
            }
        }
    }
}
