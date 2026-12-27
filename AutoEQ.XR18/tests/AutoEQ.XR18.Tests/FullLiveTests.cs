using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;
public class FullLiveTests
{
    readonly BandSource[] pair=[new(1,Instrument.Lead,-32,-15,-4),new(2,Instrument.Electric,-21,-15,5)];
    readonly Dynamics[] stats=[new(-56,-22,-17),new(-51,-18,-15)];
    Task Tick(BandDesk d,double peak=-14)=>d.StepFull(pair,stats,peak,-18,default);

    [Fact]
    public async Task FiveControlsWithSharedUndoAcrossRestart()
    {
        var mixer=new Mixer("127.0.0.1","Mẫu","XR18","Test");
        var folder=Directory.CreateTempSubdirectory().FullName;
        var w=new MockStrip();
        using var d=new BandDesk(mixer,folder,w);
        await d.ArmFull(pair,1,true,default);
        await Tick(d);Assert.False(d.Pending);
        await Tick(d);Assert.Equal(3,d.UpdatedControls);
        await Tick(d);Assert.Equal(9,d.UpdatedControls);Assert.Equal(2,d.UpdatedChannels);
        Assert.Equal(-9.5,BandLevels.Db(w.Values["/ch/01/mix/fader"]),3);
        Assert.Equal(-21.5,BandLevels.Db(w.Values["/ch/01/mix/07/level"]),3);
        Assert.Equal(-19,60*(w.Values["/ch/01/dyn/thr"]-1d),3);
        Assert.Equal(-59,80*(w.Values["/ch/01/gate/thr"]-1d),3);
        Assert.Contains(d.Recorded,x=>x.Contains("300 Hz"));
        for(int i=0;i<6;i++)await Tick(d);
        Assert.Equal(0,d.UpdatedControls);
        // Guitar compressor stops at -20 dB, within 2 dB of the -21 dB target.
        Assert.Equal(-20,60*(w.Values["/ch/02/dyn/thr"]-1d),3);
        Assert.Equal(15,d.Recorded.Length);
        using var recovery=new BandDesk(mixer,folder,w);
        await recovery.Undo(true,_=>{},default);
        Assert.False(recovery.Pending);
        foreach(var n in new[]{1,2})
        {
            string root=$"/ch/{n:00}";
            Assert.Equal(.5f,w.Values[root+"/mix/fader"]);
            Assert.Equal(BandLevels.Raw(n==1?-22:-15),w.Values[root+"/mix/07/level"]);
            Assert.Equal(.7f,w.Values[root+"/dyn/thr"]);
            Assert.Equal(n==1?.25f:.5f,w.Values[root+"/gate/thr"]);
        }
    }
    [Fact]
    public async Task InterruptedBatchRespectsOperator()
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        await d.ArmFull(pair,1,true,default);
        await Tick(d);await Tick(d);
        w.Values["/ch/02/gate/thr"]=.33f;
        await Assert.ThrowsAsync<IOException>(()=>Tick(d));
        Assert.Equal(4,d.Recorded.Length);
        await d.Undo(true,_=>{},default);
        Assert.Equal(.33f,w.Values["/ch/02/gate/thr"]);
        Assert.Equal(.5f,w.Values["/ch/02/mix/fader"]);
        Assert.Equal(.7f,w.Values["/ch/01/dyn/thr"]);
    }
    [Fact]
    public async Task NoRelaxationAlongsideBoost()
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        w.Values["/ch/01/gate/thr"]=.5f;
        w.Values["/ch/01/dyn/thr"]=.45f;
        await d.ArmFull(pair,1,true,default);
        for(int i=0;i<3;i++)await Tick(d);
        Assert.Equal(.5f,w.Values["/ch/01/gate/thr"]);
        Assert.Equal(.45f,w.Values["/ch/01/dyn/thr"]);
        Assert.True(w.Values["/ch/01/mix/fader"]>.5f);
        await Tick(d,-10);
        Assert.Equal(.5f,w.Values["/ch/01/gate/thr"]);
        Assert.Equal(.45f,w.Values["/ch/01/dyn/thr"]);
    }
    [Fact]
    public async Task ExplicitConsentAndDisabledProcessors()
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        w.Values["/ch/01/gate/on"]=0;
        await Assert.ThrowsAsync<IOException>(()=>d.ArmFull(pair,1,false,default));
        await d.ArmFull(pair,0,true,default);
        await Assert.ThrowsAsync<IOException>(()=>d.StepLive(pair,_=>{},default));
        await Assert.ThrowsAsync<IOException>(()=>d.StepDynamics(pair,stats,-14,-18,default));
        for(int i=0;i<4;i++)await Tick(d);
        Assert.Equal(.25f,w.Values["/ch/01/gate/thr"]);
        Assert.DoesNotContain(w.Values.Keys,x=>x.EndsWith("/07/level"));
    }
}
