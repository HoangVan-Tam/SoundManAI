using System.Net;
using System.Net.Sockets;
using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.XR18.Tests;

public sealed class SessionSafetyTests
{
    readonly Mixer desk=new("127.0.0.1","Desk","XR18","1.2");
    const string Fader="/ch/02/mix/fader";

    [Fact]
    public void HeartbeatExpiresAndCannotRearmOldOperations()
    {
        long clock=0;
        using var session=new SessionSafety(10024,default,()=>clock);
        session.Heartbeat(desk);
        clock=5000;
        session.Heartbeat(desk);
        clock=11999;
        Assert.Null(Xr18Connection.WriteBlock(desk));
        clock++;
        session.Heartbeat(desk);
        Assert.NotNull(Xr18Connection.WriteBlock(desk));
        var reconnected=desk with{};
        using var fresh=new SessionSafety(10024,default);
        fresh.Heartbeat(reconnected);
        Assert.Null(Xr18Connection.WriteBlock(reconnected));
        Assert.NotNull(Xr18Connection.WriteBlock(desk));
    }

    [Fact]
    public void DetectsUncommandedJumpButAllowsSmallMovesAndCuts()
    {
        using var session=new SessionSafety(10024,default);
        session.Heartbeat(desk);
        session.Observe(new(Fader,.75f));
        session.Observe(new(Fader,.5f));
        session.Observe(new(Fader,.525f));
        Assert.Null(session.Fault);
        session.Observe(new(Fader,.675f));
        Assert.NotNull(session.Fault);
        session.Heartbeat(desk);
        Assert.NotNull(session.Fault);
    }

    [Fact]
    public void UnexpectedUnmuteBlocksEvenIfFaderIsStable()
    {
        using var session=new SessionSafety(10024,default);
        session.Heartbeat(desk);
        session.Observe(new("/lr/mix/on",0));
        session.Observe(new("/lr/mix/on",1));
        Assert.NotNull(session.Fault);
    }

    [Fact]
    public void RejectsMalformedMonitorValues()
    {
        using var session=new SessionSafety(10024,default);
        session.Heartbeat(desk);
        session.Observe(new("/bus/6/mix/fader",float.NaN));
        Assert.NotNull(session.Fault);
    }

    [Fact]
    public async Task ApprovedEchoDoesNotTripProtectionAndCancelledSessionSendsNothingElse()
    {
        using var receiver=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        var target=(IPEndPoint)receiver.Client.LocalEndPoint!;
        using var sender=new UdpClient(AddressFamily.InterNetwork);
        sender.Connect(target);
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var session=new SessionSafety(target.Port,stop.Token);
        session.Heartbeat(desk);
        session.Observe(new(Fader,.3f));
        var packet=new Osc(Fader,.7f).Encode();
        await SessionSafety.Send(desk,sender,packet,default);
        session.Observe(Osc.Decode((await receiver.ReceiveAsync(stop.Token)).Buffer));
        Assert.Null(session.Fault);
        stop.Cancel();
        await Assert.ThrowsAsync<IOException>(async ()=>{await SessionSafety.Send(desk,sender,packet,default);});
        Assert.Equal(0,receiver.Available);
    }
}
