using Xunit;
namespace AutoEQ.Audio.Tests;
public class MultiWatchTests
{
    [Fact]
    public void TwoTonesPerPortAndContinuousRecovery()
    {
        var w=new RoomWatch([1],[18],17,16);
        List<RoomAlarm> events=[];
        var demo=new ShieldDemo([1,18,17,16]);
        void Run(int n,bool tone=false)
        {
            for(int i=0;i<n;i++)w.Feed(demo.Next(tone),events.Add);
        }
        Run(70,true);
        foreach(int port in new[]{1,18})
        {
            var cuts=events.SelectMany(e=>new[]{e.Hits,e.More??[]}).Where(h=>h.ContainsKey(port)).Select(h=>h[port]).ToArray();
            Assert.Equal(2,cuts.Length);
            Assert.True(Math.Abs(cuts[0]-cuts[1])>500);
        }
        Run(120);
        w.Feed(new float[2400*18],events.Add);
        Run(199);
        Assert.DoesNotContain(events,e=>e.Resume);
        Run(8);
        Assert.Single(events,e=>e.Resume);
        demo=new([1,18,17,16]);events.Clear();Run(42,true);
        Assert.Contains(events,e=>e.Hits.Count>0);
    }
    [Fact]
    public void EqualMicrophonesAndSustainedTonesStayPaused()
    {
        var w=new RoomWatch([1,2],[],17,16);
        var demo=new ShieldDemo([1,2,17,16]);
        List<RoomAlarm> events=[];
        for(int i=0;i<260;i++)
        {
            var data=demo.Next(true);
            for(int j=0;j<data.Length;j+=18)data[j+1]=data[j];
            w.Feed(data,events.Add);
        }
        Assert.NotEmpty(events);
        Assert.All(events,e=>{Assert.Empty(e.Hits);Assert.False(e.Resume);});
    }

    [Fact]
    public void WitnessesCannotWriteEq()
    {
        var w=new RoomWatch([1],[],17,16);
        var demo=new ShieldDemo([16,17,1]);
        List<RoomAlarm> events=[];
        for(int i=0;i<42;i++)w.Feed(demo.Next(true),events.Add);
        Assert.NotEmpty(events);
        Assert.All(events,e=>Assert.Empty(e.Hits));
    }
}
