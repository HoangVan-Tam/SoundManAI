using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.Audio.Tests;

public class MixScoreTests
{
    static RoomRow Row(int n,int points)=>new(new(n,Instrument.Keys,-24,-15,1),new(Instrument.Keys,.9),
        points,new(-45,-24,-15));
    readonly RoomFrame frame=new(-24,-26,300,[Row(1,10),Row(2,10)],-13,-14);

    [Fact]
    public void NewMeasurementsChangeScore()
    {
        var before=MixScore.Measure(frame with{MainPeak=-5},[-36,-24])!;
        var after=MixScore.Measure(frame,[-28,-27])!;
        Assert.True(after.Points>before.Points);
        Assert.Equal(100,after.Confidence);
        Assert.Contains("Δ +",MixScore.Compare(before,after));
    }

    [Fact]
    public void ConfidenceReflectsUsableBinsAndSources()
    {
        var sample=frame with{Valid=150,Rows=[Row(1,0),Row(2,10)]};
        Assert.Equal(25,MixScore.Measure(sample,[-25,-26])?.Confidence);
        Assert.Null(MixScore.Measure(sample with{Valid=0},[-25,-26]));
        Assert.Null(MixScore.Measure(sample,[double.NaN,-26]));
        Assert.Null(MixScore.Measure(sample,[]));
    }
}
