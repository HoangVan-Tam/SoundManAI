namespace AutoEQ.Domain;

// Statistics from a single dry, pre-dynamics USB channel at 48 kHz.
public sealed record Dynamics(double Quiet,double Loud,double Crest)
{
    public static Dynamics Measure(float[] samples)
    {
        if(samples.Length!=192000)throw new ArgumentException("Cần 4 giây tín hiệu.");
        double[] rms=new double[200],peaks=new double[200];
        for(int i=0;i<200;i++)
        {
            double sum=0,peak=0;
            foreach(float x in samples.AsSpan(960*i,960))
            {
                if(!float.IsFinite(x))throw new IOException("Lỗi mẫu USB.");
                sum+=(double)x*x;peak=Math.Max(peak,Math.Abs(x));
            }
            rms[i]=10*Math.Log10(Math.Max(1e-12,sum/960));
            peaks[i]=20*Math.Log10(Math.Max(1e-6,peak));
        }
        Array.Sort(rms);Array.Sort(peaks);
        return new(rms[20],rms[179],Math.Max(rms[179],peaks[179]));
    }
    // Nominal gain reduction at the loud percentile, separation above quiet passages.
    public static (double Reduction,double Margin) Profile(Instrument kind)=>kind switch
    {
        Instrument.Lead=>(3,5),Instrument.Backing=>(2,6),Instrument.Speech=>(3,6),
        Instrument.Bass=>(4,4),Instrument.Kick=>(4,10),Instrument.Snare=>(3,9),
        Instrument.Electric=>(2,6),Instrument.Acoustic=>(2,4),Instrument.Brass=>(2.5,5),
        Instrument.Keys=>(1.5,4),Instrument.Cymbals=>(1,0),Instrument.Playback=>(1,0),
        _=>(0,0)
    };
    public double? Target(Instrument kind,bool gate,double ratio=3,bool peak=false)
    {
        if(!double.IsFinite(Quiet+Loud+Crest) || Quiet< -120 || Quiet>Loud || Loud>Crest || Crest>=-6 || Loud< -42)return null;
        var (reduction,margin)=Profile(kind);
        if(reduction==0)return null;
        if(gate)
        {
            if(margin==0 || Quiet is < -76 or > -38 || Loud-Quiet<margin+12)return null;
            return Math.Min(-34,Quiet+margin);
        }
        if(ratio is not (>=1.5 and <=5))return null;
        return Math.Clamp((peak?Crest:Loud)-reduction/(1-1/ratio),-36,-10);
    }
}
