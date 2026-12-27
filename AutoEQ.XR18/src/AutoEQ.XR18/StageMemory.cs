using AutoEQ.Domain;
using System.Text.Json;
namespace AutoEQ.XR18;

// Observations only. A profile can never authorize a write or supply its frequency.
public sealed class StageMemory
{
    public sealed record Entry(ShieldRoute Route,double Hz,int Count);
    readonly string file;
    Entry[] entries;
    public StageMemory(string folder,string mixer,int stage)
    {
        if(stage is <1 or >8)throw new ArgumentOutOfRangeException(nameof(stage));
        var id=Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(mixer));
        file=Path.Combine(folder,"Stages",$"{id}-{stage}.json");
        entries=File.Exists(file)?JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(file))??[]:[];
        if(entries.Any(e=>e?.Route==null || e.Count<1 || !(e.Hz is >=110 and <=12500)))
            throw new IOException("Hồ sơ sân khấu không hợp lệ.");
    }
    public IReadOnlyList<Entry> Read()=>Volatile.Read(ref entries);
    public int Prior(ShieldRoute route,double hz)=>Read().FirstOrDefault(x=>x.Route==route &&
        Math.Abs(Math.Log2(x.Hz/hz))<=1d/24)?.Count??0;
    public void Remember(ShieldRoute route,double hz)
    {
        if(!(hz is >=110 and <=12500))throw new ArgumentOutOfRangeException(nameof(hz));
        var old=entries.FirstOrDefault(x=>x.Route==route && Math.Abs(Math.Log2(x.Hz/hz))<=1d/24);
        var next=entries.Where(x=>x!=old).Prepend(new Entry(route,old?.Hz??hz,Math.Min(9999,old?.Count??0)+1)).Take(256).ToArray();
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp=file+"."+Guid.NewGuid()+".tmp";
        File.WriteAllText(tmp,JsonSerializer.Serialize(next));
        File.Move(tmp,file,true);
        Volatile.Write(ref entries,next);
    }
    public Peq Suggest(ShieldRoute route,ToneEvidence tone)
    {
        if(route.Usb!=tone.Usb || !tone.Rising || tone.Musical || !(tone.Growth>=6 && tone.Contrast>=22 && tone.Db>=-35))
            throw new IOException("Đỉnh chưa đủ bằng chứng để cắt.");
        var cut=FeedbackEq.Filter(tone.Hz,1);
        bool strong=tone.Growth>=10 && tone.Contrast>=28;
        return cut with {Gain=strong || Prior(route,tone.Hz)>0?-1:-.5,Q=tone.Contrast>=32?7.5:6.5};
    }
}
