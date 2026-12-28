using AutoEQ.Domain;
using AutoEQ.DSP;

namespace AutoEQ.XR18;

// Static transfer curves for the visual practice mixer, not a time-domain audio engine.
public sealed class ChannelProcessing
{
    readonly Peq[] bands=[new(100,0,1),new(400,0,1),new(2000,0,1),new(8000,0,1)];
    readonly PeakingBiquad[] filters;
    readonly float?[] sends=new float?[4];
    public double Threshold {get;private set;}=-18;
    public double Ratio {get;private set;}=1;
    public double Makeup {get;private set;}
    public double GateThreshold {get;private set;}=-50;
    public double Range {get;private set;}

    public ChannelProcessing()=>filters=bands.Select(PeakingBiquad.Create).ToArray();
    public Peq Band(int i)=>bands[i];
    public void SetBand(int i,Peq band)
    {
        filters[i]=PeakingBiquad.Create(band);
        bands[i]=band;
    }
    public double Eq(double hz)
    {
        double db=0;
        for(int i=0;i<4;i++)if(bands[i].Gain!=0)db+=filters[i].Db(hz);
        return db;
    }
    // The handle sits on the summed response, so remove the other bands at its new frequency.
    public double GainAtTarget(int index,double hz,double target)
    {
        double others=Eq(hz)-filters[index].Db(hz);
        return Math.Clamp(Math.Round(target-others,1),-6,2);
    }
    public void SetCompressor(double threshold,double ratio,double makeup)
    {
        if(!(threshold>=-60 && threshold<=0 && ratio>=1 && ratio<=20 && makeup>=0 && makeup<=12))
            throw new ArgumentOutOfRangeException(nameof(threshold));
        (Threshold,Ratio,Makeup)=(threshold,ratio,makeup);
    }
    public void SetGate(double threshold,double range)
    {
        if(!(threshold>=-80 && threshold<=0 && range>=0 && range<=60))
            throw new ArgumentOutOfRangeException(nameof(threshold));
        (GateThreshold,Range)=(threshold,range);
    }
    public double Compress(double db)=>Math.Min(db,Threshold)+Math.Max(0,db-Threshold)/Ratio+Makeup;
    public double Gate(double db)=>db<GateThreshold?db-Range:db;
    public double Output(double db,double hz)=>Compress(Gate(db)+Eq(hz));
    public void SetSend(int slot,float raw)
    {
        if(!(raw>=0 && raw<=.75f))throw new ArgumentOutOfRangeException(nameof(raw));
        sends[slot]=raw;
    }
    public float Send(int slot,float automatic)=>sends[slot]??automatic;
}
