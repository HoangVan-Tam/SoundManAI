namespace AutoEQ.Domain;

public sealed record ToneEvidence(int Usb,double Hz,double Db,double Growth,double Contrast,
    bool Musical,bool Warning,bool Rising);
