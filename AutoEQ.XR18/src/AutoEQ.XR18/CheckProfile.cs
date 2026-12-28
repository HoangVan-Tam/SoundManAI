using System.Text.Json;
using AutoEQ.Domain;
namespace AutoEQ.XR18;
public sealed record CheckLock(int Channel,LiveControl Key);
public sealed record CheckProfile(string Band,string Venue,int Stage,int Rta,int Main,int Delay,int Fx,
    int[] Channels,Instrument[] Roles,ShieldRoute[] Paths,CheckLock[] Locks)
{
    // Physical CH 01–16, independent of the subset selected for soundcheck.
    public string[] ChannelNames {get;init;}=Enumerable.Repeat("",16).ToArray();
    public void Validate()
    {
        if(ChannelNames is not {Length:16} || !ChannelNames.All(ChannelIdentity.ValidName))
            throw new IOException("Tên kênh không hợp lệ.");
        if(string.IsNullOrWhiteSpace(Band) || string.IsNullOrWhiteSpace(Venue) || Stage is <1 or >8 ||
            Delay is <0 or >100 || Fx is <0 or >4 || Channels.Length==0 || Channels.Any(n=>n is <1 or >16) ||
            !Channels.SequenceEqual(Channels.Distinct().Order()) || Roles.Length!=Channels.Length ||
            Roles.Any(k=>!Enum.IsDefined(k)) || Locks.Any(k=>!Enum.IsDefined(k.Key) || k.Channel is <1 or >22 ||
            k.Channel>16 && k.Key!=LiveControl.Protection))throw new IOException("Kiểm tra tên ban nhạc, địa điểm và cấu hình.");
        ShieldRoute.Validate(Paths,Channels,Rta,Main);
    }
    public static string DirectoryFor(string folder,bool demo)=>Path.Combine(folder,"Soundcheck",demo?"Demo":"XR18");
    public static string FileFor(string folder,bool demo,string band,string venue,int stage)
    {
        var key=System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[]{band,venue,stage.ToString()}));
        return Path.Combine(DirectoryFor(folder,demo),Convert.ToHexString(key)+".json");
    }
    public void Save(string folder,bool demo)
    {
        Validate();
        var file=FileFor(folder,demo,Band,Venue,Stage);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp=file+Guid.NewGuid()+".tmp";
        File.WriteAllText(tmp,JsonSerializer.Serialize(this));
        File.Move(tmp,file,true);
    }
    public static CheckProfile Load(string folder,bool demo,string band,string venue,int stage)
    {
        var file=FileFor(folder,demo,band,venue,stage);
        if(!File.Exists(file))throw new IOException("Chưa lưu hồ sơ cho tên ban nhạc, địa điểm và sân khấu này.");
        var p=JsonSerializer.Deserialize<CheckProfile>(File.ReadAllText(file))??throw new IOException("Hồ sơ rỗng.");
        if(p.Band!=band || p.Venue!=venue || p.Stage!=stage)throw new IOException("Sai hồ sơ.");
        p.Validate();return p;
    }
}

public sealed partial class BandDesk
{
    public double[] CheckLevels(BandSource[] sources)=>sources.Select(s=>
        s.Level+BandLevels.Db(last[s.Channel].Fader)-s.Kind.Offset()).ToArray();

    public static string Balance(BandSource[] rows,double[] before,double[] after)
    {
        if(rows.Length!=before.Length || rows.Length!=after.Length || rows.Length==0 ||
            !before.Concat(after).All(double.IsFinite))throw new IOException("Thiếu dữ liệu cân bằng.");
        if(rows.Length<2)return "Một nguồn • chưa so sánh được cân bằng.";
        double Reference(double[] levels)
        {
            var leads=rows.Zip(levels).Where(x=>x.First.Kind==Instrument.Lead).Select(x=>x.Second).ToArray();
            return leads.Length>0?leads.Average():levels.Average();
        }
        double a=Reference(before),b=Reference(after);
        return "Lệch so với mốc vai trò (USB + Fader, ước tính)   •   "+
            string.Join("   |   ",rows.Select((r,i)=>$"CH {r.Channel:00} {before[i]-a:+0.0;-0.0;0} → {after[i]-b:+0.0;-0.0;0} dB"))+
            (after.Any(x=>Math.Abs(x-b)>3)?"   •   Nghe lại kênh lệch trên 3 dB.":"   •   Trong khoảng ±3 dB.");
    }
}
