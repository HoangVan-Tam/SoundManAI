using AutoEQ.Domain;
namespace AutoEQ.XR18;

// Relative preferences, never raw gain or OSC values. Zero strength freezes mix writes.
public sealed record SmartMix(int Voice=1,int Music=0,int Space=0,int Bass=0,int Strength=70)
{
    public void Validate()
    {
        if(new[]{Voice,Music,Space,Bass}.Any(v=>v is <-3 or >3) || Strength is <0 or >100)
            throw new ArgumentOutOfRangeException(nameof(Strength));
    }
    public double Weight=>Strength/100d;
    public double Wet(double goal,double ceiling)=>Math.Min(ceiling,goal+Space*Weight);
    public double Target(Instrument role)=>role.Offset()+
        Math.Clamp(Music-Voice+(role is Instrument.Bass or Instrument.Kick?Bass:0),-4,4)*Weight;
    public int StableRounds=>Strength<40?4:Strength<80?3:2;
    public int MaxCuts=>Strength<40?1:Strength<80?2:3;
    public bool AllowsEq(BandSource source)
    {
        // Do not turn a tonal preference into fabricated evidence for an EQ change.
        double preference=source.Kind is Instrument.Bass or Instrument.Kick?Bass:
            source.Kind is Instrument.Lead or Instrument.Backing?Voice:Music;
        return Math.Abs(source.Excess)>=3+(1-Weight)+Math.Max(0,Math.Sign(source.Excess)*preference)*Weight*.5;
    }
}

public sealed partial class BandDesk
{
    SmartMix? smart;
    readonly Dictionary<int,int> masking=[],underTarget=[];
    readonly HashSet<int> recovered=[];
    public string SmartStatus {get;private set;}="";
    public void SetSmartMix(SmartMix options)
    {
        options.Validate();
        if(smart==options)return;
        smart=options;
        masking.Clear();underTarget.Clear();
    }

    void SmartPriority(BandSource[] sources,FxCue[] cues,bool safe,SmartMix options)
    {
        var leads=sources.Where(s=>s.Kind==Instrument.Lead && s.Level>=-55 &&
            cues.Any(c=>c.Channel==s.Channel && !c.Pause && c.Activity==VocalActivity.Singing)).ToArray();
        double Level(BandSource s)=>s.Level+BandLevels.Db(last[s.Channel].Fader);
        bool singing=leads.Length>0;
        double voice=singing?leads.Average(Level):double.NaN;
        bool rest=cues.Length>0 && cues.All(c=>c.Pause || c.Activity==VocalActivity.Speech);
        restRounds=rest?Math.Min(2,restRounds+1):0;
        SmartStatus=singing?"Đang so mức hát chính với nhạc nền":rest?"Giọng đang nghỉ":"Chờ giọng hát rõ";
        foreach(var s in sources)
        {
            int n=s.Channel;
            if(s.Kind is Instrument.Unknown or Instrument.Lead or Instrument.Speech or Instrument.Backing)continue;
            var c=last[n];
            // Use a single reversible path for accompaniment faders, preserving other EQ/FX edits.
            for(int i=plan.Count-1;i>=0;i--)
            {
                var (edit,controller,eq)=plan[i];
                if(edit.Source.Channel!=n || edit.NextFader==edit.Fader)continue;
                if(eq==null && edit.NextSend==edit.Send && edit.Timing==null && edit.Threshold==null)plan.RemoveAt(i);
                else plan[i]=(edit with{NextFader=edit.Fader},controller,eq);
            }
            if(afterAlarm || !safe || Locked(n,LiveControl.Fader) || s.Level< -55 || c.Fader==0)
            {
                masking.Remove(n);underTarget.Remove(n);continue;
            }
            double error=Level(s)-voice-options.Target(s.Kind);
            masking[n]=error>2?Math.Min(4,masking.GetValueOrDefault(n)+1):0;
            underTarget[n]=error < -3?Math.Min(2,underTarget.GetValueOrDefault(n)+1):0;
            bool restore=ducked.TryGetValue(n,out var original);
            if(restore && original.Reduced!=c.Fader){ducked.Remove(n);continue;}
            bool harmful=restore && underTarget[n]>=2;
            if(restore)
            {
                if(!harmful && restRounds<2)continue;
                if(original.Original<=c.Fader || BandLevels.Db(original.Original)-BandLevels.Db(c.Fader)>.6)continue;
            }
            else if(masking[n]<options.StableRounds || recovered.Contains(n) || BandLevels.Db(c.Fader)<-44.5 ||
                changed.Count(x=>x.Priority && x.Source.Channel==n && x.NextFader<x.Fader)>=options.MaxCuts)continue;
            if(plan.Any(x=>x.change.Source.Channel==n && x.eq!=null))continue;
            plan.RemoveAll(x=>x.change.Source.Channel==n);
            float target=restore?original.Original:BandLevels.Raw(BandLevels.Db(c.Fader)-.5);
            plan.Add((c with{Source=s,Before=null,After=null,NextFader=target,Priority=true},wire.Controller(s),null));
            if(harmful)recovered.Add(n);
            SmartStatus=s.Label+(harmful?" • Nhạc quá nhỏ, trả lại 0,5 dB và ngừng hạ":restore?
                " • Giọng nghỉ, trả lại mức nhạc":" • Nhạc lấn lời, hạ 0,5 dB");
        }
    }
}
