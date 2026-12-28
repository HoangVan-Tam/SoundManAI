using AutoEQ.Domain;
namespace AutoEQ.XR18;

public sealed partial class BandDesk
{
    readonly Dictionary<int,int> masked=[],wetStreak=[];
    // Separate from tone correction: a loud instrument need not have a spectral defect.
    void PlanVoiceBalance(BandSource[] active,double aim,Func<BandSource,double> output)
    {
        bool lead=active.Any(s=>s.Kind==Instrument.Lead && s.Voice!=null);
        foreach(var s in active)
        {
            int n=s.Channel;
            var c=last[n] with{Source=s,Before=null,After=null};
            var history=changed.Where(x=>x.Source.Channel==n && x.Shield==null && x.Threshold==null && x.Timing==null).ToArray();
            var loud=lead && s.Kind!=Instrument.Lead && output(s)>aim+s.Kind.Offset()+3;
            masked[n]=loud?Math.Min(2,masked.GetValueOrDefault(n)+1):0;
            double f=BandLevels.Db(c.Fader),send=BandLevels.Db(c.Send);
            if(masked[n]>=2 && f>=-44.5 && !Locked(n,LiveControl.Fader) && history.Count(x=>x.Fader!=x.NextFader)<3)
                c=c with{NextFader=BandLevels.Raw(f-.5)};
            bool wet=s.Voice!=null && c.Slot>0 && send>s.Voice.Wet(s.Kind)+.5;
            wetStreak[n]=wet?Math.Min(2,wetStreak.GetValueOrDefault(n)+1):0;
            if(wetStreak[n]>=2 && !Locked(n,LiveControl.Fx) && history.Count(x=>x.Send!=x.NextSend)<3)
                c=c with{NextSend=BandLevels.Raw(send-1)};
            if(c.NextFader==c.Fader && c.NextSend==c.Send)continue;
            int index=plan.FindIndex(p=>p.change.Source.Channel==n && p.eq!=null);
            if(index<0)plan.Add((c,wire.Controller(s),null));
            else
            {
                var p=plan[index];
                plan[index]=(p.change with{NextFader=c.NextFader,NextSend=c.NextSend},p.desk,p.eq);
            }
        }
    }
}

public sealed record SingerProfile(string Name,Instrument Role,VoiceSpace Space,VoiceSample Reference)
{
    static string PathFor(string folder,bool demo,string name)
    {
        if(string.IsNullOrWhiteSpace(name) || name.Length>60)throw new IOException("Nhập tên ca sĩ.");
        return Path.Combine(CheckProfile.DirectoryFor(folder,demo),"Voices",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))+".json");
    }
    void Validate()
    {
        if(Role is not (Instrument.Lead or Instrument.Backing) || !Enum.IsDefined(Space) || Reference==null ||
            !(Reference.Pitch is >=70 and <=580))throw new IOException("Hồ sơ chưa có giọng hát hợp lệ.");
    }
    public void Save(string folder,bool demo)
    {
        Validate();
        var path=PathFor(folder,demo,Name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp=path+Guid.NewGuid()+".tmp";
        File.WriteAllText(temp,System.Text.Json.JsonSerializer.Serialize(this));
        File.Move(temp,path,true);
    }
    public static SingerProfile? Match(string folder,bool demo,VoiceSample sample)
    {
        string dir=Path.GetDirectoryName(PathFor(folder,demo,"sample"))!;
        if(!Directory.Exists(dir) || sample.Pitch is not (>=70 and <=580))return null;
        var ranked=new List<(double Score,SingerProfile Singer)>();
        foreach(var file in Directory.EnumerateFiles(dir,"*.json"))
        {
            try
            {
                var p=System.Text.Json.JsonSerializer.Deserialize<SingerProfile>(File.ReadAllText(file));
                if(p==null || PathFor(folder,demo,p.Name)!=file)continue;
                p.Validate();
                var v=p.Reference;
                double score=Math.Abs(Math.Log2(v.Pitch/sample.Pitch))*4+Math.Abs(v.Body-sample.Body)/8+
                    Math.Abs(v.Presence-sample.Presence)/8+Math.Abs(v.Crest-sample.Crest)/10;
                if(double.IsFinite(score))ranked.Add((score,p));
            }
            catch(Exception e) when(e is IOException or System.Text.Json.JsonException){ }
        }
        var top=ranked.OrderBy(x=>x.Score).Take(2).ToArray();
        return top.Length==0 || top[0].Score>1.5 || top.Length==2 && top[1].Score-top[0].Score<.4?null:top[0].Singer;
    }

    public static SingerProfile Load(string folder,bool demo,string name)
    {
        var file=PathFor(folder,demo,name);
        if(!File.Exists(file))throw new IOException("Chưa có hồ sơ ca sĩ này.");
        var p=System.Text.Json.JsonSerializer.Deserialize<SingerProfile>(File.ReadAllText(file));
        if(p==null || p.Name!=name)throw new IOException("Sai hồ sơ giọng.");
        p.Validate();return p;
    }
}
