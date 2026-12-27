using AutoEQ.Application;
using Xunit;

namespace AutoEQ.Audio.Tests;

public class LiveTests
{
    private static MeterReading Frame(double db=-30, double hz=1000, double prominence=22)
    {
        double[] bins=Enumerable.Repeat(db-prominence,2401).ToArray();
        bins[(int)(hz/10)]=db;
        return new MeterReading([db],db-3,0,0,0,new Spectrum(10,bins,[new(hz,db)])) { Frames=2400 };
    }

    [Fact]
    public void RequiresPersistenceAndResetsOnSilence()
    {
        var live=new LiveMonitor();
        for(int i=0;i<29;i++) live.Add(Frame(),1);
        Assert.Null(live.ToneHz);
        for(int i=0;i<45;i++) live.Add(Frame(),1);
        Assert.Equal(1000,live.ToneHz);
        Assert.Single(live.History);
        for(int i=0;i<40;i++) live.Add(Frame(-100),1);
        Assert.Null(live.ToneHz);
        Assert.Contains("rất nhỏ",live.Warning);
    }

    [Fact]
    public void MovingWeakAndBroadPeaksAreNotFeedbackWarnings()
    {
        var live=new LiveMonitor();
        for(int i=0;i<60;i++) live.Add(Frame(hz:500+i*40),1);
        for(int i=0;i<60;i++) live.Add(Frame(prominence:5),1);
        for(int i=0;i<60;i++) live.Add(Frame(-60),1);
        Assert.Empty(live.History);
    }

    [Fact]
    public void ReferenceIgnoresGlobalLevelButTracksSpectralChange()
    {
        var live=new LiveMonitor();
        live.StartReference();
        for(int i=0;i<100;i++) live.Add(Frame(-110),1);
        Assert.Equal(0,live.ReferenceSeconds);
        for(int i=0;i<199;i++) live.Add(Frame(),1);
        Assert.False(live.HasReference);
        live.Add(Frame(),1);
        Assert.True(live.HasReference);
        for(int i=0;i<100;i++) live.Add(Frame(-20),1);
        for(int i=0;i<6;i++) Assert.InRange(live.Difference(i)!.Value,-.001,.001);
        for(int i=0;i<100;i++) live.Add(Frame(hz:150),1);
        Assert.True(live.Difference(1)>3);
        live.ClearReference();
        Assert.Null(live.Difference(1));
    }

    [Fact]
    public void CounterDoesNotLatchAndBadFramesInterruptLearning()
    {
        var live=new LiveMonitor();
        live.StartReference();
        live.Add(Frame(),1);
        live.Add(Frame() with {Clips=2},1);
        Assert.Contains("toàn thang",live.Warning);
        Assert.Equal(0,live.ReferenceSeconds);
        live.Add(Frame() with {Clips=2},1);
        Assert.Equal("",live.Warning);
        live.Add(Frame() with {Dropped=1},1);
        Assert.Contains("lỗi",live.Warning);
        Assert.Equal(0,live.ReferenceSeconds);
    }

    [Fact]
    public void PeakWarningsUseSelectedChannelAndHistoryIsBounded()
    {
        var live=new LiveMonitor();
        for(int i=0;i<10;i++)
        {
            for(int j=0;j<6;j++) live.Add(Frame() with {Peaks=[0,-2]},2);
            Assert.Contains("dự phòng",live.Warning);
            live.Add(Frame() with {Peaks=[0,-22]},2);
        }
        Assert.Equal(-2,live.Highest);
        Assert.Equal(6,live.History.Count());
    }

    [Fact]
    public void DemoExercisesRealFftAndShowsBothWarnings()
    {
        var demo=new LiveDemo();
        var live=new LiveMonitor();
        live.StartReference();
        for(int i=0;i<450;i++) live.Add(demo.Next(),1);
        Assert.True(live.HasReference);
        Assert.Contains(live.History,line=>line.Contains("1000 Hz"));
        Assert.Contains(live.History,line=>line.Contains("toàn thang"));
        Assert.Equal(22.5,live.Seconds);
    }
}
