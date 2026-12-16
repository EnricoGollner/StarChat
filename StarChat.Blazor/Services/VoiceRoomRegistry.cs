using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Blazor.Services;

/// <param name="SessionId">Aba (circuito) que está no canal; é por ela que a sinalização é entregue.</param>
public sealed record VoiceParticipant(Guid SessionId, string UserId, string DisplayName, bool Muted = false);

/// <summary>
/// <see cref="Invisible"/>: quem está Invisível não entra, porque a voz e o nome no canal revelariam que está online.
/// </summary>
public enum VoiceJoinResult { Joined, Full, Invisible }

/// <summary>
/// Canais de voz das salas em memória (singleton, como o <see cref="CallRegistry"/>). Cada sala tem um canal em mesh: cada
/// participante abre uma conexão WebRTC com cada um dos outros, por isso o limite é pequeno. O servidor só repassa a
/// sinalização; quem entra já teve o acesso à sala confirmado na API.
/// </summary>
public class VoiceRoomRegistry(ILogger<VoiceRoomRegistry> logger)
{
    /// <summary>Em mesh, cada pessoa envia o próprio áudio para todas as outras; acima disso só um SFU resolve.</summary>
    public const int MaxParticipants = 6;

    private readonly Dictionary<long, List<VoiceParticipant>> _rooms = [];
    private readonly Lock _lock = new();

    /// <summary>Alguém entrou, saiu ou mudou o mudo no canal de uma sala: id da sala e participantes atuais.</summary>
    public event Action<long, IReadOnlyList<VoiceParticipant>>? Changed;
    /// <summary>Sinal do WebRTC: sessão de destino, sessão de origem e conteúdo.</summary>
    public event Action<Guid, Guid, string>? Signal;

    /// <summary>
    /// Entra no canal da sala. Uma pessoa fica em um canal só, por uma aba só: entrar de novo tira a entrada anterior.
    /// Quem está Invisível é recusado (veja <see cref="VoiceJoinResult.Invisible"/>).
    /// </summary>
    public VoiceJoinResult Join(long roomId, Guid sessionId, string userId, string displayName, UserStatus status = UserStatus.Online)
    {
        if (status == UserStatus.Invisible)
            return VoiceJoinResult.Invisible;

        List<(long, IReadOnlyList<VoiceParticipant>)> changed;
        lock (_lock)
        {
            if (_rooms.TryGetValue(roomId, out var current) && current.Count(p => !SameEntry(p, sessionId, userId)) >= MaxParticipants)
                return VoiceJoinResult.Full;

            changed = RemoveWhere(p => SameEntry(p, sessionId, userId));
            if (!_rooms.TryGetValue(roomId, out var room))
                _rooms[roomId] = room = [];
            room.Add(new(sessionId, userId, displayName));
            changed.RemoveAll(c => c.Item1 == roomId);
            changed.Add((roomId, [.. room]));
        }

        changed.ForEach(Publish);
        return VoiceJoinResult.Joined;
    }

    /// <summary>Sai do canal em que a aba estiver (saiu, fechou a aba ou entrou em uma chamada).</summary>
    public void Leave(Guid sessionId) => RemoveAndPublish(p => p.SessionId == sessionId);

    /// <summary>Tira a pessoa do canal da sala (ex.: deixou de participar da sala).</summary>
    public void RemoveUser(long roomId, string userId) => RemoveAndPublish(p => p.UserId == userId, roomId);

    /// <summary>O status do usuário mudou: ficar Invisível tira todas as abas dele dos canais, como se tivesse saído.</summary>
    public void SetUserStatus(string userId, UserStatus status)
    {
        if (status == UserStatus.Invisible)
            RemoveAndPublish(p => p.UserId == userId);
    }

    /// <summary>Esvazia o canal (ex.: a sala foi excluída).</summary>
    public void CloseRoom(long roomId) => RemoveAndPublish(_ => true, roomId);

    public void SetMuted(Guid sessionId, bool muted)
    {
        (long, IReadOnlyList<VoiceParticipant>)? changed = null;
        lock (_lock)
        {
            foreach (var (roomId, room) in _rooms)
            {
                int index = room.FindIndex(p => p.SessionId == sessionId);
                if (index < 0 || room[index].Muted == muted)
                    continue;

                room[index] = room[index] with { Muted = muted };
                changed = (roomId, [.. room]);
                break;
            }
        }

        if (changed is { } snapshot)
            Publish(snapshot);
    }

    public IReadOnlyList<VoiceParticipant> Participants(long roomId)
    {
        lock (_lock)
            return _rooms.TryGetValue(roomId, out var room) ? [.. room] : [];
    }

    /// <summary>Sala cujo canal a aba ocupa, ou null.</summary>
    public long? RoomOf(Guid sessionId)
    {
        lock (_lock)
        {
            foreach (var (roomId, room) in _rooms)
                if (room.Any(p => p.SessionId == sessionId))
                    return roomId;
            return null;
        }
    }

    /// <summary>Entrega o sinal a outro participante. Só vale entre duas abas do mesmo canal.</summary>
    public bool Send(Guid fromSessionId, Guid targetSessionId, string payload)
    {
        if (payload.Length > CallRegistry.MaxSignalLength || fromSessionId == targetSessionId)
            return false;

        lock (_lock)
        {
            if (!_rooms.Values.Any(room => room.Any(p => p.SessionId == fromSessionId) && room.Any(p => p.SessionId == targetSessionId)))
                return false;
        }

        Raise(Signal, h => h(targetSessionId, fromSessionId, payload));
        return true;
    }

    private static bool SameEntry(VoiceParticipant participant, Guid sessionId, string userId) =>
        participant.SessionId == sessionId || participant.UserId == userId;

    private void RemoveAndPublish(Func<VoiceParticipant, bool> predicate, long? roomId = null)
    {
        List<(long, IReadOnlyList<VoiceParticipant>)> changed;
        lock (_lock)
            changed = RemoveWhere(predicate, roomId);

        changed.ForEach(Publish);
    }

    /// <summary>Tira os participantes e devolve as salas alteradas; canais vazios deixam de existir. Chamar dentro do lock.</summary>
    private List<(long, IReadOnlyList<VoiceParticipant>)> RemoveWhere(Func<VoiceParticipant, bool> predicate, long? onlyRoom = null)
    {
        List<(long, IReadOnlyList<VoiceParticipant>)> changed = [];
        foreach (var (roomId, room) in _rooms.ToList())
        {
            if ((onlyRoom != null && roomId != onlyRoom) || room.RemoveAll(p => predicate(p)) == 0)
                continue;

            if (room.Count == 0)
                _rooms.Remove(roomId);
            changed.Add((roomId, [.. room]));
        }

        return changed;
    }

    private void Publish((long RoomId, IReadOnlyList<VoiceParticipant> Participants) change) =>
        Raise(Changed, h => h(change.RoomId, change.Participants));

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
                logger.LogError(ex, "Falha em um assinante dos canais de voz.");
            }
        }
    }
}
