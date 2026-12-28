using AutoEQ.Domain;
namespace AutoEQ.XR18;

internal sealed class StudioProcessor
{
    sealed class Input
    {
        public readonly float[] Probe=new float[24000];
        readonly double[] line=new double[128];
        int cursor,repeat;
        SignalFault pending;
        public SignalFault Fault;
        bool active;
        public int Delay,Sign=1;
        double a,b,depth,notch,filter,gain=1,correction,noiseBlend;
        int appliedDelay,appliedSign=1;

        public void Evaluate()
        {
            var fault=SignalInspection.Inspect(Probe,active);
            if(!active && Probe.Any(x=>Math.Abs(x)>.002))active=true;
            if(fault!=pending){repeat=0;pending=fault;}
            if(++repeat>=2 || fault is SignalFault.Clipping or SignalFault.Clear)
            {
                Fault=fault;
                if(fault is SignalFault.Hum50 or SignalFault.Hum60)
                    notch=2*Math.Cos(2*Math.PI*(fault==SignalFault.Hum50?50:60)/48000);
            }
            Delay=0;Sign=1;
        }

        public double Process(double raw)
        {
            line[cursor]=raw;
            bool changed=Delay!=appliedDelay || Sign!=appliedSign;
            correction+=Math.Clamp((!changed && (Delay!=0 || Sign<0)?1:0)-correction,-1d/960,1d/960);
            if(correction==0){appliedDelay=Delay;appliedSign=Sign;}
            double x=raw+correction*(appliedSign*line[(cursor-appliedDelay)&127]-raw);
            cursor=(cursor+1)&127;
            const double radius=.9994;
            double y=x+a;
            a=b-notch*x+radius*notch*y;
            b=x-radius*radius*y;
            depth+=Math.Clamp((Fault is SignalFault.Hum50 or SignalFault.Hum60?1:0)-depth,-.001,.001);
            x+=(y-x)*depth;
            filter+=.3*(x-filter);
            double target=Fault switch{SignalFault.Lost=>0,SignalFault.Clipping=>.5,SignalFault.Noise=>.25,_=>1};
            gain+=Math.Clamp(target-gain,-.001,.0002);
            noiseBlend+=Math.Clamp((Fault==SignalFault.Noise?1:0)-noiseBlend,-.001,.001);
            return gain*(x+(filter-x)*noiseBlend);
        }
    }
    readonly Input[] strips=Enumerable.Range(0,16).Select(_=>new Input()).ToArray();
    readonly MicOffset?[,] previous=new MicOffset?[16,16];
    int position;
    public string Report {get;private set;}="";
    public double Process(int channel,double raw)
    {
        var strip=strips[channel];
        if(position<strip.Probe.Length)strip.Probe[position]=(float)raw;
        return strip.Process(raw);
    }

    public void Advance(SoundcheckMix mix)
    {
        if(++position<24000)return;
        position=0;
        var notes=new List<string>();
        int n=mix.Inputs.Length;
        for(int i=0;i<n;i++)
        {
            var c=strips[i];
            c.Evaluate();
            if(c.Fault!=SignalFault.Clear)notes.Add($"CH {i+1:00} {SignalInspection.Describe(c.Fault)}");
        }
        Span<bool> used=stackalloc bool[16];
        used.Clear();
        for(int i=0;i<n;i++)
        for(int j=i+1;j<n;j++)
        {
            var a=strips[i];var b=strips[j];
            bool eligible=mix.Inputs[i].Mic && mix.Inputs[j].Mic && a.Fault==SignalFault.Clear && b.Fault==SignalFault.Clear;
            var offset=eligible?MicOffset.Find(a.Probe,b.Probe):null;
            var last=previous[i,j];previous[i,j]=offset;
            if(offset is not {} p || p!=last || used[i] || used[j])continue;
            used[i]=used[j]=true;
            a.Delay=Math.Max(0,p.Delay);
            b.Delay=Math.Max(0,-p.Delay);
            b.Sign=p.Inverted?-1:1;
            notes.Add($"Bù pha CH {i+1:00}/{j+1:00} • {Math.Abs(p.Delay)} mẫu"+(p.Inverted?" • đảo cực":""));
        }
        Report=string.Join(" / ",notes);
    }
}
