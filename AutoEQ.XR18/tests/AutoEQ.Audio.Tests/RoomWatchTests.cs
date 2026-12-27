using Xunit;
namespace AutoEQ.Audio.Tests;
public class RoomWatchTests
{
    [Fact]
    public void IndependentDirectAndMic()
    {
        var watch=new RoomWatch([1],[18]);
        var a=new FeedbackDemo(false,1000);var b=new FeedbackDemo(false,1500);
        var events=Enumerable.Range(0,60).Select(_=>watch.Observe([a.Next(),b.Next()])).OfType<RoomAlarm>().ToArray();
        Assert.Empty(events[0].Hits);
        var hits=events.SelectMany(e=>e.Hits).ToDictionary();
        Assert.InRange(hits[1],990,1010);Assert.InRange(hits[18],1490,1510);
    }
    [Fact]
    public void SharedSignalCannotIdentifyMic()
    {
        var watch=new RoomWatch([1,2],[]);
        var a=new FeedbackDemo(false,1000);var b=new FeedbackDemo(false,1000);
        var hits=Enumerable.Range(0,60).Select(_=>watch.Observe([a.Next(),b.Next()])).OfType<RoomAlarm>().SelectMany(e=>e.Hits);
        Assert.Empty(hits);
    }
    [Fact]
    public void InterleavedBusAcrossArbitraryBlocks()
    {
        var watch=new RoomWatch([], [18]);
        List<RoomAlarm> events=[];
        for(int start=0;start<144000;start+=1024)
        {
            var data=new float[1024*18];
            for(int i=0;i<1024;i++)
            {
                double sec=(i+start)/48000d;
                data[i*18+17]=(float)(Math.Sin(sec*2*Math.PI*1500)*Math.Min(.35,.006*Math.Pow(10,Math.Max(0,sec-.5)*.55)));
            }
            watch.Feed(data,events.Add);
        }
        Assert.Contains(events,e=>e.Hits.TryGetValue(18,out double hz) && Math.Abs(hz-1500)<10);
        var clipped=new float[18];clipped[17]=.9f;
        Assert.Throws<IOException>(()=>watch.Feed(clipped,events.Add));
    }
}
