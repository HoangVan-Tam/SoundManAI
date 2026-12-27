using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.DSP.Tests;

public class AdvisorTests
{
    private static AdvisorSample[][] Example(int kind=0)=>Enumerable.Range(0,3)
        .Select(i=>EqAdvisor.Example(i,kind)).ToArray();

    [Fact]
    public void StablePeaksAreExplainedAndPredictionsMatchCascade()
    {
        var samples=Example();
        var advice=EqAdvisor.Analyze(samples,AdvisorTarget.Flat);
        var filters=advice.Bands.Where(b=>b.Filter!=null).Select(b=>b.Filter!).ToArray();
        Assert.Contains(filters,f=>Math.Abs(f.Hz-250)<1);
        Assert.Contains(filters,f=>Math.Abs(f.Hz-2828)<2);
        Assert.InRange(filters.Length,1,3);
        Assert.True(advice.After<advice.Before);
        Assert.True(filters.Sum(f=>-f.Gain)<=3);
        Assert.All(filters,f=>Assert.InRange(f.Gain,-2,-.5));
        Assert.All(advice.Bands,b=>{
            Assert.NotEmpty(b.Reason);
            Assert.NotEmpty(EqAdvisor.ListeningHint(b.Hz));
            if(b.Error!=null)
                Assert.Equal(b.Predicted,b.Error.Value+filters.Sum(f=>PeakingBiquad.Create(f).Db(b.Hz)),7);
        });
        Assert.Equal(advice.Bands,EqAdvisor.Analyze(samples,AdvisorTarget.Flat).Bands);
    }

    [Fact]
    public void ProtectsDeepNotchAndNeverBoosts()
    {
        var advice=EqAdvisor.Analyze(Example(1),AdvisorTarget.Flat);
        var low=advice.Bands.MinBy(b=>b.Error??100)!;
        Assert.Contains("triệt tiêu",low.Reason);
        Assert.All(advice.Bands,b=>Assert.Null(b.Filter));
    }

    [Fact]
    public void GainOnlyChangesRelativeToMarkNeedNoFilters()
    {
        var samples=Example();
        var shifted=samples.Select((s,i)=>s.Select(b=>b with {Db=b.Db+5*i}).ToArray()).ToArray();
        var report=EqAdvisor.Analyze(shifted,AdvisorTarget.Reference,samples[0]);
        Assert.All(report.Bands,b=>Assert.Null(b.Filter));
        Assert.True(report.Before<.3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void MissingUnreliableOrInvalidDataDoesNotSuggestCuts(int type)
    {
        var samples=Example();
        samples[1]=samples[1].Select(b=>type switch {
            0=>b with {Coherence=.84},1=>b with {Db=double.NaN},_=>b with {Hz=250}
        }).ToArray();
        var report=EqAdvisor.Analyze(samples,AdvisorTarget.Flat);
        Assert.Equal(0,report.Coverage);
        Assert.All(report.Bands,b=>Assert.Null(b.Filter));
    }

    [Fact]
    public void NarrowCoverageAndMissingMarkBlockSuggestions()
    {
        var data=Example();
        Assert.Equal(0,EqAdvisor.Analyze(data,AdvisorTarget.Reference).Coverage);
        var sparse=data.Select(s=>s.Where(b=>b.Hz<800).ToArray()).ToArray();
        Assert.All(EqAdvisor.Analyze(sparse,AdvisorTarget.Flat).Bands,b=>Assert.Null(b.Filter));
    }

    [Fact]
    public void TransientPeaksAreRejected()
    {
        var samples=Example();
        samples[2]=samples[2].Select(b=>b with {Db=-8}).ToArray();
        var report=EqAdvisor.Analyze(samples,AdvisorTarget.Flat);
        Assert.All(report.Bands,b=>Assert.Null(b.Filter));
        Assert.Contains(report.Bands,b=>b.Reason.Contains("thay đổi"));
    }

    [Fact]
    public void GentleCurveMatchesTilt()
    {
        var data=Example().Select(s=>s.Select(b=>b with {Db=-.5*Math.Log2(b.Hz/1000)}).ToArray()).ToArray();
        var report=EqAdvisor.Analyze(data,AdvisorTarget.Gentle);
        Assert.True(report.Before<.1);
        Assert.All(report.Bands,b=>Assert.Null(b.Filter));
    }
}
