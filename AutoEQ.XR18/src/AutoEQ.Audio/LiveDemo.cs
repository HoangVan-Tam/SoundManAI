using AutoEQ.Application;

namespace AutoEQ.Audio;

// Generated input only. No hardware, playback or network access.
public sealed class LiveDemo
{
    private readonly Random random = new(18);
    private readonly float[] samples = new float[2400];
    private readonly SpectrumAnalyzer analyzer = new(8192,.2,0);
    private long position, clips;
    public MeterReading Next()
    {
        double power=0, peak=0;
        for (int i=0;i<samples.Length;i++,position++)
        {
            double t=position/48000d;
            double x=(random.NextDouble()-.5)*.1;
            if (t%24 is >= 12 and < 17) x+=.15*Math.Sin(2*Math.PI*1000*t);
            if (t%24 is >= 19 and < 20) x*=24;
            samples[i]=(float)Math.Clamp(x,-1,1);
            if (Math.Abs(samples[i])>=1) clips++;
            peak=Math.Max(peak,Math.Abs(samples[i]));
            power+=samples[i]*samples[i];
        }
        analyzer.Add(samples);
        return new MeterReading([20*Math.Log10(peak)],10*Math.Log10(power/samples.Length),0,clips,0,analyzer.Snapshot())
            { Frames=samples.Length };
    }
}
