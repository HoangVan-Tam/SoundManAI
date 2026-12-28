using Xunit;
using AutoEQ.Domain;
namespace AutoEQ.XR18.Tests;
public class TwoWayTests
{
    readonly BandSource[] pair=[new(1,Instrument.Lead,-32,-15,-4),new(2,Instrument.Electric,-21,-15,5)];
    [Fact]
    public async Task LiveSectionUsesInputLevelsAndResetsOnPause()
    {
        using var desk=new BandDesk(null,"",new MockStrip());
        var soft=pair.Select(s=>s with{Level=s.Level-8,Excess=0}).ToArray();
        var loud=pair.Select(s=>s with{Excess=0}).ToArray();
        await desk.ArmLive(soft,0,true,default);
        await desk.StepLive(soft,_=>{},default);
        await desk.StepLive(loud,_=>{},default);
        Assert.Equal(0,desk.Passage.TrimDb);
        await desk.StepLive(loud,_=>{},default);
        Assert.Equal(-.5,desk.Passage.TrimDb);
        desk.PauseLive();
        Assert.Equal(0,desk.Passage.TrimDb);
    }

    [Fact]
    public async Task BothDirectionsAndUndo()
    {
        var w=new MockStrip();using var d=new BandDesk(null,"",w);
        await d.ArmLive(pair,1,true,default,true);
        async Task Step()=>await d.StepLive(pair,_=>{},default,-14,-18);
        await Step();await Step();
        Assert.Single(d.Recorded);
        for(int i=0;i<6;i++)await Step();
        Assert.Equal(4,d.Recorded.Length);
        Assert.Equal(-9.5,BandLevels.Db(w.Values["/ch/01/mix/fader"]),3);
        Assert.Equal(-21.5,BandLevels.Db(w.Values["/ch/01/mix/07/level"]),3);
        Assert.Contains(d.Recorded,s=>s.Contains("300 Hz") && s.Contains("bù dải thiếu"));
        await d.Undo(true,_=>{},default);
        Assert.Equal(.5f,w.Values["/ch/01/mix/fader"]);
        Assert.Equal(BandLevels.Raw(-22),w.Values["/ch/01/mix/07/level"]);
        Assert.False(d.Pending);
    }
    [Theory]
    [InlineData(false,-14,-18,-4)]
    [InlineData(true,-10,-18,-4)]
    [InlineData(true,-14,-8,-4)]
    [InlineData(true,-14,-18,-7)]
    [InlineData(true,-14,-18,-2)]
    public async Task NoUnsafeBoost(bool enabled,double main,double mic,double excess)
    {
        using var d=new BandDesk(null,"");
        BandSource[] one=[pair[0] with{Excess=excess}];
        await d.ArmLive(one,1,true,default,enabled);
        for(int i=0;i<4;i++)await d.StepLive(one,_=>{},default,main,mic);
        Assert.False(d.Pending);
    }
    [Fact]
    public async Task LostReserveCancelsBeforeFirstWrite()
    {
        using var d=new BandDesk(null,"");
        using var stop=new CancellationTokenSource();
        BandSource[] one=[pair[0]];
        await d.ArmLive(one,1,true,default,true);
        Task Tick()=>d.StepLive(one,_=>{},stop.Token,-14,-18,stop.Cancel);
        await Tick();await Tick();d.PauseLive();await Tick();await Tick();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(Tick);
        Assert.False(d.Pending);
    }
    [Fact]
    public async Task DisabledSendStaysClosed()
    {
        var w=new MockStrip();w.Values["/ch/01/mix/07/level"]=0;
        using var d=new BandDesk(null,"",w);
        BandSource[] one=[pair[0]];
        await d.ArmLive(one,1,true,default,true);
        for(int i=0;i<3;i++)await d.StepLive(one,_=>{},default,-14,-18);
        Assert.Equal(0f,w.Values["/ch/01/mix/07/level"]);
        Assert.Single(d.Recorded);
    }
    [Fact]
    public async Task EqOnlyDoesNotInheritSoundcheckPlan()
    {
        var w=new MockStrip();w.Values["/ch/02/mix/07/level"]=BandLevels.Raw(-32);
        using var d=new BandDesk(null,"",w);
        BandSource[] quiet=[pair[0] with{Excess=0},pair[1] with{Level=-40}];
        await d.ArmLive(quiet,1,true,default,true);
        for(int i=0;i<2;i++)await d.StepLive(quiet,_=>{},default,-14,-18);
        Assert.Single(d.Recorded);
        Assert.False(w.Values.ContainsKey("/ch/02/mix/fader"));
        Assert.Equal(BandLevels.Raw(-32),w.Values["/ch/02/mix/07/level"]);
    }
}
