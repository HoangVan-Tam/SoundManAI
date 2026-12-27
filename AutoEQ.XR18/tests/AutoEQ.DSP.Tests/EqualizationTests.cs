using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.DSP.Tests;

public class EqualizationTests
{
    private static readonly EqSettings Main = new(SpeakerPath.MainLR,100,12000,new());
    private static Response Trace(Func<double,double> db) => new(
        Enumerable.Range(7,6819).Select(i =>
        {
            double hz = i*48000.0/16384;
            return new ResponseBin(hz,db(hz),0,.96,22,true);
        }).ToArray(),44,-80);

    [Theory]
    [InlineData(30,-6,.5)]
    [InlineData(1000,2,8)]
    [InlineData(19000,-4,2)]
    public void BellMatchesCenterAndUnityEndpoints(double hz,double gain,double q)
    {
        var b = PeakingBiquad.Create(new(hz,gain,q));
        Assert.Equal(gain,b.Db(hz),7);
        Assert.Equal(0,b.Db(0),6);
        Assert.Equal(0,b.Db(24000),6);
        Assert.True(Math.Abs(b.A2)<1 && 1+b.A1+b.A2>0 && 1-b.A1+b.A2>0);
    }

    [Fact]
    public void FlatOrTargetShapedTraceNeedsNoFilters()
    {
        var curve = new TargetCurve(-.65,3,160);
        foreach (var target in new[] {new TargetCurve(),curve})
        {
            var p = PeqOptimizer.Fit(Trace(hz=>target.At(hz)-24),Main with {Curve=target});
            Assert.Empty(p.Filters);
            Assert.InRange(p.AfterRms,0,.01);
        }
    }

    [Fact]
    public void RepeatedFitsMatchAndPredictionsUseEntireCascade()
    {
        var trace = Trace(hz=>-18+Peak(hz,500,8)+Peak(hz,710,7)+Peak(hz,3100,5));
        var p = PeqOptimizer.Fit(trace,Main);
        var again = PeqOptimizer.Fit(trace,Main);
        Assert.Equal(p.Filters,again.Filters);
        Assert.InRange(p.Filters.Length,1,4);
        Assert.True(p.AfterRms<p.BeforeRms*.75);
        Assert.Contains(p.Features,f=>f.Kind==FeatureKind.Peak);
        var eq = p.Filters.Select(PeakingBiquad.Create).ToArray();
        foreach (var point in p.Points)
            Assert.Equal(point.Before+eq.Sum(b=>b.Db(point.Hz)),point.Predicted,8);
        for (int i=1;i<24000;i++) Assert.InRange(eq.Sum(b=>b.Db(i)),-6.000001,.000001);
    }

    private static double Peak(double hz,double center,double db) =>
        db*Math.Exp(-Math.Pow(Math.Log2(hz/center)/.18,2));

    [Fact]
    public void SingleRawNullSurvivesSmoothingAndDisablesBoost()
    {
        var trace = Trace(hz=>Math.Abs(hz-6000)<1 ? -25 : Peak(hz,500,-4)+Peak(hz,2000,5));
        var p = PeqOptimizer.Fit(trace,Main with {MaxBoost=2});
        Assert.Contains(p.Features,f=>f.Kind==FeatureKind.ProtectedNull && f.Hz==6000);
        Assert.Contains(p.Points,b=>b.Protected);
        Assert.All(p.Filters,f=>Assert.True(f.Gain<0));
        Assert.All(p.Points,b=>Assert.True(b.Predicted<=b.Before+.000001));
    }

    [Fact]
    public void OptInBoostRequiresReliableMeasurement()
    {
        var trace = Trace(hz=>Peak(hz,900,-4)+Peak(hz,4200,-4));
        var settings = Main with {MaxBoost=2};
        var p = PeqOptimizer.Fit(trace,settings);
        Assert.Contains(p.Features,f=>f.Kind==FeatureKind.Dip);
        Assert.InRange(p.Filters.Sum(f=>Math.Max(0,f.Gain)),.25,2);
        Assert.True(p.AfterRms<p.BeforeRms);
        trace.Bins[150] = trace.Bins[150] with {Coherence=.2};
        Assert.DoesNotContain(PeqOptimizer.Fit(trace,settings).Filters,f=>f.Gain>0);
    }

    [Fact]
    public void SubUsesOwnRangeAndTighterConstraints()
    {
        var trace = Trace(hz=>Peak(hz,55,9)+Peak(hz,500,15));
        var p = PeqOptimizer.Fit(trace,new(SpeakerPath.SubBus1,30,100,new(),1,3,0,2,4));
        var f = Assert.Single(p.Filters);
        Assert.InRange(f.Hz,45,65);
        Assert.InRange(f.Q,2,4);
        Assert.InRange(f.Gain,-3,-.25);
        Assert.True(p.AfterRms<p.BeforeRms);
    }

    [Fact]
    public void InvalidSettingsMissingCoverageAndCancellationFailClosed()
    {
        var trace = Trace(hz=>0);
        foreach (var bad in new[] {Main with {MaxCut=7},Main with {MaxBoost=3},Main with {MinQ=.1},
            Main with {MaxQ=9},Main with {Bands=5},Main with {LowHz=double.NaN}})
            Assert.Throws<ArgumentException>(()=>PeqOptimizer.Fit(trace,bad));
        Assert.Throws<OperationCanceledException>(()=>PeqOptimizer.Fit(trace,Main,new(true)));
        Assert.Throws<ArgumentException>(()=>PeqOptimizer.Fit(trace with {Bins=[]},Main));
        Assert.Throws<ArgumentException>(()=>PeqOptimizer.Fit(trace with
            {Bins=trace.Bins.Where(b=>b.Hz<500 || b.Hz>900).ToArray()},Main));
    }
}
