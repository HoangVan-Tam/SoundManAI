using AutoEQ.Application;
using AutoEQ.Domain;

namespace AutoEQ.Audio;

public sealed record CheckLevel(int Usb,double Level,double Peak)
{
    public bool Active=>Level>=-55;
    public string Gain=>!Active?"Chưa đủ tín hiệu":Peak>-12?$"Giảm Gain khoảng {Math.Ceiling(Peak+15)} dB rồi thử lại":
        Peak< -30?"Kiểm tra nguồn, dây và Gain bằng tai":"Giữ Gain • còn dự phòng";
}

public sealed record SoloResult(CheckLevel Meter,InstrumentVote Vote,Instrument Role);

public static class Soundcheck
{
    public static CheckLevel[] Levels(float[] data)
    {
        if(data.Length!=RoomFusion.Frames*18)throw new IOException("Cần đủ 4 giây USB 18 kênh.");
        var power=new double[18];var peaks=new double[18];
        for(int i=0;i<data.Length;i++)
        {
            double x=data[i];
            if(!double.IsFinite(x))throw new IOException("Mẫu USB không hợp lệ.");
            int n=i%18;
            power[n]+=x*x;peaks[n]=Math.Max(peaks[n],Math.Abs(x));
        }
        return Enumerable.Range(0,18).Select(i=>new CheckLevel(i+1,
            10*Math.Log10(Math.Max(1e-12,power[i]/RoomFusion.Frames)),20*Math.Log10(Math.Max(1e-6,peaks[i])))).ToArray();
    }
    public static int[] Detect(CheckLevel[] levels,int rta,int main,int[] buses)=>
        levels.Where(m=>m.Usb<=16 && m.Usb!=rta && m.Usb!=main && !buses.Contains(m.Usb) && m.Active)
            .Select(m=>m.Usb).ToArray();

    public static SoloResult Solo(float[] data,int channel,int[] sources,Instrument manual,Func<float[],InstrumentVote> predict)
    {
        var levels=Levels(data);
        var input=levels[channel-1];
        if(!input.Active || input.Peak> -12)throw new IOException($"CH {channel:00} • {input.Peak:F1} dBFS • {input.Gain}");
        if(sources.Any(ch=>ch!=channel && levels[ch-1].Level>input.Level-6))
            throw new IOException($"Chỉ chơi CH {channel:00}. Kênh khác đang quá lớn, kiểm tra dây và thử lại.");
        var mono=new float[RoomFusion.Frames];
        for(int i=0;i<mono.Length;i++)mono[i]=data[i*18+channel-1];
        var vote=predict(mono);
        var role=manual==Instrument.Unknown?vote.Kind:manual;
        if(role==Instrument.Unknown)throw new IOException("Chưa nhận ra nguồn. Thử lại hoặc chọn vai trò thủ công rồi quét lại.");
        return new(input,vote,role);
    }

    public static string Summary(RoomFrame f)
    {
        var rows=f.Rows.Where(r=>r.Points>=8 && r.Source.Level>=-55).ToArray();
        var spread=rows.Length==0?"chưa đủ phổ":$"{rows.Average(r=>Math.Abs(r.Source.Excess)):F1} dB ({rows.Length}/{f.Rows.Length} kênh)";
        return $"Main {f.Main:F1} • RTA {f.Rta:F1} dBFS • độ lệch phổ trung bình {spread}";
    }
    public static string Compare(RoomFrame before,RoomFrame after)
    {
        if(before.Valid==0 || after.Valid==0 || !before.Rows.Select(x=>(x.Source.Channel,x.Source.Kind))
            .SequenceEqual(after.Rows.Select(x=>(x.Source.Channel,x.Source.Kind))))throw new IOException("Hai lượt khác nguồn hoặc thiếu phổ.");
        string Spectrum(RoomRow row)=>row.Points>=8?$"{row.Source.Excess:+0.0;-0.0;0} dB":"thiếu phổ";
        return $"TRƯỚC   {Summary(before)}\nSAU         {Summary(after)}\n"+
            string.Join("\n",before.Rows.Zip(after.Rows,(a,b)=>
                $"CH {a.Source.Channel:00}   {a.Source.Kind.Name()}   •   USB {a.Source.Level:F1} → {b.Source.Level:F1} dBFS   •   {a.Source.Tone.Hz} Hz   {Spectrum(a)} → {Spectrum(b)}"));
    }
}
public sealed partial class CoreAudioCapture
{
    public async Task<float[]> CaptureCheck(UsbDevice device,RoomWatch watch,CancellationToken token)
    {
        Check(device);
        if(!IsXr18(device))throw new IOException("Chọn đúng XR18.");
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);
        var data=new float[RoomFusion.Frames*18];int pos=0;
        try
        {
            await ReadInput(device,(samples,count)=>{
                var chunk=samples.AsSpan(0,Math.Min(count*18,data.Length-pos));
                watch.Feed(chunk,_=>throw new IOException("Nghi hú • hạ đường gây hú tại bàn ngay. Chưa ghi EQ."));
                chunk.CopyTo(data.AsSpan(pos));pos+=chunk.Length;
                if(pos==data.Length)stop.Cancel();
            },stop.Token);
        }
        catch(OperationCanceledException) when(pos==data.Length && !token.IsCancellationRequested){}
        token.ThrowIfCancellationRequested();
        if(pos!=data.Length)throw new IOException("Thiếu dữ liệu USB.");
        return data;
    }
}
