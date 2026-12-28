using AutoEQ.Domain;

namespace AutoEQ.XR18;

public sealed partial class BandDesk
{
    // Simulate the reverse walk in memory before changing any parameter.
    // Undo still checks the live value again immediately before each write.
    async Task CheckRecovery(CancellationToken token)
    {
        var values=new Dictionary<string,float>();
        var eqStates=new Dictionary<SpeakerPath,EqState>();
        await wire.Identify(token);
        async Task Compare(string path,float before,float after,bool integer=false)
        {
            if(before==after)return;
            if(!values.TryGetValue(path,out float actual))
                actual=await wire.Read(path,integer,token);
            if(actual!=before && (integer || actual==0 || after==0?actual!=after:Math.Abs(actual-after)>.0011))
                throw new IOException($"{path} đã đổi bên ngoài. Chưa bắt đầu hoàn tác.");
            values[path]=before;
        }
        foreach(var c in changed.AsEnumerable().Reverse())
        {
            token.ThrowIfCancellationRequested();
            if(c.Repeat is {} rep)
            {
                rep.Validate();
                await Compare(rep.From.Key,rep.From.Raw,rep.To.Raw);
            }
            if(c.Shared is {} shared)
            {
                shared.Validate();
                await Compare(shared.From.Key,shared.From.Raw,shared.To.Raw);
            }
            if(c.Timing is {} edit)await Compare(c.Root+edit.Key,edit.Before,edit.After,edit.Integer);
            if(c.Threshold is {} t)await Compare(c.Root+t.Key,t.Before,t.After);
            await Compare(c.SendKey,c.Send,c.NextSend);
            if(!c.FaderTaken || wire is not MockStrip)await Compare(c.FaderKey,c.Fader,c.NextFader);
            if(c.Before==null)continue;
            var output=c.Shield?.Route.Path??c.Source.Path;
            if(!eqStates.TryGetValue(output,out var state))
            {
                var d=c.Shield is {} hit?ProtectedDesk(hit.Route):wire.Controller(c.Source);
                state=await d.ReadAsync(token);
                if(d.RecoveryNeeded)throw new IOException("Cần phục hồi thao tác EQ dở trước khi hoàn tác bản phối.");
            }
            if(c.After==null || (!state.Same(c.After) && !state.Same(c.Before)))
                throw new IOException($"EQ {output} đã thay đổi. Chưa bắt đầu hoàn tác.");
            eqStates[output]=c.Before;
        }
    }
}
