using AutoEQ.Domain;
namespace AutoEQ.XR18;

internal enum Knob { Ratio, Attack, Hold, Release, Makeup, GateAttack, GateHold, GateRelease, Range, Knee, Mix, Detector, Envelope }

internal sealed record TimingEdit(Knob Control,float Before,float After,ThresholdStep State)
{
    internal bool Integer=>Control is Knob.Ratio or Knob.Detector or Knob.Envelope;
    internal bool Gate=>Control is >=Knob.GateAttack and <=Knob.Range;
    internal string Key=>Control switch
    {
        Knob.Knee=>"/dyn/knee",Knob.Mix=>"/dyn/mix",Knob.Detector=>"/dyn/det",Knob.Envelope=>"/dyn/env",
        Knob.Ratio=>"/dyn/ratio",Knob.Makeup=>"/dyn/mgain",Knob.Range=>"/gate/range",
        Knob.Attack=>"/dyn/attack",Knob.Hold=>"/dyn/hold",Knob.Release=>"/dyn/release",
        Knob.GateAttack=>"/gate/attack",Knob.GateHold=>"/gate/hold",Knob.GateRelease=>"/gate/release",
        _=>throw new IOException("Thông số không hợp lệ.")
    };
    internal string Display
    {
        get
        {
            string label=Control==Knob.Makeup?"Makeup Gain":Control.ToString().Replace("Gate","");
            if(Control is Knob.Detector or Knob.Envelope)
            {
                string Value(float raw)=>Control==Knob.Detector?(raw==0?"PEAK":"RMS"):(raw==0?"LIN":"LOG");
                return $"Compressor   •   {(Control==Knob.Detector?"Bộ dò":"Đường đáp ứng")}   {Value(Before)} → {Value(After)}";
            }
            string unit=Control==Knob.Knee?"":Control==Knob.Mix?"%":Integer?":1":Control is Knob.Range or Knob.Makeup?" dB":" ms";
            return $"{(Gate?"Gate":"Compressor")}   •   {label}   {Decode(Control,Before):0.##} → {Decode(Control,After):0.##}{unit}";
        }
    }
    internal static double Decode(Knob k,float v)=>k switch
    {
        Knob.Knee=>5d*v,Knob.Mix=>100d*v,Knob.Detector or Knob.Envelope=>v,
        Knob.Ratio=>BandDesk.RatioAt(v),
        Knob.Range=>3+57d*v,Knob.Makeup=>24d*v,
        Knob.Hold or Knob.GateHold=>.02*Math.Pow(100000,v),
        Knob.Release or Knob.GateRelease=>5*Math.Pow(800,v),
        _=>120d*v
    };
    internal static float Encode(Knob k,double v)=>(float)(k switch
    {
        Knob.Knee=>v/5,Knob.Mix=>v/100,Knob.Detector or Knob.Envelope=>v,
        Knob.Ratio=>BandDesk.RatioIndex(v),
        Knob.Range=>(v-3)/57,Knob.Makeup=>v/24,
        Knob.Hold or Knob.GateHold=>Math.Log(v/.02,100000),
        Knob.Release or Knob.GateRelease=>Math.Log(v/5,800),
        _=>v/120
    });
}

// Starting points in milliseconds. The live decision uses the dry signal and current threshold.
internal sealed record TimingProfile(double Ratio,double Attack,double Hold,double Release,double Open,double Sustain,double Tail,double Range)
{
    public static TimingProfile For(Instrument kind)=>kind switch
    {
        Instrument.Lead=>new(3,12,25,130,4,140,240,10),
        Instrument.Backing=>new(2.5,15,30,160,5,130,210,12),
        Instrument.Speech=>new(3,8,25,110,3,120,180,12),
        Instrument.Kick=>new(4,22,15,85,1,55,100,18),
        Instrument.Snare=>new(3,18,12,95,1,70,140,16),
        Instrument.Bass=>new(4,25,45,200,6,180,290,8),
        Instrument.Electric=>new(2,18,28,145,4,135,230,12),
        Instrument.Acoustic=>new(2,24,35,180,4,170,290,8),
        Instrument.Brass=>new(2.5,16,30,140,3,120,200,10),
        Instrument.Keys=>new(2,22,40,200,6,180,320,8),
        _=>new(1.5,30,40,240,6,180,320,6)
    };
    public double Target(Knob k,Dynamics d,ThresholdStep state)
    {
        double punch=d.Crest-d.Loud;
        double over=Math.Max(0,(state.Detector==0?d.Crest:d.Loud)-state.Db(state.Before));
        double reduction=over*(1-1/BandDesk.RatioAt(state.Ratio));
        return k switch
        {
            Knob.Ratio=>punch>=10?Math.Min(4,Ratio+.5):Ratio,
            Knob.Attack=>Attack*(punch>=8?1.2:1),
            Knob.Hold=>Hold*(punch>=8?.8:1),
            Knob.Release=>Release*(d.Loud-d.Quiet>30?1.15:1),
            Knob.Makeup=>Math.Min(3,reduction*.4),
            Knob.GateAttack=>Open*(punch>=8?.75:1),
            Knob.GateHold=>Sustain*(d.Loud-d.Quiet<25?1.2:1),
            Knob.GateRelease=>Tail*(d.Loud-d.Quiet<25?1.2:1),
            _=>Math.Clamp(Range+(d.Quiet> -48?2:0),6,18)
        };
    }
}

public sealed partial class BandDesk
{
    private bool timing;
    private int cursor;
    private readonly Dictionary<(int,Knob),float> initialKnobs=[];
    private readonly Dictionary<(int,Knob),int> stable=[];
    internal static double RatioAt(float index)=>index is >=0 and <=11 && index==(int)index?ratios[(int)index]:throw new IOException("Ratio không hợp lệ.");
    internal static int RatioIndex(double value)=>Array.IndexOf(ratios,value) is int i && i>=0?i:throw new IOException("Ratio ngoài bảng.");
    private static (int Detector,int Envelope,int Knee,int Mix) Shape(Instrument kind,Dynamics d)
    {
        bool drum=kind is Instrument.Kick or Instrument.Snare;
        bool voice=kind is Instrument.Lead or Instrument.Backing or Instrument.Speech;
        return (drum || d.Crest-d.Loud>=10?0:1,drum?0:1,voice?4:drum?1:3,voice?95:drum?85:90);
    }
    public static string ShapeHint(Instrument kind,Dynamics d)
    {
        var p=Shape(kind,d);
        return $"Knee {p.Knee}   •   Mix {p.Mix}%   •   {(p.Detector==0?"PEAK":"RMS")} / {(p.Envelope==0?"LIN":"LOG")}";
    }
    public static string TimingHint(Instrument kind)
    {
        var p=TimingProfile.For(kind);
        var gate=Dynamics.Profile(kind).Margin==0?"Gate giữ":$"Gate {p.Open}/{p.Sustain}/{p.Tail} ms   •   Range {p.Range} dB";
        return $"Ratio {p.Ratio:0.#}:1   •   Nén {p.Attack}/{p.Hold}/{p.Release} ms   •   {gate}";
    }
    public async Task ArmTiming(BandSource[] sources,bool consent,CancellationToken token)
    {
        if(consent && wire is MockStrip practice)
            foreach(var source in sources)practice.Values.TryAdd($"/ch/{source.Channel:00}/dyn/thr",.5f);
        await ArmDynamics(sources,ProcessorMode.Both,consent,token);
        await LoadTiming(token);
    }

    private async Task LoadTiming(CancellationToken token)
    {
        armed=false;timing=true;cursor=0;initialKnobs.Clear();stable.Clear();
        foreach(var (n,c) in last)
        {
            if(wire is MockStrip mock)
            {
                mock.Values.TryAdd(c.Root+"/dyn/auto",0);
                mock.Values.TryAdd(c.Root+"/dyn/knee",.4f);
                mock.Values.TryAdd(c.Root+"/dyn/mix",1);
                foreach(var prefix in new[]{"/dyn","/gate"})
                foreach(var suffix in new[]{"/attack","/hold","/release"})
                    mock.Values.TryAdd(c.Root+prefix+suffix,suffix=="/attack"?10f/120:.65f);
            }
            if(processors.ContainsKey((n,false)) && await wire.Read(c.Root+"/dyn/auto",true,token)!=0)
                processors.Remove((n,false));
            foreach(var k in Enum.GetValues<Knob>())
            {
                if(!combined && k>Knob.Range)continue;
                if(!processors.TryGetValue((n,k is >=Knob.GateAttack and <=Knob.Range),out var state))continue;
                var edit=new TimingEdit(k,0,0,state);
                initialKnobs[(n,k)]=k switch
                {
                    Knob.Detector=>state.Detector,Knob.Ratio=>state.Ratio,Knob.Makeup or Knob.Range=>state.Range,
                    _=>await wire.Read(c.Root+edit.Key,edit.Integer,token)
                };
                if(k is Knob.Detector or Knob.Envelope && initialKnobs[(n,k)] is not (0 or 1))
                    throw new IOException("Giá trị bộ dò hoặc đường đáp ứng không hợp lệ.");
            }
        }
        if(processors.Count==0)throw new IOException("Không có bộ phù hợp. Kiểm tra COMP thủ công hoặc GATE.");
        armed=true;
    }

    private async Task VerifyTiming(BandChange c,TimingEdit e,CancellationToken token)
    {
        var actual=await ReadProcessor(c,e.Gate,token);
        var state=e.State;
        if(actual==null || actual.Before!=state.Before || (e.Control!=Knob.Detector && actual.Detector!=state.Detector) ||
            (e.Control!=Knob.Ratio && actual.Ratio!=state.Ratio) ||
            (e.Control is not (Knob.Range or Knob.Makeup) && actual.Range!=state.Range) ||
            (!e.Gate && await wire.Read(c.Root+"/dyn/auto",true,token)!=0))
            throw new IOException($"{c.Source.Label} • cấu hình đã đổi. Kiểm tra lại.");
    }

    private static float Next(Knob k,float raw,double target)
    {
        double now=TimingEdit.Decode(k,raw);
        if(k is Knob.Detector or Knob.Envelope)return (float)target;
        if(k==Knob.Mix && raw<.5f)return raw;
        if(k==Knob.Ratio)return Math.Abs(now-target)<.49?raw:Math.Clamp(raw+Math.Sign(target-now),2,7);
        double limit=k switch
        {
            Knob.Mix=>5,Knob.Knee=>1,Knob.Makeup=>.5,Knob.Range=>2,
            Knob.Attack or Knob.GateAttack=>Math.Clamp(now*.2,1,4),
            Knob.Hold or Knob.GateHold=>Math.Clamp(now*.2,.01,20),
            _=>Math.Min(40,now*.2)
        };
        if(Math.Abs(target-now)<limit*.5)return raw;
        double goal=Math.Clamp(target,now-limit,now+limit);
        if(k is Knob.Attack or Knob.GateAttack)
            goal=target>now?Math.Floor(goal+1e-5):Math.Ceiling(goal-1e-5);
        float value=TimingEdit.Encode(k,goal);
        return Math.Abs(value-raw)<.004?raw:value;
    }

    public async Task StepTiming(BandSource[] sources,Dynamics[] frames,double mainPeak,double roomPeak,
        CancellationToken token,Action? guard=null)
    {
        if(combined || !timing || !armed || busy)throw new IOException("Cần duyệt lại phiên nâng cao.");
        armed=false;approved=false;plan.Clear();
        if(sources.Length!=last.Count || frames.Length!=sources.Length || sources.DistinctBy(x=>x.Channel).Count()!=last.Count ||
           sources.Any(s=>!last.TryGetValue(s.Channel,out var c) || s.Kind!=c.Source.Kind || !double.IsFinite(s.Peak+s.Level) || s.Peak>=-3))
            throw new IOException("Nguồn đã đổi hoặc quá tải.");
        bool reserve=mainPeak is >=-60 and <=-12 && roomPeak is >=-65 and <=-12 && sources.All(s=>s.Peak<=-12 && s.Level<=s.Peak);
        PlanTiming(sources,frames,reserve);
        LiftStatus=!reserve?"Giữ • kiểm tra đỉnh":$"{processors.Count} bộ phù hợp";
        if(plan.Count>0)
        {
            guard?.Invoke();token.ThrowIfCancellationRequested();
            approved=true;
            await CommitBatch(true,_=>{},token,true);
            foreach(var (c,_,_) in plan)
            {
                await RefreshTiming(c,token);
            }
        }
        armed=true;
    }

    private void PlanTiming(BandSource[] sources,Dynamics[] frames,bool reserve)
    {
        bool vocal=sources.Any(s=>s.Voice!=null);
        var candidates=new Dictionary<int,TimingEdit>();
        foreach(var (s,d) in sources.Zip(frames))
        foreach(var k in Enum.GetValues<Knob>())
        {
            var key=(s.Channel,k);
            if(vocal && (s.Voice==null || k is not (Knob.Ratio or Knob.Attack or Knob.Hold or Knob.Release)))continue;
            if(Locked(s.Channel,Enum.Parse<LiveControl>(k.ToString())) || !initialKnobs.TryGetValue(key,out var raw))continue;
            bool gate=k is >=Knob.GateAttack and <=Knob.Range;
            var state=processors[(s.Channel,gate)];
            bool good=reserve && s.Level>=-48 && d.Target(s.Kind,gate)!=null;
            var target=TimingProfile.For(s.Kind).Target(k,d,state);
            if(combined)
            {
                var shape=Shape(s.Kind,d);
                target=k switch
                {
                    Knob.Detector=>shape.Detector,
                    Knob.Envelope=>shape.Envelope,
                    Knob.Knee=>shape.Knee,
                    Knob.Mix=>shape.Mix,
                    _=>target
                };
            }
            var next=good?Next(k,raw,target):raw;
            int sign=Math.Sign(next-raw),old=stable.GetValueOrDefault(key);
            stable[key]=Math.Sign(old)==sign?Math.Clamp(old+sign,-3,3):sign;
            if(Math.Abs(stable[key])==3)candidates.TryAdd(s.Channel,new(k,raw,next,state));
        }
        var taken=plan.Select(p=>p.change.Source.Channel).ToHashSet();
        int added=0;
        for(int i=0;i<sources.Length && added<4;i++)
        {
            var s=sources[(cursor+i)%sources.Length];
            if(!taken.Contains(s.Channel) && candidates.TryGetValue(s.Channel,out var e))
            {
                plan.Add((last[s.Channel] with{Source=s,Before=null,After=null,Timing=e},wire.Controller(s),null));
                added++;
            }
        }
        cursor=(cursor+Math.Max(1,added))%sources.Length;
    }

    private async Task RefreshTiming(BandChange c,CancellationToken token)
    {
        var e=c.Timing!;
        var key=(c.Source.Channel,e.Gate);
        var current=await ReadProcessor(c,e.Gate,token)??throw new IOException("Bộ xử lý đã đổi.");
        var expected=e.State;
        if(e.Control==Knob.Detector)expected=expected with{Detector=(int)e.After};
        if(e.Control==Knob.Ratio)expected=expected with{Ratio=(int)e.After};
        if(e.Control is Knob.Range or Knob.Makeup)expected=expected with{Range=e.After};
        if(current.Ratio!=expected.Ratio || current.Detector!=expected.Detector ||
           current.Before!=expected.Before || Math.Abs(current.Range-expected.Range)>.0011)
            throw new IOException("Bàn vừa đổi cấu hình. Dừng và kiểm tra lịch sử.");
        processors[key]=current;
        initialKnobs.Remove((key.Item1,e.Control));
        if(e.Control is Knob.Ratio or Knob.Detector)
        {
            stable.Remove((key.Item1,Knob.Makeup));
            streak.Remove(key);
        }
    }
}
