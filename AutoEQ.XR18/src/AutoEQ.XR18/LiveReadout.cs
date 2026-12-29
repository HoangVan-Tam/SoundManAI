using AutoEQ.Domain;

namespace AutoEQ.XR18;

// Detached values for the UI. Never expose the mutable baseline used by write guards.
public sealed record LiveReadout(float Fader,EqState Eq,double? Compressor,double? Ratio,
    double? Makeup,double? Gate,double? Range,float?[] Sends)
{
    public string EqLabel
    {
        get
        {
            if(Eq.Values["on"]!=1)return "Tắt";
            return string.Join(" · ",Enumerable.Range(1,4).Where(i=>Eq.Type(i)==2 && !Eq.Flat(i))
                .Select(i=>Eq.Band(i)).Select(b=>$"{b.Hz:0} Hz {b.Gain:+0.#;-0.#;0} dB"));
        }
    }
    public bool CanPlot(int i)=>Eq.Type(i)==2 && Eq.Band(i) is {Hz:>=20 and <=20000,Gain:>=-6 and <=2,Q:>=.5 and <=8};
}

public sealed partial class BandDesk
{
    public long DisplayRevision {get;private set;}
    public LiveReadout? ReadLive(int channel)
    {
        if(!last.TryGetValue(channel,out var state) || !eqBaseline.TryGetValue(channel,out var eq))return null;
        var comp=processors.GetValueOrDefault((channel,false));
        var gate=processors.GetValueOrDefault((channel,true));
        var sends=new float?[4];
        for(int slot=1;slot<=4;slot++)
            if(rackNow.TryGetValue((channel,slot),out var value))sends[slot-1]=value;
            else if(state.Slot==slot)sends[slot-1]=state.Send;
        return new(state.Fader,eq.Copy(),comp?.Db(comp.Before),comp==null?null:ratios[comp.Ratio],
            comp==null?null:24d*comp.Range,gate?.Db(gate.Before),gate==null?null:3+57d*gate.Range,sends);
    }
}
