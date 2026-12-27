using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.Audio.Tests;

public class VoiceTests
{
    [Theory]
    [InlineData(120)]
    [InlineData(185)]
    [InlineData(330)]
    public void RegisterFromHarmonicSignal(int hz)
    {
        var x=new float[RoomFusion.Frames];
        for(int j=0;j<x.Length;j++)
        {
            var phase=Math.Tau*j*hz/48000;
            x[j]=(float)(.09*Math.Sin(phase)+.02*Math.Sin(2*phase));
        }
        var v=VoiceAnalyzer.Measure(x);
        Assert.InRange(v.Pitch,hz*.965,hz*1.035);
        Assert.Equal(0,v.Sizzle);
    }
    [Fact]
    public void SeparateHissAndPopEvents()
    {
        float[] x=new float[RoomFusion.Frames];
        for(int j=0;j<x.Length;j++)
        {
            double t=Math.Tau*j/48000;
            x[j]=(float)(.014*Math.Sin(t*210)+(j%24000<3000?.085*Math.Sin(t*7100):0)
                +(j%24000 is >12000 and <14400?.12*Math.Sin(t*85):0));
        }
        var v=VoiceAnalyzer.Measure(x);
        Assert.InRange(v.Sizzle,6,10);Assert.InRange(v.Pops,6,10);
    }
    [Fact]
    public void SilenceInvalidAndCancelled()
    {
        var x=new float[RoomFusion.Frames];
        Assert.Equal(0,VoiceAnalyzer.Measure(x).Pitch);
        Assert.Throws<OperationCanceledException>(()=>VoiceAnalyzer.Measure(x,new CancellationToken(true)));
        x[0]=float.NaN;
        Assert.Throws<IOException>(()=>VoiceAnalyzer.Measure(x));
    }
}
