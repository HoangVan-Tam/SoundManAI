using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;

namespace AutoEQ.App;

internal static class ExpertAudio
{
    public static MixSignal Measure(string[] paths,long position,int ch,Instrument role,CancellationToken ct)
    {
        var clip=ExpertClip.Read(paths,position,ch,ct);
        ct.ThrowIfCancellationRequested();
        using var model=new YamnetModel();
        var vote=model.Predict(clip.Mono);
        if(role==Instrument.Unknown)role=vote.Kind;
        return new(role,clip.Level,clip.Peak,0,0,role==vote.Kind?vote.Score:0,null,clip.Balance);
    }
}
