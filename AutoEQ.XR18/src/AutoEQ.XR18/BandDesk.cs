using AutoEQ.Domain;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace AutoEQ.XR18;

public static class BandLevels
{
    public static double Db(float v)=>v switch
    {
        0=>double.NegativeInfinity,
        >0 and <.0625f=>480d*v-90,
        >=.0625f and <.25f=>160d*v-70,
        >=.25f and <.5f=>80d*v-50,
        >=.5f and <=1=>40d*v-30,
        _=>throw new InvalidDataException("Mức OSC không hợp lệ.")
    };
    public static float Raw(double d)=>(float)(d switch
    {
        <=-90=>0,
        <-60=>(d+90)/480,
        <-30=>(d+70)/160,
        <-10=>(d+50)/80,
        <=10=>(d+30)/40,
        _=>throw new ArgumentException("Mức quá cao.")
    });
    public static string Label(float value)=>value==0?"−∞":$"{Db(value):F1}";
    public static float Balance(BandSource s,float raw,double reference)
    {
        double before=Db(raw);
        if(before< -45 || before>0)return raw;
        var target=reference+s.Kind.Offset()-s.Level;
        var delta=Math.Clamp(Math.Round((target-before)*2)/2,-2,s.Peak>=-9?0:2);
        return Raw(Math.Min(0,before+delta));
    }
    public static float Reverb(BandSource source,float raw)
    {
        if(source.Kind.Send() is not double send)return 0;
        double target=Math.Clamp(send+(-24-source.Level)*.35,-32,-18);
        return Raw(raw==0?Math.Clamp(target-3,-32,-21):Math.Clamp(target,Db(raw)-3,Db(raw)+3));
    }
}
internal interface IStrip
{
    EqController Controller(BandSource s);
    EqController Monitor(SpeakerPath path);
    Task Identify(CancellationToken token);
    Task<float> Read(string key,bool integer,CancellationToken token);
    Task Write(string key,float value,CancellationToken token);
}
internal sealed partial class StripWire(Mixer mixer):IStrip
{
    private readonly EqWire wire=new(mixer,new EqProtocol(SpeakerPath.MainLR));
    public EqController Monitor(SpeakerPath path)=>new(mixer,path);
    public EqController Controller(BandSource s)=>new(mixer,s.Path);
    public Task Identify(CancellationToken token)=>wire.Identify(token);
    public async Task<float> Read(string key,bool integer,CancellationToken token)
    {
        var msg=await wire.Query(key,token);
        return msg.Values switch
        {
            [int i] when integer && i>=0 && i<=60=>i,
            [float f] when !integer && f is >=0 and <=1=>f,
            _=>throw new IOException($"Giá trị bất thường tại {key}.")
        };
    }
    internal static byte[] ParameterPacket(string key,float value)
    {
        bool ratio=key.EndsWith("/dyn/ratio",StringComparison.Ordinal);
        bool binary=key.EndsWith("/dyn/det",StringComparison.Ordinal) || key.EndsWith("/dyn/env",StringComparison.Ordinal);
        if(binary && value is not (0 or 1))throw new ArgumentException();
        if(ratio?value is not (>=2 and <=7) || value!=(int)value:value is not (>=0 and <=1))throw new ArgumentException();
        return (ratio || binary?new Osc(key,(int)value):new Osc(key,value)).Encode();
    }
    public async Task Write(string key,float value,CancellationToken token)
    {
        using var socket=new UdpClient(AddressFamily.InterNetwork);
        socket.Connect(IPAddress.Parse(mixer.Address),10024);
        await SessionSafety.Send(mixer,socket,ParameterPacket(key,value),token);
        await Task.Delay(50,token);
    }
}
internal sealed partial class MockStrip:IStrip,IDisposable
{
    internal readonly Dictionary<string,float> Values=[];
    private readonly Dictionary<int,PracticeMixer> desks=[];
    public EqController Monitor(SpeakerPath path)
    {
        int key=100+path.Bus();
        if(!desks.ContainsKey(key))desks[key]=new(path);
        return desks[key].Controller;
    }
    public EqController Controller(BandSource s)
    {
        if(!desks.ContainsKey(s.Channel))desks[s.Channel]=new(s.Path);
        return desks[s.Channel].Controller;
    }
    public Task Identify(CancellationToken token){token.ThrowIfCancellationRequested();return Task.CompletedTask;}
    public Task<float> Read(string key,bool integer,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(Values.GetValueOrDefault(key,key.EndsWith("/fader")?.5f:key.EndsWith("/tap")?4f:key.EndsWith("/on")||key.EndsWith("/lr")?1f:0f));
    }
    public Task Write(string key,float value,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();Values[key]=value;return Task.CompletedTask;
    }
    public void Dispose(){foreach(var d in desks.Values)d.Dispose();}
}
internal sealed record BandChange(BandSource Source,int Slot,float Fader,float Send,float NextFader,float NextSend,
    EqState? Before,EqState? After,int FxType)
{
    // Session-only flags. Recovery files contain intended writes, not proof of readback.
    internal bool Verified {get;init;}
    internal bool FaderTaken {get;init;}
    public string Root=>Source.Channel==17?"/rtn/aux":$"/ch/{Source.Channel:00}";
    public string FaderKey=>Root+"/mix/fader";
    public string SendKey=>Root+$"/mix/{6+Slot:00}/level";
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ThresholdStep? Threshold {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TimingEdit? Timing {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ShieldCut? Shield {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? FxReason {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public SharedEdit? Shared {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RepeatEdit? Repeat {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Priority {get;init;}
    private Peq Filter=>Source.Cut??Source.LiveLift;
    public string Display=>Priority?$"{Source.Label} • {(NextFader<Fader?"Ưu tiên giọng hát":"Trả mức nhạc đệm")} • {BandLevels.Label(Fader)} → {BandLevels.Label(NextFader)} dB":Repeat is {} rep?$"FX {rep.From.Slot} • Delay Feedback {rep.From.Percent}% → {rep.To.Percent}%":Shared is {} fx?$"FX {fx.From.Slot} • {(fx.From.Delay?"Delay Time":"Reverb Decay")} {fx.From.Ms} → {fx.To.Ms} ms":FxReason!=null?$"{Source.Label}   •   {FxReason}   •   FX {Slot}   {BandLevels.Label(Send)} → {BandLevels.Label(NextSend)} dB":Shield is {} hit?hit.Display:Timing is {} edit?$"{Source.Label}   {Source.Kind.Name()}   •   {edit.Display}":Threshold is {} t?$"{Source.Label}   {Source.Kind.Name()}   •   {t.Display}":$"{Source.Label}  {Source.Kind.Name()}    •    "+
        (Before==null?"EQ giữ":$"EQ {Filter.Hz:F0} Hz   {Filter.Gain:+0.0;-0.0} dB   Q {Filter.Q:F1} ({(Filter.Gain>0?"bù dải thiếu":Source.Tone.Why)})")+
        $"    •    Fader {BandLevels.Label(Fader)} → {BandLevels.Label(NextFader)} dB    •    "+
        (Slot==0?"FX giữ":$"FX {Slot}   {BandLevels.Label(Send)} → {BandLevels.Label(NextSend)} dB");
}
internal sealed record BandBackup(Mixer? Owner,List<BandChange> Changes);
public sealed partial class BandDesk:IDisposable
{
    private readonly IStrip wire;
    private readonly Mixer? mixer;
    private readonly string? path;
    private readonly List<(BandChange change,EqController desk,EqReview? eq)> plan=[];
    private readonly List<BandChange> changed=[];
    private bool approved,busy;
    public bool Pending=>changed.Count!=0;
    public bool Ready=>approved && !busy && !Pending;
    public string[] Recorded=>changed.Select(c=>c.Display).ToArray();
    public string[] Preview=>plan.Select(p=>p.change.Display).ToArray();
    public BandDesk(Mixer? device,string folder):this(device,folder,device==null?new MockStrip():new StripWire(device)){}
    internal BandDesk(Mixer? device,string folder,IStrip transport)
    {
        wire=transport;mixer=device;
        if(device==null)return;
        Directory.CreateDirectory(folder);
        path=Path.Combine(folder,$"Phoi-{IPAddress.Parse(device.Address)}.json");
        if(!File.Exists(path))return;
        var data=JsonSerializer.Deserialize<BandBackup>(File.ReadAllBytes(path));
        if(data==null || data.Owner!=device || data.Changes.Any(c=>c.Source.Channel is <1 or >17 || c.Slot is <0 or >4))
            throw new IOException("Bản hoàn tác không thuộc đúng mixer. Kiểm tra bản sao cảnh.");
        changed.AddRange(data.Changes);
    }
    public void Dispose(){(wire as IDisposable)?.Dispose();}
    private FileStream? Guard()
    {
        if(path==null)return null;
        var handle=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        try
        {
            if(File.Exists(path))
            {
                var backup=JsonSerializer.Deserialize<BandBackup>(File.ReadAllBytes(path));
                if(backup==null || backup.Owner!=mixer || JsonSerializer.Serialize(backup.Changes)!=JsonSerializer.Serialize(changed))
                    throw new IOException("Bản hoàn tác vừa thay đổi. Kết nối lại và kiểm tra.");
            }
            else if(Pending)throw new IOException("Thiếu bản hoàn tác.");
            return handle;
        }
        catch {handle.Dispose();throw;}
    }
    private void Save()
    {
        if(path==null)return;
        File.WriteAllBytes(path+".tmp",JsonSerializer.SerializeToUtf8Bytes(new BandBackup(mixer,changed)));
        File.Move(path+".tmp",path,true);
    }
    private async Task Check(BandChange c,CancellationToken token)
    {
        await wire.Identify(token);
        if(c.Repeat is {} repeat)
        {
            repeat.Validate();
            if(await EffectType(repeat.From.Slot,token)!=repeat.From.Type)
                throw new IOException("Delay đã đổi chương trình. Dừng ghi.");
            return;
        }
        if(c.Shared is {} shared)
        {
            shared.Validate();
            if(await EffectType(shared.From.Slot,token)!=shared.From.Type)
                throw new IOException("Chương trình FX đã đổi. Không ghi đè.");
            return;
        }
        int n=c.Source.Channel;
        int p=(n-1)/2*2+1;
        if(n<17 && await wire.Read($"/config/chlink/{p}-{p+1}",true,token)!=0)
            throw new IOException($"{c.Source.Label} ghép stereo. Bỏ chọn cả cặp.");
        if(c.Timing is {} timingEdit)await VerifyTiming(c,timingEdit,token);
        if(c.Threshold is {} t)await VerifyProcessor(c,t,token);
        if(c.Slot==0)return;
        if(await wire.Read($"/fx/{c.Slot}/insert",true,token)!=0 ||
            await wire.Read($"/fx/{c.Slot}/type",true,token)!=c.FxType ||
            await wire.Read(c.Root+$"/mix/{6+c.Slot:00}/tap",true,token)!=4)
            throw new IOException($"{c.Source.Label} • kiểm tra FX Send, kiểu vang và điểm lấy POST.");
    }
    public async Task<string> Prepare(BandSource[] sources,int slot,bool eq,bool balance,CancellationToken token)
    {
        if(Pending || busy)throw new IOException("Hoàn tác hoặc giữ bản phối trước.");
        approved=false;plan.Clear();
        if(sources.Length==0 || sources.GroupBy(s=>s.Channel).Any(g=>g.Count()>1) || slot is <0 or >4 ||
           sources.Any(s=>s.Channel is <1 or >17 || !Enum.IsDefined(s.Kind) || s.Kind==Instrument.Unknown ||
              !double.IsFinite(s.Level+s.Peak+s.Excess) || s.Peak>=-3 || s.Level< -55))
            throw new ArgumentException("Kiểm tra lại kênh, loại nhạc cụ và tín hiệu.");
        if(!eq && !balance && slot==0)throw new IOException("Chọn ít nhất một chức năng.");
        await wire.Identify(token);
        int type=slot==0?0:(int)await wire.Read($"/fx/{slot}/type",true,token);
        var before=new List<BandChange>();
        foreach(var s in sources)
        {
            var c=new BandChange(s,slot,0,0,0,0,null,null,type);
            await Check(c,token);
            var f=await wire.Read(c.FaderKey,false,token);
            if(f==0 || BandLevels.Db(f)<-45 || await wire.Read(c.Root+"/mix/on",true,token)!=1 ||
                await wire.Read(c.Root+"/mix/lr",true,token)!=1)
                throw new IOException($"{s.Label} tắt, không ra LR hoặc fader dưới −45 dB. Bỏ chọn kênh này.");
            before.Add(c with{Fader=f,Send=slot==0?0:await wire.Read(c.SendKey,false,token)});
        }
        double Sum(BandChange c)=>c.Source.Level+BandLevels.Db(c.Fader);
        var leads=before.Where(c=>c.Source.Kind==Instrument.Lead).ToArray();
        double reference=leads.Length>0?leads.Average(Sum):before.Select(c=>Sum(c)-c.Source.Kind.Offset()).Order().ElementAt(before.Count/2);
        foreach(var old in before)
        {
            var s=old.Source;
            var c=old with{NextFader=balance?BandLevels.Balance(s,old.Fader,reference):old.Fader,
                NextSend=slot==0?old.Send:BandLevels.Reverb(s,old.Send)};
            var desk=wire.Controller(s);
            EqReview? review=null;
            if(eq && s.Cut is {} cut)
            {
                var state=await desk.ReadAsync(token);
                if(state.Values["on"]==1 && !state.Linked && Enumerable.Range(1,4).Any(i=>state.Type(i)==2 && state.Flat(i)) &&
                    !Enumerable.Range(1,4).Any(i=>state.Type(i)==2 && !state.Flat(i) && Math.Abs(Math.Log2(state.Band(i).Hz/cut.Hz))<.45))
                {
                    review=await desk.PrepareAsync(EqAction.Apply,[cut],new EqSettings(s.Path,50,12000,new()),token);
                    if(!review.Before.Same(state))throw new IOException("EQ vừa thay đổi. Đọc lại.");
                    c=c with{Before=state,After=review.Target};
                }
            }
            plan.Add((c,desk,review));
        }
        approved=plan.Any(p=>p.eq!=null || p.change.Fader!=p.change.NextFader || p.change.Send!=p.change.NextSend);
        return (leads.Length==0?"Không có hát chính • cân theo trung vị":"Ưu tiên hát chính")+
            (slot==0?" • giữ FX":$" • xác minh FX {slot} là reverb • mã loại {type}")+(approved?"":" • không có thay đổi");
    }
    private async Task Set(BandChange c,string key,float before,float after,CancellationToken token)
    {
        if(before==after)return;
        await Check(c,token);
        if(await wire.Read(key,c.Timing?.Integer==true,token)!=before)throw new IOException($"{key} đã đổi. Dừng ghi.");
        token.ThrowIfCancellationRequested();
        await wire.Write(key,after,token);
        float got=await wire.Read(key,c.Timing?.Integer==true,token);
        if(got==before || Math.Abs(got-after)>.0011 || after==0 && got!=0)
            throw new IOException($"Đọc lại không khớp {key}.");
    }
    public async Task Apply(bool consent,Action<string> log,CancellationToken token)
    {
        await CommitBatch(consent,log,token,false);
    }
    private async Task CommitBatch(bool consent,Action<string> log,CancellationToken token,bool live)
    {
        if(!consent || busy || !approved || Pending && !live)throw new IOException("Cần duyệt bản phối mới.");
        using var guard=Guard();
        approved=false;busy=true;
        try
        {
            foreach(var (c,desk,eq) in plan)
            {
                await Check(c,token);
                if(await wire.Read(c.FaderKey,false,token)!=c.Fader ||
                   c.Slot!=0 && await wire.Read(c.SendKey,false,token)!=c.Send ||
                   await wire.Read(c.Root+"/mix/on",true,token)!=1 || await wire.Read(c.Root+"/mix/lr",true,token)!=1)
                    throw new IOException($"{c.Source.Label} đã thay đổi. Kiểm tra lại.");
                if(c.Timing==null && c.Threshold==null && eq==null && c.Fader==c.NextFader && c.Send==c.NextSend)continue;
                if(c.Threshold is {} step && await wire.Read(c.Root+step.Key,false,token)!=step.Before)
                    throw new IOException("Ngưỡng đã đổi trên bàn. Dừng ghi.");
                if(c.Timing is {} planned && await wire.Read(c.Root+planned.Key,planned.Integer,token)!=planned.Before)
                    throw new IOException("Thông số đã đổi trên bàn. Dừng ghi.");
                changed.Add(c);Save();
                if(c.Timing is {} edit)await Set(c,c.Root+edit.Key,edit.Before,edit.After,token);
                if(c.Threshold is {} t)await Set(c,c.Root+t.Key,t.Before,t.After,token);
                if(eq!=null)
                {
                    var actual=await desk.CommitAsync(eq,true,token);
                    changed[^1]=c with{After=actual};Save();
                }
                await Set(c,c.FaderKey,c.Fader,c.NextFader,token);
                await Set(c,c.SendKey,c.Send,c.NextSend,token);
                changed[^1]=changed[^1] with{Verified=true};
                log($"{c.Source.Label} • đã ghi và đọc lại");
            }
        }
        finally{busy=false;}
    }
    public async Task Undo(bool consent,Action<string> log,CancellationToken token)
    {
        if(!consent || busy || !Pending)throw new IOException("Xác nhận hoàn tác trước.");
        using var guard=Guard();
        busy=true;
        try
        {
            await CheckRecovery(token);
            while(changed.Count>0)
            {
                var c=changed[^1];await Check(c,token);
                async Task Restore(string key,float original,float wanted)
                {
                    if(original==wanted)return;
                    var actual=await wire.Read(key,c.Timing?.Integer==true,token);
                    if(actual==original)return;
                    if((actual==0 || wanted==0)?actual!=wanted:Math.Abs(actual-wanted)>.0011)throw new IOException($"{key} đã đổi bên ngoài. Không ghi đè.");
                    await Set(c,key,actual,original,token);
                }
                if(c.Repeat is {} repeat)
                    await Restore(repeat.From.Key,repeat.From.Raw,repeat.To.Raw);
                if(c.Shared is {} shared)
                    await Restore(shared.From.Key,shared.From.Raw,shared.To.Raw);
                if(c.Timing is {} edit)await Restore(c.Root+edit.Key,edit.Before,edit.After);
                if(c.Threshold is {} t)await Restore(c.Root+t.Key,t.Before,t.After);
                await Restore(c.SendKey,c.Send,c.NextSend);
                if(!c.FaderTaken || wire is not MockStrip)await Restore(c.FaderKey,c.Fader,c.NextFader);
                if(c.Before!=null)
                {
                    var d=c.Shield is {} hit?ProtectedDesk(hit.Route):wire.Controller(c.Source);
                    var now=await d.ReadAsync(token);
                    if(d.RecoveryNeeded)throw new IOException($"Phục hồi ghi dở {c.Source.Label} ở EQ XR18 rồi thử lại.");
                    if(!now.Same(c.Before))
                    {
                        var undo=await d.PrepareAsync(EqAction.Undo,[],null,token);
                        if(!undo.Before.Same(c.After!) || !undo.Target.Same(c.Before))throw new IOException("EQ đã đổi. Không ghi đè.");
                        await d.CommitAsync(undo,true,token);
                    }
                }
                int n=c.Source.Channel;
                if(c.Before!=null && (c.Shield==null || c.Shield.Route.Bus==0))eqBaseline[n]=c.Before;
                if(last.TryGetValue(n,out var previous))
                {
                    if(c.NextFader!=c.Fader && !c.FaderTaken)previous=previous with{Fader=c.Fader,NextFader=c.Fader};
                    if(c.NextSend!=c.Send && c.Slot==previous.Slot)previous=previous with{Send=c.Send,NextSend=c.Send};
                    last[n]=previous;
                }
                if(c.Threshold is {} old)processors[(n,old.Gate)]=old;
                if(c.Timing is {} timingEdit)processors[(n,timingEdit.Gate)]=timingEdit.State;
                if(c.NextSend!=c.Send && rackNow.ContainsKey((n,c.Slot)))rackNow[(n,c.Slot)]=c.Send;
                DisplayRevision++;
                changed.RemoveAt(changed.Count-1);Save();log($"{c.Source.Label} • đã trả lại");
            }
        }
        finally{busy=false;}
    }
    public void Keep(bool consent)
    {
        if(!consent || busy || !Pending)throw new IOException("Cần xác nhận giữ bản phối.");
        using var guard=Guard();
        changed.Clear();Save();
    }
}
