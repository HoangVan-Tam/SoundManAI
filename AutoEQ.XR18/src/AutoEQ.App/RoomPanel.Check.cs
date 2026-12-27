using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    bool Checking=>direction.SelectedIndex==11 || Vocal || FxMode;
    readonly StackPanel checkPanel=new(){Spacing=5};
    readonly Button findSources=Button("1  Quét nguồn"),soloCheck=Button("2  Thử riêng"),
        saveCheck=Button("Lưu hồ sơ"),loadCheck=Button("Nạp hồ sơ"),openReports=Button("Thư mục báo cáo");
    readonly TextBox bandName=new(){Width=165,MaxLength=60,Text="Ban nhạc 01"};
    readonly TextBox venue=new(){Width=165,MaxLength=60,Text="Phòng tập"};
    readonly TextBlock guideLine=Text(""),results=Text("");
    readonly Dictionary<int,SoloResult> solos=[];
    int[] detected=[];
    bool applying;
    string Band=>bandName.Text?.Trim()??"";
    string Venue=>venue.Text?.Trim()??"";
    void SetupCheck()
    {
        checkPanel.Children.Add(Row(Text("Ban nhạc"),bandName,Text("Địa điểm"),venue,saveCheck,loadCheck,openReports));
        SetupVoice();SetupFx();
        guideLine.Foreground=Brushes.Turquoise;
        checkPanel.Children.Add(Row(findSources,soloCheck,guideLine));
        results.Foreground=Brushes.LightSkyBlue;
        checkPanel.Children.Add(new ScrollViewer{Content=results,MaxHeight=100});
        Children.Add(checkPanel);
        foreach(var b in new[]{findSources,soloCheck})b.Click+=async (_,_)=>await Run(b);
        foreach(var b in new[]{saveCheck,loadCheck,openReports})b.Click+=(_,_)=>ProfileAction(b);
        foreach(var box in new[]{bandName,venue})box.TextChanged+=(_,_)=>{if(Checking && active==null)Reset();};
    }
    void ClearCheck()
    {
        fxTimeline.Clear();if(FxMode)voiceInfo.Text=OneTouch?"AI sẽ nhận diện riêng từng kênh USB. Có thể chọn trước vai trò hát chính hoặc hát bè.":AutoFour?"Thử riêng từng mic và gán chống hú. Bấm 2B trước khi đo cả ban.":Integrated?"Quét và thử từng nguồn. Gán đường chống hú cho mọi mic. Kiểm tra bộ xử lý, đo mốc 4 FX rồi đo cả ban.":"Chọn thể loại, đặt tên cho từng mic rồi quét. Chỉ chọn FX 1–4 đã xác nhận là vang.";
        takes.Clear();if(Vocal)VoiceSummary();
        solos.Clear();detected=[];results.Text="";
        guideLine.Text="Chơi cùng lúc trong 4 giây • quét sẽ chọn lại các CH có tín hiệu.";
    }
    void CheckButtons(bool idle,bool pending)
    {
        VoiceButtons(idle,pending);FxButtons(idle,pending);
        checkPanel.IsVisible=Checking && !showing;
        bandName.IsEnabled=venue.IsEnabled=loadCheck.IsEnabled=idle && !pending;
        saveCheck.IsEnabled=openReports.IsEnabled=idle;
        bool ready=idle && !pending && (Demo || usb.SelectedItem!=null);
        findSources.IsEnabled=ready;
        soloCheck.IsEnabled=ready && solos.Count<detected.Length;
        if(Checking)listen.IsEnabled=ready && detected.Length>0 && solos.Count==detected.Length;
        listen.Content=Checking?"3  Đo cả ban":"Đo thử 4 giây";
        start.Content=Checking?"4  Cân và đo lại":"Chạy tự động";
    }
    void ProfileAction(Button action)
    {
        if(active!=null)return;
        try
        {
            var dir=CheckProfile.DirectoryFor(folder,Demo);
            if(action==openReports)
            {
                Directory.CreateDirectory(dir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/usr/bin/open"){ArgumentList={dir}});
                return;
            }
            if(action==saveCheck)
            {
                var channels=inputs.Where(x=>x.use.IsChecked==true).ToArray();
                var paths=channels.Where(x=>targets[x.ch-1].SelectedIndex>0)
                    .Select(x=>new ShieldRoute(x.ch,x.ch,targets[x.ch-1].SelectedIndex-1))
                    .Concat(monitors.Select((b,i)=>new ShieldRoute(0,b.SelectedIndex,i+1)).Where(x=>x.Usb>0)).ToArray();
                new CheckProfile(Band,Venue,stage.SelectedIndex+1,mic.SelectedIndex+1,mix.SelectedIndex+1,delay.SelectedIndex,slot.SelectedIndex,
                    channels.Select(x=>x.ch).ToArray(),channels.Select(x=>solos.TryGetValue(x.ch,out var s)?s.Role:(Instrument)x.kind.SelectedIndex).ToArray(),
                    paths,chosenLocks.Select(l=>new CheckLock(l.channel,l.key)).ToArray()).Save(folder,Demo);
                status.Text="Đã lưu cấu hình và khóa • cùng tên và sân khấu sẽ cập nhật hồ sơ.";return;
            }
            var p=CheckProfile.Load(folder,Demo,Band,Venue,stage.SelectedIndex+1);
            applying=true;
            try
            {
                mic.SelectedIndex=p.Rta-1;mix.SelectedIndex=p.Main-1;slot.SelectedIndex=p.Fx;delay.SelectedIndex=p.Delay;
                foreach(var x in inputs)
                {
                    int i=Array.IndexOf(p.Channels,x.ch);
                    x.use.IsChecked=i>=0;x.kind.SelectedIndex=i<0?0:(int)p.Roles[i];
                    targets[x.ch-1].SelectedIndex=0;
                }
                foreach(var b in monitors)b.SelectedIndex=0;
                foreach(var path in p.Paths)
                    if(path.Mic==0)monitors[path.Bus-1].SelectedIndex=path.Usb;
                    else targets[path.Mic-1].SelectedIndex=path.Bus+1;
                chosenLocks.Clear();foreach(var l in p.Locks)chosenLocks.Add((l.Channel,l.Key));
            }
            finally{applying=false;Reset();}
            status.Text="Đã nạp • kiểm tra cổng, vai trò, khóa và quét lại. Chưa ghi mixer.";
        }
        catch(Exception e){status.Text=e.Message;}
    }
    async Task CheckInput(bool scanAll,CancellationToken ct)
    {
        preview=null;lastFrame=null;consent.IsChecked=false;
        if(Band=="" || Venue=="")throw new IOException("Nhập ban nhạc và địa điểm.");
        int rta=mic.SelectedIndex+1,main=mix.SelectedIndex+1;
        int[] buses=monitors.Select(b=>b.SelectedIndex).Where(n=>n>0).ToArray();
        if(scanAll)ClearCheck();
        int n=scanAll?0:detected[solos.Count];
        var candidates=Enumerable.Range(1,16).Except([rta,main,..buses]).ToArray();
        var watch=new RoomWatch(candidates,buses,main,rta,(_,_)=>false);
        status.Text=scanAll?"Cả ban chơi • đang quét USB…":$"Chỉ CH {n:00} chơi • đang đo…";
        if(Demo)await Task.Delay(350,ct);
        var data=Demo?null:await capture.CaptureCheck((UsbDevice)usb.SelectedItem!,watch,ct);
        if(scanAll)
        {
            var levels=data==null?new CheckLevel[]{new(1,-32,-15),new(2,-21,-15)}:Soundcheck.Levels(data);
            var found=Soundcheck.Detect(levels,rta,main,buses);
            if(found.Length==0)throw new IOException("Chưa có nguồn. Kiểm tra USB trước xử lý và chơi lại.");
            applying=true;
            try{foreach(var x in inputs)x.use.IsChecked=found.Contains(x.ch);}
            finally{applying=false;Reset();}
            detected=found;
            results.Text="Đã chọn   •   "+string.Join("   |   ",levels.Where(l=>found.Contains(l.Usb)).Select(l=>$"CH {l.Usb:00}  {l.Peak:F1} dBFS"));
            status.Text="Đối chiếu nguồn và đích chống hú • chưa ghi bàn.";
        }
        else
        {
            var manual=(Instrument)inputs[n-1].kind.SelectedIndex;
            var guess=n==1?Instrument.Lead:Instrument.Electric;
            SoloResult result;
            if(data==null)result=new(new(n,n==1?-32:-21,-15),new(guess,.84),manual==Instrument.Unknown?guess:manual);
            else result=await Task.Run(()=>{
                using var model=new YamnetModel();
                return Soundcheck.Solo(data,n,detected,manual,model.Predict);
            },ct);
            ct.ThrowIfCancellationRequested();
            await AnalyzeSinger(n,result.Role,data,ct);
            solos[n]=result;
            inputs[n-1].detail.Text=$"AI {result.Vote.Kind.Name()} → {result.Role.Name()}   •   {result.Meter.Gain}";
            results.Text=string.Join("\n",solos.Select(k=>$"CH {k.Key:00}   {k.Value.Role.Name()}   •   đỉnh {k.Value.Meter.Peak:F1} dBFS   •   {k.Value.Meter.Gain}"));
            status.Text=$"CH {n:00} • {result.Role.Name()} • {result.Meter.Gain}";
        }
        guideLine.Text=solos.Count==detected.Length?"Mời cả ban chơi cùng • bấm 3 để đo Main, RTA và kiểm tra đường loa.":
            $"Chỉ CH {detected[solos.Count]:00} chơi ở mức biểu diễn • bấm 2 khi sẵn sàng ({solos.Count}/{detected.Length}).";
    }

    void ReviewCheck(RoomFrame f,ShieldRoute[] paths,float[] data)
    {
        if(f.Rows.Any(x=>x.Source.Kind==Instrument.Unknown || x.Source.Level< -55 || x.Source.Peak> -12) ||
            f.MainPeak> -12 || f.RtaPeak> -12)
            throw new IOException("Kiểm tra nguồn nhỏ hoặc đỉnh vượt −12 dBFS. Thử lại ở mức phù hợp.");
        if(data.Length>0)
        {
            var levels=Soundcheck.Levels(data);
            foreach(var m in paths.Where(x=>x.Mic==0))
                if(levels[m.Usb-1].Level< -65 || levels[m.Usb-1].Peak> -12)
                    throw new IOException($"{m.Label} • thiếu tín hiệu hoặc đỉnh vượt −12 dBFS.");
        }
    }
    void FinishCheck(RoomFrame before,RoomFrame after,ShieldRoute[] paths,double[] reference)
    {
        var rows=after.Rows.Select(r=>r.Source).ToArray();
        var report=Soundcheck.Compare(before,after)+"\n"+BandDesk.Balance(rows,reference,desk!.CheckLevels(rows));
        if(FxMode)report=(Integrated?"AI TOÀN DIỆN + FX • ":"AI VOCAL FX • ")+Style+" • "+(OneTouch?"Một nút • Tiếp tục Live":voiceRun.SelectedItem)+"\n"+string.Join("\n",fxTimeline)+"\n"+report;
        if(Vocal)report="GIỌNG TRƯỚC   "+VoiceReport(before)+"\nGIỌNG SAU   "+VoiceReport(after)+"\n"+report+
            "\nCao độ và phụ âm đo từ USB trước xử lý. Nghe lại trên loa để đánh giá kết quả. "+
            (voiceRun.SelectedIndex==1?"Báo cáo kết thúc trước phần Live.":"Đã chọn tự dừng.");
        var dir=CheckProfile.DirectoryFor(folder,Demo);
        Directory.CreateDirectory(dir);
        var file=$"{(Integrated?"LiveMixFX":FxMode?"VocalFX":Vocal?"Vocal":"Soundcheck")}-{DateTime.Now:yyyyMMdd-HHmmss-fff}.txt";
        File.WriteAllText(Path.Combine(dir,file),$"{(Demo?"MÔ PHỎNG • số liệu minh họa":"XR18 • "+mixer?.Address)}   {DateTime.Now:g}\n{Band} • {Venue} • {stage.SelectedItem}\n"+
            $"RTA {mic.SelectedItem} • Main {mix.SelectedItem} • {slot.SelectedItem}\n"+
            string.Join("\n",solos.Select(k=>$"CH {k.Key:00} {k.Value.Role.Name()} • đỉnh {k.Value.Meter.Peak:F1} • {k.Value.Meter.Gain}"))+
            "\nĐường đã dò • "+string.Join(" | ",paths.Select(x=>x.Label))+"\n"+report+
            "\nĐộ lệch là chỉ báo theo dải tần, cần nghe đối chiếu.\nThay đổi trước khi giữ hoặc hoàn tác\n"+string.Join("\n",desk!.Recorded));
        results.Text=report;guideLine.Text=$"Đã đo lại • {file}";
        status.Text="Đã dừng tự động • xem báo cáo, nghe lại rồi giữ hoặc hoàn tác.";
    }
}
