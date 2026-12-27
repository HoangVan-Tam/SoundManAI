using Xunit;
using AutoEQ.Application;
namespace AutoEQ.Audio.Tests;

public class FeedbackArrayTests
{
    [Theory]
    [InlineData(1000,0,0)]
    [InlineData(1000,5,0)]
    [InlineData(1000,8,1)]
    [InlineData(2500,0,2)]
    public void ComparesSameBinsAndSuppressesBleed(int other,double attenuation,int expected)
    {
        var detector=new FeedbackArray(2);
        var left=new FeedbackDemo(false);
        var right=new FeedbackDemo(false,other);
        var hits=new List<int>();
        for(int n=0;n<55;n++)
        {
            var a=left.Next();
            var b=right.Next();
            if(b.Spectrum is {} s)
                b=b with {Spectrum=s with{Db=s.Db.Select(d=>d-attenuation).ToArray(),
                    Peaks=s.Peaks.Select(p=>p with {Db=p.Db-attenuation}).ToArray()}};
            var evidence=detector.Observe([a,b]);
            for(int i=0;i<2;i++)if(evidence[i].Trigger)hits.Add(i);
        }
        Assert.Equal(expected,hits.Count);
        if(expected==1)Assert.Equal(0,hits[0]);
    }

    [Fact]
    public void RejectsBadPeerAndUnsynchronisedFrames()
    {
        var detector=new FeedbackArray(2);
        var f=new FeedbackDemo(false).Next();
        Assert.Throws<IOException>(()=>detector.Observe([f,f with{Dropped=1}]));
        Assert.Throws<IOException>(()=>detector.Observe([f,f with{Frames=12}]));
        Assert.Throws<IOException>(()=>detector.Observe([f,f with{Peaks=[-2]}]));
    }

    [Fact]
    public void SixteenEqualSourcesNeverSelectAWinner()
    {
        var detector=new FeedbackArray(16);
        var demo=new FeedbackDemo(false);
        for(int n=0;n<55;n++)
            Assert.All(detector.Observe(Enumerable.Repeat(demo.Next(),16).ToArray()),e=>Assert.False(e.Trigger));
    }
}
