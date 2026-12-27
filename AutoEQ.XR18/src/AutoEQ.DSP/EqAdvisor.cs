using AutoEQ.Domain;

namespace AutoEQ.DSP;

public readonly record struct AdvisorSample(double Hz, double Db, double Coherence);
public enum AdvisorTarget { Flat, Gentle, Reference }
public sealed record AdvisorBand(double Hz, double? Error, double Quality, double Spread,
    Peq? Filter, double Predicted, string Reason);
public sealed record Advice(AdvisorBand[] Bands, int Coverage, double Before, double After, string Summary);

public static class EqAdvisor
{
    // One vote per sixth-octave rather than one per linear FFT bin.
    public const int Count=45;
    public static double Center(int i)=>62.5*Math.Pow(2,i/6d);
    private static double Median(IEnumerable<double> values)
    {
        var a=values.Order().ToArray();
        return (a[(a.Length-1)/2]+a[a.Length/2])/2;
    }

    private static (double db,double quality)?[] Group(AdvisorSample[] input)
    {
        var cells=new (double db,double quality)?[Count];
        foreach(var g in input.Where(p=>double.IsFinite(p.Db) && p.Hz is >=50 and <=11000 &&
                    p.Coherence is >=.85 and <=1)
                .GroupBy(p=>(int)Math.Round(6*Math.Log2(p.Hz/62.5))))
        {
            if(g.Key<0 || g.Key>=Count) continue;
            var unique=g.DistinctBy(p=>p.Hz).ToArray();
            // Require at least 30% of the available 48 kHz / 16384 bins in this band.
            if(unique.Length<Math.Max(2,Math.Ceiling(.3*Center(g.Key)*.1156/(48000d/16384)))) continue;
            cells[g.Key]=(Median(unique.Select(p=>p.Db)),Median(unique.Select(p=>p.Coherence)));
        }
        return cells;
    }

    public static Advice Analyze(IReadOnlyList<AdvisorSample[]> segments,AdvisorTarget target,
        AdvisorSample[]? reference=null)
    {
        if(segments.Count!=3 || !Enum.IsDefined(target)) throw new ArgumentException("Cần đúng ba đoạn thu.");
        var data=segments.Select(Group).ToArray();
        var mark=target==AdvisorTarget.Reference?Group(reference??[]):null;
        var cells=Enumerable.Range(0,Count).Where(i=>data.All(a=>a[i]!=null) && (mark==null || mark[i]!=null)).ToArray();
        double Goal(int i)=>target switch {
            AdvisorTarget.Reference=>mark![i]!.Value.db,
            AdvisorTarget.Gentle=>-.5*Math.Log2(Center(i)/1000),
            _=>0
        };
        bool enough=cells.Length>=32 && cells[0]<=5 && cells[^1]>=Count-6;
        var bands=Enumerable.Range(0,Count).Select(i=>new AdvisorBand(Center(i),null,0,0,null,0,
            "Thiếu dữ liệu chung đủ tin cậy. Kiểm tra tham chiếu, vị trí mic và chọn đoạn nhạc phủ dải này.")).ToArray();
        if(cells.Length==0) return new(bands,0,0,0,"Không có vùng chung đủ tin cậy. Kiểm tra lại nguồn và mốc.");
        var offsets=data.Select(a=>Median(cells.Select(i=>a[i]!.Value.db-Goal(i)))).ToArray();
        var candidates=new List<int>();
        foreach(int i in cells)
        {
            var deviations=Enumerable.Range(0,3).Select(j=>data[j][i]!.Value.db-Goal(i)-offsets[j]).ToArray();
            double error=Median(deviations), spread=deviations.Max()-deviations.Min();
            double quality=data.Min(a=>a[i]!.Value.quality);
            string reason;
            if(error<=-6) reason="Hõm sâu, có thể do triệt tiêu. Không tăng EQ. Hãy đo thêm vị trí và kiểm tra pha quanh phân tần.";
            else if(!enough) reason="Chưa đủ độ phủ để xác định mức chung. Chọn đoạn nhạc có phổ rộng hơn.";
            else if(spread>1.5) reason="Ba đoạn thay đổi quá 1,5 dB. Chưa chỉnh vì có thể do nội dung hoặc nhiễu.";
            else if(error<-2) reason="Thấp hơn mục tiêu. Kiểm tra vùng phủ và phân tần trước khi nghĩ đến tăng mức.";
            else if(deviations.Min()<2) reason="Mức dư chưa đạt 2 dB ở cả ba đoạn. Giữ nguyên để tránh chỉnh quá tay.";
            else if(i==0 || i==Count-1 || !cells.Contains(i-1) || !cells.Contains(i+1))
                reason="Thiếu dữ liệu ở một phía của đỉnh. Chưa xác định được độ rộng cần cắt.";
            else
            {
                candidates.Add(i);
                reason="Không cần thêm dải riêng hoặc lợi ích mô phỏng quá nhỏ.";
            }
            bands[i]=new(Center(i),error,quality,spread,null,error,reason);
        }
        double Mse()=>cells.Average(i=>Math.Pow(bands[i].Predicted,2));
        double before=Math.Sqrt(Mse());
        double remaining=3;
        for(int n=0;n<3 && remaining>=.5;n++)
        {
            double best=Mse()-.02;
            Peq? filter=null;
            int selected=-1;
            foreach(int i in candidates)
            {
                if(bands[i].Predicted<2 || bands[i].Predicted<bands[i-1].Predicted ||
                    bands[i].Predicted<bands[i+1].Predicted ||
                    bands.Any(b=>b.Filter!=null && Math.Abs(Math.Log2(b.Hz/Center(i)))<.5)) continue;
                foreach(double q in new[]{1d,2,3,4,6})
                for(double cut=.5;cut<=Math.Min(2,Math.Min(remaining,bands[i].Predicted*.65));cut+=.5)
                {
                    var f=new Peq(Center(i),-cut,q);
                    var eq=PeakingBiquad.Create(f);
                    double mse=0;
                    foreach(int k in cells)
                    {
                        double change=eq.Db(Center(k));
                        if(bands[k].Error<=-6 && change<-.1) {mse=double.PositiveInfinity;break;}
                        mse+=Math.Pow(bands[k].Predicted+change,2);
                    }
                    mse/=cells.Length;
                    if(mse<best) {best=mse;filter=f;selected=i;}
                }
            }
            if(filter==null) break;
            remaining+=filter.Gain;
            var biquad=PeakingBiquad.Create(filter);
            foreach(int k in cells)
                bands[k]=bands[k] with { Predicted=bands[k].Predicted+biquad.Db(Center(k)) };
            bands[selected]=bands[selected] with { Filter=filter,Reason=
                $"Đỉnh dư ít nhất 2 dB trong cả ba đoạn. Q {filter.Q:0.#} cho sai số thấp nhất ở bước thử này. Cắt một phần để giữ biên dự phòng." };
        }
        int count=bands.Count(b=>b.Filter!=null);
        string summary=!enough?"Thiếu độ phủ • chưa đề xuất EQ":count==0?"Giữ nguyên • chưa có đỉnh đáp ứng điều kiện":
            $"{count} dải PEQ đề xuất • tổng mức cắt {3-remaining:F1} dB";
        return new(bands,cells.Length,before,Math.Sqrt(Mse()),summary);
    }

    public static string ListeningHint(double hz)=>hz switch {
        <80=>"Trầm sâu • nghe độ rung và đuôi tiếng trống trầm.",
        <200=>"Trầm • nghe tiếng bass có lấn giọng hay mất độ đầy.",
        <500=>"Trung trầm • nghe giọng nói có bị ù, đục hoặc mỏng.",
        <1500=>"Trung âm • nghe màu giọng và độ rõ của lời.",
        <4000=>"Trung cao • nghe phụ âm có gắt hoặc bị chìm.",
        <7000=>"Cao • nghe tiếng xì của giọng và độ sắc của nhạc cụ.",
        _=>"Cao nhất • nghe độ sáng và tiếng chũm chọe, kiểm tra hướng mic."
    };

    public static AdvisorSample[] Example(int segment,int scenario)
    {
        var values=new List<AdvisorSample>();
        double Bell(double f,double center,double width)=>Math.Exp(-.5*Math.Pow(Math.Log2(f/center)/width,2));
        for(int i=20;i<=3600;i++)
        {
            double hz=i*48000d/16384;
            double error=scenario==1? -10*Bell(hz,100,.19) :
                4.5*Bell(hz,250,.25)+3.2*Bell(hz,Math.Sqrt(8)*1000,.16)-8*Bell(hz,100,.16);
            values.Add(new(hz,-9+error+.15*Math.Sin(segment+Math.Log(hz)*4),scenario==2?.52:.96));
        }
        return values.ToArray();
    }
}
