using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;

namespace AutoEQ.App;
internal sealed partial class RoomPanel
{
    bool OneTouch=>direction.SelectedIndex==19;
    readonly TextBlock oneNotice=Text("");
    bool configuringOne;

    void OneButtons(bool idle,bool pending)
    {
        oneNotice.IsVisible=OneTouch;
        findSources.IsVisible=soloCheck.IsVisible=listen.IsVisible=consent.IsVisible=!OneTouch;
        setupFour.IsVisible=voiceRun.IsVisible=!OneTouch;
        muteFour.IsVisible=restoreFour.IsVisible=!OneTouch || desk?.HasSetup==true;
        start.FontSize=OneTouch?15:14;
        if(!OneTouch)return;
        bool fresh=desk?.HasSetup!=true;
        start.IsEnabled=idle && !pending && desk!=null && memory!=null && (Demo || usb.SelectedItem!=null);
        start.Content=Demo?"Chạy AI Live mô phỏng":fresh?"Đã tắt loa • Thiết lập và chạy AI Live":"Chạy AI Live với 4 FX đã lưu";
        hint.Text="Chơi và hát cùng lúc • quét hai lượt • tự chuyển sang Live • Esc để dừng.";
        oneNotice.Text=Demo?"Dữ liệu mẫu • không ghi lên XR18.":$"XR18 {mixer?.Address} • "+(fresh?
            "Trước khi bấm, tắt loa ngoài. Chỉ mở ở mức thấp khi ứng dụng báo đo phòng. ":
            "Dùng lại cấu hình đã xác minh. Nếu mic thay đổi, dừng và khôi phục FX gốc trước. ")+
            "Bấm chạy để duyệt EQ, fader, nén, Gate, chống hú và 4 FX chung trên XR18 đã kết nối. Kiểm tra đúng Main, RTA, USB trước xử lý và Bus không phải Sub.";
        if(idle && !pending && solos.Count==0)guideLine.Text="Chỉ quét kênh đã đánh dấu. Tự bảo vệ EQ mic khi chưa chỉ định đích. Kênh chưa rõ sẽ được bỏ qua.";
    }

    void Phase(string text)
    {
        status.Text=text;guideLine.Text=text;
    }

    async Task ScanBand(YamnetModel model,CancellationToken ct)
    {
        if(desk==null || memory==null || desk.Pending)throw new IOException("Kiểm tra mixer, sân khấu và lịch sử phiên trước.");
        ClearCheck();preview=null;
        int rta=mic.SelectedIndex+1,main=mix.SelectedIndex+1;
        var buses=monitors.Where(x=>x.SelectedIndex>0).Select(x=>x.SelectedIndex).ToArray();
        var ports=LiveScan.Candidates(inputs.Where(x=>x.use.IsChecked==true).Select(x=>x.ch).ToArray(),rta,main,buses);
        var roles=inputs.Select(x=>(Instrument)x.kind.SelectedIndex).ToArray();
        var watch=new RoomWatch(ports,buses,main,rta);
        foreach(var x in inputs)x.detail.Text=ports.Contains(x.ch)?"Đang nghe…":"Ngoài nhóm phối âm";
        async Task<SoloResult[]> Read(int pass)
        {
            Phase($"1/4 • Nhận diện USB {pass}/2 • cả ban tiếp tục chơi và hát.");
            if(Demo)
            {
                await Task.Delay(300,ct);
                return ports.Where(n=>n<=2).Select(n=>{
                    var kind=n==1?Instrument.Lead:Instrument.Electric;
                    return new SoloResult(new(n,n==1?-32:-21,-15),new(kind,.84),kind);
                }).ToArray();
            }
            var data=await capture.CaptureCheck((UsbDevice)usb.SelectedItem!,watch,ct);
            liveGain.Add(data,18,ports);
            return await Task.Run(()=>LiveScan.Read(data,ports,model.Predict,ct),ct);
        }
        var first=await Read(1);
        var second=await Read(2);
        ct.ThrowIfCancellationRequested();
        foreach(var r in LiveScan.Confirm(first,second,roles))solos.Add(r.Meter.Usb,r);
        detected=solos.Keys.Order().ToArray();
        foreach(var x in inputs)x.detail.Text=solos.TryGetValue(x.ch,out var r)?r.Role.Name():
            ports.Contains(x.ch)?"Bỏ qua • tín hiệu yếu hoặc chưa rõ":"Ngoài nhóm phối âm";
        var skipped=ports.Except(detected).ToArray();
        results.Text=string.Join(" • ",solos.Select(x=>$"CH {x.Key:00} {x.Value.Role.Name()}"))+
            (skipped.Length==0?"":"\nBỏ qua CH "+string.Join(", ",skipped));
        if(!solos.Values.Any(r=>IsMic(r.Role)))
            throw new IOException("Chưa xác nhận được mic. Hát rõ trong cả hai lượt hoặc chọn vai trò trước khi chạy.");
        if(!desk.HasSetup && solos.Any(x=>IsMic(x.Value.Role) && chosenLocks.Contains((x.Key,LiveControl.Fx))))
            throw new IOException("Mic đang khóa FX Send. Không thay đổi đường gửi khi thiết lập.");
    }

    async Task StartBand(RoomRoute route,ShieldRoute[] paths,YamnetModel model,CancellationToken ct)
    {
        var rows=route.Channels.Select(n=>solos[n]).ToArray();
        var roles=rows.Select(x=>x.Role).ToArray();
        int[] mics=rows.Where(x=>IsMic(x.Role)).Select(x=>x.Meter.Usb).ToArray();
        var sources=rows.Select(r=>new BandSource(r.Meter.Usb,r.Role,r.Meter.Level,r.Meter.Peak,0)).ToArray();
        Phase("2/4 • Kiểm tra EQ, fader, bộ xử lý và đường chống hú…");
        await desk!.CheckIntegratedInputs(sources,paths,route.Mic,route.Mix,memory!,ct);
        bool fresh=!desk.HasSetup;
        if(fresh)
        {
            configuringOne=true;
            if(!Demo)Writing?.Invoke();
            await desk.ConfigureFx(mics,true,s=>Phase("2/4 • "+s),ct);
        }
        await desk.LoadAutoRack(mics,ct);
        await desk.PrepareRack(mics,ct,true);
        await desk.VerifyRack(ct);
        configuringOne=false;
        setupInfo.Text=desk.RackSummary;
        if(!Demo)oneNotice.Text="Đã xác minh FX • mở loa ở mức thấp và nghe kiểm tra. Esc dừng tự động, không tắt loa.";
        var buses=paths.Where(x=>x.Mic==0).Select(x=>x.Usb).ToArray();
        var watch=new RoomWatch(mics,buses,route.Mix,route.Mic);
        for(int attempt=0;attempt<10;attempt++)
        {
            Phase("3/4 • FX đã xác minh. "+(fresh && !Demo?"Mở loa ở mức thấp. ":"")+"Cả ban chơi và hát để đo Main và phòng.");
            RoomFrame frame;
            float[] data=[];
            if(Demo)
            {
                await Task.Delay(350,ct);
                frame=new(-20,-28,350,rows.Select((r,i)=>new RoomRow(sources[i],r.Vote,38,new(-56,-22,-17))).ToArray(),-14,-18);
            }
            else
            {
                data=await capture.CaptureCheck((UsbDevice)usb.SelectedItem!,watch,ct);
                frame=await Task.Run(()=>RoomFusion.Measure(data,route,model.Predict,roles,ct),ct);
            }
            ct.ThrowIfCancellationRequested();
            if(frame.MainPeak> -12 || frame.RtaPeak> -12 || frame.Rows.Any(r=>r.Source.Peak> -12))
            {
                liveGain.ObserveMain(frame.MainPeak);
                foreach(var row in frame.Rows)liveGain.Observe(new(row.Source.Channel,row.Source.Level,row.Source.Peak));
                var hot=frame.Rows.Select(r=>r.Source).MaxBy(s=>s.Peak);
                throw new IOException(hot!=null && hot.Peak> -12?
                    $"{hot.Label} • {new CheckLevel(hot.Channel,hot.Level,hot.Peak).Gain}":
                    $"{(frame.MainPeak> -12?"Main LR":"RTA")} vượt −12 dBFS. Kiểm tra mức trước khi phối âm.");
            }
            if(frame.Valid==0 || frame.Rows.Any(r=>r.Source.Level< -55))continue;
            ReviewCheck(frame,paths,data);
            preview=lastFrame=frame;ObserveRoom(frame,Demo);Show(frame,0,true);
            Phase("4/4 • Đã đo phòng • đang khởi động phối âm và chống hú.");
            return;
        }
        throw new IOException("Chưa đủ tín hiệu Main, RTA hoặc kênh nguồn. Đã dừng trước khi phối âm.");
    }
}
