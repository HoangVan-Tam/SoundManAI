using Xunit;
namespace AutoEQ.Audio.Tests;

public class MusicTests
{
    private static float[] Block(int n,Func<int,(float x,float y)> input)
    {
        var block=new float[18*n];
        for(int i=0;i<n;i++)
        {
            (block[18*i+14],block[18*i+15])=input(i);
            block[18*i]=1; // unrelated channels should not cause rejection
        }
        return block;
    }

    [Theory]
    [InlineData(0,2,0)]
    [InlineData(1,1,0)]
    [InlineData(1,19,0)]
    [InlineData(1,2,-1)]
    [InlineData(1,2,101)]
    [InlineData(1,2,double.NaN)]
    public void InvalidRoutesOrDelay(int x,int y,double delay)=>
        Assert.Throws<ArgumentException>(()=>new MusicAnalyzer(x,y,delay));

    [Fact]
    public void IgnoresOtherPortsAndRejectsUnsupportedFrequencies()
    {
        var analyzer=new MusicAnalyzer(15,16);
        var data=Block(8192,i=>{
            float x=(float)(.25*Math.Sin(2*Math.PI*256*i/8192));
            return (x,-x*.5f);
        });
        MusicTrace? trace=null;
        for(int i=0;i<8;i++) trace=analyzer.Add(data);
        Assert.Empty(trace!.Bins);
        trace=analyzer.Add(data)!;
        Assert.InRange(trace.Accepted,1,5);
        var bin=Assert.Single(trace.Bins,b=>b.Hz==1500);
        Assert.InRange(bin.Db,-6.03,-6.01);
        Assert.InRange(Math.Abs(bin.Phase),179.99,180);
        Assert.True(bin.Coherence>.9999);
        Assert.DoesNotContain(trace.Bins,b=>b.Hz<1400 || b.Hz>1600);
    }

    [Fact]
    public void DelayCompensationAlignsIrregularBlocks()
    {
        var analyzer=new MusicAnalyzer(15,16,5);
        var rnd=new Random(1);
        float[] noise=Enumerable.Range(0,100000).Select(i=>rnd.NextSingle()-.5f).ToArray();
        var data=Block(noise.Length,i=>(noise[i],i<240?0:noise[i-240]*.25f));
        MusicTrace? trace=null;
        for(int j=0;j<data.Length;j+=18*357)
            trace=analyzer.Add(data.AsSpan(j,Math.Min(18*357,data.Length-j)))??trace;
        Assert.True(trace!.Accepted>6000);
        Assert.All(trace.Bins,b=>{
            Assert.InRange(b.Db,-12.05,-12.03);
            Assert.InRange(Math.Abs(b.Phase),0,.01);
        });
    }

    [Fact]
    public void IndependentSignalsAreRejected()
    {
        var analyzer=new MusicAnalyzer(15,16);
        var rnd=new Random(10);
        MusicTrace? trace=null;
        for(int i=0;i<26;i++)
            trace=analyzer.Add(Block(8192,_=>(rnd.NextSingle()-.5f,rnd.NextSingle()-.5f)));
        Assert.True(trace!.Bins.Length>6000);
        Assert.Equal(0,trace.Accepted);
        Assert.Equal(24,trace.Windows);
    }

    [Fact]
    public void ClippingSilenceAndInvalidDataCannotPassAsAValidMeasurement()
    {
        var analyzer=new MusicAnalyzer(15,16);
        var demo=new MusicDemo();
        for(int i=0;i<50;i++) demo.Next(analyzer);
        var clip=analyzer.Add(Block(8192,_=>(.1f,1f)))!;
        Assert.Equal(0,clip.Windows);
        Assert.Contains("Quá tải",clip.Status);
        // 50 x 2400 frames is not hop-aligned. The next window still includes clipped input.
        int residual=50*2400%MusicAnalyzer.Hop;
        var remaining=analyzer.Add(Block(MusicAnalyzer.Size-residual,_=>(0f,.1f)))!;
        Assert.Contains("Quá tải",remaining.Status);
        Assert.Contains("tham chiếu",analyzer.Add(Block(16384,_=>(0f,.1f)))!.Status);
        Assert.Contains("Mic",analyzer.Add(Block(16384,_=>(.1f,0f)))!.Status);
        Assert.Throws<IOException>(()=>analyzer.Add(Block(1,_=>(float.NaN,0))));
        Assert.Throws<ArgumentException>(()=>analyzer.Add(new float[19]));
    }

    [Fact]
    public void SourceChangePreservesH1AndPathChangeExpiresOldData()
    {
        var demo=new MusicDemo();
        var analyzer=new MusicAnalyzer(15,16,5);
        MusicTrace? trace=null;
        for(int i=1;i<=550;i++)
        {
            trace=demo.Next(analyzer)??trace;
            if(i is 120 or 340 or 550)
            {
                double target=i==550?-12.0412:-6.0206;
                Assert.True(trace!.Accepted>6000);
                Assert.All(trace.Bins,b=>Assert.InRange(b.Db,target-.01,target+.01));
            }
        }
    }
}
