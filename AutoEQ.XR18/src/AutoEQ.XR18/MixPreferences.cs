using AutoEQ.Domain;
using System.Text.Json;

namespace AutoEQ.XR18;

public sealed record MixPreferences(int Sessions,Dictionary<Genre,int> Styles,
    Dictionary<Instrument,double> Levels,Dictionary<Instrument,int> Counts)
{
    public static MixPreferences Empty()=>new(0,[],[],[]);
    public Genre? Preferred=>Styles.Count==0?null:Styles.OrderByDescending(k=>k.Value).ThenBy(k=>k.Key).First().Key;
    public MixPreferences Learn(bool approved,Genre style,IEnumerable<(Instrument Role,double Db)> channels)
    {
        if(!approved)return this;
        var groups=channels.Where(c=>Enum.IsDefined(c.Role) && c.Role!=Instrument.Unknown && c.Db is >=-45 and <=0)
            .GroupBy(c=>c.Role).ToArray();
        if(groups.Length==0 || !Enum.IsDefined(style))return this;
        var next=new MixPreferences(Sessions+1,new(Styles),new(Levels),new(Counts));
        next.Styles[style]=Styles.GetValueOrDefault(style)+1;
        foreach(var g in groups)
        {
            int n=Counts.GetValueOrDefault(g.Key);
            next.Levels[g.Key]=(Levels.GetValueOrDefault(g.Key)*n+g.Average(x=>x.Db))/(n+1);
            next.Counts[g.Key]=n+1;
        }
        return next;
    }

    public static string FileName(string folder,bool demo,string band,string venue)
    {
        var id=System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[]{band.Trim(),venue.Trim()}));
        return Path.Combine(CheckProfile.DirectoryFor(folder,demo),"taste-"+Convert.ToHexString(id)+".json");
    }

    public static MixPreferences Load(string path)
    {
        if(!File.Exists(path))return Empty();
        var p=JsonSerializer.Deserialize<MixPreferences>(File.ReadAllText(path));
        if(p is not {Styles:not null,Levels:not null,Counts:not null,Sessions:>0} ||
            p.Styles.Any(x=>!Enum.IsDefined(x.Key) || x.Value<=0) ||
            p.Levels.Any(x=>!Enum.IsDefined(x.Key) || x.Value is not (>=-45 and <=0) || p.Counts.GetValueOrDefault(x.Key)<=0))
            throw new InvalidDataException("Dữ liệu sở thích không hợp lệ.");
        return p;
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(temp,JsonSerializer.Serialize(this));File.Move(temp,path,true);}
        finally{File.Delete(temp);}
    }
}
