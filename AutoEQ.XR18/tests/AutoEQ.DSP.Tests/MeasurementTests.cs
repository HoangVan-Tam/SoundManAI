using System.Numerics;
using AutoEQ.Domain;
using MathNet.Numerics.IntegralTransforms;
using Xunit;
using static AutoEQ.DSP.MeasurementDsp;

namespace AutoEQ.DSP.Tests;

public class MeasurementTests
{
    private static readonly Lazy<float[]> Signal = new(() => PinkNoise(1816));

    [Fact]
    public void PinkNoiseHasBoundedPeakSilentEndsAndEqualOctaveEnergy()
    {
        var s = Signal.Value;
        Assert.Equal(11*Rate,s.Length);
        Assert.True(s.Take(Rate).All(v=>v==0));
        Assert.Equal(0,s[^1]);
        Assert.InRange(s.Max(v=>Math.Abs(v)),.005,.008);
        var block = s.Skip(Rate*2).Take(262144).Select(v=>new Complex(v,0)).ToArray();
        Fourier.Forward(block,FourierOptions.NoScaling);
        double Energy(int hz) => block.Skip(hz*block.Length/Rate).Take(hz*block.Length/Rate)
            .Sum(v=>v.Magnitude*v.Magnitude);
        Assert.InRange(Energy(200)/Energy(3200),.85,1.15);
        Assert.Throws<ArgumentOutOfRangeException>(()=>PinkNoise(1,-10));
    }

    [Fact]
    public void VerifyDelayedReferenceAndRejectSlips()
    {
        var s = Signal.Value;
        var tap = new float[s.Length];
        Array.Copy(s,0,tap,1536,s.Length-1536);
        VerifyReference(s,tap);
        Array.Copy(s,7*Rate,tap,7*Rate+1537,2*Rate);
        Assert.Throws<IOException>(()=>VerifyReference(s,tap));
        Assert.Throws<IOException>(()=>VerifyReference(s,new float[s.Length]));
    }

    [Fact]
    public void KnownGainDelayAndCorrection()
    {
        var s = Signal.Value;
        var mic = new float[s.Length];
        for (int i=12;i<s.Length;i++) mic[i] = s[i-12]*.5f;
        var trace = Analyze(new(s,mic),Parse(["20 2","20000 2"],false));
        var bin = trace.Bins.MinBy(b=>Math.Abs(b.Hz-1000))!;
        Assert.True(bin.Valid);
        Assert.InRange(bin.Db,-4.06,-3.98);
        Assert.InRange(bin.Phase,-91,-89);
        Assert.True(bin.Coherence>.999);
        Assert.Equal(44,trace.Windows);
    }

    [Fact]
    public void RejectUncorrelatedInputAndMissingReference()
    {
        var rng = new Random(4);
        var mic = Signal.Value.Select(x=>(float)(rng.NextDouble()*.02)).ToArray();
        Assert.DoesNotContain(Analyze(new(Signal.Value,mic),[]).Bins,b=>b.Valid);
        Assert.DoesNotContain(Analyze(new(new float[mic.Length],Signal.Value),[]).Bins,b=>b.Valid);
        mic[100] = -1;
        Assert.Throws<IOException>(()=>Analyze(new(Signal.Value,mic),[]));
    }

    [Fact]
    public void CalibrationSignLogFrequencyAndBounds()
    {
        var curve = Parse(["# response","100,2","10000 6"],true);
        Assert.Equal(-4,Correction(curve,1000),8);
        Assert.True(double.IsNaN(Correction(curve,80)));
        Assert.Throws<FormatException>(()=>Parse(["10 1","10 2"],false));
        Assert.Throws<FormatException>(()=>Parse(["10 1","20 NaN"],false));
    }

    [Fact]
    public void ValidateRouteAndCancellation()
    {
        new Routing(SpeakerPath.SubBus1,2,1,16).Validate();
        Assert.Throws<ArgumentException>(()=>new Routing(SpeakerPath.MainLR,0,2,16).Validate());
        Assert.Throws<ArgumentException>(()=>new Routing(SpeakerPath.MainLR,1,16,16).Validate());
        Assert.Throws<OperationCanceledException>(()=>Analyze(new(Signal.Value,Signal.Value),[],new(true)));
    }
}
