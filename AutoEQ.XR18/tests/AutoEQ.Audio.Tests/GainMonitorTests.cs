using Xunit;

namespace AutoEQ.Audio.Tests;

public class GainMonitorTests
{
    [Theory]
    [InlineData(0,-16,GainState.FullScale,-15)]
    [InlineData(-3,-16,GainState.Overload,-12)]
    [InlineData(-8.5,-20,GainState.Hot,-7)]
    [InlineData(-12,-24,GainState.Good,0)]
    [InlineData(-24,-42,GainState.Good,0)]
    [InlineData(-25,-36,GainState.Low,4)]
    [InlineData(-32,-42,GainState.Low,6)]
    [InlineData(-33,-60,GainState.Quiet,0)]
    [InlineData(-120,-120,GainState.Quiet,0)]
    public void UsesHeadroomAndLimitsUpwardAdvice(double peak,double rms,GainState state,int delta)
    {
        var reading=GainReading.Evaluate(peak,rms,RoomFusion.Frames);
        Assert.Equal(state,reading.State);
        Assert.Equal(delta,reading.Delta);
        Assert.Equal(reading.Advice,new CheckLevel(1,rms,peak).Gain);
    }

    [Fact]
    public void NeverRaisesGainBeforeFourSecondsOrWithInvalidData()
    {
        var early=GainReading.Evaluate(-32,-42,RoomFusion.Frames-1);
        Assert.Equal(GainState.Waiting,early.State);
        Assert.Equal(0,early.Delta);
        Assert.Equal(GainState.Invalid,GainReading.Evaluate(double.NaN,-42,10).State);
        Assert.Equal(GainState.Invalid,GainReading.Evaluate(-34,double.PositiveInfinity,20).State);
    }

    [Fact]
    public void HoldsSinglePeakAcrossSilenceUntilResetEvenForQuietChannels()
    {
        var meter=new GainMonitor();
        var results=new GainReading[16];
        meter.Add([0,1],2);
        meter.Add(new float[RoomFusion.Frames*2],2);
        meter.ObserveMain(-1);
        meter.ObserveMain(-30);
        Assert.Equal(-1,meter.Snapshot(results));
        Assert.Equal(GainState.Quiet,results[0].State);
        Assert.Equal(GainState.FullScale,results[1].State);
        Assert.True(results[1].Warning);
        meter.Reset();
        Assert.Equal(-120,meter.Snapshot(results));
        Assert.All(results,r=>Assert.Equal(GainState.Waiting,r.State));
    }

    [Fact]
    public void UsbSourcesExcludeMainRtaAndMonitorAndPreservePhysicalNumbers()
    {
        var meter=new GainMonitor();
        var data=Enumerable.Repeat(1f,36).ToArray();
        data[15]=.1f;
        data[33]=0;
        meter.Add(data,18,[16]);
        var results=new GainReading[16];
        meter.Snapshot(results);
        Assert.All(results.Take(15),r=>Assert.Equal(-120,r.Peak));
        Assert.Equal(-20,results[15].Peak,4);
        Assert.Equal(-23.0103,results[15].Rms,4);
        Assert.Throws<ArgumentOutOfRangeException>(()=>meter.Add(data,18,[17]));
    }

    [Fact]
    public void AggregatesMeasuredFramesByEnergyAndRemembersHighestPeak()
    {
        var meter=new GainMonitor();
        meter.Observe(new(2,-20,-8));
        meter.Observe(new(2,-40,-31));
        var results=new GainReading[16];
        meter.Snapshot(results);
        Assert.Equal(-8,results[1].Peak,5);
        Assert.Equal(-22.9671,results[1].Rms,4);
        Assert.True(results[1].Warning);
    }
}
