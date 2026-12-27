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
        string Explain(BandChange x)
        {
            if(x.Repeat!=null || x.Shared!=null || x.FxReason!=null)return x.Display;
            var source=x.Source;
            string why=x.Shield!=null?"Đỉnh hẹp tăng liên tục, đã xác nhận":
                x.Timing!=null?$"Ba lượt lệch cùng hướng so với mốc {source.Kind.Name()}":
                x.Threshold is {} t?t.Gate?(t.After>t.Before?"Giảm tiếng lọt lúc nghỉ":"Giữ phần âm nhỏ của nguồn"):
                    (t.After<t.Before?"Nén sớm hơn để giữ đỉnh":"Nén muộn hơn để giữ độ động"):
                source.Excess<0?$"Phòng thiếu {-source.Excess:F1} dB qua ba lượt":$"Phòng dư {source.Excess:F1} dB liên tiếp";
            if(x.Shield==null && x.Threshold==null && x.Timing==null)
            {
                if(x.Before==null)why="Theo mốc vai trò";
                if(x.NextFader!=x.Fader)why+=x.NextFader>x.Fader?" • mức dưới mốc vai trò":" • mức lấn giọng chính";
                if(x.NextSend!=x.Send)why+=x.NextSend>x.Send?" • thiếu vang":" • dư vang";
            }
            return x.Display+"   •   "+why;
        }
        var rack=rackNow.Where(x=>x.Key.Channel==n && x.Value>0).OrderBy(x=>x.Key.Slot).Select(x=>$"{x.Key.Slot}").ToArray();
        string send=rackNow.ContainsKey((n,1))?(rack.Length==0?"Tắt":"FX "+string.Join("+",rack)):c.Slot==0?"—":BandLevels.Label(c.Send);
        return new(BandLevels.Label(c.Fader),send,
            Threshold(false),Threshold(true),filter,string.Join("\n",edits.Take(3).Select(Explain)));
    }
    public string BusCut(int bus)=>changed.LastOrDefault(x=>x.Shield?.Route.Bus==bus)?.Shield is {} hit?
        $"{hit.Hz:F0} Hz {hit.Gain:0.#} dB":"";
}
