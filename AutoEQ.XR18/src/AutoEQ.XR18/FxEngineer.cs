using AutoEQ.Domain;
namespace AutoEQ.XR18;

public sealed record FxPreset(string Artist,Genre Genre,Instrument Role,VoiceSpace Space,int Slot)
{
    void Validate()
    {
        if(string.IsNullOrWhiteSpace(Artist) || Artist.Length>60 || !Enum.IsDefined(Genre) || !Enum.IsDefined(Space) ||
            Slot is <1 or >4 || Role is not (Instrument.Lead or Instrument.Backing or Instrument.Speech))
            throw new IOException("Kiểm tra tên, thể loại, kênh hát hoặc MC và FX 1–4.");
    }
    static string FileName(string folder,bool demo,string name,Genre genre)=>Path.Combine(
        CheckProfile.DirectoryFor(folder,demo),"VocalFX",Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))+"-"+genre+".json");
    public void Save(string folder,bool demo)
    {
        Validate();
        var file=FileName(folder,demo,Artist,Genre);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp=file+Guid.NewGuid()+".tmp";
        File.WriteAllText(tmp,System.Text.Json.JsonSerializer.Serialize(this));File.Move(tmp,file,true);
    }
    public static FxPreset Load(string folder,bool demo,string name,Genre genre)
    {
        var file=FileName(folder,demo,name,genre);
        if(!File.Exists(file))throw new IOException("Chưa lưu FX cho tên và thể loại này.");
        var p=System.Text.Json.JsonSerializer.Deserialize<FxPreset>(File.ReadAllText(file));
        if(p==null || p.Artist!=name || p.Genre!=genre)throw new IOException("Sai hồ sơ FX.");
        p.Validate();return p;
    }
}

public sealed partial class BandDesk
{
    readonly Dictionary<int,int> fxTrend=[];
    readonly Dictionary<int,float> fxOrigin=[];
    bool fxOnly;
    public async Task StepFx(FxCue[] cues,bool reserve,Action checkReserve,CancellationToken token)
    {
        if(!armed || busy || frozen || !fxOnly || !reserve || cues.Select(x=>x.Channel).Distinct().Count()!=cues.Length)
            throw new IOException("Chưa duyệt FX hoặc thiếu dự phòng. Kiểm tra lại.");
        armed=false;approved=false;plan.Clear();
        token.ThrowIfCancellationRequested();
        if(cues.Length!=fxOrigin.Count)throw new IOException("Danh sách mic đã thay đổi.");
        foreach(var cue in cues)
        {
            int n=cue.Channel;
            if(!fxOrigin.TryGetValue(n,out float origin) || !(cue.Target is >=-30 and <=-18) || !Enum.IsDefined(cue.Activity))
                throw new IOException("Mốc FX không hợp lệ.");
            var c=last[n];
            bool mc=c.Source.Kind==Instrument.Speech;
            int sign=cue.Activity==VocalActivity.Unknown?0:mc || cue.Activity==VocalActivity.Speech?-1:1;
            int prior=fxTrend.GetValueOrDefault(n);
            int count=fxTrend[n]=Math.Sign(prior)==sign?Math.Clamp(prior+sign,-2,2):sign;
            if(Math.Abs(count)<2 || Locked(n,LiveControl.Fx) || origin==0)continue;
            double baseline=BandLevels.Db(origin),now=BandLevels.Db(c.Send);
            if(baseline is < -45 or > -10)continue;
            int writes=changed.Count(h=>h.Source.Channel==n && h.Slot==c.Slot && h.Send!=h.NextSend);
            if(writes>=24)continue;
            double song=Math.Clamp(cue.Target,baseline-3,baseline);
            double goal=sign<0?Math.Max(baseline-6,song-3):song;
            // Only a positive singing decision can restore a previously lowered send.
            double delta=goal-now;
            if(Math.Abs(delta)<.35 || delta>0 && (afterAlarm || sign<0 || mc || writes==0))continue;
            if(sign<0 && writes>=22 && !mc)continue;
            var next=Math.Min(origin,BandLevels.Raw(now+Math.Clamp(delta,sign<0?-3:-1,1.5)));
            if(next==c.Send)continue;
            string why=sign<0?(mc?"MC • giảm vang":"Đang nói • giảm vang"):
                delta>0?"Hát lại • phục hồi vang":"Đang hát • giảm theo mốc phòng";
            plan.Add((c with{NextSend=next,FxReason=why},wire.Controller(c.Source),null));
        }
        if(plan.Count>0)
        {
            if(plan.Any(p=>p.change.NextSend>p.change.Send))checkReserve();
            approved=true;
            await CommitBatch(true,_=>{},token,true);
            foreach(var (c,_,_) in plan)
            {
                float actual=await wire.Read(c.SendKey,false,token);
                if(!float.IsFinite(actual) || Math.Abs(actual-c.NextSend)>.0011 || actual>fxOrigin[c.Source.Channel]+.0011)
                    throw new IOException("FX đọc lại không khớp. Kiểm tra bàn.");
                last[c.Source.Channel]=c with{Send=actual,NextSend=actual};
            }
        }
        LiftStatus=afterAlarm?"Sau hú • không phục hồi vang":plan.Count==0?"Giữ FX • theo dõi nói và hát":"Đã đọc lại FX Send";
        armed=true;
    }
}
