using AutoEQ.Domain;
namespace AutoEQ.XR18;

public enum ProcessorMode { Both, Compressor, Gate }
internal sealed record ThresholdStep(bool Gate,float Before,float After,int Ratio,int Detector,float Range)
{
    public string Prefix=>Gate?"/gate":"/dyn";
    public string Key=>Prefix+"/thr";
    public int Scale=>Gate?80:60;
    public double Db(float raw)=>(raw-1d)*Scale;
    public string Display=>$"{(Gate?"Noise Gate":"Compressor")}   {Db(Before):F1} → {Db(After):F1} dB";
}

public sealed partial class BandDesk
{
    private readonly Dictionary<(int,bool),ThresholdStep> processors=[];
    private readonly Dictionary<(int,bool),int> streak=[];
    public bool HasProcessor(int channel,bool gate)=>processors.ContainsKey((channel,gate));
    private static readonly double[] ratios=[1.1,1.3,1.5,2,2.5,3,4,5,7,10,20,100];
    private async Task<ThresholdStep?> ReadProcessor(BandChange c,bool gate,CancellationToken token)
    {
        string root=c.Root+(gate?"/gate":"/dyn");
        Task<float> Read(string suffix,bool integer=true)=>wire.Read(root+"/"+suffix,integer,token);
        if(await Read("on")!=1 || await Read("mode")!=0 || await Read("keysrc")!=0 || await Read("filter/on")!=0)return null;
        int ratio=gate?0:(int)await Read("ratio"),det=gate?0:(int)await Read("det");
        float range=gate?await Read("range",false):await Read("mgain",false);
        if(!gate && (ratio is <2 or >7 || det is <0 or >1 || range>.25f))return null;
        var raw=await Read("thr",false);
        return new(gate,raw,raw,ratio,det,range);
    }
    private async Task VerifyProcessor(BandChange c,ThresholdStep t,CancellationToken token)
    {
        var now=await ReadProcessor(c,t.Gate,token);
        if(timing && combined && !t.Gate && await wire.Read(c.Root+"/dyn/auto",true,token)!=0)
            throw new IOException("Compressor đang chuyển sang Auto. Dừng ghi.");
        if(now==null || now.Ratio!=t.Ratio || now.Detector!=t.Detector || now.Range!=t.Range)
            throw new IOException($"{c.Source.Label} • chế độ xử lý đã đổi. Kiểm tra mixer.");
    }
    public async Task ArmDynamics(BandSource[] sources,ProcessorMode mode,bool consent,CancellationToken token)
    {
        timing=false;combined=false;armed=false;processors.Clear();PauseLive();last.Clear();
        if(!consent || !Enum.IsDefined(mode) || sources.Any(s=>s.Channel>16))throw new IOException("Duyệt kênh mono trước.");
        await Prepare(sources,0,false,true,token);
        approved=false;
        foreach(var (old,_,_) in plan)
        {
            var c=old with{NextFader=old.Fader};
            last.Add(c.Source.Channel,c);
        }
        await LoadProcessors(mode,token);
    }
    private async Task LoadProcessors(ProcessorMode mode,CancellationToken token)
    {
        foreach(var c in last.Values)
        {
            if(wire is MockStrip mock)
            {
                mock.Values.TryAdd(c.Root+"/dyn/ratio",5);
                mock.Values.TryAdd(c.Root+"/dyn/det",1);
                mock.Values.TryAdd(c.Root+"/dyn/thr",.7f);
                mock.Values.TryAdd(c.Root+"/gate/thr",c.Source.Kind==Instrument.Electric?.5f:.25f);
                mock.Values.TryAdd(c.Root+"/gate/range",.15f);
                foreach(string k in new[]{"/gate/filter/on","/dyn/filter/on"})mock.Values.TryAdd(c.Root+k,0);
            }
            foreach(bool gate in new[]{false,true})
            {
                if(mode!=ProcessorMode.Both && gate!=(mode==ProcessorMode.Gate))continue;
                if(await ReadProcessor(c,gate,token) is {} t)processors.Add((c.Source.Channel,gate),t);
            }
        }
        plan.Clear();
        if(processors.Count==0)throw new IOException("Không có bộ xử lý phù hợp. Kiểm tra COMP / GATE bật, SELF, filter tắt và ratio.");
        armed=true;
    }
    public async Task StepDynamics(BandSource[] sources,Dynamics[] stats,double mainPeak,double roomPeak,
        CancellationToken token)
    {
        if(timing || combined || !armed || busy || processors.Count==0)throw new IOException("Cần duyệt phiên xử lý.");
        armed=false;approved=false;plan.Clear();
        if(sources.Length!=last.Count || stats.Length!=sources.Length || sources.DistinctBy(x=>x.Channel).Count()!=last.Count ||
           sources.Any(s=>!last.TryGetValue(s.Channel,out var c) || s.Kind!=c.Source.Kind || !double.IsFinite(s.Level+s.Peak) || s.Peak>=-3))
            throw new IOException("Nguồn đã đổi hoặc quá tải.");
        PlanThresholds(sources,stats,mainPeak,roomPeak,false);
        if(plan.Count>0)
        {
            approved=true;
            await CommitBatch(true,_=>{},token,true);
            foreach(var (c,_,_) in plan)
            {
                await RefreshThreshold(c,token);
            }
        }
        armed=true;
    }

    private async Task RefreshThreshold(BandChange c,CancellationToken token)
    {
        var t=c.Threshold!;
        var raw=await wire.Read(c.Root+t.Key,false,token);
        if(Math.Abs(raw-t.After)>.0011)throw new IOException("Ngưỡng đọc lại không khớp.");
        processors[(c.Source.Channel,t.Gate)]=t with{Before=raw,After=raw};
    }
    private void PlanThresholds(BandSource[] sources,Dynamics[] stats,double mainPeak,double roomPeak,bool headroom)
    {
        bool vocal=sources.Any(s=>s.Voice!=null);
        bool reserve=mainPeak is >=-60 and <=-9 && roomPeak is >=-65 and <=-9;
        foreach(var (s,data) in sources.Zip(stats))
        foreach(bool gate in new[]{false,true})
        {
            var key=(s.Channel,gate);
            if(vocal && (gate || s.Voice==null))continue;
            if(Locked(s.Channel,gate?LiveControl.GateThreshold:LiveControl.CompThreshold) || !processors.TryGetValue(key,out var t))continue;
            var c=last[s.Channel] with{Before=null,After=null,Source=s};
            double before=t.Db(t.Before);
            double? goal=data.Target(s.Kind,gate,ratios[t.Ratio],t.Detector==0);
            if(s.Voice?.Dynamic==true && goal.HasValue)goal=Math.Max(-36,goal.Value-1);
            int sign=reserve && s.Level>=-48 && s.Peak<=-9 && goal is {} g && Math.Abs(g-before)>=2?Math.Sign(g-before):0;
            // A higher compressor threshold or a lower gate can let more signal through.
            if(combined && (gate?sign<0:sign>0) && !headroom)sign=0;
            int count=streak.GetValueOrDefault(key);
            streak[key]=Math.Sign(count)==sign?Math.Clamp(count+sign,-3,3):sign;
            if(Math.Abs(streak[key])<3 || changed.Count(x=>x.Source.Channel==s.Channel && x.Threshold?.Gate==gate)>=3)continue;
            double next=before+sign;
            if(gate && (next is < -75 or > -33 || sign>0 && (next>data.Loud-12 || 3+57*t.Range>20)) ||
               !gate && next is < -40 or > -8)continue;
            var step=t with{After=(float)(1+next/t.Scale)};
            plan.Add((c with{Threshold=step},wire.Controller(s),null));
        }
        if(!combined)LiftStatus=!reserve?"Giữ • kiểm tra đỉnh":$"{processors.Count} bộ đủ điều kiện";
    }
}
