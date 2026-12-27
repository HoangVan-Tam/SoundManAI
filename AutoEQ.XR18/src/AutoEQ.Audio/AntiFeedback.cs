using AutoEQ.Application;

namespace AutoEQ.Audio;

public sealed class AntiFeedback
{
    private readonly FeedbackDetector detector=new();
    private double center;
    public int Confirmations {get;private set;}
    public FeedbackReading Current=>detector.Current;

    public static void Validate(MeterReading frame,int channel)
    {
        if(channel<1 || channel>frame.Peaks.Length || frame.Dropped!=0 || frame.Invalid!=0 ||
           !double.IsFinite(frame.Peaks[channel-1]+frame.Rms) || frame.Peaks[channel-1]>=-3 || frame.Clips!=0)
            throw new IOException("Quá tải (≥ −3 dBFS) hoặc lỗi tín hiệu. Kiểm tra mic tại bàn trộn.");
    }

    private Spectrum? last;
    public double? Observe(MeterReading frame,int channel)
    {
        Validate(frame,channel);
        var r=detector.Add(frame,channel);
        if(r.State==FeedbackState.Invalid) throw new IOException("Phổ tín hiệu không hợp lệ.");
        if(r.State!=FeedbackState.Rising || r.Contrast<22)
        {
            Confirmations=0;
            return null;
        }
        if(ReferenceEquals(last,frame.Spectrum)) return null;
        last=frame.Spectrum;
        if(Confirmations==0 || Math.Abs(r.Hz-center)>Math.Max(4,center*.004))
        {
            center=r.Hz;
            Confirmations=0;
        }
        return ++Confirmations==3?r.Hz:null;
    }
}
