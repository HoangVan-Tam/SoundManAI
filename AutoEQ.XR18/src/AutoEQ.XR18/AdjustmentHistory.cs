using AutoEQ.Domain;

namespace AutoEQ.XR18;

public sealed record AiAdjustment(int Step,string Target,LiveControl Control,string Parameter,
    string Before,string After,string Reason,bool Locked,bool Verified);

public sealed partial class BandDesk
{
    // A null channel includes shared effects and independent monitor buses.
    public AiAdjustment[] Adjustments(int? channel=null,Func<int,LiveControl,bool>? isLocked=null)
    {
        if(channel is <1 or >16)throw new ArgumentOutOfRangeException(nameof(channel));
        isLocked??=Locked;
        var rows=new List<AiAdjustment>();
        for(int i=changed.Count-1;i>=0;i--)
        {
            var edit=changed[i];
            bool shared=edit.Shared!=null || edit.Repeat!=null;
            int n=edit.Shield?.Route.Mic??edit.Source.Channel;
            if(channel!=null && (shared || channel!=n))continue;
            bool IsLocked(LiveControl key)
            {
                if(shared)return fxOrigin.Keys.Any(ch=>isLocked(ch,key));
                if(edit.Shield?.Route is {Bus:>0} route && isLocked(16+route.Bus,key))return true;
                return n>0 && isLocked(n,key);
            }
            rows.AddRange(Describe(edit,i+1,IsLocked));
        }
        return rows.ToArray();
    }

    internal static IEnumerable<AiAdjustment> Describe(BandChange c,int step,Func<LiveControl,bool> locked)
    {
        var source=c.Source;
        string target=c.Shield?.Route.Label??(c.Shared!=null || c.Repeat!=null?"FX chung":source.Label);
        AiAdjustment Row(LiveControl key,string name,string before,string after,string reason)=>
            new(step,target,key,name,before,after,reason,locked(key),c.Verified);
        static string Level(float raw)=>BandLevels.Label(raw)+" dB";
        static string Filter(Peq p)=>$"{p.Hz:0} Hz • {p.Gain:+0.0;-0.0;0} dB • Q {p.Q:0.##}";

        if(c.Shared is {} fx)
        {
            yield return Row(LiveControl.Fx,$"FX {fx.From.Slot} • {(fx.From.Delay?"Delay":"Decay")}",
                $"{fx.From.Ms} ms",$"{fx.To.Ms} ms",fx.From.Delay?
                "Khớp thời gian lặp với nhịp và khoảng nghỉ.":"Điều chỉnh độ dài đuôi vang theo giọng hát.");
            yield break;
        }
        if(c.Repeat is {} repeat)
        {
            yield return Row(LiveControl.Fx,$"FX {repeat.From.Slot} • Feedback P{repeat.From.Parameter}",
                $"{repeat.From.Percent}%",$"{repeat.To.Percent}%","Theo giới hạn lặp thấp nhất của các giọng dùng chung Delay.");
            yield break;
        }
        if(c.Timing is {} t)
        {
            string Format(float raw)
            {
                if(t.Control==Knob.Detector)return raw==0?"PEAK":"RMS";
                if(t.Control==Knob.Envelope)return raw==0?"LIN":"LOG";
                string unit=t.Control switch{
                    Knob.Knee=>"",Knob.Ratio=>":1",Knob.Mix=>"%",Knob.Makeup or Knob.Range=>" dB",_=>" ms"};
                return $"{TimingEdit.Decode(t.Control,raw):0.##}{unit}";
            }
            yield return Row(Enum.Parse<LiveControl>(t.Control.ToString()),
                (t.Gate?"Gate • ":"Nén • ")+t.Control.ToString().Replace("Gate",""),
                Format(t.Before),Format(t.After),$"Điều chỉnh theo đặc tính động của {source.Kind.Name()}.");
            yield break;
        }
        if(c.Threshold is {} threshold)
        {
            bool up=threshold.After>threshold.Before;
            string reason=threshold.Gate?(up?"Giảm tiếng lọt khi nghỉ.":"Giữ âm nhỏ khỏi bị cắt."):
                (up?"Nén muộn hơn để giữ độ động.":"Nén sớm hơn để giảm đỉnh tín hiệu.");
            yield return Row(threshold.Gate?LiveControl.GateThreshold:LiveControl.CompThreshold,
                threshold.Gate?"Ngưỡng Gate":"Ngưỡng nén",$"{threshold.Db(threshold.Before):0.##} dB",
                $"{threshold.Db(threshold.After):0.##} dB",reason);
            yield break;
        }
        if(c.Before is {} before && c.After is {} after)
        {
            for(int b=1;b<=before.Bands;b++)
            {
                var a=before.Band(b);
                var z=after.Band(b);
                if(a==z)continue;
                bool protect=c.Shield!=null;
                string reason=protect?"Giảm đỉnh hẹp có nguy cơ hú.":z.Gain>a.Gain?
                    $"Bù dải thiếu của {source.Kind.Name()}.":$"{source.Kind.Name()} • {source.Tone.Why}.";
                yield return Row(protect?LiveControl.Protection:LiveControl.Eq,
                    (protect?"Chống hú":"EQ")+$" • Dải {b}",Filter(a),Filter(z),reason);
            }
        }
        if(c.NextFader!=c.Fader)
        {
            string reason=c.NextFader>c.Fader?"Mức thấp hơn mốc vai trò.":"Giảm mức vượt mốc để giữ rõ giọng chính.";
            if(c.FaderTaken)reason+=" Sau đó đã chỉnh tay.";
            yield return Row(LiveControl.Fader,"Fader",Level(c.Fader),Level(c.NextFader),reason);
        }
        if(c.NextSend!=c.Send)
            yield return Row(LiveControl.Fx,$"FX Send {c.Slot}",Level(c.Send),Level(c.NextSend),
                c.FxReason??(c.NextSend>c.Send?"Bổ sung vang theo vai trò.":"Giảm vang dư theo vai trò."));
    }
}
