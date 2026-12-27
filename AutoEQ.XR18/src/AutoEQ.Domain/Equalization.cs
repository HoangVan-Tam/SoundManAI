namespace AutoEQ.Domain;

public sealed record TargetCurve(double TiltDbPerOctave = 0, double BassDb = 0, double KneeHz = 100)
{
    public double At(double hz) => TiltDbPerOctave * Math.Log2(hz / 1000) +
        BassDb / (1 + Math.Pow(hz / KneeHz, 4));
}

public sealed record EqSettings(SpeakerPath Path, double LowHz, double HighHz, TargetCurve Curve,
    int Bands = 4, double MaxCut = 6, double MaxBoost = 0, double MinQ = .5, double MaxQ = 8)
{
    public void Validate()
    {
        double[] values = [LowHz, HighHz, MaxCut, MaxBoost, MinQ, MaxQ,
            Curve.TiltDbPerOctave, Curve.BassDb, Curve.KneeHz];
        if (Path is not (SpeakerPath.MainLR or SpeakerPath.SubBus1) || values.Any(x => !double.IsFinite(x)) ||
            LowHz < 20 || HighHz > 20000 || HighHz < LowHz * 1.5 ||
            Bands is < 1 or > 4 || MaxCut is < 0 or > 6 || MaxBoost is < 0 or > 2 ||
            MinQ < .5 || MaxQ > 8 || MaxQ < MinQ || Math.Abs(Curve.TiltDbPerOctave) > 3 ||
            Math.Abs(Curve.BassDb) > 9 || Curve.KneeHz is < 20 or > 500)
            throw new ArgumentException("Kiểm tra dải tần (tỷ lệ tối thiểu 1,5 lần), mục tiêu và giới hạn PEQ.");
    }
}

public sealed record Peq(double Hz, double Gain, double Q);
public enum FeatureKind { Peak, Dip, ProtectedNull }
public sealed record Feature(FeatureKind Kind, double Hz, double Deviation);
public sealed record Comparison(double Hz, double Before, double Target, double Predicted, bool Protected);
public sealed record Proposal(Peq[] Filters, Feature[] Features, Comparison[] Points,
    double BeforeRms, double AfterRms, double PeakGain, string BoostPolicy);
