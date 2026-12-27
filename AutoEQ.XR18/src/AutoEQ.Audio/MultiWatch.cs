using AutoEQ.Domain;
using AutoEQ.Application;
namespace AutoEQ.Audio;

internal sealed class MultiWatch(int[] ports,int microphones,Func<int,double,bool>? known)
{
    ToneEvidence[] live=[];
    public ToneEvidence[] Live=>Volatile.Read(ref live);
    sealed class Track
    {
        public double Hz;
        public int Lead;
        public readonly Queue<double> Pitch=new();
        public int HarmonicHold;
        public readonly AntiFeedback Detector=new();
    }
    readonly List<Track>[] tracks=ports.Select(_=>new List<Track>()).ToArray();
    readonly Spectrum?[] previous=new Spectrum?[ports.Length];
    readonly HashSet<(int port,int bin)> suspects=[];
    bool held;
    int clear;

    static double Local(Spectrum s,int bin)
    {
        int radius=Math.Max(1,(int)Math.Ceiling(bin*.004));
        double max=-120;
        for(int j=bin-radius;j<=bin+radius;j++)max=Math.Max(max,s.Db[j]);
        return max;
    }

    public RoomAlarm? Observe(MeterReading[] frames)
    {
        var tones=known==null?null:new List<ToneEvidence>();
        var hits=new Dictionary<int,double>();
        var more=new Dictionary<int,double>();
        bool safe=true,rising=false;
        bool freshMics=Enumerable.Range(0,microphones).All(i=>frames[i].Spectrum!=null &&
            !ReferenceEquals(previous[i],frames[i].Spectrum) && frames[i].Frames==2400);
        for(int i=0;i<ports.Length;i++)
        {
            var f=frames[i];
            AntiFeedback.Validate(f,1);
            var s=f.Spectrum;
            if(s==null || ReferenceEquals(s,previous[i]) || f.Frames!=2400)
            {
                tracks[i].Clear();safe=false;continue;
            }
            previous[i]=s;
            safe&=f.Rms>=-65 && f.Peaks[0]<=-12;
            var old=tracks[i];
            tracks[i]=[];
            foreach(var p in s.Peaks.Where(p=>p.Hz is >=120 and <=12000 && p.Db>=-50))
            {
                var t=old.MinBy(x=>Math.Abs(x.Hz-p.Hz));
                if(t==null || Math.Abs(t.Hz-p.Hz)>Math.Max(4,t.Hz*.004))t=new();
                else old.Remove(t);
                t.Hz=p.Hz;tracks[i].Add(t);
                var ordered=s with{Peaks=[p,..s.Peaks.Where(q=>q!=p)]};
                var trigger=t.Detector.Observe(f with{Spectrum=ordered},1);
                var r=t.Detector.Current;
                if(known!=null)
                {
                    t.Pitch.Enqueue(p.Hz);
                    if(t.Pitch.Count>12)t.Pitch.Dequeue();
                    if(r.State==FeedbackState.Harmonic)t.HarmonicHold=14;
                    else if(t.HarmonicHold>0)t.HarmonicHold--;
                    // Vibrato or a harmonic series vetoes an automatic cut, never a safety pause.
                    bool music=t.HarmonicHold>0 || t.Pitch.Max()-t.Pitch.Min()>Math.Max(3,p.Hz*.003)
                        || r.State==FeedbackState.Sustained && r.Growth<3;
                    bool warn=!music && r.State==FeedbackState.Tracking && r.Seconds>=.2 &&
                        r.Growth>=(known(ports[i],p.Hz)?2:3) && r.Contrast>=18;
                    tones!.Add(new(ports[i],p.Hz,p.Db,r.Growth,r.Contrast,music,warn,r.State==FeedbackState.Rising));
                    if(music)trigger=null;
                }
                if(r.State is FeedbackState.Tracking or FeedbackState.Sustained or FeedbackState.Rising)safe=false;
                int bin=(int)Math.Round(p.Hz/s.BinHz);
                if(r.State==FeedbackState.Rising){suspects.Add((i,bin));rising=true;}
                if(i>=ports.Length-2)continue; // Main and room are witnesses only.
                bool leads=i>=microphones || freshMics;
                if(i<microphones)
                    for(int j=0;j<microphones;j++)
                        if(j!=i && (frames[j].Spectrum is not {} other || Local(other,bin)>p.Db-6))leads=false;
                t.Lead=leads?t.Lead+1:0;
                if(trigger is double hz && t.Lead>=3 && !hits.TryAdd(ports[i],hz))more.TryAdd(ports[i],hz);
            }
        }
        if(tones!=null)Volatile.Write(ref live,tones.ToArray());
        if(rising)
        {
            bool notify=!held || clear>0 || hits.Count>0;
            held=true;clear=0;
            return notify?new(hits,"Nghi hú • hạ đường gây hú ngay",Environment.TickCount64,false,more,Live):null;
        }
        if(!held)return null;
        if(!safe || suspects.Any(x=>Local(previous[x.port]!,x.bin)>=-45))
        {
            bool reset=clear>0;
            clear=0;
            return reset?new([],"Đếm lại • kiểm tra tiếng rít, mức và tín hiệu USB",Environment.TickCount64):null;
        }
        if(++clear<200)return clear%20==0?new([],$"Ổn định {clear/20}/10 giây • đang giữ EQ",Environment.TickCount64):null;
        held=false;clear=0;suspects.Clear();
        return new([],"Đã ổn định 10 giây",Environment.TickCount64,true);
    }
}

public sealed class ShieldDemo(int[] ports,bool smart=false)
{
    readonly Random noise=new(39);
    int sample;
    public float[] Next(bool tones)
    {
        var data=new float[18*2400];
        for(int j=0;j<2400;j++,sample++)
        {
            double time=sample/48000d-(smart?1:0);
            double level=tones?Math.Min(.09,.006*Math.Pow(10,time*.65)):0;
            for(int i=0;i<ports.Length;i++)
            {
                double x=.015*(noise.NextDouble()-.5);
                if(time<0 && i==0 && tones)
                    x+=.04*Math.Sin(Math.Tau*time*440)+.023*Math.Sin(Math.Tau*time*880);
                if(time>=0 && i<2) x+=(smart && i==0 && tones?Math.Min(.085,.012*Math.Pow(10,time*.43)):level)*(Math.Sin(Math.Tau*time*(1000+i*500))+.83*Math.Sin(Math.Tau*time*(1630+i*760)));
                data[18*j+ports[i]-1]=(float)x;
            }
        }
        return data;
    }
}
