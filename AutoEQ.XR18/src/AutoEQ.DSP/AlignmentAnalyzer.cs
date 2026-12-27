using System.Numerics;
using AutoEQ.Domain;

namespace AutoEQ.DSP;

public static class AlignmentAnalyzer
{
    private static double Wrap(double degrees) => Math.IEEERemainder(degrees,360);
    private static Complex Phasor(ResponseBin b) =>
        Complex.FromPolarCoordinates(Math.Pow(10,b.Db/20),b.Phase*Math.PI/180);
    private static double Db(double x) => 20*Math.Log10(Math.Max(x,1e-12));
    private static bool Good(ResponseBin b) => b.Valid && b.Coherence is >=.8 and <=1 &&
        double.IsFinite(b.Snr) && b.Snr>=10 && b.Db is >=-200 and <=200 && double.IsFinite(b.Phase);

    public static AlignmentReport Analyze(Response main,Response sub,Response combined,double nominalHz)
    {
        if (!(nominalHz>=40 && nominalHz<=300)) throw new ArgumentException("Nhập tần số phân tần từ 40 đến 300 Hz.");
        if (main.Bins.Length!=sub.Bins.Length || sub.Bins.Length!=combined.Bins.Length ||
            Math.Min(main.Windows,Math.Min(sub.Windows,combined.Windows))<2)
            throw new ArgumentException("Dùng ba đường đo đã lấy trung bình trên cùng lưới tần số.");
        var points=new List<Interaction>();
        var weights=new List<double>();
        for (int i=0;i<main.Bins.Length;i++)
        {
            var m=main.Bins[i];
            var s=sub.Bins[i];
            var both=combined.Bins[i];
            if (m.Hz!=s.Hz || m.Hz!=both.Hz || i>0 && m.Hz<=main.Bins[i-1].Hz)
                throw new ArgumentException("Lưới tần số khác nhau.");
            if (m.Hz<nominalHz/2 || m.Hz>nominalHz*2 || !Good(m) || !Good(s)) continue;
            Complex a=Phasor(m), b=Phasor(s);
            bool accepted=Good(both);
            points.Add(new(m.Hz,m.Db,s.Db,Wrap(s.Phase-m.Phase),Db((a+b).Magnitude),
                Db((a-b).Magnitude),accepted?both.Db:null,
                accepted?(Phasor(both)-a-b).Magnitude/(a.Magnitude+b.Magnitude):null));
            weights.Add(Math.Min(m.Coherence,s.Coherence)*Math.Pow(10,-Math.Abs(m.Db-s.Db)/20));
        }
        // Interpolate the closest upward equal-level crossing of locally averaged magnitudes.
        double? crossing=null;
        double Balance(int index)
        {
            var group=points.Where(p=>Math.Abs(Math.Log2(p.Hz/points[index].Hz))<=1.0/12);
            return group.Average(p=>p.MainDb-p.SubDb);
        }
        for (int i=1;i<points.Count;i++)
        {
            double lo=Balance(i-1), hi=Balance(i);
            double f=points[i-1].Hz, next=points[i].Hz;
            if (lo>0 || hi<0 || hi-lo<1e-6 || next-f>Math.Max(6,f*.12)) continue;
            double hz=f*Math.Pow(next/f,-lo/(hi-lo));
            double distance=Math.Abs(Math.Log2(hz/nominalHz));
            if (distance<=.5 && (crossing==null || distance<Math.Abs(Math.Log2(crossing.Value/nominalHz))))
                crossing=hz;
        }
        double center=crossing??nominalHz;
        var fit=Enumerable.Range(0,points.Count).Where(i=>
            Math.Abs(Math.Log2(points[i].Hz/center))<=.5 &&
            Math.Abs(points[i].MainDb-points[i].SubDb)<=12).ToArray();
        if (fit.Length<7 || points[fit[0]].Hz>center*.9 || points[fit[^1]].Hz<center*1.1)
            throw new ArgumentException("Vùng chồng lấn tin cậy của loa chính và loa siêu trầm quá hẹp. Kiểm tra định tuyến, nhiễu và dải phân tần.");

        // Relative transfer phase is Sub minus Main. A negative slope means Sub arrives later.
        double[] phase=new double[points.Count];
        phase[fit[0]]=points[fit[0]].RelativeDegrees;
        for (int j=1;j<fit.Length;j++)
        {
            int i=fit[j], prev=fit[j-1];
            double delta=Wrap(points[i].RelativeDegrees-points[prev].RelativeDegrees);
            if (points[i].Hz-points[prev].Hz>Math.Max(7,center*.12) || Math.Abs(delta)>135)
                throw new ArgumentException("Không thể xác định pha liên tục. Hãy đo lại với vùng chồng lấn rộng hơn.");
            phase[i]=phase[prev]+delta;
        }
        double Weighted(Func<int,double> value) => fit.Sum(i=>weights[i]*value(i))/fit.Sum(i=>weights[i]);
        double meanF=Weighted(i=>points[i].Hz), meanP=Weighted(i=>phase[i]);
        double variance=Weighted(i=>Math.Pow(points[i].Hz-meanF,2));
        double slope=Weighted(i=>(points[i].Hz-meanF)*(phase[i]-meanP))/variance;
        double intercept=meanP-slope*meanF;
        double scatter=Math.Sqrt(Weighted(i=>Math.Pow(phase[i]-intercept-slope*points[i].Hz,2)));
        double delay=-slope/0.36;
        double error=scatter/Math.Sqrt(variance*(fit.Length-2))/.36;
        double residual=Wrap(intercept);
        double atCenter=Wrap(intercept+slope*center);
        var measured=fit.Select(i=>points[i]).Where(p=>p.ErrorRatio.HasValue).ToArray();
        double? mismatch=measured.Length==0 ? null : Math.Sqrt(measured.Average(p=>Math.Pow(p.ErrorRatio!.Value,2)));
        var near=measured.Where(p=>Math.Abs(Math.Log2(p.Hz/center))<=.16).ToArray();
        double? interaction=near.Length==0?null:near.Average(p=>p.MeasuredDb!.Value-Math.Max(p.MainDb,p.SubDb));
        bool verified=measured.Length>=Math.Ceiling(.7*fit.Length) && near.Length>=2 && mismatch<=.2;
        bool trusted=verified && scatter<=15 && error<=.75 && Math.Abs(delay)<=30;
        bool inverted=Math.Abs(residual)>=150;
        bool aligned=Math.Abs(residual)<=30;
        string polarity=!trusted || !(inverted||aligned) || error*center*.36>20 ? "Chưa xác định" :
            inverted ? "Ngược pha sau khi bù trễ" : "Cùng pha sau khi bù trễ";
        string advice;
        if (!verified) advice="Phép đo chung chưa xác nhận được tổng phức. Kiểm tra tham chiếu, độ lợi, định tuyến và vị trí mic. Đo lại cả ba đường.";
        else if (!trusted) advice="Ước tính độ trễ nhóm chưa tin cậy. Kiểm tra phản xạ và pha phân tần. Đo thêm ở vị trí gần đó trước khi chỉnh DSP.";
        else if (polarity=="Chưa xác định") advice="Pha còn dư chưa rõ. Kiểm tra độ dốc phân tần và pha bộ lọc trên DSP ngoài trước khi chỉnh trễ hoặc đảo cực.";
        else
        {
            bool applyDelay=Math.Abs(delay)>Math.Max(.1,2*error);
            string target=delay>0?"Loa chính LR":"Siêu trầm";
            double current=Weighted(i=>Math.Cos(phase[i]*Math.PI/180));
            double proposed=Weighted(i=>Math.Cos((phase[i]+(applyDelay?.36*delay*points[i].Hz:0)+(inverted?180:0))*Math.PI/180));
            advice=proposed-current<.025 ? "Chưa dự đoán được cải thiện rõ rệt khi cộng tín hiệu. Giữ nguyên độ trễ." :
                "Chỉ thử trên DSP ngoài. "+(applyDelay?$"Làm trễ {target} thêm {Math.Abs(delay):F2} ms. ":"")+
                (inverted?"Thử đảo cực tương đối của loa siêu trầm. ":"")+"Đo lại cả ba đường trước khi chấp nhận.";
        }
        if (crossing==null) advice="Không tìm thấy điểm giao theo chiều tăng gần tần số đã nhập. Kiểm tra mức tín hiệu và phân tần trên DSP ngoài trước khi chỉnh.";
        return new(crossing,center,points.ToArray(),delay,error,atCenter,scatter,residual,mismatch,interaction,
            trusted && crossing!=null,polarity,advice);
    }
}
