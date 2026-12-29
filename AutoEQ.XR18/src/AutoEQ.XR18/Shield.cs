using AutoEQ.Domain;
namespace AutoEQ.XR18;

// Mic=0 denotes a dedicated USB tap from a monitor bus.
public sealed record ShieldRoute(int Mic,int Usb,int Bus)
{
    public SpeakerPath Path=>new MicRoute(Mic,Usb,Bus).Path;
    public string Label=>Mic==0?$"USB {Usb:00} → Bus {Bus}":Bus==0?$"Mic {Mic:00}":$"Mic {Mic:00} → Bus {Bus}";
    public static void Validate(ShieldRoute[] routes,int[] channels,int rta,int main)
    {
        if(rta is <1 or >18 || main is <1 or >18 || main==rta || channels.Contains(main) || channels.Contains(rta) ||
           routes.Length==0 || routes.Select(r=>r.Usb).Distinct().Count()!=routes.Length ||
           routes.Any(r=>r.Usb is <1 or >18 || r.Usb==rta || r.Usb==main || r.Bus is <0 or >6 ||
              r.Mic is <0 or >16 || (r.Mic==0 ? r.Bus==0 || channels.Contains(r.Usb) :
                  r.Usb!=r.Mic || !channels.Contains(r.Mic))) ||
           routes.Any(r=>r.Mic==0 && routes.Count(x=>x.Bus==r.Bus)>1))
            throw new IOException("Chọn đích chống hú. USB Bus phải riêng, không trùng nguồn, RTA, Main hay đích Bus đã gán.");
    }
}
internal sealed record ShieldCut(ShieldRoute Route,double Hz,double Gain=-1,double Q=7.5)
{
    public string Display=>$"Chống hú   •   {Route.Label}   •   {Hz:F0} Hz   •   −{Math.Abs(Gain):0.#} dB   •   Q {Q:0.#}";
}
public sealed partial class BandDesk
{
    private readonly Dictionary<SpeakerPath,EqController.AutoSession> shields=[];
    private ShieldRoute[] protection=[];
    private StageMemory? stage;
    private bool frozen,multiple,afterAlarm;
    private int Limit=>multiple?2:1;
    private int Reserved(SpeakerPath path)=>shields.TryGetValue(path,out var session)?Limit-session.Steps:0;
    public void FreezeMix()
    {
        if(!multiple || !armed || busy)throw new IOException("Phiên bị gián đoạn. Kiểm tra mixer và lịch sử trước khi tiếp tục.");
        frozen=true;afterAlarm=true;PauseLive();
    }
    public async Task ResumeProtected(CancellationToken token)
    {
        if(!multiple || !armed || !frozen || busy)throw new IOException("Không thể tự tiếp tục. Kiểm tra lịch sử.");
        using var handle=Guard();
        armed=false;
        foreach(var r in protection.DistinctBy(x=>x.Path))
        {
            var desk=ProtectedDesk(r);
            var state=await desk.ReadAsync(token);
            var expected=r.Bus==0?eqBaseline[r.Mic]:shields[r.Path].Current;
            if(desk.RecoveryNeeded || !state.Same(expected))throw new IOException($"{r.Label} • EQ thay đổi. Dừng tự tiếp tục.");
        }
        token.ThrowIfCancellationRequested();
        PauseLive();frozen=false;armed=true;
    }
    private void ClearShield()
    {
        foreach(var session in shields.Values)session.Stop();
        integrated=false;fxOnly=false;fxOrigin.Clear();locks.Clear();stage=null;shields.Clear();protection=[];frozen=multiple=afterAlarm=false;
    }
    private EqController ProtectedDesk(ShieldRoute r)
    {
        if(r.Bus is <0 or >6 || r.Mic is <0 or >16 || r.Mic==0 && r.Bus==0)throw new IOException("Sai đích chống hú.");
        return r.Bus!=0?wire.Monitor(r.Path):wire.Controller(new BandSource(r.Mic,Instrument.Lead,-30,-15,0));
    }

    public async Task ArmProtected(BandSource[] sources,int slot,ShieldRoute[] routes,int rta,int main,bool consent,CancellationToken token,bool autoResume=false,StageMemory? memory=null,bool sendsOnly=false)
    {
        ShieldRoute.Validate(routes,sources.Select(s=>s.Channel).ToArray(),rta,main);
        if(sendsOnly)
        {
            var vocals=sources.Where(s=>s.Kind is Instrument.Lead or Instrument.Backing or Instrument.Speech).ToArray();
            if(slot is <1 or >4 || memory==null || !autoResume || vocals.Length==0 ||
                vocals.Any(v=>!routes.Any(r=>r.Mic==v.Channel)))throw new IOException("Chọn FX POST và bảo vệ từng mic hát hoặc MC.");
            await ArmLive(sources,slot,consent,token);
            fxOnly=true;
            foreach(var v in vocals)fxOrigin.Add(v.Channel,last[v.Channel].Send);
        }
        else await ArmComplete(sources,slot,consent,token);
        armed=false;
        stage=autoResume?memory:null;multiple=autoResume;protection=routes.ToArray();
        foreach(var r in protection.DistinctBy(r=>r.Path))
        {
            var session=await ProtectedDesk(r).PreviewAutoAsync(Limit,token,true);
            if(r.Bus==0 && !session.Initial.Same(eqBaseline[r.Mic]))throw new IOException("EQ mic đã đổi.");
            await session.ArmAsync(consent,token);
            shields.Add(r.Path,session);
        }
        armed=true;
    }
    public async Task<string> Suppress(IReadOnlyDictionary<int,double> byUsb,CancellationToken token,ToneEvidence[]? evidence=null)
    {
        if(!armed && shields.Count!=0)throw new IOException("Phối âm bị ngắt. Hạ loa ngay và kiểm tra lịch sử trước khi ghi tiếp.");
        if(!armed || (!fxOnly && (!combined || !timing)) || busy || shields.Count==0 || byUsb.Keys.Any(k=>!protection.Any(r=>r.Usb==k)))
            throw new IOException("Chưa duyệt đúng nguồn chống hú.");
        afterAlarm=multiple;frozen=true;armed=false;approved=false;plan.Clear();PauseLive();
        using var guard=Guard();
        busy=true;
        var lines=new List<string>();
        try
        {
            foreach(var group in protection.Where(r=>byUsb.ContainsKey(r.Usb)).GroupBy(r=>r.Path))
            {
                var route=group.First();
                if((route.Mic>0 && Locked(route.Mic,LiveControl.Protection)) ||
                    (route.Bus>0 && Locked(16+route.Bus,LiveControl.Protection)))
                {
                    lines.Add($"{route.Label} • khóa chống hú, chỉ báo");continue;
                }
                var session=shields[group.Key];
                if(group.Count()>1 || session.Steps>=Limit){lines.Add($"{route.Label} • trùng hoặc đã cắt, giữ");continue;}
                var cut=FeedbackEq.Filter(byUsb[route.Usb],1);
                if(route.Bus==0 && !session.Current.Same(eqBaseline[route.Mic]))
                {
                    if(session.Steps!=0)throw new IOException("EQ đã khác lịch sử chống hú.");
                    session.Stop();
                    session=await ProtectedDesk(route).PreviewAutoAsync(Limit,token,true);
                    if(!session.Current.Same(eqBaseline[route.Mic]))throw new IOException("EQ mic vừa đổi bên ngoài.");
                    await session.ArmAsync(true,token);
                    shields[group.Key]=session;
                }
                if(stage!=null)
                {
                    var tone=evidence?.FirstOrDefault(t=>t.Usb==route.Usb && t.Hz==cut.Hz)
                        ??throw new IOException("Thiếu phổ xác nhận.");
                    cut=stage.Suggest(route,tone);
                }
                var state=session.Current;
                if(multiple && Enumerable.Range(1,state.Bands).Any(i=>state.Type(i)==2 && !state.Flat(i) &&
                    Math.Abs(Math.Log2(state.Band(i).Hz/cut.Hz))<1d/6))
                {
                    lines.Add($"{route.Label} • gần dải đã có, giữ");continue;
                }
                if(multiple && !Enumerable.Range(1,state.Bands).Any(i=>state.Type(i)==2 && state.Flat(i)))
                {
                    lines.Add($"{route.Label} • hết PEQ phẳng, giữ");continue;
                }
                var result=await session.CutTracked(cut,token,review=>{
                    var source=route.Mic==0?new BandSource(17,Instrument.Playback,-30,-15,0):last[route.Mic].Source;
                    changed.Add(new BandChange(source,0,0,0,0,0,review.Before,review.Target,0){Shield=new(route,cut.Hz,cut.Gain,cut.Q)});
                    Save();
                },stage!=null);
                changed[^1]=changed[^1] with{Verified=true,After=session.Current,Shield=new(route,result.Hz,result.Gain,result.Q)};
                Save();
                if(route.Bus==0)eqBaseline[route.Mic]=session.Current;
                DisplayRevision++;
                stage?.Remember(route,result.Hz);
                lines.Add($"{route.Label} • {result.Hz:F0} Hz");
            }
            armed=true;
            return string.Join("   |   ",lines);
        }
        finally{busy=false;}
    }
}
