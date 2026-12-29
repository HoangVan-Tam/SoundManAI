using AutoEQ.Domain;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using AutoEQ.Application;

namespace AutoEQ.Audio;

public sealed partial class CoreAudioCapture : IAudioCapture, IMeasurementCapture
{
    private const string Lib = "AutoEQCapture";
    [DllImport(Lib)] private static extern IntPtr ae_devices();
    [DllImport(Lib)] private static extern int ae_permission(int request);
    [DllImport(Lib)] private static extern int ae_open(uint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string uid, out IntPtr session);
    [DllImport(Lib)] private static extern int ae_health(IntPtr session);
    [DllImport(Lib)] private static extern int ae_read(IntPtr session, [Out] float[] data, int capacity, out uint drops);
    [DllImport(Lib)] private static extern void ae_close(IntPtr session);

    public const string UnsupportedMessage = "Đo bằng tín hiệu phát thử yêu cầu CoreAudio trên macOS. Windows hỗ trợ thu ASIO 18 kênh.";

    private static void EnsureSupported()
    {
        if (!OperatingSystem.IsMacOS()) throw new IOException(UnsupportedMessage);
    }

    public UsbDevice[] Discover()
    {
        if(OperatingSystem.IsWindows())return WindowsAsio.Discover();
        EnsureSupported();
        var ptr = ae_devices();
        if (ptr == IntPtr.Zero) throw new IOException("CoreAudio không tìm được danh sách thiết bị");
        try
        {
            return JsonSerializer.Deserialize<UsbDevice[]>(Marshal.PtrToStringUTF8(ptr)!)!
                .OrderByDescending(IsXr18).ThenBy(d => d.Name).ToArray();
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    public static bool IsXr18(UsbDevice device) =>
        device.Uid=="asio:"+device.Name && WindowsAsioName.Match(device.Name) ||
        device.Name.Replace(" ", "").Replace("-", "").Contains("XR18", StringComparison.OrdinalIgnoreCase);

    public static void Check(UsbDevice device)
    {
        if (device.Inputs != 18 || device.Outputs != 18 || string.IsNullOrEmpty(device.Uid))
            throw new IOException("Chọn XR18 ở chế độ USB 18 vào / 18 ra.");
        if (device.Rate != 48000) throw new IOException("Đặt XR18 ở 48 kHz rồi quét lại.");
    }

    public async Task MonitorAsync(UsbDevice device, int channel, ISpectrumAnalyzer analyzer, IProgress<MeterReading> progress, CancellationToken token)
    {
        Check(device);
        var meter = new LevelMeter(channel);
        await ReadInput(device,(samples,frames)=>
        {
            var block=samples.AsSpan(0,frames*LevelMeter.Channels);
            meter.Add(block);
            analyzer.Add(block,LevelMeter.Channels,channel-1);
            if(meter.Frames>=2400)
                progress.Report(meter.Finish(0) with { Spectrum=analyzer.Snapshot() });
        },token);
    }

    public Task AnalyzeMusicAsync(UsbDevice device, MusicAnalyzer analyzer, IProgress<MusicTrace> progress, CancellationToken token)
    {
        Check(device);
        if(!IsXr18(device)) throw new IOException("Chọn XR18 để phân tích nhạc.");
        return ReadInput(device,(samples,frames)=>
        {
            var trace=analyzer.Add(samples.AsSpan(0,frames*LevelMeter.Channels));
            if(trace!=null) progress.Report(trace);
        },token);
    }

    public Task MonitorAutoAsync(UsbDevice device,int reference,int mic,double delay,Action<MusicTrace> report,CancellationToken token)
    {
        Check(device);
        if(!IsXr18(device)) throw new IOException("Chọn đúng XR18.");
        var analyzer=new MusicAnalyzer(reference,mic,delay);
        var detector=new FeedbackDetector();
        var spectrum=new SpectrumAnalyzer(4096,0,0);
        var meter=new LevelMeter(mic);
        return ReadInput(device,(samples,frames)=>
        {
            var block=samples.AsSpan(0,frames*LevelMeter.Channels);
            meter.Add(block);
            spectrum.Add(block,18,mic-1);
            if(meter.Frames>=2400)
            {
                var r=meter.Finish(0) with {Spectrum=spectrum.Snapshot()};
                if(r.Invalid>0 || r.Peaks[reference-1]>=-3 || r.Peaks[mic-1]>=-3)
                    throw new IOException("Đầu vào lỗi hoặc đạt −3 dBFS. Kiểm tra độ lợi trước khi chạy lại.");
                if(detector.Add(r,mic).State==FeedbackState.Rising)
                    throw new IOException("Nghi hú • hạ đường gây hú ngay trên bàn trộn.");
            }
            var trace=analyzer.Add(block);
            if(trace!=null) report(trace);
        },token);
    }

    public Task RecordInputs(UsbDevice device,Action<float[],int> consume,CancellationToken token)
    {
        Check(device);
        if(!IsXr18(device))throw new IOException("Cần USB XR18.");
        return ReadInput(device,consume,token);
    }

    private async Task ReadInput(UsbDevice device, Action<float[],int> consume, CancellationToken token)
    {
        if(OperatingSystem.IsWindows())
        {
            await WindowsAsio.Capture(device,consume,token);
            return;
        }
        await Permission(token);
        await Task.Run(() =>
        {
            var current = Discover().FirstOrDefault(d => d.Uid == device.Uid && d.Id == device.Id);
            if (current == null) throw new IOException("Thiết bị USB đã thay đổi. Quét lại thiết bị.");
            Check(current);
            token.ThrowIfCancellationRequested();
            var samples = new float[8192 * LevelMeter.Channels];
            Ensure(ae_open(device.Id, device.Uid, out var session));
            try
            {
                var silence = Stopwatch.StartNew();
                var health = Stopwatch.StartNew();
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    if (health.ElapsedMilliseconds >= 500)
                    {
                        Ensure(ae_health(session));
                        health.Restart();
                    }
                    int frames = ae_read(session, samples, samples.Length, out uint drops);
                    if (frames < 0)
                    {
                        Ensure(ae_health(session));
                        throw new IOException("Lỗi bộ đệm CoreAudio");
                    }
                    if (frames == 0)
                    {
                        if (silence.ElapsedMilliseconds > 2000) throw new IOException("Không nhận được khung CoreAudio trong 2 giây.");
                        Thread.Sleep(1);
                        continue;
                    }
                    silence.Restart();
                    if (drops != 0) throw new IOException("Mất khối âm thanh. Hãy thu lại.");
                    consume(samples,frames);
                }
            }
            finally { ae_close(session); }
        }, token);
    }

    private static async Task Permission(CancellationToken token)
    {
        EnsureSupported();
        token.ThrowIfCancellationRequested();
        int permission = ae_permission(1);
        while (permission == 0)
        {
            await Task.Delay(250, token);
            permission = ae_permission(0);
        }
        if (permission == -2) throw new IOException("Mở ứng dụng macOS bằng ./run-macos.sh để xin quyền truy cập.");
        if (permission != 1) throw new IOException("Cấp quyền mic trong Cài đặt hệ thống → Quyền riêng tư và bảo mật.");
    }

    [DllImport(Lib)] private static extern void ae_stop(IntPtr session);
    [DllImport(Lib)] private static extern int ae_measure_mask(uint id, [MarshalAs(UnmanagedType.LPUTF8Str)] string uid,
        out IntPtr session, [In] float[] stimulus, int length, int outputMask, int mic, int reference);

    public async Task<CapturePair> MeasureAsync(UsbDevice device, Routing route, float[] stimulus,
        IProgress<int> progress, CancellationToken token)
    {
        route.Validate();
        Check(device);
        if (!IsXr18(device)) throw new IOException("Để phát tín hiệu đo, thiết bị USB phải có tên chứa XR18.");
        EnsureSupported();
        if (ae_permission(0) != 1)
        {
            await Permission(token);
            throw new IOException("Đã cấp quyền. Kiểm tra lại định tuyến và xác nhận lượt đo mới.");
        }
        return await Task.Run(() =>
        {
            var current = Discover().SingleOrDefault(d => d.Id == device.Id && d.Uid == device.Uid);
            if (current != device) throw new IOException("Thiết bị USB đã thay đổi. Quét lại trước khi đo.");
            var data = new float[8192*18];
            var pair = new CapturePair(new float[stimulus.Length], new float[stimulus.Length]);
            token.ThrowIfCancellationRequested();
            Ensure(ae_measure_mask(device.Id, device.Uid, out var session, stimulus, stimulus.Length,
                route.OutputMask, route.Mic-1, route.Reference-1));
            try
            {
                using var halt = token.Register(() => ae_stop(session));
                int written = 0, last = -1;
                var stalled = Stopwatch.StartNew();
                while (written < stimulus.Length)
                {
                    token.ThrowIfCancellationRequested();
                    int frames = ae_read(session,data,data.Length,out uint lost);
                    if (lost != 0) throw new IOException("Tràn bộ đệm USB. Đã hủy đo.");
                    if (frames < 0) { Ensure(ae_health(session)); throw new IOException("Lỗi thu âm."); }
                    if (frames == 0)
                    {
                        if (stalled.ElapsedMilliseconds > 500) throw new IOException("Luồng USB bị gián đoạn.");
                        Thread.Sleep(1);
                        continue;
                    }
                    stalled.Restart();
                    for (int i=0; i<frames && written<stimulus.Length; i++, written++)
                    {
                        pair.Reference[written] = data[18*i + route.Reference-1];
                        pair.Mic[written] = data[18*i + route.Mic-1];
                    }
                    int tenth = written/4800;
                    if (tenth != last)
                    {
                        Ensure(ae_health(session));
                        progress.Report(tenth);
                        last = tenth;
                        if (tenth >= 30 && tenth < 100 && tenth%5 == 0)
                        {
                            double sum = 0;
                            for (int i=written-24000; i<written; i++) sum += pair.Reference[i]*pair.Reference[i];
                            if (sum/24000 < 1e-10) throw new IOException("Thiếu tín hiệu tham chiếu. Kiểm tra đường gửi USB.");
                        }
                    }
                }
                return pair;
            }
            finally { ae_stop(session); ae_close(session); }
        },token);
    }

    private static void Ensure(int status)
    {
        if (status != 0) throw new IOException(status switch
        {
            -1010 => "Quá tải hoặc đầu vào không hợp lệ. Đã ngừng phát.",
            -1011 => "Tín hiệu không an toàn hoặc cấu hình ngõ ra USB không được hỗ trợ.",
            -1012 => "Mất đồng bộ vào/ra. Đã ngừng phát.",
            -1009 => "Gián đoạn đồng hồ lấy mẫu. Hãy thu lại.",
            -1003 => "Thiết bị USB đã ngắt kết nối",
            -1004 => "Tần số lấy mẫu đã thay đổi. Đặt lại 48 kHz rồi quét lại.",
            -1005 or -1006 => "Cấu hình thiết bị thay đổi. Quét lại thiết bị.",
            _ => $"CoreAudio không thu được âm thanh (OSStatus {status})"
        });
    }
}
