using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.Audio.Tests;
public class RoomTests
{
    [Fact]
    public void PairedPathAndIndependentChannel()
    {
        Assert.Throws<IOException>(()=>new RoomRoute(16,17,0,[16]).Validate());
        var rng=new Random(582);
        float Noise()=>(float)(rng.NextDouble()-.5)*.15f;
        var data=new float[RoomFusion.Frames*18];
        float smooth=0;
        for(int i=0;i<data.Length;i+=18)
        {
            float x=data[i]=data[i+16]=Noise();
            data[i+1]=Noise();
            smooth=.95f*smooth+.05f*x;
            data[i+15]=x+3*smooth;
        }
        RoomFrame Analyze()=>RoomFusion.Measure(data,new(16,17,0,[1,2]),_=>new(Instrument.Lead,.9),[Instrument.Unknown,Instrument.Unknown],default);
        var frame=Analyze();
        Assert.True(frame.Valid>100);
        Assert.True(frame.Rows[0].Source.Excess>3);
        Assert.Equal(0,frame.Rows[1].Source.Excess);
        for(int i=15;i<data.Length;i+=18)data[i]=Noise();
        Assert.Equal(0,Analyze().Valid);
    }
}
