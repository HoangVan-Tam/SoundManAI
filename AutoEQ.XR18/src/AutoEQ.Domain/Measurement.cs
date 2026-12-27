namespace AutoEQ.Domain;

public enum SpeakerPath { MainLR, SubBus1, Combined, Bus2, Bus3, Bus4, Bus5, Bus6, Mic1, Mic2, Mic3, Mic4, Mic5, Mic6, Mic7, Mic8, Mic9, Mic10, Mic11, Mic12, Mic13, Mic14, Mic15, Mic16, AuxStereo }
public record Routing(SpeakerPath Path, int Output, int Reference, int Mic, int SecondOutput = 0, int DryOutput = 0)
{
    public int OutputMask
    {
        get
        {
            Validate();
            return (1 << (Output-1)) | (SecondOutput==0 ? 0 : 1 << (SecondOutput-1)) |
                (DryOutput==0 ? 0 : 1 << (DryOutput-1));
        }
    }

    public void Validate()
    {
        if (!Enum.IsDefined(Path) || Output is < 1 or > 18 || Reference is < 1 or > 18 ||
            Mic is < 1 or > 18 || Reference == Mic)
            throw new ArgumentException("Chọn hai ngõ vào USB khác nhau từ 1 đến 18 cho mic và tham chiếu.");
        if (SecondOutput is <0 or >18 || DryOutput is <0 or >18 ||
            (Path==SpeakerPath.Combined) != (SecondOutput!=0) ||
            SecondOutput==Output || DryOutput==Output || DryOutput!=0 && DryOutput==SecondOutput)
            throw new ArgumentException("Chọn các ngõ USB riêng cho loa chính, loa siêu trầm và tham chiếu.");
    }
}

public record CapturePair(float[] Reference, float[] Mic);
public record ResponseBin(double Hz, double Db, double Phase, double Coherence, double Snr, bool Valid);
public record Response(ResponseBin[] Bins, int Windows, double AmbientDbfs);
public record CalibrationPoint(double Hz, double CorrectionDb);
