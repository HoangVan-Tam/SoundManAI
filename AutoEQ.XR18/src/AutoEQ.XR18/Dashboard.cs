using AutoEQ.Domain;
namespace AutoEQ.XR18;

public enum LiveControl
{
    Eq,Fader,Fx,CompThreshold,Ratio,Attack,Hold,Release,Makeup,Knee,Mix,Detector,Envelope,
    GateThreshold,GateAttack,GateHold,GateRelease,Range,Protection
}
public record StripSnapshot(string Fader,string Fx,string Compressor,string Gate,string Eq,string Explanation);
public sealed partial class BandDesk
{
    // 1..16 are strips. 17..22 are monitor EQ destinations.
    readonly HashSet<(int,LiveControl)> locks=[];
    public bool TryLock(int channel,LiveControl control)
    {
        if(!armed || busy || stage==null || channel is <1 or >22 || !Enum.IsDefined(control) ||
            (channel>16 && control!=LiveControl.Protection))return false;
        locks.Add((channel,control));
        return true;
    }
    bool Locked(int n,LiveControl key)=>locks.Contains((n,key));

    public float? ConsoleFader(int n)
    {
        if(n is <1 or >16)return null;
        if(wire is MockStrip mock && !busy)return mock.Values.GetValueOrDefault($"/ch/{n:00}/mix/fader",.5f);
        return last.TryGetValue(n,out var c)?c.Fader:null;
    }
    public bool SetPracticeFader(int n,float raw)
    {
        if(wire is not MockStrip mock || busy || Pending || armed || n is <1 or >16 ||
           !float.IsFinite(raw) || raw<BandLevels.Raw(-45) || raw>.75f)return false;
        mock.Values[$"/ch/{n:00}/mix/fader"]=raw;
        approved=false;
        return true;
    }
    public StripSnapshot? Snapshot(int n)
    {
        if(!last.TryGetValue(n,out var c))return null;
        string Threshold(bool gate)=>processors.TryGetValue((n,gate),out var t)?$"{t.Db(t.Before):0.#}":"—";
        var edits=changed.Where(x=>x.Shield is {} hit?hit.Route.Mic==n:x.Source.Channel==n).Reverse().ToArray();
        var eq=edits.FirstOrDefault(x=>x.Shield==null && x.Before!=null);
        string filter=eq==null?"Giữ":$"{eq.Source.Tone.Hz:0} Hz";
        var summary=edits.Where(x=>x.Shared==null && x.Repeat==null)
            .SelectMany(x=>Describe(x,0,key=>Locked(n,key))).Take(3)
            .Select(row=>$"{row.Parameter}  {row.Before} → {row.After}"+(row.Verified?"":" (chưa xác minh)")+
                (row.Locked?" • Đã khóa":"")+"\n"+row.Reason);
        var rack=rackNow.Where(x=>x.Key.Channel==n && x.Value>0).OrderBy(x=>x.Key.Slot).Select(x=>$"{x.Key.Slot}").ToArray();
        string send=rackNow.ContainsKey((n,1))?(rack.Length==0?"Tắt":"FX "+string.Join("+",rack)):c.Slot==0?"—":BandLevels.Label(c.Send);
        return new(BandLevels.Label(c.Fader),send,
            Threshold(false),Threshold(true),filter,string.Join("\n",summary));
    }
    public string BusCut(int bus)=>changed.LastOrDefault(x=>x.Shield?.Route.Bus==bus)?.Shield is {} hit?
        $"{hit.Hz:F0} Hz {hit.Gain:0.#} dB":"";
}
