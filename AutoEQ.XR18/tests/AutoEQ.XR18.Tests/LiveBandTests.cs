using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;
public class LiveBandTests
{
    readonly BandSource[] rows=[new(1,Instrument.Lead,-26,-10,1),new(2,Instrument.Electric,-19,-10,5)];
    [Fact]
    public async Task RequiresConsecutiveEvidenceCapsAndRestores()
    {
        var w=new MockStrip();using var desk=new BandDesk(null,"",w);
        await Assert.ThrowsAsync<IOException>(()=>desk.ArmLive(rows,1,false,default));
        await desk.ArmLive(rows,1,true,default);
        await desk.StepLive(rows,_=>{},default);
        Assert.False(desk.Pending);
        await desk.StepLive([rows[0],rows[1] with{Excess=0}],_=>{},default);
        await desk.StepLive(rows,_=>{},default);
        Assert.False(desk.Pending);
        for(int i=0;i<6;i++)await desk.StepLive(rows,_=>{},default);
        Assert.Equal(3,desk.Recorded.Length);
        Assert.Equal(-11.5,BandLevels.Db(w.Values["/ch/02/mix/fader"]),3);
        Assert.Equal(-18,BandLevels.Db(w.Values["/ch/02/mix/07/level"]),3);
        Assert.Single(desk.Recorded,x=>x.Contains("3200 Hz"));
        await desk.Undo(true,_=>{},default);
        Assert.False(desk.Pending);
        Assert.Equal(.5f,w.Values["/ch/02/mix/fader"]);
        Assert.Equal(BandLevels.Raw(-15),w.Values["/ch/02/mix/07/level"]);
    }
    [Fact]
    public async Task ProtectsExternalFader()
    {
        var w=new MockStrip();using var desk=new BandDesk(null,"",w);
        await desk.ArmLive(rows,0,true,default);
        await desk.StepLive(rows,_=>{},default);
        w.Values["/ch/02/mix/fader"]=.42f;
        await Assert.ThrowsAsync<IOException>(()=>desk.StepLive(rows,_=>{},default));
        Assert.False(desk.Pending);
    }
}
