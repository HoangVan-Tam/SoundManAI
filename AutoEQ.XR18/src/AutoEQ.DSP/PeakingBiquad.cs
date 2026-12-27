using AutoEQ.Domain;

namespace AutoEQ.DSP;

// Digital constant-Q peaking EQ at 48 kHz. Coefficients are normalized to a0 = 1.
public readonly record struct PeakingBiquad(double B0, double B1, double B2, double A1, double A2)
{
    public static PeakingBiquad Create(Peq filter)
    {
        if (!(filter.Hz >= 20 && filter.Hz <= 20000 && filter.Gain >= -6 && filter.Gain <= 2 &&
              filter.Q >= .5 && filter.Q <= 8)) throw new ArgumentOutOfRangeException(nameof(filter));
        double a = Math.Pow(10, filter.Gain / 40);
        double omega = 2*Math.PI*filter.Hz/48000;
        double alpha = Math.Sin(omega)/(2*filter.Q);
        double scale = 1/(1+alpha/a);
        double middle = -2*Math.Cos(omega)*scale;
        return new((1+alpha*a)*scale, middle, (1-alpha*a)*scale, middle, (1-alpha/a)*scale);
    }

    public double Db(double hz)
    {
        // Multiply numerator and denominator by z before evaluating on the unit circle.
        var (s,c) = Math.SinCos(2*Math.PI*hz/48000);
        double nr = (B0+B2)*c+B1, ni = (B0-B2)*s;
        double dr = (1+A2)*c+A1, di = (1-A2)*s;
        return 10*Math.Log10((nr*nr+ni*ni)/(dr*dr+di*di));
    }
}
