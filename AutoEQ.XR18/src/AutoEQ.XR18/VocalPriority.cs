using AutoEQ.Domain;
namespace AutoEQ.XR18;

public sealed partial class BandDesk
{
    readonly Dictionary<int,(float Original,float Reduced)> ducked=[];
    int singingRounds,restRounds;

    void PlanPriority(BandSource[] sources,FxCue[] cues,bool safe)
    {
        bool singing=cues.Any(c=>c.Activity==VocalActivity.Singing);
        singingRounds=singing?Math.Min(2,singingRounds+1):0;
        restRounds=!singing && cues.All(c=>c.Pause || c.Activity==VocalActivity.Speech)
            ?Math.Min(2,restRounds+1):0;
        foreach(var s in sources)
        {
            int n=s.Channel;
            if(s.Kind is Instrument.Unknown or Instrument.Lead or Instrument.Backing or Instrument.Speech ||
                Locked(n,LiveControl.Fader) || afterAlarm)continue;
            var c=last[n];
            bool restoring=ducked.TryGetValue(n,out var saved);
            if(restoring && c.Fader!=saved.Reduced){ducked.Remove(n);continue;}
            if(restoring && restRounds>=2 && safe)
                plan.RemoveAll(p=>p.change.Source.Channel==n && (p.change.Threshold!=null || p.change.Timing!=null));
            if(plan.Any(p=>p.change.Source.Channel==n))continue;
            if(restoring ? restRounds<2 || !safe :
                singingRounds<2 || s.Level< -55 || BandLevels.Db(c.Fader)< -44.5)continue;
            float target=restoring?saved.Original:BandLevels.Raw(BandLevels.Db(c.Fader)-.5);
            plan.Add((c with{Source=s,Before=null,After=null,NextFader=target,Priority=true},wire.Controller(s),null));
        }
    }
}
