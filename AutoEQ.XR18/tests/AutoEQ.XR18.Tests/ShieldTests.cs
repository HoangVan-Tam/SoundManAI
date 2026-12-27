using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;
public class ShieldTests
{
    readonly BandSource[] pair=[new(1,Instrument.Lead,-32,-15,-4),new(2,Instrument.Electric,-21,-15,5)];
    readonly Dynamics[] stats=[new(-56,-22,-17),new(-51,-18,-15)];
    readonly ShieldRoute[] routes=[new(1,1,0),new(0,18,1)];
    Task Tick(BandDesk d)=>d.StepComplete(pair,stats,-14,-18,default);

    [Fact]
    public async Task MixThenProtectThenRecoverAfterRestart()
    {
        var w=new MockStrip();
        var dir=Directory.CreateTempSubdirectory().FullName;
        var device=new Mixer("127.0.0.1","Mẫu","XR18","Test");
        using var d=new BandDesk(device,dir,w);
        await d.ArmProtected(pair,1,routes,16,17,true,default);
        var mic=await w.Controller(pair[0]).ReadAsync(default);
        var bus=await w.Monitor(SpeakerPath.SubBus1).ReadAsync(default);
        for(int i=0;i<4;i++)await Tick(d);
        int before=d.Recorded.Length;
        await d.Suppress(new Dictionary<int,double>{{1,1000},{18,1500}},default);
        Assert.Equal(before+2,d.Recorded.Length);
        await d.Suppress(new Dictionary<int,double>{{1,4000},{18,6000}},default);
        Assert.Equal(before+2,d.Recorded.Length);
        await Assert.ThrowsAsync<IOException>(()=>Tick(d));
        using var recovery=new BandDesk(device,dir,w);
        await recovery.Undo(true,_=>{},default);
        Assert.True(mic.Same(await w.Controller(pair[0]).ReadAsync(default)));
        Assert.True(bus.Same(await w.Monitor(SpeakerPath.SubBus1).ReadAsync(default)));
        Assert.False(recovery.Pending);
    }

    [Fact]
    public async Task SixIndependentBuses()
    {
        using var w=new MockStrip();using var d=new BandDesk(null,"",w);
        var monitors=Enumerable.Range(1,6).Select(i=>new ShieldRoute(0,i+2,i)).ToArray();
        await d.ArmProtected(pair,0,monitors,16,17,true,default);
        await d.Suppress(monitors.ToDictionary(r=>r.Usb,r=>1000d+r.Bus*500),default);
        Assert.Equal(6,d.Recorded.Length);
        foreach(var r in monitors)Assert.Contains(d.Recorded,s=>s.Contains($"Bus {r.Bus}"));
        await d.Undo(true,_=>{},default);
        Assert.False(d.Pending);
    }

    [Fact]
    public async Task SharedBusCannotReceiveTwoCuts()
    {
        using var d=new BandDesk(null,"");
        await d.ArmProtected(pair,0,[new(1,1,3),new(2,2,3)],16,17,true,default);
        await d.Suppress(new Dictionary<int,double>{{1,700},{2,1000}},default);
        Assert.False(d.Pending);
        await d.Suppress(new Dictionary<int,double>{{1,700}},default);
        Assert.Single(d.Recorded);
    }
    [Fact]
    public async Task InvalidSelectionsRejected()
    {
        using var d=new BandDesk(null,"");
        await Assert.ThrowsAsync<IOException>(()=>d.ArmProtected(pair,1,routes,16,17,false,default));
        foreach(var r in new ShieldRoute[]{new(0,16,1),new(0,17,2),new(0,1,1),new(1,1,7),new(0,18,0),new(2,1,2)})
            Assert.Throws<IOException>(()=>ShieldRoute.Validate([r],[1,2],16,17));
        Assert.Throws<IOException>(()=>ShieldRoute.Validate([new(1,1,4),new(0,18,4)],[1,2],16,17));
    }

    [Fact]
    public async Task MultipleCutsAcrossEpisodesWithUndo()
    {
        using var w=new MockStrip();using var d=new BandDesk(null,"",w);
        var paths=Enumerable.Range(1,6).Select(i=>new ShieldRoute(0,i+2,i)).Prepend(routes[0]).ToArray();
        await d.ArmProtected(pair,0,paths,16,17,true,default,true);
        var mic=await w.Controller(pair[0]).ReadAsync(default);
        Task Cut(double hz)=>d.Suppress(paths.ToDictionary(r=>r.Usb,_=>hz),default);
        await Cut(1000);
        await Cut(1020);
        Assert.Equal(7,d.Recorded.Length);
        await Assert.ThrowsAsync<IOException>(()=>Tick(d));
        await d.ResumeProtected(default);
        await Tick(d);
        await Cut(2400);
        await Cut(4000);
        Assert.Equal(14,d.Recorded.Count(x=>x.Contains("Chống hú")));
        await d.ResumeProtected(default);
        for(int i=0;i<4;i++)await Tick(d);
        Assert.Contains("chỉ giảm",d.LiftStatus);
        await d.Undo(true,_=>{},default);
        Assert.True(mic.Same(await w.Controller(pair[0]).ReadAsync(default)));
        Assert.False(d.Pending);
    }

    [Fact]
    public async Task InterruptedResumeLocksSession()
    {
        using var d=new BandDesk(null,"");
        await d.ArmProtected(pair,0,routes,16,17,true,default,true);
        d.FreezeMix();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>d.ResumeProtected(new CancellationToken(true)));
        await Assert.ThrowsAsync<IOException>(()=>Tick(d));
    }
}
