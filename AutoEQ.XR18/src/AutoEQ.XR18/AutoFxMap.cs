using System.Globalization;
namespace AutoEQ.XR18;

// X AIR scene identifiers and units: XAirSetScene.h and XAir_fxparse1.c
// https://github.com/pmaillot/X32-Behringer . Verify physical units via /node on the connected firmware.
internal static class AutoFxMap
{
    public static readonly string[] Names=("HALL AMBI RPLT ROOM CHAM PLAT VREV VRM GATE RVRS DLY 3TAP 4TAP CRS FLNG PHAS "+
        "DIMC FILT ROTA PAN SUB D/RV CR/R FL/R D/CR D/FL MODD GEQ2 GEQ TEQ2 TEQ DES2 DES P1A P1A2 PQ5 PQ5S WAVD "+
        "LIM CMB CMB2 FAC FAC1M FAC2 LEC LEC2 ULC ULC2 ENH2 ENH EXC2 EXC IMG EDI SON AMP2 AMP DRV2 DRV PIT2 PIT").Split();
    public static readonly int[] Counts=[12,10,16,16,16,12,10,13,10,9,12,15,15,11,12,12,7,14,8,9,10,12,12,12,12,12,13,64,32,64,32,6,6,11,22,9,18,6,8,29,58,7,14,14,5,10,6,12,18,9,14,7,7,8,8,18,9,20,10,12,6];
    public static int Program(int s)=>s switch{1=>0,2=>3,3=>10,4=>11,_=>throw new IOException("Sai ô FX.")};
    public static string Key(int s,int p)=>$"/fx/{s}/par/{p:00}";
    public static int Clock(int s)=>s==4?1:2;
    public static float Time(int s,int ms)=>(float)(s switch
    {
        1=>Math.Log(ms/200d)/Math.Log(25),
        2=>Math.Log(ms/300d)/Math.Log(29/.3),
        _=>(ms-1)/2999d
    });
    public static double Display(string[] values,int p)
    {
        if(values.Length<p || !double.TryParse(values[p-1].TrimEnd('%'),NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingSign,
           CultureInfo.InvariantCulture,out var n) || !double.IsFinite(n))throw new IOException($"Không xác minh được P{p:00}.");
        return n;
    }
    public static IEnumerable<(int Parameter,FxNumber Value)> Defaults(int s)
    {
        // Fully wet delays. Zero cross-feedback. Unity time factors on stereo.
        if(s<=2)
        {
            yield return (6,new(.375f));
            if(s==2){yield return (15,new(.5f));yield return (16,new(.5f));}
        }
        else if(s==3)
        {
            yield return (10,new(0));yield return (11,new(0));
            yield return (1,new(1));yield return (3,new(0,true));
            yield return (4,new(4,true));yield return (5,new(4,true));yield return (6,new(.5f));
        }
        else
        {
            yield return (4,new(0));yield return (13,new(0,true));yield return (15,new(0,true));
            yield return (2,new(.55f));yield return (7,new(2,true));yield return (8,new(.18f));
            yield return (10,new(1,true));yield return (11,new(.12f));
        }
    }
}
