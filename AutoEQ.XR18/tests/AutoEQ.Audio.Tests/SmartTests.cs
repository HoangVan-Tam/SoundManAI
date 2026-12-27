using AutoEQ.Application;
using Xunit;
namespace AutoEQ.Audio.Tests;

public class SmartTests
{
    static MeterReading Frame(double hz,double db,bool harmonic=false)
    {
        var bins=Enumerable.Repeat(-90d,2049).ToArray();
        bins[(int)Math.Round(hz/11.71875)]=db;
        SpectralPeak[] peaks=harmonic?[new(hz,db),new(2*hz,db-8)]:[new(hz,db)];
        return new([-16],-24,0,0,0,new(11.71875,bins,peaks)){Frames=2400};
    }
    [Fact]
    public void EarlyWarningDoesNotAuthorizeCut()
    {
        var seen=new RoomWatch([1],[],17,16,(_,_)=>true);
        var fresh=new RoomWatch([1],[],17,16,(_,_)=>false);
        int first=99,second=99,trigger=99;
        for(int i=0;i<25;i++)
        {
            MeterReading[] data=[Frame(1000,-40+i*.6),Frame(250,-65),Frame(500,-60)];
            var hit=seen.Observe(data);
            fresh.Observe(data);
            if(seen.Live.Any(t=>t.Warning))first=Math.Min(first,i);
            if(fresh.Live.Any(t=>t.Warning))second=Math.Min(second,i);
            if(hit?.Hits.Count>0)trigger=i;
        }
        Assert.True(first<second && second<trigger && trigger<25);
    }
    [Fact]
    public void SmartDemoShowsMusicThenWarningAndRecovers()
    {
        var watch=new RoomWatch([1],[18],17,16,(_,_)=>false);
        var demo=new ShieldDemo([1,18,17,16],true);
        var alarms=new List<RoomAlarm>();
        bool music=false,warning=false;
        for(int n=0;n<275;n++)
        {
            watch.Feed(demo.Next(n<62),alarms.Add);
            if(n<20)music|=watch.Live.Any(t=>t.Musical);
            if(alarms.Count==0)warning|=watch.Live.Any(t=>t.Warning);
        }
        Assert.True(music && warning);
        Assert.Equal(4,alarms.Sum(a=>a.Hits.Count+(a.More?.Count??0)));
        Assert.Single(alarms,a=>a.Resume);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HarmonicOrWaveringPitchCannotCut(bool harmonic)
    {
        var watch=new RoomWatch([1],[],17,16,(_,_)=>true);
        for(int i=0;i<25;i++)
        {
            var hit=watch.Observe([Frame(1000+(harmonic?0:(i%2)*3.7),-40+i*.7,harmonic),Frame(500,-70),Frame(500,-70)]);
            Assert.False(hit?.Hits.Count>0);
        }
        Assert.Contains(watch.Live,t=>t.Musical);
    }
}
