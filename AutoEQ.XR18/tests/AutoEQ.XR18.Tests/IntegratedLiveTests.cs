using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class IntegratedLiveTests
{
    readonly BandSource[] sources=[new(1,Instrument.Lead,-32,-15,-4),new(2,Instrument.Electric,-21,-15,5)];
    readonly Dynamics[] stats=[new(-56,-22,-17),new(-51,-18,-15)];
    readonly ShieldRoute[] routes=[new(1,1,0),new(0,18,6)];
    readonly StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
    async Task Arm(BandDesk d)
    {
        await d.PrepareRack([1],default,true);
        await d.ArmIntegrated(sources,routes,16,17,true,memory,default);
    }
    Task Tick(BandDesk d,VocalActivity voice=VocalActivity.Singing,double peak=-14,Action? guard=null,CancellationToken ct=default)=>
        d.StepIntegrated(sources,stats,peak,-18,[new(1,voice,-19)],Genre.Ballad,new(100,.32),new VoiceSpace[16],guard??(()=>{}),ct);

    [Fact]
    public async Task SingingDucksAndPauseRestoresExactFader()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await Arm(d);
        var clean=sources.Select(s=>s with{Excess=0}).ToArray();
        Task Step(bool pause)=>d.StepIntegrated(clean,stats,-14,-18,
            [new FxCue(1,pause?VocalActivity.Unknown:VocalActivity.Singing,-19){Pause=pause,SendCut=pause?6:3}],
            Genre.Ballad,new(100,.32),new VoiceSpace[16],()=>{},default);
        string key="/ch/02/mix/fader";
        var initial=w.Values[key]=.5f;
        await Step(false);
        Assert.Equal(initial,w.Values[key]);
        await Step(false);
        Assert.Equal(BandLevels.Db(initial)-.5,BandLevels.Db(w.Values[key]),3);
        for(int i=0;i<8;i++)await Step(true);
        Assert.Equal(initial,w.Values[key]);
        Assert.Contains(d.Recorded,s=>s.Contains("Trả mức"));
        Assert.Equal(0,w.Values["/ch/01/mix/10/level"]);
    }

    [Fact]
    public async Task MixEffectsAlarmAndReverseUndo()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        var initial=await w.Controller(sources[0]).ReadAsync(default);
        await Arm(d);
        var before=w.Values.ToArray();
        for(int i=0;i<24;i++)await Tick(d,i<4?VocalActivity.Speech:VocalActivity.Singing);
        Assert.True(w.Values["/ch/02/mix/fader"]<.5f);
        Assert.NotEqual(.7f,w.Values["/ch/02/dyn/thr"]);
        Assert.NotEqual(.5f,w.Values["/ch/02/gate/thr"]);
        Assert.Contains(d.Recorded,s=>s.Contains("Reverb Decay"));
        Assert.Contains(d.Recorded,s=>s.Contains("Delay Feedback"));
        Assert.Equal(.15f,w.Values["/fx/4/par/02"]);
        Assert.Equal(0,w.Values["/ch/01/mix/08/level"]);
        Assert.True(w.Values["/ch/01/mix/10/level"]>0);
        Assert.False(initial.Same(await w.Controller(sources[0]).ReadAsync(default)));
        d.FreezeMix();
        await d.Suppress(new Dictionary<int,double>{{1,1000},{18,2700}},default,
            [new(1,1000,-30,8,26,false,false,true),new(18,2700,-30,12,36,false,false,true)]);
        Assert.Equal(2,memory.Read().Count);
        await Assert.ThrowsAsync<IOException>(()=>Tick(d));
        await d.ResumeProtected(default);
        var clocks=w.Values.Where(k=>k.Key.StartsWith("/fx/")).ToArray();
        for(int i=0;i<4;i++)await Tick(d,VocalActivity.Speech);
        for(int i=0;i<5;i++)await Tick(d);
        foreach(var p in clocks)Assert.Equal(p.Value,w.Values[p.Key]);
        Assert.Equal(0,w.Values["/ch/01/mix/10/level"]);
        await d.Undo(true,_=>{},default);
        Assert.False(d.Pending);
        Assert.True(initial.Same(await w.Controller(sources[0]).ReadAsync(default)));
        Assert.Equal(.5f,w.Values["/ch/02/mix/fader"]);
        foreach(var p in before)Assert.Equal(p.Value,w.Values[p.Key]);
    }

    [Fact]
    public async Task LocksAndHeadroomAreShared()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await Arm(d);
        Assert.True(d.TryLock(1,LiveControl.Fx));
        Assert.True(d.TryLock(2,LiveControl.Fader));
        Assert.True(d.TryLock(2,LiveControl.GateThreshold));
        var start=w.Values.ToArray();
        await Tick(d);await Tick(d,peak:-9);await Tick(d);
        Assert.False(d.Pending);
        for(int i=0;i<8;i++)await Tick(d);
        Assert.True(d.Pending);
        foreach(var p in start.Where(x=>x.Key.StartsWith("/fx/") || x.Key.Contains("/mix/")))
            Assert.Equal(p.Value,w.Values[p.Key]);
        Assert.False(w.Values.ContainsKey("/ch/02/mix/fader"));
        Assert.Equal(.5f,w.Values["/ch/02/gate/thr"]);
    }

    [Fact]
    public async Task ManualFxEditStopsBeforeChannelWrites()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await Arm(d);await Tick(d);
        w.Values["/fx/4/par/02"]=.11f;
        await Assert.ThrowsAsync<IOException>(()=>Tick(d));
        Assert.False(d.Pending);
        Assert.Equal(.11f,w.Values["/fx/4/par/02"]);
    }

    [Fact]
    public async Task CancelledBetweenMixAndFxCanUndo()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await Arm(d);
        await Tick(d,VocalActivity.Speech);
        using var cancel=new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>Tick(d,VocalActivity.Speech,guard:cancel.Cancel,ct:cancel.Token));
        Assert.True(d.Pending);
        await d.Undo(true,_=>{},default);
        Assert.Equal(.5f,w.Values["/ch/02/mix/fader"]);
    }
}
