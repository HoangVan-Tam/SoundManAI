using AutoEQ.XR18;
using Avalonia.Controls;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly bool[,] editedEq=new bool[16,4];
    readonly LiveReadout?[] liveStrips=new LiveReadout?[16];
    readonly TextBlock[] stripEq=new TextBlock[16];
    BandDesk? displayedDesk;
    long displayedRevision=-1;
    void SyncReadouts(bool force=false)
    {
        if(displayedDesk!=desk)
        {
            Array.Clear(liveStrips);
            displayedDesk=desk;
            displayedRevision=-1;
        }
        if(desk==null || (!force && displayedRevision==desk.DisplayRevision))return;
        displayedRevision=desk.DisplayRevision;
        for(int i=0;i<16;i++)
        {
            var previous=liveStrips[i];
            var next=liveStrips[i]=desk.ReadLive(i+1);
            if(next==null)continue;
            // Accept subsequent OSC movements until another AI fader readback arrives.
            if(!Demo && (force || previous?.Fader!=next.Fader))receivedFaders[i]=next.Fader;
            if(i==selected-1 && previous!=null && !previous.Eq.Same(next.Eq))
                for(int k=1;k<=4;k++)
                    if(next.Eq.Type(k)==2 && previous.Eq.Band(k)!=next.Eq.Band(k)){band=k-1;break;}
        }
    }

    string EqualizerText(int i)
    {
        var read=liveStrips[i];
        if(!Demo || !Enumerable.Range(0,4).Any(k=>editedEq[i,k]))return read?.EqLabel??"";
        return string.Join(" · ",Enumerable.Range(0,4)
            .Select(k=>editedEq[i,k] || read==null || read.Eq.Flat(k+1)?processing[i].Band(k):read.Eq.Band(k+1))
            .Where(b=>Math.Abs(b.Gain)>.001).Select(b=>$"{b.Hz:0} Hz {b.Gain:+0.#;-0.#;0} dB"));
    }

    // Build only the visual curve. Do not feed AI changes back through the manual controls.
    ChannelProcessing DisplayStrip()
    {
        int n=selected;
        var src=CurrentStrip;
        if(liveStrips[n-1] is not {} live)return src;
        bool Hand(LiveControl key)=>Demo && chosenLocks.Contains((n,key));
        var plot=new ChannelProcessing();
        for(int i=0;i<4;i++)
        {
            var eq=live.Eq.Band(i+1);
            if(Demo && (live.Eq.Flat(i+1) || editedEq[n-1,i]))plot.SetBand(i,src.Band(i));
            else if(live.Eq.Values["on"]==1 && live.CanPlot(i+1))plot.SetBand(i,eq);
        }
        plot.SetCompressor(Hand(LiveControl.CompThreshold)?src.Threshold:live.Compressor??src.Threshold,
            Hand(LiveControl.Ratio)?src.Ratio:live.Ratio??src.Ratio,
            Hand(LiveControl.Makeup)?src.Makeup:live.Makeup??src.Makeup);
        plot.SetGate(Hand(LiveControl.GateThreshold)?src.GateThreshold:live.Gate??src.GateThreshold,
            Hand(LiveControl.Range)?src.Range:live.Range??src.Range);
        return plot;
    }
}
