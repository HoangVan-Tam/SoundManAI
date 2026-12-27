using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Calibration;
using Avalonia.Controls;
using Avalonia.Media;
using System.Threading.Channels;
namespace AutoEQ.App;

internal sealed class StagePanel:StackPanel
{
    private static TextBlock Text(string s)=>new(){Text=s,TextWrapping=TextWrapping.Wrap};
    private static StackPanel Row(params Control[] controls)
    {
        var r=new StackPanel{Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=10};
        foreach(var c in controls){c.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;r.Children.Add(c);}
        return r;
    }
    private static ComboBox Box(string[] names,int width=150,int index=0)=>new(){ItemsSource=names,SelectedIndex=index,Width=width};
    private static string[] Numbers(string label,int n)=>Enumerable.Range(1,n).Select(i=>$"{label} {i:00}").ToArray();
    private static Button Btn(string s)=>new(){Content=s};
    private sealed class Line(int i)
    {
        public readonly ComboBox Mic=Box(Numbers("Mic",16),100,i),Usb=Box(Numbers("USB",18),110,i),
            Bus=Box(["EQ kênh","Bus 1","Bus 2","Bus 3","Bus 4","Bus 5","Bus 6"],125,i==1?2:0);
        public readonly TextBox Name=new(){Width=220,Text=$"Người hát {i+1}",MaxLength=40};
        public StageInput Read()=>new(Mic.SelectedIndex+1,Usb.SelectedIndex+1,Bus.SelectedIndex,Name.Text?.Trim()??"");
    }
    private readonly CoreAudioCapture capture;
    private readonly StageFiles files;
    private readonly string folder;
    private readonly StackPanel setup=new(){Spacing=10},test=new(){Spacing=10},live=new(){Spacing=10},past=new(){Spacing=10},rows=new(){Spacing=5},meters=new(){Spacing=5};
    private readonly TextBox title=new(){Width=260,Text="Buổi thử sân khấu",MaxLength=60},note=new(){Width=340,Watermark="Ví dụ • MC đổi mic",MaxLength=160};
    private readonly ComboBox mode=Box(["Mô phỏng","XR18 qua USB"],175),device=new(){Width=330},groups=new(){Width=285},saved=new(){Width=420},
        filter=Box(["Tất cả","Nghi hú","Đỉnh cao","Tín hiệu nhỏ","Ghi chú","Hệ thống"],155);
    private readonly Button scan=Btn("Quét USB"),add=Btn("+ Mic"),remove=Btn("Bỏ dòng cuối"),import=Btn("Nạp nhóm"),validate=Btn("Kiểm tra sơ đồ"),
        run=Btn("Thử lần lượt"),matrix=Btn("Xem âm lọt"),gain=Btn("Xem mức và gợi ý"),start=Btn("Bắt đầu nghe"),stop=Btn("Dừng • Esc"),
        mark=Btn("Đánh dấu"),save=Btn("Lưu phiên"),reload=Btn("Mở bản lưu"),export=Btn("Xuất ZIP"),prev=Btn("− 1 giây"),next=Btn("+ 1 giây");
    private readonly Button[] nav=[Btn("1   Chuẩn bị"),Btn("2   Thử mic"),Btn("3   Trực tiếp"),Btn("4   Xem lại")];
    private readonly TextBlock status=Text(""),info=Text(""),summary=Text(""),results=Text(""),events=Text(""),replay=Text(""),archive=Text(""),where=Text("");
    private readonly ProgressBar progress=new(){Minimum=0,Height=9};
    private readonly Slider position=new(){Width=435,Minimum=0,Maximum=1,TickFrequency=1,IsSnapToTickEnabled=true};
    private readonly List<Line> lines=[];
    private readonly List<(ProgressBar bar,TextBlock value)> bars=[];
    private CancellationTokenSource? active;
    private StageSession? tested,current,view;
    private StageWatch? watch;
    private string[] savedPaths=[];
    private int page;
    private bool Demo=>mode.SelectedIndex==0;
    public event Action<bool>? Busy;
    public void Stop()=>active?.Cancel();
    public StagePanel(CoreAudioCapture capture,string folder)
    {
        this.capture=capture;this.folder=folder;
        files=new(Path.Combine(folder,"Buoi-dien"));
        Spacing=11;
        Children.Add(new TextBlock{Text="BUỔI DIỄN    /    THEO DÕI 2–16 MIC    •    CHỈ ĐỌC    •    KHÔNG GHI EQ",FontSize=19,Foreground=Brushes.Turquoise});
        Children.Add(Text("Nếu nghe hú, hạ hoặc tắt đường gây hú tại bàn ngay. Esc dừng tác vụ, không tắt loa."));
        stop.Background=Brushes.DarkRed;
        Children.Add(Row(nav[0],nav[1],nav[2],nav[3],stop));
        status.Foreground=Brushes.Gold;Children.Add(status);
        foreach(var p in new[]{setup,test,live,past})Children.Add(p);
        setup.Children.Add(Text("M21    /    Tên buổi, người dùng mic và đường tín hiệu"));
        setup.Children.Add(Row(title,mode,device,scan));
        setup.Children.Add(Row(groups,import,add,remove));
        setup.Children.Add(Text("Chọn kênh, đặt tên người cầm mic, chọn USB thu riêng và đường loa cần đối chiếu."));
        setup.Children.Add(rows);
        setup.Children.Add(Row(validate,Text("M22    /    Kiểm tra số mic, USB, Bus dùng chung và tên trùng.")));
        setup.Children.Add(info);
        setup.Children.Add(Text("Đối chiếu số cổng trong X AIR Edit. Tắt tiếng loa trước khi thử mic. Không cố tạo hú."));
        test.Children.Add(Text("M23    /    Mỗi mic 4 giây • im lặng 1 giây, sau đó nói đều trong 3 giây theo lời nhắc."));
        test.Children.Add(Row(run,matrix,gain));
        test.Children.Add(progress);
        summary.FontSize=17;summary.Foreground=Brushes.Turquoise;
        test.Children.Add(summary);test.Children.Add(results);
        live.Children.Add(Text("M26–27    /    Mức số dBFS • thanh mức từ −60 đến 0 • đỉnh cao từ −6 • dừng ở −3"));
        live.Children.Add(Row(start,note,mark,filter));
        live.Children.Add(meters);
        live.Children.Add(Text("M28    /    Sự kiện mới nhất • hiển thị tối đa 20 dòng phù hợp"));
        live.Children.Add(events);
        past.Children.Add(Text("M29    /    Xem lại mức theo giây • không phát âm thanh"));
        past.Children.Add(Row(save,saved,reload,export));
        past.Children.Add(where);
        past.Children.Add(archive);
        past.Children.Add(Row(prev,position,next));
        past.Children.Add(replay);
        past.Children.Add(Text("M30    /    ZIP gồm báo cáo HTML, bảng mức CSV và dữ liệu phiên JSON. Kiểm tra tên và ghi chú trước khi chia sẻ."));
        for(int i=0;i<nav.Length;i++){int k=i;nav[i].Click+=(_,_)=>Page(k);}
        add.Click+=(_,_)=>Append();
        remove.Click+=(_,_)=>{if(lines.Count>2){lines.RemoveAt(lines.Count-1);rows.Children.RemoveAt(rows.Children.Count-1);Dirty();}};
        scan.Click+=(_,_)=>Scan();
        mode.SelectionChanged+=(_,_)=>{Dirty();device.ItemsSource=null;if(!Demo)Scan();};
        device.SelectionChanged+=(_,_)=>Dirty();
        title.TextChanged+=(_,_)=>Dirty();
        import.Click+=(_,_)=>Try(()=>{
            if(groups.SelectedItem is not GroupRecord g)throw new IOException("Lưu cấu hình ở thẻ Nhiều mic trước.");
            var mapping=new ProfileStore(folder).LoadGroup(g);
            mode.SelectedIndex=0;lines.Clear();rows.Children.Clear();title.Text=g.Name;
            foreach(var r in mapping.Routes)
            {
                Append();
                var l=lines[^1];l.Mic.SelectedIndex=r.Mic-1;l.Usb.SelectedIndex=r.Usb-1;l.Bus.SelectedIndex=r.Bus;
            }
            info.Text="Đã nạp vào mô phỏng. Đặt lại tên người dùng và đối chiếu dây.";
        });
        validate.Click+=(_,_)=>Try(()=>info.Text=Plan().Audit());
        run.Click+=async (_,_)=>await Run(true);
        matrix.Click+=(_,_)=>Matrix();
        gain.Click+=(_,_)=>Advice();
        start.Click+=async (_,_)=>await Run(false);
        stop.Click+=(_,_)=>Stop();
        mark.Click+=(_,_)=>Try(()=>{watch?.Note(note.Text??"");note.Text="";filter.SelectedIndex=0;Events();});
        filter.SelectionChanged+=(_,_)=>Events();
        position.ValueChanged+=(_,_)=>Replay();
        prev.Click+=(_,_)=>position.Value--;
        next.Click+=(_,_)=>position.Value++;
        save.Click+=(_,_)=>Try(()=>Persist(view!));
        reload.Click+=(_,_)=>Try(()=>{
            if(saved.SelectedIndex<0)return;
            var loaded=files.Load(savedPaths[saved.SelectedIndex]);
            SetView(loaded);where.Text="Đã mở bản lưu. Không thay đổi sơ đồ đang chuẩn bị.";
        });
        export.Click+=(_,_)=>Try(()=>where.Text="Đã xuất • "+files.Export(view!));
        Append();Append();Page(0);
    }

    private void Try(Action work){try{work();}catch(Exception e){status.Text=e.Message;}}
    private void Page(int index)
    {
        page=index;
        var panels=new[]{setup,test,live,past};
        for(int i=0;i<panels.Length;i++)panels[i].IsVisible=i==index;
        status.Text=index==3?"Xem lại • kiểm tra tên bản đang hiển thị trước khi xuất.":Demo?"MÔ PHỎNG • dữ liệu mẫu, không mở mic hoặc phát âm.":"XR18 • chỉ nghe USB, không gửi OSC.";
        if(index==0)Try(()=>{
            var list=new ProfileStore(folder).Groups(false);
            groups.ItemsSource=list;groups.SelectedIndex=list.Length==0?-1:0;
        });
        if(index==3)Try(()=>Refresh());
        if(index==2 && current!=null)status.Text=$"Phiên đã dừng • {current.Title} • {current.Source}";
        Enable();
    }
    private void Enable()
    {
        bool idle=active==null;
        for(int i=0;i<nav.Length;i++)nav[i].IsEnabled=idle && i!=page;
        add.IsEnabled=lines.Count<16;remove.IsEnabled=lines.Count>2;
        device.IsEnabled=scan.IsEnabled=!Demo;
        run.IsEnabled=start.IsEnabled=idle && (Demo || device.SelectedItem is UsbDevice);
        stop.IsEnabled=!idle;mark.IsEnabled=watch!=null && !idle;
        gain.IsEnabled=matrix.IsEnabled=idle && tested?.Tests.Count>0;
        save.IsEnabled=export.IsEnabled=view!=null;
        reload.IsEnabled=savedPaths.Length>0;
        prev.IsEnabled=next.IsEnabled=position.IsEnabled=view?.Points.Count>0;
    }
    private void Dirty()
    {
        if(active!=null)return;
        current=null;events.Text="";meters.Children.Clear();bars.Clear();
        info.Text="";tested=null;results.Text=summary.Text="";progress.Value=0;
        if(page==0)status.Text=Demo?"MÔ PHỎNG • không mở mic hoặc phát âm.":"XR18 • chỉ nghe USB, không gửi OSC.";
        Enable();
    }
    private void Append()
    {
        if(lines.Count>=16)return;
        var l=new Line(lines.Count);
        lines.Add(l);rows.Children.Add(Row(l.Mic,l.Name,l.Usb,l.Bus));
        l.Mic.SelectionChanged+=(_,_)=>Dirty();l.Usb.SelectionChanged+=(_,_)=>Dirty();
        l.Bus.SelectionChanged+=(_,_)=>Dirty();l.Name.TextChanged+=(_,_)=>Dirty();Dirty();
    }
    private void Scan()=>Try(()=>{
        device.ItemsSource=null;
        var list=capture.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
        device.ItemsSource=list;device.SelectedIndex=list.Length==1?0:-1;
        info.Text=list.Length==0?"Không thấy XR18 qua USB. Hãy kiểm tra dây và chế độ 18 vào / 18 ra.":"Chọn đúng bàn 48 kHz.";
    });
    private StageSession Plan()
    {
        if(!Demo && device.SelectedItem is not UsbDevice)throw new IOException("Chọn thiết bị USB trước.");
        var session=new StageSession{Title=title.Text?.Trim()??"",Source=Demo?"Mô phỏng":device.SelectedItem!.ToString()!,
            Inputs=lines.Select(l=>l.Read()).ToArray()};
        session.Validate();return session;
    }
    private void Matrix()
    {
        if(tested==null)return;
        summary.Text="M24    /    Chênh lệch dB so với cổng dự kiến • 0 là mốc, số dương là mạnh hơn";
        results.Text=string.Join("\n\n",tested.Tests.Select(t=>tested.Inputs[t.Index].Label+"\n"+
            string.Join("     ",tested.Inputs.Select((m,i)=>$"USB {m.Usb:00}   {t.Relative(i):+0.0;-0.0;0} dB"+(i!=t.Index && t.Relative(i)>-6?" ⚠":"")))))+
            "\n\n⚠ Cổng khác cách dưới 6 dB hoặc mạnh hơn. Kiểm tra âm lọt, dây và độ lợi.";
    }
    private void Advice()
    {
        if(tested==null)return;
        summary.Text="M25    /    Nền và đỉnh tính bằng dBFS • không tự thay đổi độ lợi";
        results.Text=string.Join("\n\n",tested.Tests.Select(t=>$"{tested.Inputs[t.Index].Label}   /   nền {t.Noise:F1}   •   đỉnh {t.Peak:F1}   •   cao nhất USB {tested.Inputs[t.Check.Strongest].Usb:00}\n{t.Check.Result}    →    {t.Advice}"));
    }
    private void Events()
    {
        if(current==null)return;
        events.Text=string.Join("\n",current.Events.AsEnumerable().Reverse().Where(e=>filter.SelectedIndex<=0 || e.Kind==filter.SelectedItem?.ToString()).Take(20));
    }
    private void SetView(StageSession s)
    {
        view=s;position.Maximum=Math.Max(1,s.Points.Count-1);position.Value=0;
        archive.Text=$"Đang xem • {s.Title}   /   {s.Started:dd/MM/yyyy HH:mm:ss}   /   {s.Source}\n{s.Tests.Count} lượt thử • {s.Points.Count} mốc mức • {s.Events.Count} sự kiện";
        Replay();Enable();
    }
    private void Replay()
    {
        if(view==null)return;
        int k=Math.Min((int)position.Value,view.Points.Count-1);
        string levels=k<0?"Chưa có mức trực tiếp.":$"Giây {view.Points[k].Second}\n"+string.Join("\n",view.Inputs.Select((m,i)=>
            $"{m.Label}    /    đỉnh {view.Points[k].Peak[i]:F1}    •    RMS {view.Points[k].Rms[i]:F1} dBFS"));
        replay.Text=levels+"\n\n"+string.Join("\n",view.Events.Where(e=>k<0 || Math.Abs(e.Second-view.Points[k].Second)<=1))+
            "\n"+string.Join("\n",view.Tests.Select(t=>$"{view.Inputs[t.Index].Label} • {t.Check.Result} • {t.Advice}"));
    }
    private void Refresh(string? path=null)
    {
        savedPaths=files.Files();
        saved.ItemsSource=savedPaths.Select(f=>Path.GetFileNameWithoutExtension(f)[..Math.Min(22,Path.GetFileNameWithoutExtension(f).Length)]).ToArray();
        saved.SelectedIndex=path==null?(savedPaths.Length>0?0:-1):Array.IndexOf(savedPaths,path);
        Enable();
    }
    private void Persist(StageSession session)
    {
        var path=files.Save(session);Refresh(path);where.Text="Đã lưu • "+path;
    }
    private async Task Run(bool testing)
    {
        if(active!=null)return;
        StageSession s;
        try{s=Plan();}catch(Exception e){status.Text=e.Message;return;}
        using var cancel=new CancellationTokenSource();
        active=cancel;Busy?.Invoke(true);
        var token=cancel.Token;
        var queue=Channel.CreateBounded<(MeterReading[] frames,long time)>(10);
        async Task Listen()
        {
            try
            {
                await capture.ListenArrayAsync((UsbDevice)device.SelectedItem!,s.Inputs.Select(i=>i.Usb).ToArray(),frames=>{
                    if(!queue.Writer.TryWrite((frames,Environment.TickCount64)))throw new IOException("Phân tích chậm. Hãy thử lại.");
                },token).ConfigureAwait(false);
            }
            finally{queue.Writer.TryComplete();cancel.Cancel();}
        }
        async Task<MeterReading[]> Next()
        {
            var b=await queue.Reader.ReadAsync(token);
            if(Environment.TickCount64-b.time>250)throw new IOException("Khung USB trễ. Hãy đo lại.");
            return b.frames;
        }
        Task reader=Task.CompletedTask;
        var n=s.Inputs.Length;
        try
        {
            if(!Demo)reader=Listen();
            try
            {
                if(testing)
                {
                    tested=s;results.Text="";progress.Maximum=n*80;progress.Value=0;Enable();
                    for(int i=0;i<n;i++)
                    {
                        var probe=new StageProbe(n,i);
                        for(int block=0;block<80;block++)
                        {
                            status.Text=$"{s.Source} • thử {i+1}/{n}";
                            summary.Text=s.Inputs[i].Label+(block<20?"    /    Im lặng để đo nền":$"    /    Nói đều vào mic này • còn {(99-block)/20} giây");
                            if(Demo)
                            {
                                await Task.Delay(50,token);
                                var levels=Enumerable.Range(0,n).Select(j=>block<20?-70d:i==j?-23d:i==1 && j==0?-27d:-46d).ToArray();
                                probe.Add(levels,block<20?-60:i==1?-5:-12);
                            }
                            else
                            {
                                var frames=await Next();
                                probe.Add(frames.Select(f=>f.Rms).ToArray(),frames[i].Peaks[0]);
                            }
                            progress.Value=i*80+block+1;
                        }
                        var t=probe.Finish();s.Tests.Add(t);
                        results.Text+=$"{s.Inputs[i].Label} • {t.Check.Result}\n";
                    }
                    Advice();
                }
                else
                {
                    if(tested!=null && tested.Inputs.SequenceEqual(s.Inputs) && tested.Source==s.Source)s.Tests.AddRange(tested.Tests);
                    current=s;watch=new StageWatch(s);meters.Children.Clear();bars.Clear();
                    filter.SelectedIndex=0;events.Text="";note.Text="";
                    foreach(var m in s.Inputs)
                    {
                        var bar=new ProgressBar{Width=310,Height=13,Minimum=0,Maximum=60};
                        var name=Text(m.Label);name.Width=300;
                        var value=Text("");bars.Add((bar,value));meters.Children.Add(Row(name,bar,value));
                    }
                    Enable();
                    var samples=s.Inputs.Select((_,i)=>new FeedbackDemo(i>0,1000+i*250)).ToArray();
                    for(int frame=0;!Demo || frame<240;frame++)
                    {
                        MeterReading[] frames;
                        if(Demo)
                        {
                            await Task.Delay(50,token);
                            frames=samples.Select(x=>x.Next()).ToArray();
                            if(frame>=60 && frame<68)frames[0]=frames[0] with {Peaks=[-5]};
                            if(frame>=70)frames[1]=new MeterReading([-90],-95,0,0,0){Frames=2400};
                        }
                        else frames=await Next();
                        int before=s.Events.Count;
                        watch.Add(frames);
                        if(s.Events.Count!=before)Events();
                        if(frame%2!=0)continue;
                        status.Text=$"{s.Source} • {watch.Seconds} giây • {s.Events.Count} sự kiện"+(Demo?" • mẫu 12 giây":"");
                        for(int i=0;i<n;i++)
                        {
                            var peak=frames[i].Peaks[0];
                            bars[i].bar.Foreground=peak>=-6?Brushes.OrangeRed:Brushes.Turquoise;
                            bars[i].bar.Value=Math.Clamp(peak+60,0,60);
                            bars[i].value.Text=$"Đỉnh {peak:F1}   •   RMS {frames[i].Rms:F1} dBFS   •   {s.Inputs[i].Destination}";
                        }
                    }
                }
                token.ThrowIfCancellationRequested();
                status.Text=$"{s.Source} • hoàn thành.";
            }
            finally
            {
                cancel.Cancel();
                try{await reader;}catch(OperationCanceledException) when(token.IsCancellationRequested){}
            }
        }
        catch(Exception e)
        {
            status.Text=e is OperationCanceledException?"Đã dừng. Giữ phần đã hoàn tất.":e.Message;
            if(testing)summary.Text=$"Đã thử đủ {s.Tests.Count}/{n} mic.";
        }
        finally
        {
            watch?.Finish();watch=null;
            s.Events.Add(new(s.Points.Count,"Hệ thống",status.Text??"Đã dừng"));
            if(!testing)Events();
            if(!testing && s.Points.Count==0)current=null;
            active=null;Busy?.Invoke(false);
            if(s.Tests.Count>0 || s.Points.Count>0)
            {
                SetView(s);
                Try(()=>Persist(s));
            }
            Enable();
        }
    }
}
