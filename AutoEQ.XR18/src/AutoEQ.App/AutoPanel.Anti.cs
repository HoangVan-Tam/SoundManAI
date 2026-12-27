using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.Application;
using AutoEQ.XR18;
using System.Threading.Channels;

namespace AutoEQ.App;

internal sealed partial class AutoPanel
{
    private sealed class Input(Action<MeterReading> push):IProgress<MeterReading>
    {
        public void Report(MeterReading value)=>push(value);
    }

    private async Task AntiFeedback(EqController.AutoSession run,CancellationToken cancellation)
    {
        int channel=Demo?1:mic.SelectedIndex+1;
        using var stream=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var token=stream.Token;
        var queue=Channel.CreateBounded<(MeterReading frame,long at)>(8);
        int writing=0;
        var input=new Input(frame=>{
            Audio.AntiFeedback.Validate(frame,channel);
            if(Volatile.Read(ref writing)!=0) return;
            if(!queue.Writer.TryWrite((frame,Environment.TickCount64)))
                throw new IOException("Xử lý chậm. Dừng để tránh dùng tín hiệu cũ.");
        });
        async Task Listen()
        {
            try
            {
                await capture.MonitorAsync((UsbDevice)devices.SelectedItem!,channel,
                    new SpectrumAnalyzer(4096,0,0),input,token).ConfigureAwait(false);
            }
            finally { queue.Writer.TryComplete();stream.Cancel(); }
        }
        var reader=Demo?Task.CompletedTask:Listen();
        try
        {
            long resume=0;
            var detector=new Audio.AntiFeedback();
            var sample=new FeedbackDemo(false);
            while(run.Steps<Budget)
            {
                MeterReading frame;
                long at;
                if(Demo)
                {
                    await Task.Delay(65,token);
                    at=Environment.TickCount64;
                    if(at<resume) continue;
                    frame=sample.Next();
                }
                else
                {
                    (frame,at)=await queue.Reader.ReadAsync(token);
                    if(at<resume) continue;
                    if(Environment.TickCount64-at>250) throw new IOException("Tín hiệu trễ. Đã dừng.");
                }
                double? hz=detector.Observe(frame,channel);
                var r=detector.Current;
                progress.Value=detector.Confirmations;
                level.Text=$"Đỉnh mic {frame.Peaks[channel-1]:F1} dBFS    •    "+(r.Hz>0?
                    $"{r.Hz:F0} Hz    •    tăng {r.Growth:F1} dB trong {r.Seconds:F2} giây    •    nổi {r.Contrast:F1} dB":"chưa có đỉnh hẹp");
                state.Text=r.State switch
                {
                    FeedbackState.Harmonic=>"Có họa âm • giữ nguyên",
                    FeedbackState.Quiet=>"Mic rất nhỏ • vẫn đang nghe",
                    FeedbackState.Rising=>$"Nghi hú • kiểm tra tại bàn ngay • {detector.Confirmations}/3",
                    FeedbackState.Sustained=>"Âm kéo dài • chưa đủ dấu hiệu",
                    FeedbackState.Tracking=>"Theo dõi đỉnh hẹp",
                    _=>"Đang nghe mic…"
                };
                if(hz==null) continue;
                Log($"Nghi hú {hz:F0} Hz • tăng {r.Growth:F1} dB • {Destination.Destination()}");
                if(!Demo) Writing?.Invoke();
                Volatile.Write(ref writing,1);
                var actual=await run.CutAsync(FeedbackEq.Filter(hz.Value,1),token);
                Log($"Đã đọc lại • {actual.Hz:F0} Hz • {actual.Gain:F1} dB • Q {actual.Q:F2}");
                summary.Text=$"Đã cắt {run.Steps}/{Budget} dải    •    "+
                    string.Join("    |    ",run.Cuts.Select(f=>$"{f.Hz:F0} Hz   {f.Gain:F1} dB"));
                resume=Environment.TickCount64+3000;
                Volatile.Write(ref writing,0);
                state.Text="Nghỉ 3 giây sau khi cắt • nếu vẫn hú, hạ mức tại bàn ngay";
                sample=new FeedbackDemo(false,2500);
                detector=new Audio.AntiFeedback();
                progress.Value=0;
            }
        }
        finally
        {
            stream.Cancel();
            try {await reader;} catch(OperationCanceledException) when(token.IsCancellationRequested){}
        }
    }
}
