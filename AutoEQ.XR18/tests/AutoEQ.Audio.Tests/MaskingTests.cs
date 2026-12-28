using Xunit;

namespace AutoEQ.Audio.Tests;

public class MaskingTests
{
    static float[] Pair(int hz,int second,double amplitude=.05)
    {
        var data=new float[24000];
        for(int i=0;i<12000;i++)
        {
            data[2*i]=(float)(.1*Math.Sin(2*Math.PI*hz*i/48000));
            data[2*i+1]=(float)(amplitude*Math.Sin(2*Math.PI*second*i/48000));
        }
        return data;
    }

    [Theory]
    [InlineData(80,40,125)]
    [InlineData(350,250,500)]
    [InlineData(2600,2000,4000)]
    public void RequiresThreeWindowsAndClearsOnSilence(int hz,int low,int high)
    {
        var g=new GainMonitor();
        var block=Pair(hz,hz+10);
        g.Add(block,2);
        g.Add(block,2);
        Assert.Null(g.Masking);
        for(int j=0;j<block.Length;j+=750)g.Add(block.AsSpan(j,750),2);
        var r=Assert.IsType<MaskingRisk>(g.Masking);
        Assert.Equal((1,2,low,high),(r.Louder,r.Quieter,r.LowHz,r.HighHz));
        Assert.InRange(r.DifferenceDb,5.9,6.2);
        g.Add(new float[24000],2);
        Assert.Null(g.Masking);
    }

    [Theory]
    [InlineData(3000,.05)]
    [InlineData(750,.1)]
    [InlineData(750,.001)]
    public void RejectsSeparatedBalancedOrQuietInputs(int second,double amplitude)
    {
        var g=new GainMonitor();
        var block=Pair(750,second,amplitude);
        for(int i=0;i<4;i++)g.Add(block,2);
        Assert.Null(g.Masking);
    }

    [Fact]
    public void RespectsUsbMappingAndReset()
    {
        var g=new GainMonitor();
        var block=Pair(1500,1510,.2);
        var usb=new float[36000*18];
        for(int i=0;i<36000;i++)
        {
            usb[i*18+2]=block[2*(i%12000)];
            usb[i*18+8]=usb[i*18+17]=block[2*(i%12000)+1];
        }
        g.Add(usb,18,[3,4]);
        Assert.Null(g.Masking);
        g.Add(usb,18,[3,9]);
        Assert.Equal(9,g.Masking?.Louder);
        Assert.Equal(3,g.Masking?.Quieter);
        g.Reset();
        Assert.Null(g.Masking);
    }
}
