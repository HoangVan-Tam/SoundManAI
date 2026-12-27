using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.Audio.Tests;

public class FxTests
{
    [Fact]
    public void SilenceAndReferencePulses()
    {
        RoomRoute route=new(16,17,0,[1]);
        float[] samples=new float[192000*18];
        Assert.Equal(new FxAcoustics(0,null),FxAnalysis.Analyze(samples,route));
        for(int i=0;i<192000;i++)
        {
            int t=i/480%50;
            samples[i*18+16]=t<10?.1f:0;
            samples[i*18+15]=t<35?.07f:0;
        }
        Assert.Equal(new FxAcoustics(120,.25),FxAnalysis.Analyze(samples,route));
        samples[15]=float.NaN;
        Assert.Throws<IOException>(()=>FxAnalysis.Analyze(samples,route));
    }

    [Fact]
    public void VoteIsIndependentOfAssignedRole()
    {
        RoomRow row=new(new(1,Instrument.Lead,-30,-15,0),new(Instrument.Speech,.8),20,new(-50,-25,-13));
        Assert.Equal(VocalActivity.Speech,FxAnalysis.Classify(row));
        Assert.Equal(VocalActivity.Unknown,FxAnalysis.Classify(row with{Vote=new(Instrument.Lead,.15)}));
        Assert.Equal(VocalActivity.Singing,FxAnalysis.Classify(row with{Vote=new(Instrument.Lead,.8)}));
    }

    [Fact]
    public void TimingAndRoomAdaptation()
    {
        foreach(var style in Enum.GetValues<Genre>())
        {
            FxRecipe Pick(Instrument role,double tail)=>FxRecipe.Choose(style,role,VoiceSpace.Natural,new(120,tail));
            var lead=Pick(Instrument.Lead,.1);
            Assert.True(Pick(Instrument.Backing,.1).Target<lead.Target);
            Assert.True(Pick(Instrument.Lead,.6).Seconds<lead.Seconds);
            Assert.Null(Pick(Instrument.Speech,.1).DelayMs);
            Assert.NotNull(lead.DelayMs);
        }
    }
}
