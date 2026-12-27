using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;
public class DynamicsTests
{
    readonly BandSource[] vocals=[new(1,Instrument.Lead,-26,-15,0)];
    readonly Dynamics[] stats=[new(-56,-22,-17)];
    Task Tick(BandDesk d,double peak=-14)=>d.StepDynamics(vocals,stats,peak,-18,default);
    const string C="/ch/01/dyn/thr",G="/ch/01/gate/thr";
    [Fact]
    public void AnalyzeDryInput()
    {
        var pcm=new float[192000];
        Array.Fill(pcm,.001f,0,96000);Array.Fill(pcm,.1f,96000,96000);
        var data=Dynamics.Measure(pcm);
        Assert.Equal(-60,data.Quiet,3);Assert.Equal(-20,data.Loud,3);
        Assert.Equal(-55,data.Target(Instrument.Lead,true)!.Value,3);
        Assert.Equal(-50,data.Target(Instrument.Kick,true)!.Value,3);
        Assert.Equal(-24.5,data.Target(Instrument.Lead,false)!.Value,3);
        Assert.Null(data.Target(Instrument.Cymbals,true));
        Assert.Null(new Dynamics(-40,-35,-23).Target(Instrument.Lead,true));
        Assert.Null(new Dynamics(-120,-21,-12).Target(Instrument.Lead,true));
        pcm[0]=float.NaN;
        Assert.Throws<IOException>(()=>Dynamics.Measure(pcm));
    }
    [Theory]
    [InlineData(ProcessorMode.Both,6)]
    [InlineData(ProcessorMode.Gate,3)]
    [InlineData(ProcessorMode.Compressor,3)]
    public async Task ConfirmCapAndRecover(ProcessorMode mode,int count)
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        await d.ArmDynamics(vocals,mode,true,default);
        await Tick(d);await Tick(d);await Tick(d,-5);await Tick(d);await Tick(d);
        Assert.False(d.Pending);
        for(int i=0;i<8;i++)await Tick(d);
        Assert.Equal(count,d.Recorded.Length);
        Assert.Equal(mode==ProcessorMode.Gate?-18:-21,60*(w.Values[C]-1d),3);
        Assert.Equal(mode==ProcessorMode.Compressor?-60:-57,80*(w.Values[G]-1d),3);
        Assert.DoesNotContain(w.Values.Keys,x=>x.Contains("/mix/"));
        await d.Undo(true,_=>{},default);
        Assert.Equal(.7f,w.Values[C]);Assert.Equal(.25f,w.Values[G]);Assert.False(d.Pending);
    }
    [Theory]
    [InlineData("/dyn/on",0)]
    [InlineData("/dyn/keysrc",1)]
    [InlineData("/dyn/filter/on",1)]
    [InlineData("/dyn/mode",1)]
    [InlineData("/dyn/ratio",10)]
    public async Task SkipIncompatible(string suffix,int value)
    {
        var w=new MockStrip();w.Values["/ch/01"+suffix]=value;
        using var d=new BandDesk(null,"",w);
        await Assert.ThrowsAsync<IOException>(()=>d.ArmDynamics(vocals,ProcessorMode.Compressor,true,default));
        Assert.False(d.Pending);
    }
    [Fact]
    public async Task ExternalChangeAndPartialRollback()
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        await d.ArmDynamics(vocals,ProcessorMode.Both,true,default);
        await Tick(d);await Tick(d);w.Values[G]=.45f;
        await Assert.ThrowsAsync<IOException>(()=>Tick(d));
        Assert.Single(d.Recorded);
        await d.Undo(true,_=>{},default);
        Assert.Equal(.45f,w.Values[G]);Assert.Equal(.7f,w.Values[C]);
    }
    [Fact]
    public async Task IndependentChannelsAndRestart()
    {
        var dir=Directory.CreateTempSubdirectory();
        var mixer=new Mixer("127.0.0.1","Mẫu","XR18","Test");
        var w=new MockStrip();
        BandSource[] pair=[vocals[0],new(2,Instrument.Electric,-21,-15,0)];
        using var d=new BandDesk(mixer,dir.FullName,w);
        await d.ArmDynamics(pair,ProcessorMode.Gate,true,default);
        for(int i=0;i<3;i++)await d.StepDynamics(pair,[stats[0],new(-51,-18,-15)],-14,-18,default);
        Assert.Equal(-59,80*(w.Values[G]-1d),3);
        Assert.Equal(-41,80*(w.Values["/ch/02/gate/thr"]-1d),3);
        using var reopened=new BandDesk(mixer,dir.FullName,w);
        Assert.Equal(2,reopened.Recorded.Length);
        await reopened.Undo(true,_=>{},default);
        Assert.Equal(.25f,w.Values[G]);Assert.Equal(.5f,w.Values["/ch/02/gate/thr"]);
    }
}
