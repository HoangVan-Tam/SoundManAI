using System.Numerics;
using AutoEQ.Domain;
using AutoEQ.DSP;
using Xunit;

namespace AutoEQ.DSP.Tests;

public class AlignmentTests
{
    private static Response Trace(Func<double,Complex> transfer,Func<double,bool>? valid=null)
    {
        var bins=Enumerable.Range(7,130).Select(k=>
        {
            double hz=k*48000.0/16384;
            var v=transfer(hz);
            return new ResponseBin(hz,20*Math.Log10(Math.Max(1e-10,v.Magnitude)),
                v.Phase*180/Math.PI,.99,40,valid?.Invoke(hz)??true);
        }).ToArray();
        return new(bins,44,-80);
    }

    private static Complex Speaker(double f)=>new(f/100,0);
    private static Complex Sub(double f,double delay,bool invert=false)=>
        Complex.FromPolarCoordinates(100/f,(invert?Math.PI:0)-2*Math.PI*f*delay/1000);

    [Theory]
    [InlineData(2.5,"Loa chính LR")]
    [InlineData(-3.8,"Siêu trầm")]
    [InlineData(14.5,"Loa chính LR")]
    public void RecoversWrappedPhaseAndEarlierPath(double delay,string earlier)
    {
        var report=AlignmentAnalyzer.Analyze(Trace(Speaker),Trace(f=>Sub(f,delay)),
            Trace(f=>Speaker(f)+Sub(f,delay)),100);
        Assert.True(report.Trusted);
        Assert.InRange(report.CrossingHz!.Value,98,102);
        Assert.Equal(delay,report.DelayMs,6);
        Assert.Contains($"Làm trễ {earlier}",report.Advice);
        Assert.StartsWith("Cùng pha",report.Polarity);
        Assert.InRange(report.SumError!.Value,0,1e-8);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DistinguishesReversalAndConstructiveSummation(bool reverse)
    {
        var report=AlignmentAnalyzer.Analyze(Trace(Speaker),Trace(f=>Sub(f,0,reverse)),
            Trace(f=>Speaker(f)+Sub(f,0,reverse)),100);
        Assert.True(report.Trusted);
        if (reverse)
        {
            Assert.True(report.InteractionDb < -10);
            Assert.StartsWith("Ngược pha",report.Polarity);
            Assert.Contains("đảo cực",report.Advice);
        }
        else
        {
            Assert.InRange(report.InteractionDb!.Value,5,6.03);
            Assert.Contains("Giữ nguyên",report.Advice);
        }
    }

    [Fact]
    public void MismatchedCombinedAndMissingCoverageWithholdAdvice()
    {
        var report=AlignmentAnalyzer.Analyze(Trace(Speaker),Trace(f=>Sub(f,2)),
            Trace(f=>Speaker(f)-Sub(f,2)),100);
        Assert.False(report.Trusted);
        Assert.Equal("Chưa xác định",report.Polarity);
        Assert.DoesNotContain("Làm trễ Loa chính",report.Advice);
        Assert.Throws<ArgumentException>(()=>AlignmentAnalyzer.Analyze(Trace(Speaker),
            Trace(Speaker,f=>f<82),Trace(Speaker),100));
        Assert.Throws<ArgumentException>(()=>AlignmentAnalyzer.Analyze(Trace(Speaker),Trace(Speaker),Trace(Speaker),0));
    }

    [Fact]
    public void MissingCrossingAndQuadratureAreNotPolarityProof()
    {
        var report=AlignmentAnalyzer.Analyze(Trace(Speaker),Trace(Speaker),Trace(f=>2*Speaker(f)),100);
        Assert.Null(report.CrossingHz);
        Assert.False(report.Trusted);
        Assert.Contains("Không tìm thấy",report.Advice);
        var ambiguous=AlignmentAnalyzer.Analyze(Trace(Speaker),Trace(f=>Complex.ImaginaryOne*Sub(f,1)),
            Trace(f=>Speaker(f)+Complex.ImaginaryOne*Sub(f,1)),100);
        Assert.Equal("Chưa xác định",ambiguous.Polarity);
        Assert.DoesNotContain("Làm trễ Loa chính",ambiguous.Advice);
    }

    [Fact]
    public void DelayedLowPassThroughFullMeasurementPipeline()
    {
        var source=MeasurementDsp.PinkNoise(7);
        var high=new float[source.Length];
        var low=new float[source.Length];
        var both=new float[source.Length];
        double a=Math.Exp(-2*Math.PI*100/48000);
        double state=0;
        for (int i=0;i<source.Length;i++)
        {
            state=a*state+(1-a)*source[i];
            high[i]=(float)(source[i]-state);
            if (i+96<low.Length) low[i+96]=(float)state;
            both[i]=high[i]+low[i];
        }
        Response Measure(float[] samples)=>MeasurementDsp.Analyze(new(source,samples),[]);
        var result=AlignmentAnalyzer.Analyze(Measure(high),Measure(low),Measure(both),100);
        Assert.InRange(result.CrossingHz!.Value,97,103);
        Assert.InRange(result.DelayMs,1.9,2.1);
        Assert.True(result.SumError<.001);
        Assert.Equal("Chưa xác định",result.Polarity);
    }

    [Fact]
    public void CombinedCannotBeUsedAsAnEqOutput()
    {
        Assert.Throws<ArgumentException>(()=>new EqSettings(SpeakerPath.Combined,30,100,new()).Validate());
    }
}
