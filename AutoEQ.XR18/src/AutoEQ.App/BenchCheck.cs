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
        var log=new DiagnosticLog(Environment.CurrentDirectory);
        Console.WriteLine(log.FilePath);
        var devices=new CoreAudioCapture().Discover().Where(CoreAudioCapture.IsXr18).ToArray();
        bool usb=devices.Any(d=>d.Inputs==18 && d.Outputs==18 && d.Rate==48000 && d.Uid.Length>0);
        log.Record("Tìm XR18 qua CoreAudio",usb?"Đúng định dạng":"Chưa thể tiếp tục",devices);
        Console.WriteLine($"Số thiết bị USB có tên XR18: {devices.Length}");
        foreach(var device in devices) Console.WriteLine(device);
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
