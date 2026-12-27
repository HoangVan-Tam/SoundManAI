using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class TimingTests
{
    readonly BandSource[] pair=[new(1,Instrument.Lead,-26,-15,0),new(2,Instrument.Kick,-21,-15,0)];
    readonly Dynamics[] stats=[new(-56,-22,-17),new(-51,-18,-15)];
    Task Tick(BandDesk d,double main=-15)=>d.StepTiming(pair,stats,main,-18,default);

    [Fact]
    public void Mapping()
    {
        Assert.Equal(6,Assert.IsType<int>(Osc.Decode(StripWire.ParameterPacket("/ch/01/dyn/ratio",6)).Values.Single()));
        Assert.Equal(.5f,Assert.IsType<float>(Osc.Decode(StripWire.ParameterPacket("/ch/01/gate/hold",.5f)).Values.Single()));
        Assert.Throws<ArgumentException>(()=>StripWire.ParameterPacket("/ch/01/dyn/ratio",3.5f));
        Assert.Equal(60,TimingEdit.Decode(Knob.Attack,.5f),5);
        Assert.Equal(Math.Sqrt(40),TimingEdit.Decode(Knob.GateHold,.5f),5);
        Assert.Equal(Math.Sqrt(20000),TimingEdit.Decode(Knob.Release,.5f),5);
        Assert.Equal(31.5,TimingEdit.Decode(Knob.Range,.5f));
        Assert.Equal(12,TimingEdit.Decode(Knob.Makeup,.5f));
        Assert.Equal(4,TimingEdit.Decode(Knob.Ratio,6));
        foreach(var k in Enum.GetValues<Knob>())
        {
            float raw=k==Knob.Ratio?5:.7f;
            Assert.Equal(raw,TimingEdit.Encode(k,TimingEdit.Decode(k,raw)),5);
        }
    }

    [Fact]
    public async Task AllNineSettingsAreBoundedAndRestorable()
    {
        var folder=Directory.CreateTempSubdirectory().FullName;
        var mixer=new Mixer("127.0.0.1","Mẫu","XR18","Test");
        var w=new MockStrip();using var d=new BandDesk(mixer,folder,w);
        await d.ArmTiming(pair,true,default);
        var baseline=w.Values.ToDictionary();
        await Tick(d);await Tick(d);await Tick(d,-10);await Tick(d);await Tick(d);
        Assert.False(d.Pending);
        for(int i=0;i<16;i++)
        {
            await Tick(d);
            Assert.InRange(d.UpdatedControls,0,2);
        }
        Assert.Equal(0,d.UpdatedControls);
        Assert.Equal(6,w.Values["/ch/02/dyn/ratio"]);
        Assert.Equal(5,w.Values["/ch/01/dyn/ratio"]);
        Assert.Equal(.5,w.Values["/ch/02/dyn/mgain"]*24,4);
        Assert.Equal(.5,w.Values["/ch/01/dyn/thr"]);
        foreach(var suffix in new[]{"dyn/attack","dyn/hold","dyn/release","gate/attack","gate/hold","gate/release","gate/range"})
        {
            string key="/ch/02/"+suffix;
            Assert.NotEqual(baseline[key],w.Values[key]);
        }
        using var reopened=new BandDesk(mixer,folder,w);
        await reopened.Undo(true,_=>{},default);
        Assert.False(reopened.Pending);
        foreach(var (key,v) in baseline)Assert.Equal(v,w.Values[key]);
    }
    [Fact]
    public async Task AutoAndUnsupportedSourcesUntouched()
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        w.Values["/ch/01/dyn/auto"]=1;
        w.Values["/ch/02/gate/on"]=0;
        await Assert.ThrowsAsync<IOException>(()=>d.ArmTiming(pair,false,default));
        await d.ArmTiming(pair,true,default);
        await Assert.ThrowsAsync<IOException>(()=>d.StepDynamics(pair,stats,-14,-18,default));
        for(int i=0;i<14;i++)await Tick(d);
        Assert.NotEmpty(d.Recorded);
        Assert.DoesNotContain(d.Recorded,x=>x.Contains("CH 01") && x.Contains("Compressor") || x.Contains("CH 02") && x.Contains("Gate"));
    }
    [Fact]
    public async Task ForeignChangeStopsWithoutOverwrite()
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        await d.ArmTiming(pair,true,default);
        await Tick(d);await Tick(d);
        w.Values["/ch/01/dyn/attack"]=.4f;
        await Assert.ThrowsAsync<IOException>(()=>Tick(d));
        Assert.Equal(.4f,w.Values["/ch/01/dyn/attack"]);
    }
}
