using System.Net;
using AutoEQ.Audio;
using AutoEQ.Calibration;
using AutoEQ.Domain;
using AutoEQ.XR18;

namespace AutoEQ.App;

internal static class BenchCheck
{
    public static async Task<int> Run(string[] args)
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine(CoreAudioCapture.UnsupportedMessage);
            return 1;
        }
        var log=new DiagnosticLog(Environment.CurrentDirectory);
        Console.WriteLine(log.FilePath);
        var devices=new CoreAudioCapture().Discover().Where(CoreAudioCapture.IsXr18).ToArray();
        bool usb=false;
        log.Record("Tìm XR18 qua USB / ASIO",devices.Length==1?"Chờ thu thử":"Cần đúng một XR18",devices);
        Console.WriteLine($"Số thiết bị USB có tên XR18: {devices.Length}");
        foreach(var device in devices) Console.WriteLine(device);
        if(devices.Length==1)
        {
            try
            {
                using var captureTimeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
                var samples=await new CoreAudioCapture().CaptureCheck(devices[0],new RoomWatch([1],[]),captureTimeout.Token);
                var levels=Soundcheck.Levels(samples);
                usb=levels.Length==18 && levels.All(l=>double.IsFinite(l.Level+l.Peak));
                log.Record("USB 4 giây",usb?"Đã nhận 18 kênh":"Không hợp lệ",levels);
                foreach(var l in levels)Console.WriteLine($"USB {l.Usb:00} RMS {l.Level:F1} Peak {l.Peak:F1} dBFS");
            }
            catch(Exception e){log.Record("USB","Không thu được",e.Message);Console.Error.WriteLine(e.Message);}
        }
        if(args.Length==1)return usb?0:2;
        if (args.Length!=2 || !IPAddress.TryParse(args[1],out var address) || address.ToString()!=args[1])
        {
            log.Record("OSC","Chưa chạy","Nhập địa chỉ IPv4 của bàn trộn sau --bench-read");
            return 2;
        }
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try
        {
            Mixer? desk=null;
            await foreach(var e in new Xr18Connection().WatchAsync(address,timeout.Token))
            {
                if (e.Device!=null) {desk=e.Device;break;}
                if (e.Status!="Đang kết nối") throw new IOException(e.Status);
            }
            if (desk==null) throw new IOException("Không nhận được thông tin nhận dạng XR18.");
            log.Record("Nhận dạng qua OSC","Đã nhận",desk);
            foreach(var path in new[]{SpeakerPath.MainLR,SpeakerPath.SubBus1})
            {
                var probe=new DeskProbe(new EqController(desk,path),path);
                var result=await probe.ReadStable(timeout.Token);
                log.Record(path.Vi(),"Hai lượt đọc trùng khớp",new{result.Values,probe.Pending});
                Console.WriteLine($"{path.Vi()} • cần phục hồi: {(probe.Pending?"có":"không")}\n{MixerEqPanel.Describe(result)}");
            }
            return usb?0:2;
        }
        catch(Exception e)
        {
            log.Record("OSC","Chưa thể tiếp tục",e.Message);
            Console.Error.WriteLine(e.Message);
            return 2;
        }
    }
}
