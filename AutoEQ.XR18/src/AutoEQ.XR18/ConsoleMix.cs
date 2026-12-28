namespace AutoEQ.XR18;

public sealed partial class BandDesk
{
    // Only the simulated desk accepts manual changes. Preserve user edits on AI undo.
    public bool TakeFader(int channel,float raw)
    {
        if(wire is not MockStrip mock || busy || channel is <1 or >16 ||
           !float.IsFinite(raw) || raw<BandLevels.Raw(-45) || raw>.75f)return false;
        if(armed && !TryLock(channel,LiveControl.Fader))return false;
        if(!armed && Pending)return false;
        mock.Values[$"/ch/{channel:00}/mix/fader"]=raw;
        if(last.TryGetValue(channel,out var state))
            last[channel]=state with{Fader=raw,NextFader=raw};
        for(int i=0;i<changed.Count;i++)
        {
            var edit=changed[i];
            if(edit.Source.Channel==channel && edit.NextFader!=edit.Fader)
                changed[i]=edit with{FaderTaken=true};
        }
        approved=false;
        return true;
    }

    public float PracticeFxSend(int channel,int slot) =>
        wire is MockStrip ? rackNow.GetValueOrDefault((channel,slot)) : 0;
}

// Post-fader level estimates for the visual simulator. Solo affects audition only.
public sealed class ConsoleMix
{
    public sealed class Strip
    {
        public bool Mute, Solo;
        public float Pan {get; private set;}
        public float Level {get; private set;}=.75f;
        public void SetPan(float pan)=>Pan=Validate(pan,-1,1);
        public void SetLevel(float raw)=>Level=Validate(raw,0,.75f);
        static float Validate(float value,float min,float max)=>
            float.IsFinite(value) && value>=min && value<=max ? value : throw new ArgumentOutOfRangeException(nameof(value));
        public double Gain=>Mute?0:Amplitude(Level);
    }
    public Strip[] Channels {get;}=Create(16);
    public Strip[] Buses {get;}=Create(6);
    public Strip[] Returns {get;}=Create(4);
    public Strip Main {get;}=new();
    readonly float[,] sends=new float[16,6];
    static Strip[] Create(int count)=>Enumerable.Range(0,count).Select(_=>new Strip()).ToArray();
    static double Amplitude(float raw)=>Math.Pow(10,BandLevels.Db(raw)/20);
    public float Send(int channel,int bus)=>sends[channel,bus];
    public void SetSend(int channel,int bus,float raw)
    {
        if(!float.IsFinite(raw) || raw<0 || raw>.75f)throw new ArgumentOutOfRangeException(nameof(raw));
        sends[channel,bus]=raw;
    }
    public (double Left,double Right,double[] Monitor,double[] FxReturns) Measure(double[] input,Func<int,int,float> fxSend)
    {
        double left=0,right=0;
        var monitor=new double[6];
        var wet=new double[4];
        bool solo=Channels.Any(c=>c.Solo);
        for(int i=0;i<16;i++)
        {
            var c=Channels[i];
            double level=input[i]*c.Gain;
            for(int b=0;b<6;b++)monitor[b]+=level*Amplitude(sends[i,b])*Buses[b].Gain;
            if(solo && !c.Solo)continue;
            left+=level*Math.Sqrt((1-c.Pan)/2);
            right+=level*Math.Sqrt((1+c.Pan)/2);
            for(int f=0;f<4;f++)wet[f]+=level*Amplitude(fxSend(i+1,f+1));
        }
        for(int f=0;f<4;f++)
        {
            wet[f]*=Returns[f].Gain;
            double gain=wet[f]/Math.Sqrt(2);
            left+=gain;
            right+=gain;
        }
        return (left*Main.Gain,right*Main.Gain,monitor,wet);
    }
}
