using AutoEQ.Application;

namespace AutoEQ.Audio;

public enum FeedbackState { Listening, Tracking, Sustained, Rising, Harmonic, Overload, Quiet, Invalid }
public sealed record FeedbackReading(FeedbackState State,double Hz=0,double Db=-120,
    double Contrast=0,double Growth=0,double Seconds=0);

// Input: unsmoothed 4096-point spectra. Never count one FFT twice.
public sealed class FeedbackDetector
{
    private Spectrum? last;
    private double anchor, previous;
    private readonly Queue<(long Frame,double Db)> recent=new();
    private long held, clips;
    public FeedbackReading Current { get; private set; }=new(FeedbackState.Listening);
    public FeedbackReading? Candidate { get; private set; }
    public bool EarlyWarning {get;private set;}
    public int Events { get; private set; }
    public void Dismiss()
    {
        Candidate=null;
        Reset(FeedbackState.Listening);
    }

    private void Reset(FeedbackState state)
    {
        EarlyWarning=false;
        anchor=0;
        held=0;
        recent.Clear();
        Current=new(state);
    }

    public FeedbackReading Add(MeterReading reading,int channel)
    {
        if(channel<1 || channel>reading.Peaks.Length || reading.Frames<=0) throw new ArgumentOutOfRangeException();
        bool clipped=reading.Clips>clips || reading.Peaks[channel-1]>=0;
        clips=reading.Clips;
        var s=reading.Spectrum;
        if(reading.Invalid>0 || reading.Dropped>0 || !double.IsFinite(reading.Rms+reading.Peaks[channel-1]))
        {
            Candidate=null;
            Reset(FeedbackState.Invalid);
            return Current;
        }
        if(clipped || reading.Rms < -75 || s==null)
        {
            Reset(clipped?FeedbackState.Overload:reading.Rms < -75?FeedbackState.Quiet:FeedbackState.Listening);
            return Current;
        }
        if(ReferenceEquals(s,last)) return Current;
        last=s;
        if(!(s.BinHz>0) || !double.IsFinite(s.BinHz)) { Reset(FeedbackState.Invalid); return Current; }
        // Only follow the dominant narrow component. Compare against both sides outside the Hann lobe.
        var p=s.Peaks.FirstOrDefault();
        if(p==null || !(p.Hz is >=120 and <=12000 && p.Db is >=-50 and <=3))
        { Reset(FeedbackState.Listening); return Current; }
        int k=(int)Math.Round(p.Hz/s.BinHz);
        if(k<9 || k>s.Db.Length-10) { Reset(FeedbackState.Listening); return Current; }
        double floor=0;
        for(int j=3;j<=9;j++) floor+=s.Db[k-j]+s.Db[k+j];
        double contrast=p.Db-floor/14;
        if(!double.IsFinite(contrast) || contrast<18) { Reset(FeedbackState.Listening); return Current; }
        bool harmonic=s.Peaks.Skip(1).Any(q=>q.Db>=p.Db-18 && Enumerable.Range(2,4).Any(n=>
            Math.Abs(q.Hz-n*p.Hz)<Math.Max(6,q.Hz*.01) || Math.Abs(q.Hz*n-p.Hz)<Math.Max(6,p.Hz*.01)));
        if(harmonic)
        {
            Reset(FeedbackState.Harmonic);
            return Current=new(FeedbackState.Harmonic,p.Hz,p.Db,contrast);
        }
        if(anchor==0 || Math.Abs(p.Hz-anchor)>Math.Max(4,anchor*.004) || p.Db<previous-3)
        {
            Reset(FeedbackState.Tracking);
            anchor=p.Hz;
            previous=p.Db;
        }
        previous=p.Db;
        held+=reading.Frames;
        recent.Enqueue((held,p.Db));
        while(held-recent.Peek().Frame>60000) recent.Dequeue();
        double initial=recent.Peek().Db;
        double growth=p.Db-initial;
        double seconds=(held-recent.Peek().Frame)/48000d;
        int rising=0;
        foreach(var point in recent)
        {
            if(point.Db>initial+.25) rising++;
            initial=point.Db;
        }
        EarlyWarning=seconds>=.20 && growth>=3 && rising>=3 && p.Db>=-45;
        bool alert=seconds>=.45 && growth>=6 && rising>=4 && p.Db>=-35;
        var state=alert?FeedbackState.Rising:seconds>=1?FeedbackState.Sustained:FeedbackState.Tracking;
        var now=new FeedbackReading(state,p.Hz,p.Db,contrast,growth,seconds);
        if(alert)
        {
            if(Current.State!=FeedbackState.Rising) Events++;
            Candidate=now;
        }
        return Current=now;
    }
}

// Deterministic synthetic input, never sent to an audio output.
public sealed class FeedbackDemo(bool harmonics,double hz=1000)
{
    private readonly SpectrumAnalyzer analyzer=new(4096,0,0);
    private readonly float[] block=new float[2400];
    private readonly Random random=new(12);
    private int position;
    public MeterReading Next()
    {
        double power=0,peak=0;
        for(int i=0;i<block.Length;i++,position++)
        {
            double t=position/48000d;
            double angle=2*Math.PI*hz*t;
            double amplitude=Math.Min(.35,.006*Math.Pow(10,Math.Max(0,t-.5)*.55));
            double sample=(random.NextDouble()-.5)*.004+amplitude*(Math.Sin(angle)+(harmonics?.45*Math.Sin(2*angle):0));
            block[i]=(float)sample;
            power+=sample*sample;
            peak=Math.Max(peak,Math.Abs(sample));
        }
        analyzer.Add(block);
        return new MeterReading([20*Math.Log10(peak)],10*Math.Log10(power/block.Length),0,0,0,analyzer.Snapshot())
            {Frames=block.Length};
    }
}
