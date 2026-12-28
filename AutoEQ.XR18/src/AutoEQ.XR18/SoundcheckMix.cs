using AutoEQ.DSP;
using AutoEQ.Domain;

namespace AutoEQ.XR18;

// UI values are copied together. The audio worker never touches a live mixer or UI control.
public sealed class SoundcheckMix
{
    internal sealed record Input(double Left,double Right,PeakingBiquad[] Filters,
        double Threshold,double Slope,double Makeup,double Gate,double Reduction,double[] Sends,bool Singer,bool Accompaniment,bool Mic);
    internal Input[] Inputs {get;}
    internal double Master {get;}
    internal double MainGain {get;}
    public SoundcheckMix(ConsoleMix console,ChannelProcessing[] processing,Func<int,float> fader,
        Func<int,int,float> send,double volume,int channels,Func<int,Instrument>? role=null,Func<int,bool>? locked=null)
    {
        if(volume is not (>=0 and <=1) || channels is <1 or >18)throw new ArgumentOutOfRangeException();
        MainGain=console.Main.Gain;
        Master=volume*MainGain;
        int count=Math.Min(channels,16);
        Inputs=new Input[count];
        bool solo=console.Channels.Take(count).Any(c=>c.Solo);
        for(int i=0;i<count;i++)
        {
            var c=console.Channels[i];
            var p=processing[i];
            double gain=solo && !c.Solo?0:c.Gain*Math.Pow(10,BandLevels.Db(fader(i+1))/20);
            var eq=Enumerable.Range(0,4).Select(p.Band).Where(b=>b.Gain!=0).Select(PeakingBiquad.Create).ToArray();
            var sends=Enumerable.Range(0,4).Select(s=>gain*Math.Pow(10,BandLevels.Db(send(i+1,s+1))/20)).ToArray();
            var kind=role?.Invoke(i+1)??Instrument.Unknown;
            Inputs[i]=new(gain*Math.Sqrt((1-c.Pan)/2),gain*Math.Sqrt((1+c.Pan)/2),eq,
                Math.Pow(10,p.Threshold/20),1/p.Ratio-1,Math.Pow(10,p.Makeup/20),
                Math.Pow(10,p.GateThreshold/20),Math.Pow(10,-p.Range/20),sends,kind is Instrument.Lead or Instrument.Backing,
                kind is not (Instrument.Unknown or Instrument.Lead or Instrument.Backing or Instrument.Speech)
                && locked?.Invoke(i+1)!=true,kind is Instrument.Lead or Instrument.Backing or Instrument.Speech);
        }
        Returns=console.Returns.Select(r=>r.Gain).ToArray();
    }
    internal double[] Returns {get;}
}

public sealed class SoundcheckRenderer
{
    sealed class Channel
    {
        readonly double[] z1=new double[4],z2=new double[4];
        double envelope,gain=1;
        public double Process(double sample,SoundcheckMix.Input p)
        {
            for(int i=0;i<p.Filters.Length;i++)
            {
                var b=p.Filters[i];
                double y=b.B0*sample+z1[i];
                z1[i]=b.B1*sample-b.A1*y+z2[i];
                z2[i]=b.B2*sample-b.A2*y;
                sample=y;
            }
            for(int i=p.Filters.Length;i<4;i++)z1[i]=z2[i]=0;
            envelope=Math.Max(Math.Abs(sample),envelope*.9997);
            double target=p.Makeup*(envelope<p.Gate?p.Reduction:1);
            if(envelope>p.Threshold && p.Slope!=0)target*=Math.Pow(envelope/p.Threshold,p.Slope);
            gain+=(target-gain)*(target<gain?.01:.002);
            return sample*gain;
        }
    }
    sealed class Tap(int frames,double feedback)
    {
        readonly double[] line=new double[frames];
        int cursor;
        public double Tick(double x)
        {
            double y=line[cursor];
            line[cursor]=x+y*feedback;
            if(++cursor==line.Length)cursor=0;
            return y;
        }
    }
    readonly Channel[] state=Enumerable.Range(0,16).Select(_=>new Channel()).ToArray();
    // Two local ambience returns and two delays, independent of XR18 presets.
    readonly Tap[][] effects=[
        [new(1559,.68),new(1867,.65),new(2089,.66),new(2333,.64)],
        [new(937,.49),new(1091,.52),new(1279,.51),new(1483,.48)],
        [new(18000,.18)],[new(12000,.14)]];
    readonly StudioProcessor? studio;
    readonly SongLevel? song;
    public SoundcheckRenderer(bool studioProcessing=false)
    {
        if(studioProcessing){studio=new();song=new();}
    }
    public string Report=>studio?.Report??"";
    public double? Loudness=>song?.Loudness;
    public double SongTrim=>song?.TrimDb??0;
    public double MainPeak {get;private set;}
    public SectionTracker Passage {get;}=new();
    double windowPower,sectionGain=1;
    int windowFrames;
    double blend,voicePower,duck;
    int holdVoice;
    public double DuckDb=>20*Math.Log10(1-duck);
    bool first=true;
    public void Render(ReadOnlySpan<float> input,int channels,Span<float> output,SoundcheckMix mix,bool processed)
    {
        if(channels is <1 or >18 || mix.Inputs.Length!=Math.Min(channels,16) || input.Length%channels!=0 ||
           output.Length!=2*(input.Length/channels))throw new ArgumentException("Sai số mẫu âm thanh.");
        MainPeak=0;
        double goal=processed?1:0;
        if(first){blend=goal;first=false;}
        Span<double> sends=stackalloc double[4];
        for(int frame=0;frame<output.Length/2;frame++)
        {
            sends.Clear();
            blend+=Math.Clamp(goal-blend,-1d/480,1d/480);
            double left=0,right=0,voice=0;
            for(int i=0;i<mix.Inputs.Length;i++)
            {
                var p=mix.Inputs[i];
                double raw=input[frame*channels+i];
                windowPower+=raw*raw;
                double wet=state[i].Process(studio?.Process(i,raw)??raw,p);
                double x=raw+(wet-raw)*blend;
                if(p.Singer && (p.Left!=0 || p.Right!=0))voice+=raw*raw;
                double priority=p.Accompaniment?1-duck*blend:1;
                x*=priority;
                left+=x*p.Left;
                right+=x*p.Right;
                for(int f=0;f<4;f++)sends[f]+=wet*p.Sends[f]*priority;
            }
            studio?.Advance(mix);
            voicePower+=(voice-voicePower)/960;
            if(voicePower>1e-4)holdVoice=12000;
            else if(holdVoice>0)holdVoice--;
            // About 1.5 dB, 100 ms attack and 600 ms release.
            duck+=Math.Clamp((holdVoice>0?.1586:0)-duck,-.1586/28800,.1586/4800);
            for(int f=0;f<4;f++)
            {
                double sum=0;
                foreach(var tap in effects[f])sum+=tap.Tick(sends[f]);
                double echo=sum/effects[f].Length*mix.Returns[f]*blend*.35;
                left+=echo;
                right+=echo;
            }
            if(++windowFrames==24000)
            {
                Passage.Observe(windowPower/windowFrames);
                windowFrames=0;
                windowPower=0;
            }
            // 1 dB/s at 48 kHz. Keep bypass independent of the section trim.
            double prior=Passage.TrimDb;
            double trim=Passage.Advance(1d/48000);
            if(trim!=prior)sectionGain=Math.Pow(10,trim/20);
            double level=song?.Tick(left*mix.MainGain,right*mix.MainGain)??1;
            double scale=1+(sectionGain*level-1)*blend;
            left*=scale;
            right*=scale;
            // Measure before the listening volume and protective output clamp.
            MainPeak=Math.Max(MainPeak,Math.Max(Math.Abs(left),Math.Abs(right))*mix.MainGain);
            output[2*frame]=(float)Math.Clamp(left*mix.Master,-.95,.95);
            output[2*frame+1]=(float)Math.Clamp(right*mix.Master,-.95,.95);
        }
    }
}
