namespace AutoEQ.Domain;

public sealed record Interaction(double Hz, double MainDb, double SubDb, double RelativeDegrees,
    double SumDb, double ReversedDb, double? MeasuredDb, double? ErrorRatio);

public sealed record AlignmentReport(double? CrossingHz, double CenterHz, Interaction[] Points,
    double DelayMs, double DelayErrorMs, double PhaseDegrees, double PhaseScatter,
    double ResidualDegrees, double? SumError, double? InteractionDb, bool Trusted,
    string Polarity, string Advice);
