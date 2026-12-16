using Microsoft.Extensions.Logging.Abstractions;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Tests.Services;

public class VoiceRoomRegistryTests
{
    private readonly VoiceRoomRegistry _voice = new(NullLogger<VoiceRoomRegistry>.Instance);
    private readonly Guid _ana = Guid.NewGuid(), _bia = Guid.NewGuid(), _caio = Guid.NewGuid();

    [Fact]
    public void Join_PublishesParticipantsAndRefusesFullRoom()
    {
        List<(long, int)> changes = [];
        _voice.Changed += (room, participants) => changes.Add((room, participants.Count));

        for (int i = 0; i < VoiceRoomRegistry.MaxParticipants; i++)
            Assert.Equal(VoiceJoinResult.Joined, _voice.Join(1, Guid.NewGuid(), $"user{i}", $"User {i}"));

        Assert.Equal(VoiceJoinResult.Full, _voice.Join(1, _ana, "ana", "Ana"));
        Assert.Equal(VoiceRoomRegistry.MaxParticipants, _voice.Participants(1).Count);
        Assert.Equal((1L, VoiceRoomRegistry.MaxParticipants), changes[^1]);
    }

    [Fact]
    public void Join_MovesPersonOutOfPreviousChannelAndTab()
    {
        List<long> changedRooms = [];
        _voice.Join(1, _ana, "ana", "Ana");
        _voice.Changed += (room, _) => changedRooms.Add(room);

        _voice.Join(2, _bia, "ana", "Ana");

        Assert.Empty(_voice.Participants(1));
        Assert.Equal(_bia, Assert.Single(_voice.Participants(2)).SessionId);
        Assert.Null(_voice.RoomOf(_ana));
        Assert.Equal(2, _voice.RoomOf(_bia));
        Assert.Equal([1L, 2L], changedRooms);
    }

    [Fact]
    public void Send_RelaysOnlyWithinTheSameChannel()
    {
        List<(Guid Target, Guid From, string Payload)> delivered = [];
        _voice.Signal += (target, from, payload) => delivered.Add((target, from, payload));
        _voice.Join(1, _ana, "ana", "Ana");
        _voice.Join(1, _bia, "bia", "Bia");
        _voice.Join(2, _caio, "caio", "Caio");

        Assert.True(_voice.Send(_ana, _bia, "oferta"));
        Assert.False(_voice.Send(_ana, _caio, "outra sala"));
        Assert.False(_voice.Send(_ana, _ana, "si mesma"));
        Assert.False(_voice.Send(_ana, _bia, new string('x', CallRegistry.MaxSignalLength + 1)));

        Assert.Equal((_bia, _ana, "oferta"), Assert.Single(delivered));
    }

    [Fact]
    public void RemoveUserCloseRoomAndLeave_EmptyChannels()
    {
        _voice.Join(1, _ana, "ana", "Ana");
        _voice.Join(1, _bia, "bia", "Bia");
        _voice.Join(2, _caio, "caio", "Caio");

        _voice.RemoveUser(1, "ana");
        Assert.Equal("bia", Assert.Single(_voice.Participants(1)).UserId);

        _voice.CloseRoom(1);
        Assert.Empty(_voice.Participants(1));

        _voice.Leave(_caio);
        Assert.Null(_voice.RoomOf(_caio));
    }

    [Fact]
    public void SetMuted_PublishesOnlyRealChanges()
    {
        int changes = 0;
        _voice.Join(1, _ana, "ana", "Ana");
        _voice.Changed += (_, _) => changes++;

        _voice.SetMuted(_ana, true);
        _voice.SetMuted(_ana, true);
        _voice.SetMuted(_caio, true);

        Assert.Equal(1, changes);
        Assert.True(Assert.Single(_voice.Participants(1)).Muted);
    }

    [Fact]
    public void Join_RefusesInvisibleWithoutTouchingTheChannel()
    {
        int changes = 0;
        _voice.Join(1, _ana, "ana", "Ana");
        _voice.Changed += (_, _) => changes++;

        Assert.Equal(VoiceJoinResult.Invisible, _voice.Join(1, _bia, "bia", "Bia", UserStatus.Invisible));
        // A recusa também não tira a pessoa de um canal em que já estivesse por outra aba.
        Assert.Equal(VoiceJoinResult.Invisible, _voice.Join(2, _caio, "ana", "Ana", UserStatus.Invisible));

        Assert.Equal(_ana, Assert.Single(_voice.Participants(1)).SessionId);
        Assert.Empty(_voice.Participants(2));
        Assert.Equal(0, changes);
        Assert.Equal(VoiceJoinResult.Joined, _voice.Join(1, _bia, "bia", "Bia", UserStatus.Away));
    }

    [Fact]
    public void SetUserStatus_InvisibleRemovesThePersonFromTheChannel()
    {
        List<(long, int)> changes = [];
        _voice.Join(1, _ana, "ana", "Ana");
        _voice.Join(1, _bia, "bia", "Bia");
        _voice.Changed += (room, participants) => changes.Add((room, participants.Count));

        _voice.SetUserStatus("ana", UserStatus.DoNotDisturb);
        Assert.Empty(changes);

        _voice.SetUserStatus("ana", UserStatus.Invisible);
        Assert.Equal("bia", Assert.Single(_voice.Participants(1)).UserId);
        Assert.Null(_voice.RoomOf(_ana));
        Assert.Equal((1L, 1), Assert.Single(changes));
    }
}
