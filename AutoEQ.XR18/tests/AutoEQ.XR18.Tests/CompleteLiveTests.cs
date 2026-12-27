using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class CompleteLiveTests
{
    readonly BandSource[] sources=[new(1,Instrument.Lead,-32,-15,-4),new(2,Instrument.Electric,-21,-15,5)];
    readonly Dynamics[] frames=[new(-56,-22,-17),new(-51,-18,-15)];
    Task Tick(BandDesk d,double peak=-14)=>d.StepComplete(sources,frames,peak,-18,default);
    [Fact]
    public async Task IntegratedSessionRestoresEveryFamily()
    {
        var w=new MockStrip();
        var dir=Directory.CreateTempSubdirectory().FullName;
        var device=new Mixer("127.0.0.1","Mẫu","XR18","Test");
        w.Values["/ch/01/dyn/det"]=0;
        w.Values["/ch/01/dyn/thr"]=.5f;
        w.Values["/ch/01/dyn/env"]=0;
        using var d=new BandDesk(device,dir,w);
        await d.ArmComplete(sources,1,true,default);
        var original=w.Values.ToDictionary();
        await Tick(d);Assert.False(d.Pending);
        await Tick(d);Assert.Equal(3,d.UpdatedControls);
        await Tick(d);Assert.Equal(8,d.UpdatedControls);
        Assert.Equal(.5f,w.Values["/ch/01/dyn/thr"]); // No compressor relaxation alongside the lift.
        for(int i=0;i<26;i++)await Tick(d);
        Assert.Equal(0,d.UpdatedControls);
        Assert.Contains(d.Recorded,x=>x.Contains("300 Hz"));
        Assert.Equal(1,w.Values["/ch/01/dyn/det"]);
        Assert.Equal(1,w.Values["/ch/01/dyn/env"]);
        Assert.Equal(.6f,w.Values["/ch/01/dyn/knee"],4);
        Assert.Equal(.95f,w.Values["/ch/01/dyn/mix"],4);
        Assert.Equal(.5,w.Values["/ch/01/dyn/mgain"]*24,3);
        Assert.Equal(4,w.Values["/ch/02/dyn/ratio"]);
        foreach(string suffix in new[]{"dyn/thr","gate/thr","dyn/attack","dyn/hold","dyn/release","gate/attack","gate/hold","gate/release","gate/range","mix/07/level"})
        {
            string k="/ch/01/"+suffix;
            Assert.NotEqual(original[k],w.Values[k]);
        }
        Assert.True(w.Values["/ch/01/mix/fader"]>.5f);
        using var reopened=new BandDesk(device,dir,w);
        await reopened.Undo(true,_=>{},default);
        Assert.False(reopened.Pending);
        foreach(var (k,v) in original)Assert.Equal(v,w.Values[k]);
        Assert.Equal(.5f,w.Values["/ch/01/mix/fader"]);
    }
    [Fact]
    public async Task NoCrossModeOrBypass()
    {
        var w=new MockStrip();w.Values["/ch/01/dyn/auto"]=1;
        using var d=new BandDesk(null,"",w);
        await Assert.ThrowsAsync<IOException>(()=>d.ArmComplete(sources,1,false,default));
        await d.ArmComplete(sources,0,true,default);
        await Assert.ThrowsAsync<IOException>(()=>d.StepFull(sources,frames,-14,-18,default));
        await Assert.ThrowsAsync<IOException>(()=>d.StepTiming(sources,frames,-14,-18,default));
        for(int i=0;i<20;i++)await Tick(d);
        Assert.DoesNotContain(d.Recorded,x=>x.Contains("CH 01") && x.Contains("Compressor"));
        Assert.DoesNotContain(w.Values.Keys,k=>k.Contains("/mix/07/"));
    }
    [Fact]
    public async Task InsufficientReserveBlocksAdvanced()
    {
        using var d=new BandDesk(null,"");
        await d.ArmComplete(sources,1,true,default);
        for(int i=0;i<15;i++)await Tick(d,-10);
        Assert.DoesNotContain(d.Recorded,x=>x.Contains("Attack") || x.Contains("Knee") || x.Contains("Ratio"));
    }
    [Theory]
    [InlineData("env")]
    [InlineData("det")]
    public void SelectorIsBinary(string suffix)
    {
        var path="/ch/01/dyn/"+suffix;
        Assert.Equal(1,Assert.IsType<int>(Osc.Decode(StripWire.ParameterPacket(path,1)).Values.Single()));
        Assert.Throws<ArgumentException>(()=>StripWire.ParameterPacket(path,.5f));
    }
    [Fact]
    public async Task OperatorSwitchToAutoStopsFurtherWrites()
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        await d.ArmComplete(sources,1,true,default);
        await Tick(d);await Tick(d);
        w.Values["/ch/01/dyn/auto"]=1;
        await Assert.ThrowsAsync<IOException>(()=>Tick(d));
        Assert.Single(d.Recorded);
        await d.Undo(true,_=>{},default);
        Assert.Equal(1,w.Values["/ch/01/dyn/auto"]);
        Assert.Equal(.5f,w.Values["/ch/02/mix/fader"]);
    }
    [Fact]
    public async Task ManualAdvancedEditLeavesEarlierChangesRecoverable()
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        await d.ArmComplete(sources,1,true,default);
        for(int i=0;i<4;i++)await Tick(d);
        w.Values["/ch/01/dyn/knee"]=.8f;
        await Assert.ThrowsAsync<IOException>(async ()=>{
            for(int i=0;i<24;i++)await Tick(d);
        });
        await d.Undo(true,_=>{},default);
        Assert.Equal(.8f,w.Values["/ch/01/dyn/knee"]);
        Assert.False(d.Pending);
    }
}
