using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.Audio.Tests;

public class StageAnalysisTests
{
    static RoomRow Voice(int n,Instrument role,double db)=>new(new(n,role,db,db+10,0),new(role,.95),40,new(-55,db,10));

    [Fact]
    public void RolesUseActivityAndRelativeLevel()
    {
        var lead=Voice(1,Instrument.Lead,-22);
        var harmony=Voice(2,Instrument.Backing,-30);
        var partner=Voice(3,Instrument.Backing,-23);
        var mc=Voice(4,Instrument.Speech,-24);
        Assert.Equal("Hát chính",FxAnalysis.Part(lead,[lead,harmony]));
        Assert.Equal("Hát bè",FxAnalysis.Part(harmony,[lead,harmony]));
        Assert.Equal("Song ca",FxAnalysis.Part(partner,[lead,partner,mc]));
        Assert.Equal("MC",FxAnalysis.Part(mc,[lead,partner,mc]));
        Assert.Equal("Ngắt câu",FxAnalysis.Part(lead with{EndsQuiet=true},[lead]));
    }

    [Fact]
    public void EarlyWarningPrecedesExistingAlarmAndRejectsHarmonics()
    {
        var detector=new FeedbackDetector();
        var signal=new FeedbackDemo(false);
        int early=-1,alarm=-1;
        for(int i=0;i<80;i++)
        {
            var frame=detector.Add(signal.Next(),1);
            if(detector.EarlyWarning && early<0)early=i;
            if(frame.State==FeedbackState.Rising){alarm=i;break;}
        }
        Assert.True(early>=0 && alarm>early);
        detector.Dismiss();
        Assert.False(detector.EarlyWarning);
        var music=new FeedbackDemo(true);
        for(int i=0;i<60;i++){detector.Add(music.Next(),1);Assert.False(detector.EarlyWarning);}
    }

    [Theory]
    [InlineData(50,SignalFault.Hum50)]
    [InlineData(60,SignalFault.Hum60)]
    [InlineData(900,SignalFault.Clear)]
    public void DetectsMainsTone(int hz,SignalFault expected)
    {
        var samples=Enumerable.Range(0,4800).Select(i=>(float)(.1*Math.Sin(2*Math.PI*i*hz/48000))).ToArray();
        Assert.Equal(expected,SignalInspection.Inspect(samples,true));
        Assert.Null(MicOffset.Find(samples,samples));
    }

    [Fact]
    public void SilentInputNeedsHistoryAndClippingIsDistinct()
    {
        var samples=new float[4800];
        Assert.Equal(SignalFault.Clear,SignalInspection.Inspect(samples,false));
        Assert.Equal(SignalFault.Lost,SignalInspection.Inspect(samples,true));
        Array.Fill(samples,1f);
        Assert.Equal(SignalFault.Clipping,SignalInspection.Inspect(samples,true));
        for(int i=0;i<samples.Length;i++)samples[i]=i%2==0?.01f:-.01f;
        Assert.Equal(SignalFault.Noise,SignalInspection.Inspect(samples,true));
    }
}
