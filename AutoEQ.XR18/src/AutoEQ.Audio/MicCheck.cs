namespace AutoEQ.Audio;

public sealed record MicCheckResult(int Strongest,double Level,double Rise,double Margin,string Result);
public sealed class MicCheck(int count,int selected)
{
    public const int QuietBlocks=20,Total=80;
    private readonly List<double[]> blocks=[];
    public int Count=>blocks.Count;
    public void Add(double[] rms)
    {
        if(count is <2 or >16 || selected<0 || selected>=count || rms.Length!=count ||
           Count>=Total || rms.Any(x=>!double.IsFinite(x) || x>=-3))
            throw new IOException("Sai kênh, mức quá cao hoặc dữ liệu không hợp lệ.");
        blocks.Add(rms.ToArray());
    }
    public MicCheckResult Finish()
    {
        if(Count!=Total)throw new IOException("Chưa đủ 4 giây dữ liệu.");
        // Median noise and tenth loudest speech block reject isolated taps.
        double Noise(int i)=>blocks.Take(QuietBlocks).Select(b=>b[i]).Order().ElementAt(10);
        double Speech(int i)=>blocks.Skip(QuietBlocks).Select(b=>b[i]).OrderDescending().ElementAt(9);
        var order=Enumerable.Range(0,count).OrderByDescending(Speech).ToArray();
        int first=order[0];
        double level=Speech(first),rise=level-Noise(first),margin=level-Speech(order[1]);
        string result=level< -55 || rise<12?"Chưa đủ tín hiệu so với nền":
            margin<6?"Nhiều cổng gần bằng nhau":first!=selected?"Nghi nhầm cổng USB":"Phù hợp với cổng đã chọn";
        return new(first,level,rise,margin,result);
    }
}
