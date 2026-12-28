using AutoEQ.Domain;
using System.Text.Json;
namespace AutoEQ.XR18;

internal sealed record FxSetupBackup(Mixer? Owner,int[] Channels,Dictionary<string,FxNumber> Initial,
    Dictionary<string,FxNumber>? Ready=null,FxMark[]? Times=null,RepeatMark[]? Feedback=null);

public sealed partial class BandDesk
{
    IFxSetupWire SetupWire=>wire as IFxSetupWire??throw new IOException("Thiếu kết nối FX.");
    FxSetupBackup? setupBackup;
    string? SetupPath=>path==null?null:path+".fx49";
    public bool HasSetup=>setupBackup!=null || SetupPath!=null && File.Exists(SetupPath);
    bool autoRack;
    static string ReturnKey(int s)=>$"/rtn/{s}/mix/on";
    static string TapKey(int n,int s)=>$"/ch/{n:00}/mix/{6+s:00}/tap";
    void Persist(FxSetupBackup b)
    {
        if(SetupPath is {} file)
        {
            File.WriteAllBytes(file+".tmp",JsonSerializer.SerializeToUtf8Bytes(b));
            File.Move(file+".tmp",file,true);
        }
        setupBackup=b;
    }
    FxSetupBackup Backup()
    {
        if(SetupPath is {} file)setupBackup=JsonSerializer.Deserialize<FxSetupBackup>(File.ReadAllBytes(file));
        if(setupBackup==null || setupBackup.Owner!=mixer)throw new IOException("Bản FX không thuộc đúng XR18.");
        if(setupBackup.Channels==null || setupBackup.Initial==null)throw new IOException("Thiếu dữ liệu gốc FX.");
        CheckMics(setupBackup.Channels);
        ValidateSnapshot(setupBackup.Initial,setupBackup.Channels);
        if(setupBackup.Ready!=null)ValidateSnapshot(setupBackup.Ready,setupBackup.Channels);
        return setupBackup;
    }
    static void ValidateSnapshot(Dictionary<string,FxNumber> data,int[] channels)
    {
        int count=0;
        int Require(string key,bool? integer=null,int max=255)
        {
            count++;
            if(!data.TryGetValue(key,out var v) || integer!=null && integer!=v.Integer ||
                !float.IsFinite(v.Value) || v.Value<0 ||
                (v.Integer?v.Value>max || v.Value!=(int)v.Value:v.Value>1))
                throw new IOException($"Bản lưu FX thiếu hoặc sai giá trị {key}. Chưa ghi mixer.");
            return (int)v.Value;
        }
        for(int s=1;s<=4;s++)
        {
            int type=Require($"/fx/{s}/type",true,AutoFxMap.Counts.Length-1);
            for(int p=1;p<=AutoFxMap.Counts[type];p++)Require(AutoFxMap.Key(s,p));
            Require(ReturnKey(s),true,1);
            Require($"/rtn/{s}/mix/fader",false);
            Require($"/rtn/{s}/mix/lr",true,1);
            Require($"/fxsend/{s}/mix/fader",false);
            Require($"/fxsend/{s}/mix/on",true,1);
            foreach(int ch in channels)
            {
                Require(TapKey(ch,s),true);
                Require(RackKey(ch,s),false);
            }
        }
        if(count!=data.Count)throw new IOException("Bản lưu FX chứa trường không xác định.");
    }
    static void CheckMics(int[] channels)
    {
        if(channels.Length==0 || channels.Any(n=>n is <1 or >16) || channels.Distinct().Count()!=channels.Length)
            throw new IOException("Kiểm tra danh sách mic.");
    }
    async Task<int> ConfirmProgram(int s,CancellationToken ct)
    {
        int type=await EffectType(s,ct);
        var node=await SetupWire.Node($"/fx/{s}",ct);
        if(type>=AutoFxMap.Names.Length || node is not [string name,"OFF"] || name!=AutoFxMap.Names[type])
            throw new IOException($"FX {s} • loại hoặc Insert không khớp dữ liệu cảnh.");
        return type;
    }
    async Task<Dictionary<string,FxNumber>> CaptureSetup(int[] channels,CancellationToken ct)
    {
        await wire.Identify(ct);
        var values=new Dictionary<string,FxNumber>();
        async Task Capture(string key)=>values.Add(key,await SetupWire.Get(key,ct));
        for(int s=1;s<=4;s++)
        {
            int type=await ConfirmProgram(s,ct);
            values.Add($"/fx/{s}/type",new(type,true));
            var scene=await SetupWire.Node($"/fx/{s}/par",ct);
            int count=AutoFxMap.Counts[type];
            if(scene.Length<count || scene.Skip(count).Any(x=>x!="0" && x!="0.0"))
                throw new IOException($"FX {s} • không thể sao lưu đủ tham số.");
            for(int p=1;p<=count;p++)await Capture(AutoFxMap.Key(s,p));
            await Capture(ReturnKey(s));
            await Capture($"/rtn/{s}/mix/fader");
            await Capture($"/rtn/{s}/mix/lr");
            await Capture($"/fxsend/{s}/mix/fader");
            await Capture($"/fxsend/{s}/mix/on");
            for(int bus=7;bus<=10;bus++)
                if(await wire.Read($"/rtn/{s}/mix/{bus:00}/level",false,ct)!=0)
                    throw new IOException("Có đường FX Return gửi ngược vào FX. Dừng thiết lập.");
            foreach(int n in channels)
            {
                await Capture(TapKey(n,s));await Capture(RackKey(n,s));
            }
        }
        return values;
    }
    static void EqualSetup(Dictionary<string,FxNumber> a,Dictionary<string,FxNumber> b)
    {
        if(a.Count!=b.Count || a.Any(k=>!b.TryGetValue(k.Key,out var v) || k.Value!=v))
            throw new IOException("Mixer đã thay đổi. Dừng để tránh ghi đè.");
    }
    async Task<FxNumber> PutChecked(string key,FxNumber wanted,CancellationToken ct,bool exact=false)
    {
        if(wanted.Integer ? wanted.Value is not (>=0 and <=255) || wanted.Value!=(int)wanted.Value :
            wanted.Value is not (>=0 and <=1))throw new IOException("Giá trị FX ngoài phạm vi.");
        if(await SetupWire.Get(key,ct)!=wanted)await SetupWire.Put(key,wanted,ct);
        var got=await SetupWire.Get(key,ct);
        if(got.Integer!=wanted.Integer || (wanted.Integer || exact || wanted.Value==0?got!=wanted:Math.Abs(got.Value-wanted.Value)>.002))
            throw new IOException($"Đọc lại không khớp tại {key}.");
        return got;
    }
    async Task SilenceReturns(CancellationToken ct)
    {
        for(int s=1;s<=4;s++)await PutChecked(ReturnKey(s),new(0,true),ct);
    }
    async Task ReturnState(Dictionary<string,FxNumber> state,CancellationToken ct)
    {
        for(int s=1;s<=4;s++)await PutChecked(ReturnKey(s),state[ReturnKey(s)],ct,true);
    }
    async Task CalibrateSlot(int s,CancellationToken ct)
    {
        int type=AutoFxMap.Program(s);
        if(await wire.Read(ReturnKey(s),true,ct)!=0)throw new IOException("FX Return đã mở.");
        await PutChecked($"/fx/{s}/type",new(type,true),ct);
        if(await ConfirmProgram(s,ct)!=type)throw new IOException("Sai chương trình FX.");
        foreach(var (p,v) in AutoFxMap.Defaults(s))await PutChecked(AutoFxMap.Key(s,p),v,ct);
        int clock=AutoFxMap.Clock(s);
        int[] targets=s<=2?[750,1000,1250,1500,1750,2000,2250,2450]:[90,150,225,300,375,450,525,600,675,750,795];
        foreach(int target in targets)
        {
            var raw=await PutChecked(AutoFxMap.Key(s,clock),new(AutoFxMap.Time(s,target)),ct);
            var fields=await SetupWire.Node($"/fx/{s}/par",ct);
            int ms=checked((int)Math.Round(AutoFxMap.Display(fields,clock)*(s<=2?1000:1)));
            if(Math.Abs(ms-target)>(s<=2?25:4))throw new IOException($"FX {s} • cần {target} ms, mixer báo {ms} ms.");
            var mark=new FxMark(s,clock,type,s>=3,ms,raw.Value);
            mark.Validate();
            if(marks.Any(x=>x.Slot==s && (x.Ms>=ms || x.Raw>=raw.Value)))throw new IOException("Mốc thời gian không tăng.");
            marks.Add(mark);
            if(await SetupWire.Get(mark.Key,ct)!=raw)throw new IOException("Thời gian thay đổi trong lúc đo.");
        }
        var start=marks.Single(m=>m.Slot==s && Math.Abs(m.Ms-(s==1?1500:s==2?1000:375))<=25);
        await PutChecked(start.Key,new(start.Raw),ct,true);
        if(s>=3)
        {
            int p=s==3?10:4;
            foreach(int pct in new[]{0,5,10,15,20})
            {
                var raw=await PutChecked(AutoFxMap.Key(s,p),new(pct/100f),ct);
                if(s==3)await PutChecked(AutoFxMap.Key(3,11),raw,ct,true);
                var fields=await SetupWire.Node($"/fx/{s}/par",ct);
                if(AutoFxMap.Display(fields,p)!=pct || s==3 && AutoFxMap.Display(fields,11)!=pct)
                    throw new IOException($"Sai đơn vị Feedback FX {s} tại {pct}%.");
                var mark=new RepeatMark(s,type,p,pct,raw.Value);
                mark.Validate();repeats.Add(mark);
                if(await SetupWire.Get(mark.Key,ct)!=raw)throw new IOException("Feedback vừa đổi.");
            }
            await PutChecked(AutoFxMap.Key(s,p),new(0),ct);
            if(s==3)await PutChecked(AutoFxMap.Key(3,11),new(0),ct);
        }
        if(await ConfirmProgram(s,ct)!=type || await wire.Read(ReturnKey(s),true,ct)!=0)
            throw new IOException("Đường FX vừa thay đổi.");
    }

    public async Task ConfigureFx(int[] channels,bool consent,Action<string> progress,CancellationToken ct)
    {
        CheckMics(channels);
        if(!consent || Pending || busy || armed || HasSetup)throw new IOException("Cần duyệt thiết lập mới và xử lý bản sao cũ trước.");
        using var hold=Guard();
        if(HasSetup)throw new IOException("Đã có bản sao FX.");
        busy=true;autoRack=false;
        try
        {
            progress("Đang đối chiếu hai bản đọc XR18…");
            var initial=await CaptureSetup(channels,ct);
            EqualSetup(initial,await CaptureSetup(channels,ct));
            foreach(int n in channels)
            {
                int i=(n-1)/2*2+1;
                if(await wire.Read($"/config/chlink/{i}-{i+1}",true,ct)!=0)
                    throw new IOException($"CH {n:00} ghép stereo.");
            }
            ValidateSnapshot(initial,channels);
            var backup=new FxSetupBackup(mixer,channels.ToArray(),initial);
            Persist(backup);
            ClearMarks();ClearRepeats();
            await SilenceReturns(ct);
            for(int s=1;s<=4;s++)
            {
                await wire.Identify(ct);
                progress($"FX {s}/4 • {FxSelection.Name(s)} • đang hiệu chuẩn…");
                if(await EffectType(s,ct)!=initial[$"/fx/{s}/type"].Value)throw new IOException("Loại FX đã đổi.");
                await CalibrateSlot(s,ct);
                foreach(int n in channels)
                {
                    await PutChecked(RackKey(n,s),new(0),ct);
                    await PutChecked(TapKey(n,s),new(4,true),ct);
                }
                string rtn=$"/rtn/{s}/mix/fader",send=$"/fxsend/{s}/mix/fader";
                if(initial[rtn].Value==0)await PutChecked(rtn,new(BandLevels.Raw(-18)),ct);
                if(initial[send].Value==0)await PutChecked(send,new(BandLevels.Raw(-10)),ct);
            }
            var ready=await CaptureSetup(channels,ct);
            for(int s=1;s<=4;s++)
            {
                if(ready[ReturnKey(s)].Value!=0 || ready[$"/fx/{s}/type"].Value!=AutoFxMap.Program(s))
                    throw new IOException("FX không ổn định khi kiểm tra cuối.");
                ready[ReturnKey(s)]=initial[ReturnKey(s)];
            }
            foreach(var n in channels)
                for(int s=1;s<=4;s++)
                    if(ready[RackKey(n,s)]!=new FxNumber(0) || ready[TapKey(n,s)]!=new FxNumber(4,true))
                        throw new IOException("Đường gửi mic đã thay đổi.");
            for(int s=1;s<=4;s++)
            {
                foreach(var (p,v) in AutoFxMap.Defaults(s))
                {
                    var actual=ready[AutoFxMap.Key(s,p)];
                    if(actual.Integer!=v.Integer || Math.Abs(actual.Value-v.Value)>.002)
                        throw new IOException($"FX {s} • P{p:00} đã đổi trước khi mở Return.");
                }
                if(!marks.Any(m=>m.Slot==s && m.Raw==ready[m.Key].Value))
                    throw new IOException("Thời gian đã đổi trước khi mở Return.");
            }
            await ReturnState(initial,ct);
            EqualSetup(ready,await CaptureSetup(channels,ct));
            Persist(backup with{Ready=ready,Times=marks.ToArray(),Feedback=repeats.ToArray()});
            autoRack=true;
            bool muted=ready.Any(p=>(p.Key.EndsWith("/on") || p.Key.EndsWith("/lr")) && p.Value.Value==0);
            progress($"Đã xác minh {marks.Count} mốc thời gian, {repeats.Count} mốc Feedback. "+
                (muted?"Có đường FX tắt hoặc chưa vào Main. Giữ nguyên trạng thái.":"Bật lại loa ở mức thấp trước bước 3."));
        }
        finally{busy=false;}
    }

    public async Task LoadAutoRack(int[] channels,CancellationToken ct)
    {
        var b=Backup();
        if(b.Ready==null || b.Times==null || b.Feedback==null || !b.Channels.Order().SequenceEqual(channels.Order()))
            throw new IOException("Chưa hoàn tất thiết lập hoặc danh sách mic đã đổi. Khôi phục rồi thiết lập lại.");
        EqualSetup(b.Ready,await CaptureSetup(channels,ct));
        foreach(var t in b.Times)
        {
            t.Validate();
            if(Math.Abs(t.Raw-AutoFxMap.Time(t.Slot,t.Ms))>.01 || t.Type!=AutoFxMap.Program(t.Slot) || t.Parameter!=AutoFxMap.Clock(t.Slot) || t.Delay!=(t.Slot>=3))
                throw new IOException("Sai hồ sơ thời gian FX.");
        }
        foreach(var f in b.Feedback)
        {
            f.Validate();
            if(f.Type!=AutoFxMap.Program(f.Slot) || f.Parameter!=(f.Slot==3?10:4) || Math.Abs(f.Raw-f.Percent/100f)>.002)
                throw new IOException("Sai hồ sơ Feedback.");
        }
        ClearMarks();ClearRepeats();
        marks.AddRange(b.Times);repeats.AddRange(b.Feedback);
        autoRack=true;
    }

    // Commit only read-back changes from this Live journal, never unrelated console edits.
    public async Task KeepAutoFx(bool consent,CancellationToken ct)
    {
        if(!consent || busy || !Pending)throw new IOException("Cần duyệt giữ phiên FX.");
        using var hold=Guard();
        var b=Backup();
        if(b.Ready==null)throw new IOException("Cần hoàn tất thiết lập trước.");
        var expected=new Dictionary<string,FxNumber>(b.Ready);
        var sends=new HashSet<string>();
        foreach(var change in changed)
        {
            if(change.Shared is {} clock)expected[clock.To.Key]=new(clock.To.Raw);
            if(change.Repeat is {} repeat)expected[repeat.To.Key]=new(repeat.To.Raw);
            if(change.FxReason!=null && change.Send!=change.NextSend)
            {
                expected[change.SendKey]=new(change.NextSend);
                sends.Add(change.SendKey);
            }
        }
        var actual=await CaptureSetup(b.Channels,ct);
        foreach(var key in sends)
            if(actual.TryGetValue(key,out var got) && !got.Integer && expected[key].Value>0 &&
               Math.Abs(got.Value-expected[key].Value)<=.0011)expected[key]=got;
        EqualSetup(expected,actual);
        ct.ThrowIfCancellationRequested();
        Persist(b with{Ready=actual});
        changed.Clear();Save();armed=false;
    }

    public async Task RestoreSetup(bool consent,Action<string> progress,CancellationToken ct)
    {
        if(!consent || Pending || busy)throw new IOException("Kết thúc phối âm và xác nhận khôi phục FX.");
        using var hold=Guard();
        var b=Backup();
        await wire.Identify(ct);
        if(b.Ready!=null)EqualSetup(b.Ready,await CaptureSetup(b.Channels,ct));
        busy=true;armed=false;autoRack=false;
        try
        {
            for(int s=1;s<=4;s++)
            {
                int current=await EffectType(s,ct);
                if(current!=AutoFxMap.Program(s) && current!=b.Initial[$"/fx/{s}/type"].Value)
                    throw new IOException($"FX {s} đã bị đổi bên ngoài.");
            }
            Persist(b with{Ready=null});
            await SilenceReturns(ct);
            async Task Restore(string key)=>await PutChecked(key,b.Initial[key],ct,true);
            for(int s=1;s<=4;s++)
            {
                progress($"Khôi phục FX {s}/4…");
                await wire.Identify(ct);
                await Restore($"/fx/{s}/type");
                int type=await ConfirmProgram(s,ct);
                for(int p=1;p<=AutoFxMap.Counts[type];p++)await Restore(AutoFxMap.Key(s,p));
                foreach(int n in b.Channels)
                {
                    await Restore(TapKey(n,s));await Restore(RackKey(n,s));
                }
                await Restore($"/rtn/{s}/mix/fader");
                await Restore($"/fxsend/{s}/mix/fader");
            }
            var muted=await CaptureSetup(b.Channels,ct);
            for(int s=1;s<=4;s++)muted[ReturnKey(s)]=b.Initial[ReturnKey(s)];
            EqualSetup(b.Initial,muted);
            await ReturnState(b.Initial,ct);
            EqualSetup(b.Initial,await CaptureSetup(b.Channels,ct));
            if(SetupPath!=null)File.Delete(SetupPath);
            setupBackup=null;ClearMarks();ClearRepeats();
            progress("Đã xác minh cấu hình gốc của cả 4 FX.");
        }
        finally{busy=false;}
    }
}
