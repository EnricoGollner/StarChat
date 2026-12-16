using Microsoft.Extensions.Logging.Abstractions;
using StarChat.Blazor.Services;

namespace StarChat.Tests.Services;

public class CallRegistryTests
{
    private readonly CallRegistry _calls = new(NullLogger<CallRegistry>.Instance);
    private readonly Guid _ana = Guid.NewGuid(), _bia = Guid.NewGuid(), _other = Guid.NewGuid();

    private CallInfo Ring() => _calls.Start(_ana, "ana", "Ana", "bia", "Bia")!;

    [Fact]
    public void Start_RefusesBusyPeopleAndSelfCalls()
    {
        Assert.Null(_calls.Start(_ana, "ana", "Ana", "ana", "Ana"));
        Ring();

        Assert.Null(_calls.Start(_other, "caio", "Caio", "bia", "Bia"));
        Assert.Null(_calls.Start(_bia, "bia", "Bia", "caio", "Caio"));
    }

    [Fact]
    public void Accept_OnlyByCalleeAndOnlyOnce()
    {
        var call = Ring();

        Assert.False(_calls.Accept(call.Id, _other, "caio"));
        Assert.True(_calls.Accept(call.Id, _bia, "bia"));
        Assert.False(_calls.Accept(call.Id, _other, "bia"));
    }

    [Fact]
    public void Send_RelaysOnlyBetweenTheTwoSessions()
    {
        List<(Guid, string)> delivered = [];
        _calls.Signal += (target, _, payload) => delivered.Add((target, payload));
        var call = Ring();
        Assert.False(_calls.Send(call.Id, _ana, "cedo demais"));
        _calls.Accept(call.Id, _bia, "bia");

        Assert.True(_calls.Send(call.Id, _ana, "oferta"));
        Assert.True(_calls.Send(call.Id, _bia, "resposta"));
        Assert.False(_calls.Send(call.Id, _other, "intruso"));
        Assert.False(_calls.Send(call.Id, _ana, new string('x', CallRegistry.MaxSignalLength + 1)));

        Assert.Equal([(_bia, "oferta"), (_ana, "resposta")], delivered);
    }

    [Theory]
    [InlineData(true, CallEndReason.Declined)]
    [InlineData(false, CallEndReason.Canceled)]
    public void End_WhileRinging_TellsDeclineFromCancel(bool byCallee, CallEndReason expected)
    {
        CallInfo? last = null;
        _calls.Changed += c => last = c;
        var call = Ring();

        Assert.True(byCallee ? _calls.End(call.Id, _bia, "bia") : _calls.End(call.Id, _ana, "ana"));

        Assert.Equal(expected, last!.Reason);
        Assert.Null(_calls.RingingFor("bia"));
        Assert.NotNull(_calls.Start(_ana, "ana", "Ana", "bia", "Bia"));
    }

    [Fact]
    public void End_IgnoresOtherSessions_AndDroppingASessionEndsTheCall()
    {
        CallInfo? last = null;
        _calls.Changed += c => last = c;
        var call = Ring();
        _calls.Accept(call.Id, _bia, "bia");

        Assert.False(_calls.End(call.Id, _other, "bia"));
        _calls.DropSession(_other);
        Assert.Equal(CallState.Active, last!.State);

        _calls.DropSession(_bia);
        Assert.Equal((CallState.Ended, CallEndReason.Disconnected), (last.State, last.Reason));
    }
}
