using AutoEQ.Domain;

namespace AutoEQ.DSP;

public static class PeqOptimizer
{
    private sealed record Sample(double Hz, double Db, double Weight, double Minimum, double MinHz);

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length-1)/2]+sorted[sorted.Length/2])/2;
    }

    private static bool Reliable(ResponseBin b) => b.Valid && double.IsFinite(b.Db) &&
        b.Coherence is >= .8 and <= 1 && double.IsFinite(b.Snr) && b.Snr >= 10;

    public static Proposal Fit(Response trace, EqSettings settings, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        settings.Validate();
        var curve = settings.Curve;
        var raw = trace.Bins.Where(b => b.Hz >= settings.LowHz && b.Hz <= settings.HighHz)
            .OrderBy(b => b.Hz).ToArray();
        var valid = raw.Where(Reliable).ToArray();
        if (trace.Windows < 2 || valid.Length < 8 || valid.Select(b => b.Hz).Distinct().Count() != valid.Length)
            throw new ArgumentException("Cần ít nhất tám ô tần số tin cậy khác nhau và hai cửa sổ lấy trung bình.");

        // Equal log-frequency cells avoid giving treble disproportionate influence.
        var points = valid.GroupBy(b => (int)Math.Floor(24*Math.Log2(b.Hz/settings.LowHz)))
            .Select(g =>
            {
                var min = g.MinBy(b => b.Db)!;
                double power = g.Average(b => Math.Pow(10, b.Db/10));
                return new Sample(Math.Exp(g.Average(b => Math.Log(b.Hz))),10*Math.Log10(power),
                    g.Average(b => b.Coherence),min.Db,min.Hz);
            }).ToArray();
        if (points.Length < 8 || points.Any(p => !double.IsFinite(p.Db)) ||
            Math.Log(points[^1].Hz/points[0].Hz) < .65*Math.Log(settings.HighHz/settings.LowHz))
            throw new ArgumentException("Không đủ dải tần. Thu hẹp vùng tối ưu hoặc đo lại.");

        double offset = Median(points.Select(p => p.Db-curve.At(p.Hz)));
        double Target(double hz) => offset+curve.At(hz);
        var error = points.Select(p => p.Db-Target(p.Hz)).ToArray();
        var protect = new bool[points.Length];
        var features = new List<Feature>();
        bool gap = raw.Length != valid.Length;
        for (int i=0;i<points.Length;i++)
        {
            var p = points[i];
            if (i>0 && Math.Log2(p.Hz/points[i-1].Hz) > .25)
                throw new ArgumentException("Khoảng trống lớn hơn ¼ quãng tám. Thu hẹp dải hoặc đo lại.");
            double local = Median(points.Where(q => Math.Abs(Math.Log2(p.Hz/q.Hz)) <= .5).Select(q => q.Db));
            double deviation = p.Minimum-Target(p.MinHz);
            protect[i] = deviation <= -9 || p.Minimum <= local-9;
            if (protect[i]) features.Add(new(FeatureKind.ProtectedNull,p.MinHz,deviation));
            else if (i>0 && i+1<points.Length && Math.Abs(error[i])>=1.5 &&
                     (error[i]>0 ? error[i]>error[i-1] && error[i]>=error[i+1]
                                 : error[i]<error[i-1] && error[i]<=error[i+1]))
                features.Add(new(error[i]>0 ? FeatureKind.Peak : FeatureKind.Dip,p.Hz,error[i]));
        }

        bool nulls = protect.Any(x => x);
        double boost = nulls || gap ? 0 : settings.MaxBoost;
        string policy = nulls ? "Chỉ cắt • bảo vệ vùng triệt tiêu" : gap ? "Chỉ cắt • có ô bị loại" :
            boost == 0 ? "Chỉ cắt" : $"Giới hạn tăng +{boost:F1} dB";
        var weights = points.Select((p,i) => protect[i] ? 0 : p.Weight).ToArray();
        double total = weights.Sum();
        if (total < 5) throw new ArgumentException("Quá ít dữ liệu tin cậy ngoài vùng triệt tiêu được bảo vệ.");
        double Mse(double[] residual) => residual.Select((v,i) => weights[i]*v*v).Sum()/total;
        double initial = Mse(error);
        var filters = new List<Peq>();
        double[] qs = [settings.MinQ,.5,.7,1,1.4,2,2.8,4,5.6,8,settings.MaxQ];
        var grid = qs.Distinct().Where(q => q>=settings.MinQ && q<=settings.MaxQ).Order().ToArray();
        var residual = error.ToArray();
        for (int band=0;band<settings.Bands;band++)
        {
            double current = Mse(residual), best = current;
            Peq? choice = null;
            double remaining = boost - filters.Sum(f => Math.Max(0,f.Gain));
            for (int i=1;i<points.Length-1;i++)
            {
                token.ThrowIfCancellationRequested();
                if (protect[i] || Math.Abs(residual[i])<.75) continue;
                bool cut = residual[i]>0;
                double limit = cut ? settings.MaxCut : remaining;
                if (limit < .25 || Math.Sign(error[i]) != Math.Sign(residual[i])) continue;
                // Require a neighboring cell with the same trend. Avoid fitting single-bin spikes.
                if (Math.Max(Math.Sign(residual[i])*error[i-1],Math.Sign(residual[i])*error[i+1]) < .5) continue;
                double hz = points[i].Hz;
                if (filters.Any(f => Math.Abs(Math.Log2(f.Hz/hz))<.125)) continue;
                foreach (double q in grid)
                for (double g=.25;g<=limit;g+=.25)
                {
                    var candidate = new Peq(hz,cut ? -g : g,q);
                    var eq = PeakingBiquad.Create(candidate);
                    double sum = 0;
                    for (int j=0;j<points.Length;j++)
                    {
                        double r = residual[j]+eq.Db(points[j].Hz);
                        sum += weights[j]*r*r;
                    }
                    double score = sum/total + .01 + (cut ? .001 : .012)*g*g + .0002*q*q;
                    if (score >= best || !CutBudget(filters,candidate,settings.MaxCut)) continue;
                    choice = candidate;
                    best = score;
                }
            }
            if (choice == null) break;
            filters.Add(choice);
            var selected = PeakingBiquad.Create(choice);
            for (int j=0;j<points.Length;j++) residual[j] += selected.Db(points[j].Hz);
        }
        var comparison = points.Select((p,i) => new Comparison(p.Hz,p.Db,Target(p.Hz),
            Target(p.Hz)+residual[i],protect[i])).ToArray();
        return new(filters.ToArray(),features.OrderByDescending(f => Math.Abs(f.Deviation)).ToArray(),
            comparison,Math.Sqrt(initial),Math.Sqrt(Mse(residual)),
            filters.Sum(f => Math.Max(0,f.Gain)),policy);
    }

    public static bool WithinBudget(Peq[] filters, double cut, double boost)
    {
        if (filters.Length>4 || filters.Sum(f=>Math.Max(0,f.Gain))>boost+1e-5) return false;
        var cuts = filters.Where(f=>f.Gain<0).ToList();
        if (cuts.Count==0) return true;
        var last = cuts[^1];
        cuts.RemoveAt(cuts.Count-1);
        return CutBudget(cuts,last,cut+1e-5);
    }

    // Each bell is monotone on either side of its center. Summing the deepest cut
    // in each interval bounds the cascade even between measured frequencies.
    private static bool CutBudget(List<Peq> selected, Peq candidate, double limit)
    {
        if (candidate.Gain >= 0) return true;
        var cuts = selected.Append(candidate).Where(f => f.Gain<0).OrderBy(f => f.Hz).ToArray();
        if (cuts.Sum(f => -f.Gain)<=limit) return true;
        if (cuts[0].Hz==cuts[^1].Hz) return false;
        var sections = cuts.Select(PeakingBiquad.Create).ToArray();
        for (double lo=cuts[0].Hz; lo<cuts[^1].Hz;)
        {
            double hi = Math.Min(cuts[^1].Hz,lo*1.00725);
            double depth = 0;
            for (int i=0;i<cuts.Length;i++) depth -= sections[i].Db(Math.Clamp(cuts[i].Hz,lo,hi));
            if (depth>limit+1e-8) return false;
            lo=hi;
        }
        return true;
    }
}
