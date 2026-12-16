using StarChat.Core;
using StarChat.Core.Data.DTOs.Chat;

namespace StarChat.Blazor.Services;

/// <summary>Canal de voz das salas, visto deste circuito.</summary>
public partial class ChatService
{
    /// <summary>Os participantes do canal de uma sala mudaram (recebe o id da sala).</summary>
    public event Action<long>? OnVoiceChanged;
    /// <summary>Sinal do WebRTC destinado a esta aba: sessão de origem e conteúdo.</summary>
    public event Action<Guid, string>? OnVoiceSignal;

    private void HandleVoiceChanged(long roomId, IReadOnlyList<VoiceParticipant> participants) => OnVoiceChanged?.Invoke(roomId);

    private void HandleVoiceSignal(Guid target, Guid from, string payload)
    {
        if (target == _sessionId)
            OnVoiceSignal?.Invoke(from, payload);
    }

    public IReadOnlyList<VoiceParticipant> GetVoiceParticipants(long roomId) => _voice.Participants(roomId);

    /// <summary>Sala cujo canal de voz esta aba ocupa.</summary>
    public long? CurrentVoiceRoom => _voice.RoomOf(_sessionId);

    public bool IsMe(VoiceParticipant participant) => participant.SessionId == _sessionId;

    /// <summary>
    /// Entra no canal de voz de uma sala (não de conversa direta). A lista de conversas da API confirma o acesso. Devolve os
    /// outros participantes, para quem esta aba vai abrir as conexões.
    /// </summary>
    public async Task<Result<IReadOnlyList<VoiceParticipant>>> JoinVoiceAsync(long conversationId)
    {
        if (CurrentPresence is not { } me)
            return Result<IReadOnlyList<VoiceParticipant>>.Fail("Entre no chat para usar o canal de voz.");
        if (_calls.HasSession(_sessionId))
            return Result<IReadOnlyList<VoiceParticipant>>.Fail("Encerre a chamada para entrar no canal de voz.");

        var conversations = await GetConversationsAsync();
        if (!conversations.Success)
            return Result<IReadOnlyList<VoiceParticipant>>.Fail(conversations.Errors[0]);
        if (conversations.Data!.FirstOrDefault(c => c.Id == conversationId) is not { Kind: not ConversationKind.Direct })
            return Result<IReadOnlyList<VoiceParticipant>>.Fail("Esta conversa não tem canal de voz.");

        if (_voice.Join(conversationId, _sessionId, me.Id, me.DisplayName) == VoiceJoinResult.Full)
            return Result<IReadOnlyList<VoiceParticipant>>.Fail($"O canal de voz está cheio (até {VoiceRoomRegistry.MaxParticipants} pessoas).");

        return Result<IReadOnlyList<VoiceParticipant>>.Ok([.. _voice.Participants(conversationId).Where(p => p.SessionId != _sessionId)]);
    }

    public void LeaveVoice() => _voice.Leave(_sessionId);

    public void SetVoiceMuted(bool muted) => _voice.SetMuted(_sessionId, muted);

    public void SendVoiceSignal(Guid targetSessionId, string payload) => _voice.Send(_sessionId, targetSessionId, payload);
}
