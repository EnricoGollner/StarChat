using Microsoft.Extensions.Logging.Abstractions;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs.Authentication;

namespace StarChat.Tests.Services;

public class ChatStatusTests
{
    private static ChatEventBus NewBus() => new(NullLogger<ChatEventBus>.Instance);

    private static UserDTO User(string id = "u1", string name = "Ana") => new() { Id = id, UserName = name.ToLower(), DisplayName = name };

    [Fact]
    public void SetStatus_UpdatesAllSessionsAndNotifies()
    {
        var bus = NewBus();
        bus.TryJoin(Guid.NewGuid(), User(), 0);
        int changes = 0;
        bus.StatusChanged += () => changes++;

        bus.SetStatus("u1", UserStatus.DoNotDisturb, "Em reunião");

        UserDTO online = Assert.Single(bus.GetOnlineUsers());
        Assert.Equal(UserStatus.DoNotDisturb, online.Status);
        Assert.Equal("Em reunião", online.StatusText);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void Idle_ShowsAwayOnlyWhenAllSessionsAreIdle()
    {
        var bus = NewBus();
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        bus.TryJoin(first, User(), 0);
        bus.TryJoin(second, User(), 0);

        bus.SetSessionIdle(first, true);
        Assert.Equal(UserStatus.Online, Assert.Single(bus.GetOnlineUsers()).Status);

        bus.SetSessionIdle(second, true);
        Assert.Equal(UserStatus.Away, Assert.Single(bus.GetOnlineUsers()).Status);

        bus.SetSessionIdle(second, false);
        Assert.Equal(UserStatus.Online, Assert.Single(bus.GetOnlineUsers()).Status);
    }

    [Fact]
    public void Idle_DoesNotOverrideDoNotDisturb()
    {
        var bus = NewBus();
        Guid session = Guid.NewGuid();
        bus.TryJoin(session, User(), 0);
        bus.SetStatus("u1", UserStatus.DoNotDisturb, null);

        bus.SetSessionIdle(session, true);

        Assert.Equal(UserStatus.DoNotDisturb, Assert.Single(bus.GetOnlineUsers()).Status);
    }

    [Fact]
    public void Invisible_SuppressesJoinAndLeaveAnnouncements_AndAnnouncesTransitions()
    {
        var bus = NewBus();
        List<(string, bool)> announced = [];
        bus.UserConnectionChanged += (name, joined) => announced.Add((name, joined));
        Guid session = Guid.NewGuid();
        bus.TryJoin(session, User(), 0);

        bus.SetStatus("u1", UserStatus.Invisible, null);
        bus.SetStatus("u1", UserStatus.Online, null);
        bus.SetStatus("u1", UserStatus.Invisible, null);
        bus.Leave(session);

        // Entrada inicial, sumiço ao ficar invisível, volta ao ficar visível e sumiço de novo; sair já invisível não avisa.
        Assert.Equal([("Ana", true), ("Ana", false), ("Ana", true), ("Ana", false)], announced);
    }

    [Fact]
    public void RenameAndAdminChanges_KeepStatus()
    {
        var bus = NewBus();
        bus.TryJoin(Guid.NewGuid(), User(), 0);
        bus.SetStatus("u1", UserStatus.Away, "Almoço");

        bus.RenameUser("u1", "Ana Maria");
        bus.SetAdmin("u1", true);

        UserDTO online = Assert.Single(bus.GetOnlineUsers());
        Assert.Equal(UserStatus.Away, online.Status);
        Assert.Equal("Almoço", online.StatusText);
        Assert.True(online.IsAdmin);
    }

    [Fact]
    public void Leave_RecordsLastSeenOnlyWhenLastSessionLeaves()
    {
        var bus = NewBus();
        Guid first = Guid.NewGuid(), second = Guid.NewGuid();
        bus.TryJoin(first, User(), 0);
        bus.TryJoin(second, User(), 0);

        bus.Leave(first);
        Assert.Null(bus.GetLastSeen("u1"));

        bus.Leave(second);
        Assert.NotNull(bus.GetLastSeen("u1"));
    }
}
