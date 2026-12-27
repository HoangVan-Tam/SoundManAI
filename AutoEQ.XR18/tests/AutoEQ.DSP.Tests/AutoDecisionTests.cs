using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.DSP.Tests;

public class AutoDecisionTests
{
    [Fact]
    public void NeedsNineFreshEstimatesForEveryStep()
    {
        var engine=new AutoDecision(AdvisorTarget.Flat);
        for(int i=0;i<18;i++)
        {
            var next=engine.Observe(EqAdvisor.Example(i%3,0));
            if(i%9!=8) Assert.Null(next);
            else
            {
                Assert.Equal(250,next!.Hz,2);
                Assert.Equal(-.5,next.Gain);
                Assert.Equal(0,engine.Count);
            }
        }
    }

    [Fact]
    public void RejectsUnstableWeakAndNotchedData()
    {
        var engine=new AutoDecision(AdvisorTarget.Flat);
        for(int i=0;i<9;i++)
        {
            var samples=EqAdvisor.Example(i,0);
            if(i<3) samples=samples.Select(p=>p with{Db=-5}).ToArray();
            Assert.Null(engine.Observe(samples));
        }
        for(int i=0;i<9;i++) Assert.Null(engine.Observe(EqAdvisor.Example(i,1)));
        for(int i=0;i<9;i++) Assert.Null(engine.Observe(EqAdvisor.Example(i,0).Select(p=>p with{Coherence=.88}).ToArray()));
    }

    [Fact]
    public void ReferenceRejectsGlobalGainAndResetForgetsOldVotes()
    {
        var mark=EqAdvisor.Example(0,0);
        var engine=new AutoDecision(AdvisorTarget.Reference,mark);
        for(int i=0;i<9;i++) Assert.Null(engine.Observe(mark.Select(p=>p with{Db=p.Db-7}).ToArray()));
        engine=new(AdvisorTarget.Flat);
        for(int i=0;i<8;i++) engine.Observe(mark);
        engine.Reset("Mất âm");
        Assert.Null(engine.Observe(mark));
        Assert.Equal(1,engine.Count);
    }
}
