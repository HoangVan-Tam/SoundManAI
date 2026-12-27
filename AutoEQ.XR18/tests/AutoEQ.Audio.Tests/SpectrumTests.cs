using Xunit;

namespace AutoEQ.Audio.Tests;

public class SpectrumTests
{
    private static float[] Tone(int n, double hz) => Enumerable.Range(0,n)
        .Select(i => (float)(.5*Math.Sin(2*Math.PI*hz*i/48000))).ToArray();

    [Theory]
    [InlineData(1024)]
    [InlineData(2048)]
    [InlineData(4096)]
    [InlineData(8192)]
    [InlineData(16384)]
    [InlineData(32768)]
    public void HannScalesBinCenteredToneAndAdjacentBins(int n)
    {
        var fft = new SpectrumAnalyzer(n,0,0);
        fft.Add(Tone(n,1500));
        var result = fft.Snapshot()!;
        Assert.Equal(-6.0206, result.Db[n/32],4);
        Assert.Equal(-12.0412, result.Db[n/32+1],4);
        Assert.Equal(1500, result.Peaks[0].Hz,3);
        Assert.Equal(-6.0206, result.Peaks[0].Db,4);
    }

    [Fact]
    public void SelectedChannelAcrossIrregularBlocks()
    {
        var samples = new float[8192*18];
        var tone = Tone(8192,1000);
        for (int i=0; i<8192; i++)
        {
            samples[i*18+15] = tone[i];
            samples[i*18+16] = 1;
        }
        var fft = new SpectrumAnalyzer();
        fft.Add(samples.AsSpan(0,18*7999),18,15);
        Assert.Null(fft.Snapshot());
        fft.Add(samples.AsSpan(18*7999),18,15);
        var peak = fft.Snapshot()!.Peaks[0];
        Assert.InRange(peak.Hz,999.8,1000.2);
        Assert.InRange(peak.Db,-6.3,-5.7);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    public void FractionalBandMeansPower(int fraction)
    {
        var fft = new SpectrumAnalyzer(8192,0,fraction);
        fft.Add(Tone(8192,1500));
        var result = fft.Snapshot()!;
        int count = Enumerable.Range(1,4096).Count(k => Math.Abs(Math.Log2(k/256.0)) <= .5/fraction);
        Assert.Equal(10*Math.Log10(.375/count), result.Db[256],5);
        Assert.Equal(-6.0206,result.Peaks[0].Db,4);
    }

    [Fact]
    public void HalfHopUpdatesExponentialPower()
    {
        var fft = new SpectrumAnalyzer(1024,.5,0);
        var raw = new SpectrumAnalyzer(1024,0,0);
        foreach (var analyzer in new[] { fft,raw })
        {
            analyzer.Add(Tone(1024,1500));
            var initial = analyzer.Snapshot();
            analyzer.Add(new float[511]);
            Assert.Same(initial,analyzer.Snapshot());
            analyzer.Add(new float[1]);
        }
        double keep = Math.Exp(-512.0/24000);
        double newest = Math.Pow(10,raw.Snapshot()!.Db[32]/10);
        Assert.Equal(10*Math.Log10(keep*.25+(1-keep)*newest),fft.Snapshot()!.Db[32],5);
    }

    [Fact]
    public void SilenceAndValidation()
    {
        var fft = new SpectrumAnalyzer();
        fft.Add(new float[8192]);
        Assert.Empty(fft.Snapshot()!.Peaks);
        Assert.All(fft.Snapshot()!.Db,x => Assert.Equal(-140,x));
        Assert.Throws<IOException>(() => fft.Add([float.NaN]));
        Assert.Throws<ArgumentException>(() => fft.Add([0],18,15));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpectrumAnalyzer(1500));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpectrumAnalyzer(seconds:-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SpectrumAnalyzer(fraction:6));
    }
}
