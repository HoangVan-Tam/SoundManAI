namespace AutoEQ.Audio;

public sealed record MixScore(int Points,int Confidence,double Peak,double Spread,double Excess)
{
    public static MixScore? Measure(RoomFrame f,double[] levels)
    {
        if(f.Valid<=0 || levels.Length==0 || levels.Length!=f.Rows.Length ||
            levels.Any(x=>!double.IsFinite(x)) ||
            f.Rows.Any(r=>!double.IsFinite(r.Source.Peak+r.Source.Level+r.Source.Excess)) ||
            !double.IsFinite(f.MainPeak+f.RtaPeak))return null;
        double peak=Math.Max(Math.Max(f.MainPeak,f.RtaPeak),f.Rows.Max(r=>r.Source.Peak));
        double spread=levels.Max()-levels.Min();
        var measured=f.Rows.Where(r=>r.Points>=8 && r.Source.Level>=-55).ToArray();
        if(measured.Length==0)return null;
        double excess=measured.Average(r=>Math.Abs(r.Source.Excess));
        double confidence=Math.Min(1,f.Valid/300d)*measured.Length/f.Rows.Length;
        double penalty=Math.Clamp((peak+12)*4,0,40)+Math.Clamp((spread-2)*3,0,35)+Math.Min(25,excess*4);
        return new((int)Math.Round(100-penalty),(int)Math.Round(100*confidence),peak,spread,excess);
    }
    public string Summary=>$"{Points}/100 • Tin cậy {Confidence}% • Đỉnh {Peak:F1} dBFS • Chênh {Spread:F1} dB • Lệch phổ {Excess:F1} dB";
    public static string Compare(MixScore? before,MixScore? after)=>
        "Trước • "+(before?.Summary??"Thiếu dữ liệu")+"\nĐo lại • "+(after?.Summary??"Thiếu dữ liệu")+
        (before!=null && after!=null?$" • Δ {after.Points-before.Points:+0;-0;0} điểm":"");
}
