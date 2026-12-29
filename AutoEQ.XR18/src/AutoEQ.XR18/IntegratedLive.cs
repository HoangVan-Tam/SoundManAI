using AutoEQ.Domain;
namespace AutoEQ.XR18;

public sealed partial class BandDesk
{
    bool integrated;
    int integratedRound;

    public async Task CheckIntegratedInputs(BandSource[] sources,ShieldRoute[] routes,int rta,int main,StageMemory memory,CancellationToken ct)
    {
        if(Pending || busy || !sources.Any(s=>s.Kind is Instrument.Lead or Instrument.Backing or Instrument.Speech))
            throw new IOException("Kiểm tra mic và phiên trước.");
        try
        {
            // Exercise the same read-only checks as the final arm, before replacing any FX.
            await ArmProtected(sources,0,routes,rta,main,true,ct,true,memory);
        }
        finally
        {
            armed=false;approved=false;plan.Clear();ClearShield();
        }
    }

    public async Task ArmIntegrated(BandSource[] sources,ShieldRoute[] routes,int rta,int main,
        bool consent,StageMemory memory,CancellationToken ct)
    {
        armed=false;
        var vocals=sources.Where(s=>s.Kind is Instrument.Lead or Instrument.Backing or Instrument.Speech).ToArray();
        if(!consent || Pending || !coordinated || memory==null || vocals.Length==0 ||
           vocals.Any(v=>!routes.Any(r=>r.Mic==v.Channel)) ||
           !rackStart.Keys.Select(k=>k.Channel).Distinct().Order().SequenceEqual(vocals.Select(s=>s.Channel).Order()))
            throw new IOException("Đo và duyệt lại toàn bộ FX, mic và đường chống hú.");
        await VerifyRack(ct);
        // Slot zero keeps the legacy balance algorithm away from all four FX sends.
        await ArmProtected(sources,0,routes,rta,main,true,ct,true,memory);
        armed=false;
        foreach(var v in vocals)fxOrigin.Add(v.Channel,rackStart[(v.Channel,1)]);
        masking.Clear();underTarget.Clear();recovered.Clear();SmartStatus="";
        integratedRound=0;integrated=true;armed=true;
    }

    public async Task StepIntegrated(BandSource[] sources,Dynamics[] stats,double mainPeak,double roomPeak,
        FxCue[] cues,Genre genre,FxAcoustics env,VoiceSpace[] spaces,Action guard,CancellationToken ct)
    {
        if(!integrated || !armed || busy || frozen || !coordinated || spaces.Length!=16 ||
           !Enum.IsDefined(genre) || cues.Any(c=>!Enum.IsDefined(c.Activity)) ||
           !cues.Select(c=>c.Channel).Order().SequenceEqual(fxOrigin.Keys.Order()))
            throw new IOException("Kiểm tra phiên phối âm và danh sách mic.");
        ct.ThrowIfCancellationRequested();
        if(mainPeak is not (>=-60 and <=-12) || roomPeak is not (>=-65 and <=-12) ||
           sources.Any(s=>!double.IsFinite(s.Peak) || s.Peak> -12 || s.Peak<s.Level))
        {
            PauseLive();plan.Clear();LiftStatus="Giữ toàn bộ • kiểm tra đỉnh và tín hiệu Main / RTA.";return;
        }
        if(smart is {Strength:0})
        {
            PauseLive();plan.Clear();SmartStatus=LiftStatus="Chỉ giám sát • vẫn dò hú";return;
        }
        int first=changed.Count;
        try
        {
            await VerifyRack(ct);
            foreach(var c in last.Values)
            {
                if(await wire.Read(c.FaderKey,false,ct)!=c.Fader ||
                   await wire.Read(c.Root+"/mix/on",true,ct)!=1 || await wire.Read(c.Root+"/mix/lr",true,ct)!=1)
                    throw new IOException($"{c.Source.Label} đã đổi fader, mute hoặc Main. Dừng phối âm.");
            }
            integratedRound++;
            await StepMix(sources,_=>{},ct,mainPeak,roomPeak,guard,stats,true,cues);
            var mix=changed.Skip(first).ToArray();
            var hold=mix.Where(c=>c.Timing!=null || c.NextFader>c.Fader ||
                c.Threshold is {} t && Relaxes(t) || c.Before!=null && c.Source.Excess<0)
                .Select(c=>c.Source.Channel).Where(fxOrigin.ContainsKey).ToHashSet();
            string summary=$"EQ {mix.Count(c=>c.Before!=null)} • Fader {mix.Count(c=>c.NextFader!=c.Fader)} • "+
                $"Nén / Gate {mix.Count(c=>c.Threshold!=null || c.Timing!=null)}";
            ct.ThrowIfCancellationRequested();
            await RunRack(cues,genre,env,guard,ct,spaces,hold);
            LiftStatus=summary+" • "+LiftStatus+(hold.Count>0?" • hoãn tăng FX sau chỉnh kênh":"");
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested && changed.Count==first)
        {
            // A detector alarm can interrupt polling. With no pending write the
            // protection handler can safely take ownership of this session.
            PauseLive();armed=true;
            throw;
        }
        catch
        {
            armed=false;
            throw;
        }
    }
}
