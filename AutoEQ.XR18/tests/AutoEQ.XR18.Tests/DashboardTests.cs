using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;
public class DashboardTests
{
    readonly BandSource[] pair=[new(1,Instrument.Lead,-32,-15,-4),new(2,Instrument.Electric,-21,-15,5)];
    readonly Dynamics[] stats=[new(-56,-22,-17),new(-51,-18,-15)];
    readonly StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
    Task Start(BandDesk desk)=>desk.ArmProtected(pair,1,[new(1,1,0),new(0,18,6)],16,17,true,default,true,memory);
    Task Tick(BandDesk desk)=>desk.StepComplete(pair,stats,-14,-18,default);
    [Fact]
    public async Task LockEveryControlLeavesNoTransactions()
    {
        using var d=new BandDesk(null,"");
        Assert.False(d.TryLock(1,LiveControl.Fader));
        await Start(d);
        foreach(int n in new[]{1,2})
            foreach(var key in Enum.GetValues<LiveControl>())Assert.True(d.TryLock(n,key));
        Assert.True(d.TryLock(22,LiveControl.Protection));
        Assert.False(d.TryLock(23,LiveControl.Protection));
        Assert.False(d.TryLock(17,LiveControl.Fx));
        for(int i=0;i<10;i++)await Tick(d);
        await d.Suppress(new Dictionary<int,double>{{1,1000},{18,2300}},default);
        Assert.Empty(d.Recorded);
        Assert.Empty(memory.Read());
    }
    [Fact]
    public async Task AddingFaderLockDoesNotFreezeOtherControls()
    {
        using var d=new BandDesk(null,"");
        await Start(d);
        for(int i=0;i<2;i++)await Tick(d);
        var before=d.Snapshot(2)!;
        Assert.True(d.TryLock(2,LiveControl.Fader));
        for(int i=0;i<3;i++)await Tick(d);
        var after=d.Snapshot(2)!;
        Assert.Equal(before.Fader,after.Fader);
        Assert.NotEqual(before.Fx,after.Fx);
        Assert.NotEmpty(after.Explanation);
        Assert.Null(d.Snapshot(3));
        await d.Undo(true,_=>{},default);
        Assert.False(d.Pending);
    }
    [Fact]
    public async Task JournalShowsEachVerifiedChangeNewestFirstAndClearsOnUndo()
    {
        using var d=new BandDesk(null,"");
        await Start(d);
        for(int i=0;i<6;i++)await Tick(d);
        var rows=d.Adjustments(2);
        Assert.NotEmpty(rows);
        Assert.Equal(rows.OrderByDescending(x=>x.Step),rows);
        Assert.All(rows,r=>{
            Assert.Equal("CH 02",r.Target);
            Assert.NotEqual(r.Before,r.After);
            Assert.NotEmpty(r.Reason);
            Assert.True(r.Verified);
        });
        Assert.Contains(rows,r=>r.Control==LiveControl.Eq && r.Before.Contains("Hz") && r.After.Contains("3200"));
        Assert.True(d.TryLock(2,LiveControl.Eq));
        Assert.Contains(d.Adjustments(2),r=>r.Control==LiveControl.Eq && r.Locked);
        Assert.Empty(d.Adjustments(3));
        await d.Undo(true,_=>{},default);
        Assert.Empty(d.Adjustments());
    }

    [Fact]
    public async Task ManualFaderDoesNotEraseHistoricalLevels()
    {
        using var d=new BandDesk(null,"");
        await Start(d);
        for(int i=0;i<6;i++)await Tick(d);
        var old=d.Adjustments(2).First(x=>x.Control==LiveControl.Fader);
        Assert.True(d.TakeFader(2,.47f));
        var row=d.Adjustments(2).First(x=>x.Control==LiveControl.Fader);
        Assert.Equal(old.Before,row.Before);
        Assert.Equal(old.After,row.After);
        Assert.True(row.Locked);
        Assert.Contains("chỉnh tay",row.Reason);
        await d.Undo(true,_=>{},default);
        Assert.Equal(.47f,d.ConsoleFader(2));
    }

    [Fact]
    public async Task MusicEqAndProtectionAreIndependent()
    {
        using var d=new BandDesk(null,"");
        await Start(d);
        Assert.True(d.TryLock(1,LiveControl.Eq));
        Assert.True(d.TryLock(22,LiveControl.Protection));
        for(int i=0;i<4;i++)await Tick(d);
        Assert.Equal("Giữ",d.Snapshot(1)!.Eq);
        await d.Suppress(new Dictionary<int,double>{{1,1000},{18,2500}},default,
            [new ToneEvidence(1,1000,-23,12,36,false,false,true)]);
        Assert.Single(memory.Read());
        Assert.Empty(d.BusCut(6));
        Assert.Contains("1000",d.Snapshot(1)!.Explanation);
        Assert.Contains("1000 Hz",d.ReadLive(1)!.EqLabel);
        Assert.Contains(d.Adjustments(1),r=>r.Control==LiveControl.Protection && r.Verified && !r.Locked);
        await d.Undo(true,_=>{},default);
    }
    [Fact]
    public async Task DisplayTracksVerifiedBandsLevelsAndUndo()
    {
        using var wire=new MockStrip();
        using var d=new BandDesk(null,"",wire);
        await Start(d);
        var initial=d.ReadLive(2)!;
        var before=initial.Eq.Copy();
        initial.Eq.Values["on"]=0;
        Assert.True(before.Same(d.ReadLive(2)!.Eq));
        Assert.Null(d.ReadLive(3));
        for(int i=0;i<5;i++)await Tick(d);
        Assert.True(d.DisplayRevision>0);
        var live=d.ReadLive(2)!;
        Assert.Equal(wire.Values["/ch/02/mix/fader"],live.Fader);
        Assert.True(live.Fader<initial.Fader);
        Assert.True(live.Eq.Same(await wire.Controller(pair[1]).ReadAsync(default)));
        Assert.Contains("3200 Hz",live.EqLabel);
        Assert.Equal(wire.Values["/ch/02/mix/07/level"],live.Sends[0]);
        Assert.Equal(60*(wire.Values["/ch/02/dyn/thr"]-1d),live.Compressor!.Value,4);
        await d.Undo(true,_=>{},default);
        var restored=d.ReadLive(2)!;
        Assert.True(before.Same(restored.Eq));
        Assert.Equal(initial.Fader,restored.Fader);
        Assert.Equal(initial.Compressor,restored.Compressor);
        Assert.Equal(initial.Sends,restored.Sends);
    }
}
