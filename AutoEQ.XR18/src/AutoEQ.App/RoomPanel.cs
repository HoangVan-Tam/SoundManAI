using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class RoomPanel:StackPanel
{
    private static Button Button(string s)=>new(){Content=s};
    private static TextBlock Text(string s)=>new(){Text=s,TextWrapping=TextWrapping.Wrap};
    private static ComboBox Box(string[] list,int index,int width)=>new(){ItemsSource=list,SelectedIndex=index,Width=width};
    private static StackPanel Row(params Control[] items)
    {
        var panel=new StackPanel{Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=10};
        foreach(var c in items){c.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;panel.Children.Add(c);}
        return panel;
    }
    private static ComboBox Port(int n)=>Box(Enumerable.Range(1,18).Select(x=>$"USB {x:00}").ToArray(),n-1,112);
    readonly ComboBox direction=Box(["Chỉ giảm","Tăng và giảm","Compressor + Gate","Chỉ Compressor","Chỉ Noise Gate","Phối hợp 5 chức năng","Nén và Gate nâng cao","Toàn diện • 18 thông số","Toàn diện + chống hú","Đa tần + tự tiếp tục","Chống hú thích ứng","Auto Soundcheck","AI Vocal Engineer","AI Vocal FX Engineer","AI Reverb + Delay Live","AI chọn FX + Feedback","AI phối hợp FX Live","AI toàn diện + FX Live","AI Live + tự thiết lập FX","AI Live một nút"],0,258),mode=Box(["Mô phỏng","XR18 thật"],0,150),usb=new(){Width=245},mic=Port(16),mix=Port(17),
        delay=Box(Enumerable.Range(0,101).Select(n=>$"{n} ms").ToArray(),5,108),slot=Box(["Giữ FX","FX 1","FX 2","FX 3","FX 4"],1,115);
    readonly Button scan=Button("Quét USB"),listen=Button("Đo thử 4 giây"),start=Button("Chạy tự động"),stop=Button("Dừng • Esc"),
        undo=Button("Hoàn tác phiên"),keep=Button("Giữ bản phối");
    readonly CheckBox consent=new(){Content="Đã kiểm tra đúng XR18, nguồn, vai trò và vang POST. Cho phép chỉnh theo chế độ đã chọn."},
        confirm=new(){Content="Đã tắt tiếng loa và kiểm tra lịch sử"};
    readonly TextBlock status=Text(""),quality=Text(""),history=Text("");
    readonly StackPanel setup=new(){Spacing=8},list=new(){Spacing=4};
    readonly List<(int ch,CheckBox use,ComboBox kind,TextBlock detail)> inputs=[];
    readonly CoreAudioCapture capture;
    readonly string folder;
    Mixer? mixer;
    BandDesk? desk;
    CancellationTokenSource? active;
    RoomFrame? preview;
    bool Timing=>direction.SelectedIndex==6;
    bool Adaptive=>direction.SelectedIndex==9 || Smart;
    bool Shield=>direction.SelectedIndex is 8 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 16 or 17 or 18 or 19;
    bool Complete=>direction.SelectedIndex==7 || Shield;
    readonly ComboBox[] targets=Enumerable.Range(1,16).Select(_=>Box(["Không","EQ mic","Bus 1","Bus 2","Bus 3","Bus 4","Bus 5","Bus 6"],0,117)).ToArray();
    readonly ComboBox[] monitors=Enumerable.Range(1,6).Select(_=>Box(["Tắt",..Enumerable.Range(1,18).Select(i=>$"USB {i:00}")],0,112)).ToArray();
    readonly StackPanel busRow=Row();
    readonly TextBlock alarm=Text("");
    bool Full=>direction.SelectedIndex==5 || Complete;
    bool Dynamic=>direction.SelectedIndex is >=2 and <=4;
    readonly TextBlock hint=Text(""),columns=Text(""),limits=Text("");
    bool Demo=>mode.SelectedIndex==0;
    public event Action<bool>? Busy;
    public event Action? Writing;
    public RoomPanel(CoreAudioCapture capture,string folder)
    {
        this.capture=capture;this.folder=folder;Spacing=8;
        Children.Add(Row(new TextBlock{Text="AI LIVE    /    BAN NHẠC    •    ƯU TIÊN GIỌNG HÁT",FontSize=19,Foreground=Brushes.Turquoise},switchView));
        Children.Add(Text("USB riêng trước Gate, nén, EQ và fader • Main mono sau trộn • mic RTA trong phòng phải tách khỏi Main, monitor và FX."));
        Children.Add(oneNotice);
        Children.Add(setup);
        setup.Children.Add(Row(mode,usb,scan,Text("RTA"),mic,Text("Main"),mix,Text("Bù trễ"),delay,slot));
        setup.Children.Add(Row(direction,stage,hint));
        busRow.Children.Add(Text("Monitor trực tiếp"));
        for(int i=0;i<6;i++)
        {
            busRow.Children.Add(Text($"Bus {i+1}"));busRow.Children.Add(monitors[i]);
            monitors[i].SelectionChanged+=(_,_)=>Reset();
        }
        setup.Children.Add(busRow);
        setup.Children.Add(columns);
        channelList.Content=list;setup.Children.Add(channelList);
        SetupCheck();InitializeChart();CreateBoard();
        for(int n=1;n<=16;n++)
        {
            var use=new CheckBox{Content=$"CH {n:00}  •  USB {n:00}",Width=160,IsChecked=n<=2};
            var kind=Box(Enum.GetValues<Instrument>().Select(i=>i==Instrument.Unknown?"AI tự nhận":i.Name()).ToArray(),0,170);
            var detail=Text("—");
            inputs.Add((n,use,kind,detail));list.Children.Add(Row(use,kind,targets[n-1],detail));
            targets[n-1].SelectionChanged+=(_,_)=>Reset();
            use.IsCheckedChanged+=(_,_)=>{
                if(Checking && !applying && active==null && solos.Count==0 && detected.Length>1 && use.IsChecked!=true)
                {
                    detected=inputs.Where(x=>x.use.IsChecked==true).Select(x=>x.ch).ToArray();
                    results.Text="Đã chọn   •   "+string.Join("   |   ",detected.Select(i=>$"CH {i:00}"));
                    guideLine.Text=$"Chỉ CH {detected[0]:00} chơi • bấm 2 khi sẵn sàng.";return;
                }
                Reset();
            };
            kind.SelectionChanged+=(_,_)=>Reset();
        }
        status.Foreground=dim;history.Foreground=dim;
        start.Height=stop.Height=38;
        stop.CornerRadius=start.CornerRadius=new(7);start.FontWeight=FontWeight.Bold;
        start.Background=accent;start.Foreground=Brush.Parse("#09221E");stop.Background=Brush.Parse("#A03646");
        var actions=new DockPanel{Children={Row(listen,start,stop),status}};status.Margin=new Avalonia.Thickness(14,6);
        Children.Add(actions);
        int normalPosition=Children.IndexOf(actions);
        bool[]? earlierChannels=null;
        alarm.FontSize=13;alarm.Foreground=Brushes.Orange;Children.Add(alarm);Children.Add(quality);Children.Add(consent);
        Children.Add(limits);
        var recovery=Row(confirm,undo,keep);Children.Add(recovery);
        SessionTools();BuildExpert();BuildShow();BuildRelease();
        Children.Add(new ScrollViewer{Content=history,MaxHeight=165});
        foreach(var b in new[]{usb,mic,mix,delay,slot,direction})b.SelectionChanged+=(_,_)=>Reset();
        direction.SelectionChanged+=(_,_)=>{
            Children.Remove(recovery);
            int position=OneTouch?3:normalPosition;
            if(Children.IndexOf(actions)!=position)
            {
                Children.Remove(actions);Children.Insert(position,actions);
            }
            Children.Insert(OneTouch?position+1:Children.IndexOf(limits)+1,recovery);
            applying=true;
            try
            {
                if(OneTouch)
                {
                    earlierChannels=inputs.Select(x=>x.use.IsChecked==true).ToArray();
                    foreach(var x in inputs)x.use.IsChecked=true;
                }
                else if(earlierChannels!=null)
                {
                    foreach(var x in inputs)x.use.IsChecked=earlierChannels[x.ch-1];
                    earlierChannels=null;
                }
                if(Shield)
                {
                    foreach(var box in targets.Concat(monitors))box.SelectedIndex=0;
                    if(Demo){targets[0].SelectedIndex=1;monitors[0].SelectedIndex=18;}
                }
            }
            finally{applying=false;}
            Reset();
        };
        mode.SelectionChanged+=(_,_)=>{
            Array.Clear(spaces);for(int i=0;i<16;i++)names[i]=$"Ca sĩ {i+1:00}";
            artist.Text=names[singerChannel.SelectedIndex];space.SelectedIndex=voiceRun.SelectedIndex=0;
            chosenLocks.Clear();
            Array.Fill(channelNames,"");
            scores.Text="";
            identityChannel=0;
            if(!OneTouch)direction.SelectedIndex=0;
            applying=true;
            try
            {
                foreach(var x in inputs)x.kind.SelectedIndex=0;
                foreach(var box in targets.Concat(monitors))box.SelectedIndex=0;
                if(OneTouch && Demo){targets[0].SelectedIndex=1;monitors[0].SelectedIndex=18;}
            }
            finally{applying=false;}
            Reset();if(!Demo)Scan();};
        consent.IsCheckedChanged+=(_,_)=>Enable();confirm.IsCheckedChanged+=(_,_)=>Enable();
        scan.Click+=(_,_)=>Scan();stop.Click+=(_,_)=>Stop();
        foreach(var b in new[]{listen,start,undo,keep})b.Click+=async (_,_)=>await Run(b);
        direction.SelectedIndex=19;
    }
    void Scan()
    {
        try
        {
            Reset();
            var items=capture.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
            usb.ItemsSource=items;usb.SelectedIndex=items.Length==1?0:-1;
            if(items.Length==0)status.Text=OperatingSystem.IsWindows()?"Chưa thấy driver ASIO X AIR • cần 18 vào / 18 ra, 48 kHz.":"Chưa thấy XR18 USB • cần 48 kHz và 18 đầu vào.";
        }
        catch(Exception e){status.Text=e.Message;}
        if(Smart)Draw([],[],0,0);
        Enable();
    }
    public void Connect(Mixer? current)
    {
        if(current==mixer)return;
        CloseBuses();Array.Clear(receivedFaders);
        if(!Demo && mixer!=null && current!=mixer)interrupted=true;
        mixer=current;
        if(!Demo){if(active!=null)Stop();else Reset();}
    }
    public void Stop(){CloseBuses();fileWork?.Cancel();CancelSpeech();StopSoundcheck();active?.Cancel();}
    public void Leave(){EndRemote();Stop();preview=null;consent.IsChecked=confirm.IsChecked=false;Enable();}
    public void Shutdown(){EndRemote();CloseSoundcheck();Stop();if(active==null)desk?.Dispose();}
    void Reset()
    {
        if(applying)return;
        scores.Text="";
        identityChannel=0;
        muteFour.IsChecked=false;setupInfo.Text="";
        ClearCheck();
        lastFrame=null;peakFrame=null;watched=[];
        liveGain.Reset();
        emptyRoom=null;currentRoom=null;
        stage.IsVisible=chart.IsVisible=Smart;
        channelList.Height=Smart?140:208;
        busRow.IsVisible=alarm.IsVisible=Shield;
        foreach(var b in targets)b.IsVisible=Shield;
        alarm.Text=Adaptive?"Nghi hú sẽ tạm dừng phối âm • hạ đường gây hú ngay • tự tiếp tục sau 10 giây ổn định.":"Nghi hú sẽ khóa phối âm tới hết phiên • nếu nghe rít, hạ đường gây hú ngay tại bàn.";
        list.Spacing=Complete?10:4;
        hint.Text=Vocal?"Đo giọng và phòng • ưu tiên giọng chính • chỉ giảm vang và nhạc lấn.":Checking?"Bốn lượt chỉnh • một lượt chờ • đo lại và tự dừng • Gain chỉ gợi ý.":Smart?"Chọn đúng sân khấu • tím là lịch sử • vàng báo sớm • đỏ nghi hú.":Shield?"Chọn EQ mic hoặc Bus nhận mic • Bus nghe trực tiếp cần USB riêng • không dùng Bus Sub.":Complete?"EQ • Fader • FX Send • Compressor và Gate nâng cao   |   Lấy USB trước xử lý, Main và mic RTA.":Timing?"Compressor và Gate • chỉnh thời gian, Ratio, Range và Makeup Gain • giữ nguyên ngưỡng.":Full?"EQ • Fader • FX Send • Compressor • Noise Gate   |   USB trước xử lý, mic RTA và Main cùng XR18.":Dynamic?"Ngưỡng tự động • chỉ chỉnh bộ đang bật • giữ nguyên EQ, fader và FX • lấy USB trước nén và Gate.":"Tăng tối đa +0,5 dB mỗi thông số sau 3 lượt thiếu • đỉnh mọi nguồn, Main và RTA ≤ −12 dBFS.";
        columns.Text=Shield?"Kênh USB   /   Vai trò   /   Đích chống hú   /   Mức nguồn và phòng   /   Mốc nén và Gate":Complete?"USB   /   Vai trò   /   Nhận diện, mức nguồn và phòng   /   Nén, Gate và mốc thời gian Attack / Hold / Release (ms)":Timing?"Kênh USB   /   Vai trò   /   AI → nguồn   /   Mốc tham khảo • Attack / Hold / Release theo mili giây":Full?"Kênh USB   /   Vai trò   /   AI → nguồn   /   Mức USB   /   Lệch trong phòng   /   Mục tiêu nén và Gate":Dynamic?"Kênh USB   /   Vai trò   /   Nhận diện   /   Mức nhỏ và lớn (dBFS)   /   Mục tiêu nén và khoảng Gate":"Chọn CH trùng số USB   /   Vai trò   /   Nhận diện và mức nguồn   /   Dải phòng so với nền   /   Số ô phổ chung";
        limits.Text=Smart?"Tối đa 2 dải mỗi đích • −0,5 hoặc −1 dB • Q 6,5 hoặc 7,5 • sau hú chỉ giảm • Esc không tắt loa.":Adaptive?"Mỗi đích tối đa 2 tần số • −1 dB mỗi dải • Q 7,5 • sau cảnh báo chỉ giảm • Dừng không hoàn tác.":Shield?"Mỗi đích cắt tối đa 1 lần • −1 dB • Q 7,5 • 120–12.000 Hz • Dừng không tắt loa và không hoàn tác.":Complete?"Ưu tiên bản phối và ngưỡng • thông số nâng cao chỉnh từng bước khi kênh rảnh • Dừng không hoàn tác.":Timing?"Sau 3 lượt cùng hướng • mỗi thông số chỉnh một lần • tối đa 1 thay đổi mỗi kênh mỗi lượt • Dừng không hoàn tác.":Full?"EQ −1 / +0,5 dB • Fader −1,5 / +0,5 dB • FX −3 / +0,5 dB • mỗi ngưỡng tối đa 3 bước 1 dB • Dừng không hoàn tác.":Dynamic?"Sau 3 lượt cùng hướng • 1 dB mỗi lượt, tối đa 3 bước mỗi ngưỡng mỗi kênh • Dừng không hoàn tác.":"Giảm sau 2 lượt dư ≥ 3 dB • mỗi phiên EQ −1 dB, fader tối đa 3 × −0,5 dB, FX tối đa 3 × −1 dB mỗi kênh. Dừng không hoàn tác.";
        slot.IsEnabled=!Dynamic && !Timing && !RackMode;
        consent.Content=Smart?"Tôi duyệt phối âm, lọc thích ứng, lưu lịch sử và tự tiếp tục. Đã kiểm tra FX POST, SELF, COMP và Bus không phải Sub.":Adaptive?"Tôi duyệt 18 thông số, chống hú đa tần và tự tiếp tục. Đã kiểm tra FX POST, SELF, COMP và Bus không phải Sub.":Shield?"Tôi duyệt phối âm 18 thông số và các đích chống hú đã chọn. Đã kiểm tra FX POST, SELF, COMP thủ công và Bus không phải Sub.":Complete?"Cho phép tăng, giảm bản phối và xử lý động, gồm PEAK/RMS và LIN/LOG. Đã kiểm tra FX POST, SELF và COMP thủ công.":Timing?"Cho phép chỉnh Ratio, Attack, Hold, Release, Range và Makeup Gain. Đã kiểm tra USB trước xử lý, SELF và COMP thủ công.":Full?"Tôi cho phép tăng và giảm bản phối cùng các ngưỡng nén và Gate. Đã kiểm tra nguồn USB, FX POST và bộ xử lý SELF.":Dynamic?$"Cho phép chỉnh ngưỡng • {direction.SelectedItem}. Đã kiểm tra nguồn USB, vai trò, COMP / GATE và SELF trên XR18.":direction.SelectedIndex==1?"Tôi cho phép TĂNG và GIẢM EQ, fader, FX đã chọn. Đã kiểm tra loa, nguồn, vai trò và vang POST.":"Đã kiểm tra đúng XR18, nguồn, vai trò và vang POST. Chỉ cho phép GIẢM.";
        preview=null;quality.Text="";consent.IsChecked=confirm.IsChecked=false;
        foreach(var x in inputs)x.detail.Text="—";
        desk?.Dispose();desk=null;
        if(player==null)status.Text=Demo?"Kéo fader để phối thử hoặc mở tệp WAV trong Thu & phát.":"Đo thử chỉ đọc • cần kết nối LAN để ghi.";
        memory=null;
        try
        {
            if(Demo || mixer!=null)desk=new(Demo?null:mixer,folder);
            if(Smart && (Demo || mixer!=null))memory=new StageMemory(folder,Demo?"demo":mixer!.Address,stage.SelectedIndex+1);
        }
        catch(Exception e){status.Text=e.Message;}
        if(Smart)Draw([],[],0,0);
        Enable();
    }
    void Enable()
    {
        bool idle=active==null,pending=desk?.Pending==true;
        setup.IsEnabled=idle && !pending;usb.IsEnabled=scan.IsEnabled=!Demo;
        listen.IsEnabled=setup.IsEnabled && (Demo || usb.SelectedItem!=null);
        CheckButtons(idle,pending);
        consent.IsEnabled=listen.IsEnabled && preview!=null && desk!=null && (!Smart || memory!=null);
        start.IsEnabled=consent.IsEnabled && consent.IsChecked==true;
        stop.IsEnabled=!idle;confirm.IsEnabled=idle && pending;
        learnMix.IsEnabled=idle && pending && lastFrame!=null;
        useStyle.IsEnabled=idle && !pending && FxMode;
        if(!pending)learnMix.IsChecked=false;
        undo.IsEnabled=keep.IsEnabled=confirm.IsEnabled && confirm.IsChecked==true;
        OneButtons(idle,pending);
        BoardVisibility();
        if(idle)History();
    }
    void History(){RefreshBoard();history.Text=desk?.Pending==true?string.Join("\n",desk.Recorded.Reverse()):"Chưa có thay đổi cần hoàn tác.";}
    void Show(RoomFrame f,int cycle,bool previewing)
    {
        if(Demo || previewing)
        {
            foreach(var r in f.Rows)liveGain.Observe(new(r.Source.Channel,r.Source.Level,r.Source.Peak));
            liveGain.ObserveMain(f.MainPeak);
        }
        quality.Text=$"Lượt {cycle}   •   Main {f.Main:F1} dBFS   /   RTA {f.Rta:F1} dBFS   •   {f.Valid} ô tin cậy   •   Đỉnh Main / RTA {f.MainPeak:F1} / {f.RtaPeak:F1} dBFS   •   "+
            (Demo?"Nhãn và số đo giả lập":"YAMNet trên máy • điểm AI không phải xác suất đúng");
        foreach(var r in f.Rows)
        {
            var s=r.Source;
            if(Timing)
            {
                string info=s.Kind==Instrument.Unknown?"Chọn vai trò rồi đo lại":BandDesk.TimingHint(s.Kind);
                if(!previewing)info+="   •   "+(desk!.HasProcessor(s.Channel,false)?"Nén":"Nén tắt / bỏ qua")+"   /   "+
                    (desk.HasProcessor(s.Channel,true) && r.Stats.Target(s.Kind,true)!=null?"Gate":"Gate giữ");
                inputs[s.Channel-1].detail.Text=$"{r.Vote.Kind.Name()} ({r.Vote.Score:F2}) → {s.Kind.Name()}   •   {info}";
                continue;
            }
            if(Dynamic || Full)
            {
                var (gr,margin)=Dynamics.Profile(s.Kind);
                bool gate=direction.SelectedIndex!=3 && (previewing || desk!.HasProcessor(s.Channel,true)) && r.Stats.Target(s.Kind,true)!=null;
                string comp=direction.SelectedIndex==4 || !previewing && !desk!.HasProcessor(s.Channel,false) || r.Stats.Target(s.Kind,false)==null?"Nén giữ":$"Nén {gr:0.#} dB";
                string level=Full?$"{s.Level:F1} dBFS   •   "+(r.Points<8?"Thiếu phổ":$"{s.Tone.Hz} Hz {s.Excess:+0.0;-0.0;0} dB"):
                    $"{r.Stats.Quiet:F1} / {r.Stats.Loud:F1}";
                inputs[s.Channel-1].detail.Text=$"{r.Vote.Kind.Name()} ({r.Vote.Score:F2}) → {s.Kind.Name()}   •   {level}   •   {comp}   •   "+
                    (gate?$"Gate +{margin} dB":"Gate giữ");
                if(FxMode && !Integrated)
                {
                    inputs[s.Channel-1].detail.Text=$"{s.Kind.Name()} • {s.Level:F1} dBFS • "+(IsMic(s.Kind)?$"AI {r.Vote.Kind.Name()} ({r.Vote.Score:F2})":"Chỉ theo dõi");
                    continue;
                }
                if(Vocal)
                {
                    inputs[s.Channel-1].detail.Text=$"{s.Kind.Name()} • {level} • "+
                        (s.Voice==null?"Chỉ hạ Fader khi lấn giọng chính":$"{comp} • Gate giữ • {s.Tone.Why}");
                    continue;
                }
                if(Complete && s.Kind!=Instrument.Unknown)
                {
                    var p=BandDesk.TimingHint(s.Kind);
                    inputs[s.Channel-1].detail.Text+="\nMốc   •   "+p+"   •   "+BandDesk.ShapeHint(s.Kind,r.Stats);
                }
                continue;
            }
            inputs[s.Channel-1].detail.Text=$"{r.Vote.Kind.Name()} ({r.Vote.Score:F2})   •   {s.Level:F1} dBFS   →   "+
                (s.Kind==Instrument.Unknown?"Chọn vai trò rồi đo lại":$"{s.Kind.Name()}   •   {s.Tone.Hz} Hz   •   "+
                (r.Points<8?"thiếu dữ liệu":$"{s.Excess:+0.0;-0.0;0} dB   •   {r.Points} ô   •   "+(s.Excess>=3?s.Tone.Why:direction.SelectedIndex==1 && s.Excess is >=-6 and <=-3?"xét tăng":"giữ")));
        }
        History();
    }
    async Task Run(Button action)
    {
        if(profileBusy || observing || active!=null || !action.IsEnabled || player!=null)return;
        using var cancel=new CancellationTokenSource();
        var token=cancel.Token;var owner=mixer;
        Avalonia.Threading.DispatcherTimer? plot=null;
        if(action==start || action==listen || action==findSources)liveGain.Reset();
        CancelSpeech();active=cancel;Enable();Busy?.Invoke(true);
        try
        {
            if(action==recordOnly)
            {
                if(Demo || armAudio.IsChecked!=true || usb.SelectedItem is not UsbDevice input)
                    throw new IOException("Chọn USB và xác nhận quyền ghi âm.");
                BeginConcert();status.Text="Chỉ thu USB • không ghi mixer • Esc để chốt WAV";
                var recording=recorder!;
                await capture.RecordInputs(input,(samples,count)=>{
                    recording.Push(samples,count);
                    if(recording.Error is {} reason)throw new IOException(reason);
                },token);
                return;
            }
            if(action==setupFour || action==restoreFour)
            {
                if(!AutoFour || desk==null || muteFour.IsChecked!=true)throw new IOException("Xác nhận tắt loa và chọn đúng XR18.");
                preview=null;muteFour.IsChecked=false;
                if(!Demo)Writing?.Invoke();
                void Notify(string text){status.Text=text;setupInfo.Text=text;}
                if(action==restoreFour)await desk.RestoreSetup(true,Notify,token);
                else await desk.ConfigureFx(solos.Where(x=>IsMic(x.Value.Role)).Select(x=>x.Key).ToArray(),true,Notify,token);
                return;
            }
            if(action==learnRackTime)
            {
                preview=null;
                if(desk==null || Demo || !CombineFx || !int.TryParse(rackMs.Text,out int ms))
                    throw new IOException("Kết nối XR18 và nhập thời gian tính bằng ms.");
                int s=rackSlot.SelectedIndex+1;
                await desk.LearnMark(s,rackParam.SelectedIndex+1,s>=3,ms,token,true);
                status.Text=$"Đã đọc FX {s} hai lần • {ms} ms";
                return;
            }
            if(action==learnRepeat)
            {
                preview=null;
                if(desk==null || Demo || !RackMode || !int.TryParse(percent.Text,out int pct))
                    throw new IOException("Kết nối XR18 và nhập Feedback 0–20%.");
                await desk.LearnRepeat(repeatSlot.SelectedIndex+3,repeatParam.SelectedIndex+1,pct,token);
                status.Text="Đã kiểm tra mốc • "+desk.RepeatSummary;
                return;
            }
            if(action==learnDecay || action==learnTime)
            {
                preview=null;
                if(desk==null || Demo)throw new IOException("Kết nối XR18 trước.");
                bool echo=action==learnTime;
                if(!int.TryParse((echo?timeValue:decayValue).Text,out int ms))throw new IOException("Nhập số nguyên mili giây.");
                await desk.LearnMark(echo?delaySlot.SelectedIndex+1:slot.SelectedIndex,
                    (echo?timeParam:decayParam).SelectedIndex+1,echo,ms,token);
                status.Text="Đã đọc hai lần • "+desk.MarkSummary;
                return;
            }
            if(action==undo || action==keep)
            {
                var approved=action==keep && learnMix.IsChecked==true && lastFrame!=null;
                var sample=approved?lastFrame!.Rows.Where(r=>desk!.ConsoleFader(r.Source.Channel)!=null)
                    .Select(r=>(r.Source.Kind,BandLevels.Db(desk!.ConsoleFader(r.Source.Channel)!.Value))).ToArray():[];
                if(action==undo){if(!Demo)Writing?.Invoke();await desk!.Undo(true,_=>SyncReadouts(),token);}
                else if(AutoFour && desk!.HasSetup)await desk.KeepAutoFx(true,token);
                else desk!.Keep(true);
                if(approved)RememberMix(sample);
                learnMix.IsChecked=false;
                if(Smart)
                {
                    if(!AutoFour || !Demo){desk!.Dispose();desk=new(Demo?null:mixer,folder);}
                    lastFrame=null;peakFrame=null;watched=[];
                    liveGain.Reset();
                    emptyRoom=null;currentRoom=null;preview=null;
                }
                if(Adaptive)alarm.Text="Phiên đã kết thúc • đo lại trước khi chạy tự động.";
                status.Text=action==undo?"Đã trả lại thiết lập trước phiên.":"Đã giữ bản phối và xóa lịch sử hoàn tác.";
                return;
            }
            if(action==guided)
            {
                if(solos.Count==detected.Length)liveGain.Reset();
                await GuidedCheck(token);
                return;
            }
            if(action==findSources || action==soloCheck)
            {
                await CheckInput(action==findSources,token);return;
            }
            bool auto=action==start,demo=Demo,lift=Full || direction.SelectedIndex==1;
            using var model=await Task.Run(()=>new YamnetModel(),token);
            if(OneTouch && auto && !Demo && armAudio.IsChecked==true && audioRoot==null)throw new IOException("Chọn thư mục thu trước.");
            if(OneTouch && auto)await ScanBand(model,token);
            var chosen=inputs.Where(x=>OneTouch?solos.ContainsKey(x.ch):x.use.IsChecked==true).ToArray();
            var route=new RoomRoute(mic.SelectedIndex+1,mix.SelectedIndex+1,delay.SelectedIndex,chosen.Select(x=>x.ch).ToArray());
            route.Validate();
            ShieldRoute[] paths=Shield?chosen.Where(x=>targets[x.ch-1].SelectedIndex>0 || OneTouch && IsMic(solos[x.ch].Role))
                .Select(x=>new ShieldRoute(x.ch,x.ch,Math.Max(0,targets[x.ch-1].SelectedIndex-1)))
                .Concat(monitors.Select((b,i)=>new ShieldRoute(0,b.SelectedIndex,i+1)).Where(r=>r.Usb>0)).ToArray():[];
            if(Shield)
            {
                ShieldRoute.Validate(paths,route.Channels,route.Mic,route.Mix);
                alarm.Text="Chống hú   •   "+string.Join("   |   ",paths.Select(r=>r.Label));
            }
            if(Smart && memory==null && (Demo || mixer!=null))
                throw new IOException("Không đọc được hồ sơ. Chọn sân khấu khác hoặc kiểm tra thư mục Stages.");
            watched=paths;peakFrame=null;
            if(Checking && (!route.Channels.SequenceEqual(detected) || solos.Count!=detected.Length))
                throw new IOException("Quét và thử riêng lại từng kênh trước.");
            if(Checking)
            {
                if(!OneTouch)results.Text="";
                guideLine.Text=auto?"Cả ban tiếp tục chơi • đang cân, chưa có báo cáo.":"Đang kiểm tra cả ban • chưa ghi mixer.";
            }
            var current=Smart?memory:null;
            bool Known(int port,double hz)=>paths.FirstOrDefault(r=>r.Usb==port) is {} path && current!.Prior(path,hz)>0;
            RoomWatch? watch=Shield && (auto || Checking)?new RoomWatch(paths.Where(r=>r.Mic>0).Select(r=>r.Usb).ToArray(),
                paths.Where(r=>r.Mic==0).Select(r=>r.Usb).ToArray(),Adaptive?route.Mix:0,Adaptive?route.Mic:0,current!=null?Known:null):null;
            if(current!=null && watch!=null)
            {
                plot=new(){Interval=TimeSpan.FromMilliseconds(80)};
                plot.Tick+=(_,_)=>{
                    latestTones=watch.Live;
                    if(!showing)Draw(latestTones,paths,route.Mix,route.Mic);
                    else if(liveLocks && desk?.DisplayRevision!=displayedRevision)RefreshBoard();
                    else UpdateRisk(latestTones);
                };
                plot.Start();
            }
            async Task Respond(RoomAlarm alert,CancellationToken ct)
            {
                if(!auto)throw new IOException("Nghi hú. Hạ loa ngay và đo lại. Chưa ghi thiết lập.");
                if(alert.Resume)
                {
                    await desk!.ResumeProtected(ct);
                    status.Text="Đã tự tiếp tục • đang thu lượt mới";
                    alarm.Text="Ổn định 10 giây • giữ bộ lọc chống hú • chỉ giảm đến hết phiên";
                    return;
                }
                if(Adaptive)desk!.FreezeMix();
                status.Text=Adaptive?"Tạm dừng phối âm • nếu nghe rít, hạ loa ngay!":"Khóa phối âm • còn nghe chống hú. Hạ đường gây hú ngay!";
                alarm.Text=alert.Message;
                if(alert.Hits.Count==0)return;
                var result=await desk!.Suppress(alert.Hits,ct,alert.Evidence);
                if(alert.More?.Count>0)
                {
                    // Do not let a secondary peak bypass a shared monitor conflict.
                    var unique=paths.Where(r=>alert.Hits.ContainsKey(r.Usb)).GroupBy(r=>r.Path)
                        .Where(g=>g.Count()==1).Select(g=>g.Single().Usb).ToHashSet();
                    var next=alert.More.Where(x=>unique.Contains(x.Key)).ToDictionary();
                    if(next.Count>0)result+=" | "+await desk.Suppress(next,ct,alert.Evidence);
                }
                alarm.Text=(demo?"Mẫu • ":"")+"Chống hú   •   "+result;
                History();
            }
            var monitorPorts=Integrated?paths.Where(p=>p.Mic==0).Select(p=>p.Usb).ToArray():Array.Empty<int>();
            var roles=chosen.Select(x=>Checking?solos[x.ch].Role:(Instrument)x.kind.SelectedIndex).ToArray();
            var singers=Vocal?takes.ToDictionary(t=>t.Key,t=>(sample:t.Value,space:spaces[t.Key-1])):null;
            if(Vocal && (takes.Count==0 || takes.Keys.Any(n=>!paths.Any(p=>p.Mic==n))))
                throw new IOException("Cần ít nhất một giọng hát. Gán EQ mic hoặc Bus cho mỗi ca sĩ trước khi quét.");
            if(FxMode)
            {
                if((!RackMode && slot.SelectedIndex<1) || !roles.Any(IsMic) || chosen.Where((x,i)=>IsMic(roles[i])).Any(x=>!paths.Any(p=>p.Mic==x.ch)))
                    throw new IOException("Chọn bộ vang FX 1–4 và gán đích chống hú cho từng kênh hát hoặc MC.");
                fxTimeline.Clear();
                if(RackMode)
                {
                    if(desk==null)throw new IOException("Cần kết nối mixer.");
                    if(OneTouch && auto)await StartBand(route,paths,model,token);
                    else if(auto)await desk.VerifyRack(token);
                    else
                    {
                        int[] mics=chosen.Where((x,i)=>IsMic(roles[i])).Select(x=>x.ch).ToArray();
                        if(AutoFour)await desk.LoadAutoRack(mics,token);
                        await desk.PrepareRack(mics,token,CombineFx);
                    }
                }
                if(DirectFx)
                {
                    if(desk==null)throw new IOException("Cần kết nối mixer.");
                    if(auto)await desk.VerifyShared(token);
                    else await desk.PrepareShared(slot.SelectedIndex,delaySlot.SelectedIndex+1,token);
                }
            }
            bool keepLive=OneTouch || (Vocal || FxMode) && voiceRun.SelectedIndex==1;
            var initial=preview;preview=null;
            double[] reference=[];
            status.Text=auto?"Đang kiểm tra mixer…":"Đang đo • chờ đủ một lượt…";
            if(auto)
            {
                if(!demo)Writing?.Invoke();
                if(Integrated)await desk!.ArmIntegrated(initial!.Rows.Select(x=>x.Source).ToArray(),paths,route.Mic,route.Mix,OneTouch || consent.IsChecked==true,current!,token);
                else if(Shield)await desk!.ArmProtected(initial!.Rows.Select(x=>x.Source).ToArray(),RackMode?1:slot.SelectedIndex,paths,route.Mic,route.Mix,consent.IsChecked==true,token,Adaptive,current,FxMode);
                else if(Complete)await desk!.ArmComplete(initial!.Rows.Select(x=>x.Source).ToArray(),slot.SelectedIndex,consent.IsChecked==true,token);
                else if(Timing)await desk!.ArmTiming(initial!.Rows.Select(x=>x.Source).ToArray(),consent.IsChecked==true,token);
                else if(Full)await desk!.ArmFull(initial!.Rows.Select(x=>x.Source).ToArray(),slot.SelectedIndex,consent.IsChecked==true,token);
                else if(Dynamic)await desk!.ArmDynamics(initial!.Rows.Select(x=>x.Source).ToArray(),
                    (ProcessorMode)(direction.SelectedIndex-2),consent.IsChecked==true,token);
                else await desk!.ArmLive(initial!.Rows.Select(x=>x.Source).ToArray(),slot.SelectedIndex,consent.IsChecked==true,token,lift);
                if(Smart)
                {
                    foreach(var item in chosenLocks)
                        if(!desk!.TryLock(item.channel,item.key))throw new IOException("Chưa khóa được thông số. Đã dừng.");
                    if(Checking)
                    {
                        reference=desk!.CheckLevels(initial!.Rows.Select(r=>r.Source).ToArray());
                        scores.Text=(Demo?"Mô phỏng • ":"")+"Trước • "+(MixScore.Measure(initial,reference)?.Summary??"Thiếu dữ liệu")+" • Chờ đo lại";
                    }
                    liveLocks=true;SyncReadouts(true);if(OneTouch)Remember();RefreshBoard();
                }
                status.Text=Timing || Dynamic?"Đang nghe • chờ 3 lượt.":"Đang nghe • chưa đủ hai lượt.";
            }
            if(OneTouch && auto){BeginConcert();StartShow();}
            if(OneTouch)Phase("4/4 • AI Live đang chạy • Esc để dừng.");
            if(demo)await Task.Run(()=>model.Predict(new float[48000]),token);
            int cycle=0,completed=0,rounds=CombineFx?18:FxMode?10:4;
            using var reserve=new CancellationTokenSource();
            int writingLift=0,lost=0;
            void CheckReserve(bool ok)
            {
                if(ok)return;
                Interlocked.Exchange(ref lost,1);
                if(Volatile.Read(ref writingLift)==1)reserve.Cancel();
            }
            async Task<bool> Process(float[] data,CancellationToken ct)
            {
                Interlocked.Exchange(ref lost,0);
                cycle++;
                var frame=demo?new RoomFrame(-20,-28,350,chosen.Select((x,i)=>{
                    var guessed=i==0?Instrument.Lead:Instrument.Electric;
                    if(singers!=null && singers.TryGetValue(x.ch,out var singer))
                        return new RoomRow(new BandSource(x.ch,roles[i],-26,-15,4)
                            {Voice=new(singer.sample.Issue,singer.space,true,true,true)},new(roles[i],.89),38,new(-56,-22,-13),singer.sample);
                    return new RoomRow(new(x.ch,roles[i]==Instrument.Unknown?guessed:roles[i],i==0?(lift?-32:-26):-21,-15,i==0?(lift?-4:1):5),new(FxMode && auto && i==0 && (cycle-1)%(CombineFx?18:10)<4?Instrument.Speech:guessed,.84),38,i==0?new(-56,-22,-17):new(-51,-18,-15));
                }).ToArray(),-14,-18):await Task.Run(()=>RoomFusion.Measure(data,route,model!.Predict,roles,ct,singers),ct);
                ct.ThrowIfCancellationRequested();lastFrame=frame;
                ObserveRoom(frame,demo);
                Show(frame,cycle,!auto);
                if(OneTouch && auto && paused)
                {
                    desk!.PauseLive();status.Text="Đã giữ bản phối • vẫn theo dõi tín hiệu và chống hú.";return true;
                }
                if(auto && frame.Rows.Any(r=>r.Fault!=SignalFault.Clear && !(r.Fault==SignalFault.Lost && IsMic(r.Source.Kind))))
                {
                    desk!.PauseLive();
                    status.Text="Tạm giữ chỉnh tự động • kiểm tra nguồn USB và dây tín hiệu.";
                    return true;
                }
                if(auto && OneTouch)SceneBoundary();
                var sceneSpaces=Scene is {} song?Enumerable.Repeat(song.Space,16).ToArray():spaces;
                FxCue[] cues=[];
                FxAcoustics env=new(0,null);
                if(FxMode)
                {
                    if(frame.Valid==0 && auto)
                    {
                        desk!.PauseLive();status.Text="Tạm giữ • thiếu dữ liệu phòng, chờ tín hiệu.";return true;
                    }
                    env=demo?new FxAcoustics(100,.32):frame.Environment??new(0,null);
                    ct.ThrowIfCancellationRequested();
                    if(Scene is {Bpm:>0} scene)env=env with{Bpm=scene.Bpm};
                    cues=AnalyzeFx(frame,env,cycle,auto,demo,sceneSpaces);
                }
                if(frame.Valid==0)throw new IOException("Main và RTA chưa khớp. Kiểm tra tín hiệu và trễ.");
                if(Checking)
                {
                    if(Vocal)
                    {
                        if(frame.Rows.Any(r=>r.Voice is {Pitch:0} || r.Source.Level< -55))
                        {
                            desk?.PauseLive();status.Text="Thiếu giọng hoặc nguồn • giữ bản phối. Hát và chơi lại.";
                            if(!auto)throw new IOException("Chưa đủ giọng để duyệt. Hát cùng ban nhạc rồi đo lại.");
                            return true;
                        }
                        voiceInfo.Text=VoiceReport(frame);
                    }
                    if(FxMode && auto)
                    {
                        if(!demo && monitorPorts.Length>0)
                        {
                            var measured=Soundcheck.Levels(data);
                            if(monitorPorts.Any(n=>measured[n-1].Peak> -12))
                            {
                                desk!.PauseLive();status.Text="Tạm giữ phối âm và FX • Monitor vượt −12 dBFS.";return true;
                            }
                        }
                        if(frame.Rows.Any(r=>r.Source.Peak> -12) || frame.MainPeak> -12 || frame.RtaPeak> -12)
                        {
                            desk!.PauseLive();status.Text="Tạm giữ • đỉnh vượt −12 dBFS.";return true;
                        }
                    }
                    else ReviewCheck(frame,paths,data);
                    if(!auto)
                    {
                        results.Text=Soundcheck.Summary(frame)+"\nĐã dò "+string.Join(" • ",paths.Select(x=>x.Label))+" • chưa có cảnh báo trong lượt đo.";
                        guideLine.Text="Kiểm tra vai trò và khóa • duyệt rồi bấm 4 • tiếp tục chơi cùng một đoạn.";
                    }
                    else if(completed==rounds || completed==rounds+1)
                    {
                        if(completed++==rounds){status.Text="Ngừng chỉnh bản phối • đang lấy lượt kiểm tra mới…";return true;}
                        ct.ThrowIfCancellationRequested();
                        FinishCheck(initial!,frame,paths,reference);
                        if(keepLive)
                        {
                            guideLine.Text="Đã lưu báo cáo • đang tiếp tục Live • Esc để dừng.";
                            status.Text=guideLine.Text;
                            return true;
                        }
                        return false;
                    }
                }
                var sources=frame.Rows.Select(r=>r.Source).ToArray();
                if(!auto)
                {
                    bool ok=sources.All(s=>s.Kind!=Instrument.Unknown && s.Level>=-55);
                    if(ok)preview=frame;
                    status.Text=!ok?"Nguồn nhỏ hoặc chưa rõ. Chọn vai trò và đo lại.":desk==null?"Kết nối XR18 qua LAN để chỉnh.":"Đã đo • kiểm tra vai trò rồi xác nhận.";
                    return false;
                }
                if(sources.Any(s=>s.Kind==Instrument.Unknown))
                {
                    desk!.PauseLive();
                    status.Text="AI chưa rõ • tạm giữ mọi kênh và chờ nhận lại.";
                    return true;
                }
                var valid=sources.Select((s,i)=>s.Kind==initial!.Rows[i].Source.Kind).All(x=>x);
                if(!valid)throw new IOException("AI đổi nhãn hoặc mất nhận diện. Kiểm tra lại.");
                if(Dynamic)
                {
                    await desk!.StepDynamics(sources,frame.Rows.Select(r=>r.Stats).ToArray(),frame.MainPeak,frame.RtaPeak,ct);
                    History();
                    status.Text=$"Lượt {cycle} • {desk.Preview.Length} ngưỡng vừa chỉnh • {desk.LiftStatus}"+(demo?" (mẫu)":"");
                    return true;
                }
                if(OneTouch && !showBudget.Admit(holdMix.IsChecked==true))
                {
                    desk!.PauseLive();
                    status.Text=(holdMix.IsChecked==true?"Tạm giữ từ lượt này":"Đã đủ lượt phối trong phiên")+" • vẫn theo dõi chống hú • Esc để dừng.";
                    return true;
                }
                using var safe=CancellationTokenSource.CreateLinkedTokenSource(ct,reserve.Token);
                try
                {
                    void Guard()
                    {
                        Interlocked.Exchange(ref writingLift,1);
                        if(Volatile.Read(ref lost)!=0)reserve.Cancel();
                    }
                    if(Integrated)
                        await desk!.StepIntegrated(sources,frame.Rows.Select(r=>r.Stats).ToArray(),frame.MainPeak,frame.RtaPeak,
                            cues,Style,env,sceneSpaces,Guard,safe.Token);
                    else if(FxMode)
                    {
                        if(DirectFx)await desk!.VerifyShared(safe.Token);
                        if(RackMode)await desk!.StepRack(cues,Style,env,Guard,safe.Token,CombineFx?spaces:null);
                        else await desk!.StepFx(cues,true,Guard,safe.Token);
                        if(DirectFx)
                        {
                            var lead=frame.Rows.Where(r=>IsMic(r.Source.Kind))
                                .OrderBy(r=>r.Source.Kind==Instrument.Lead?0:r.Source.Kind==Instrument.Backing?1:2).First().Source;
                            var recipe=FxRecipe.Choose(Style,lead.Kind,spaces[lead.Channel-1],env);
                            await desk.FollowShared(cues,recipe,lead.Channel,env.Tail!=null,Guard,safe.Token);
                        }
                    }
                    else if(Complete)await desk!.StepComplete(sources,frame.Rows.Select(r=>r.Stats).ToArray(),frame.MainPeak,frame.RtaPeak,safe.Token,Guard);
                    else if(Timing)await desk!.StepTiming(sources,frame.Rows.Select(r=>r.Stats).ToArray(),frame.MainPeak,frame.RtaPeak,safe.Token,Guard);
                    else if(Full)await desk!.StepFull(sources,frame.Rows.Select(r=>r.Stats).ToArray(),frame.MainPeak,frame.RtaPeak,safe.Token,Guard);
                    else await desk!.StepLive(sources,_=>{},safe.Token,frame.MainPeak,frame.RtaPeak,Guard);
                }
                catch(OperationCanceledException) when(reserve.IsCancellationRequested)
                {
                    throw new IOException("Đỉnh vượt −12 dBFS khi ghi. Đã dừng, kiểm tra lịch sử và mixer.");
                }
                finally{Interlocked.Exchange(ref writingLift,0);}
                if(reserve.IsCancellationRequested)throw new IOException("Mất dự phòng khi ghi. Kiểm tra lịch sử.");
                completed++;
                History();status.Text=RackMode?$"Lượt {cycle} • {desk.LiftStatus}":$"Lượt {cycle} • {desk.UpdatedControls} thay đổi trên {desk.UpdatedChannels} kênh • {desk.LiftStatus}"+(demo?" (mẫu)":"");
                return true;
            }
            if(demo)
            {
                do
                {
                    await Task.Delay(auto?1000:250,token);
                    if(watch!=null && cycle==4 && !Checking)
                    {
                        if(Adaptive)
                        {
                            var simulation=new ShieldDemo([..paths.Select(r=>r.Usb),route.Mix,route.Mic],Smart);
                            int duration=Smart?62:42;
                            for(int n=0;;n++)
                            {
                                await Task.Delay(n<duration?(Smart?50:20):50,token);
                                RoomAlarm? hit=null;
                                watch.Feed(simulation.Next(n<duration),a=>hit=a);
                                if(hit==null)continue;
                                await Respond(hit,token);
                                if(hit.Resume)break;
                            }
                            await Task.Delay(1000,token);
                            continue;
                        }
                        var signals=paths.Select((r,i)=>new FeedbackDemo(false,1000+500*i)).ToArray();
                        for(int i=0;i<60;i++)
                        {
                            await Task.Delay(18,token);
                            if(watch.Observe(signals.Select(s=>s.Next()).ToArray()) is {} alert)
                                await Respond(alert,token);
                        }
                        await Task.Delay(Timeout.Infinite,token);
                    }
                }while(await Process([],token));
            }
            else await capture.ListenRoom((UsbDevice)usb.SelectedItem!,route,Process,token,CheckReserve,watch,watch==null?null:Respond,Smart?peaks=>Volatile.Write(ref peakFrame,peaks):null,monitorPorts,liveGain,recorder is {} take?take.Push:null);
        }
        catch(OperationCanceledException){preview=null;status.Text=configuringOne || action==setupFour || action==restoreFour?
            "Đã dừng FX • giữ loa tắt và kiểm tra bản sao trước khi khôi phục.":"Đã dừng • kiểm tra lịch sử trước khi tiếp tục.";}
        catch(Exception e)
        {
            preview=null;status.Text=e.Message;
            if(configuringOne || action==setupFour || action==restoreFour)
                setupInfo.Text=e.Message+(desk?.HasSetup==true?" Giữ loa tắt. Kiểm tra và khôi phục 4 FX gốc.":"");
        }
        finally
        {
            if((Vocal || FxMode) && action==start && guideLine.Text?.Contains("đang tiếp tục Live")==true)
                guideLine.Text="Đã dừng Live • báo cáo chỉ gồm các lượt trước khi chuyển sang Live.";
            if(Checking && (action==start || action==listen) && results.Text=="")
                guideLine.Text="Chưa hoàn tất • kiểm tra trạng thái và lịch sử trước khi đo lại.";
            if(OneTouch && action==start)
            {
                if(configuringOne && desk?.HasSetup==true)status.Text+=" Giữ loa tắt và kiểm tra bản sao FX.";
                guideLine.Text=status.Text;
                configuringOne=false;
            }
            await FinishConcert();EndShow();paused=false;liveLocks=false;latestTones=[];plot?.Stop();
            if(Smart)Draw([],[],0,0);
            active=null;consent.IsChecked=confirm.IsChecked=muteFour.IsChecked=false;
            if(!Demo && mixer!=owner)Reset();
            Enable();Busy?.Invoke(false);
        }
    }
}
