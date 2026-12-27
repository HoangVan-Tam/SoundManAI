using AutoEQ.Application;
using Xunit;
namespace AutoEQ.Audio.Tests;

public class FeedbackTests
{
    private static MeterReading Frame(double db,double hz=1000,double contrast=22)
    {
        var levels=Enumerable.Repeat(db-contrast,2049).ToArray();
        levels[(int)Math.Round(hz*4096/48000)]=db;
        return new MeterReading([0,db],db-3,0,0,0,new Spectrum(48000d/4096,levels,[new(hz,db)])){Frames=2400};
    }

    [Fact]
    public void RampTriggersOnceAndDismissRemovesCandidate()
    {
        var detector=new FeedbackDetector();
        for(int i=0;i<9;i++) detector.Add(Frame(-43+i),2);
        Assert.Null(detector.Candidate);
        for(int i=9;i<20;i++) detector.Add(Frame(-43+i),2);
        Assert.Equal(1,detector.Events);
        Assert.Equal(1000,detector.Candidate!.Hz);
        detector.Dismiss();
        Assert.Null(detector.Candidate);
        for(int i=0;i<35;i++) detector.Add(Frame(-24),2);
        Assert.Equal(FeedbackState.Sustained,detector.Current.State);
        Assert.Null(detector.Candidate);
    }

    [Fact]
    public void RejectSlowGainChangesAndBroadOrDriftingPeaks()
    {
        var detector=new FeedbackDetector();
        for(int i=0;i<150;i++) detector.Add(Frame(-48+i*.15),2);
        for(int i=0;i<30;i++) detector.Add(Frame(-45+i,contrast:8),2);
        for(int i=0;i<30;i++) detector.Add(Frame(-45+i,500+i*15),2);
        Assert.Null(detector.Candidate);
        Assert.Equal(0,detector.Events);
    }

    [Fact]
    public void ErrorsAndClippingInterruptTracking()
    {
        var detector=new FeedbackDetector();
        for(int i=0;i<8;i++) detector.Add(Frame(-38+i),2);
        Assert.Equal(FeedbackState.Overload,detector.Add(Frame(0),2).State);
        Assert.Equal(FeedbackState.Quiet,detector.Add(Frame(-90),2).State);
        Assert.Equal(FeedbackState.Invalid,detector.Add(Frame(-10) with {Dropped=1},2).State);
        Assert.Null(detector.Candidate);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DemoUsesRealFftAndSeparatesHarmonics(bool harmonic)
    {
        var detector=new FeedbackDetector();
        var demo=new FeedbackDemo(harmonic);
        for(int i=0;i<80;i++) detector.Add(demo.Next(),1);
        if(harmonic)
        {
            Assert.Equal(FeedbackState.Harmonic,detector.Current.State);
            Assert.Null(detector.Candidate);
        }
        else
        {
            Assert.InRange(detector.Candidate!.Hz,999,1001);
            Assert.Equal(1,detector.Events);
        }
    }

    [Theory]
    [InlineData(false,1000)]
    [InlineData(false,2500)]
    [InlineData(true,1000)]
    public void AntiRequiresRepeatedRisingWithoutHarmonics(bool music,double hz)
    {
        var demo=new FeedbackDemo(music,hz);
        var guard=new AntiFeedback();
        double? cut=null;
        for(int i=0;i<85;i++)
        {
            var frame=demo.Next();
            cut??=guard.Observe(frame,1);
            Assert.Null(guard.Observe(frame,1));
        }
        if(music) Assert.Null(cut);
        else Assert.InRange(cut??0,hz-5,hz+5);
    }

    [Fact]
    public void AntiStopsOnBadInputAndIgnoresSteadyNotes()
    {
        var guard=new AntiFeedback();
        for(int i=0;i<100;i++) Assert.Null(guard.Observe(Frame(-24),2));
        Assert.Throws<IOException>(()=>guard.Observe(Frame(-3),2));
        Assert.Throws<IOException>(()=>guard.Observe(Frame(-15) with {Dropped=1},2));
        Assert.Throws<IOException>(()=>guard.Observe(Frame(-15) with {Invalid=1},2));
    }
}
