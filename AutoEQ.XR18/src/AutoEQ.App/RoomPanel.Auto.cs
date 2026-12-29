using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using System.Text.Json;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    sealed record AutoProfile(string Band,string Venue,int Stage,int Mic,int Main,int Delay,
        string Address,string MixerName,string Usb,int[] Buses,int[] Targets,bool[] Enabled);
    string AutoFile=>Path.Combine(folder,"auto-live.json");
    AutoProfile? saved;
    bool paused,interrupted;
    string autoNetwork="Đang tìm XR18…",saveWarning="";
    internal string? LastMixer=>saved?.Address;
    internal bool CanOpenAuto=>OneTouch && active!=null && liveLocks;
    internal bool AutoBusy=>active!=null || profileBusy || fileWork!=null || observing;
    internal void NetworkStatus(string value)=>autoNetwork=value;

    void Remember()
    {
        if(Demo || mixer==null || usb.SelectedItem is not UsbDevice d)return;
        var p=new AutoProfile(Band,Venue,stage.SelectedIndex,mic.SelectedIndex,mix.SelectedIndex,delay.SelectedIndex,
            mixer.Address,mixer.Name,d.Uid,monitors.Select(c=>c.SelectedIndex).ToArray(),
            targets.Select(c=>c.SelectedIndex).ToArray(),inputs.Select(x=>x.use.IsChecked==true).ToArray());
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(AutoFile+".tmp",JsonSerializer.Serialize(p));
            File.Move(AutoFile+".tmp",AutoFile,true);
            saved=p;saveWarning="";
        }
        catch(Exception){saveWarning="Không lưu được cấu hình phòng.";}
    }

    void Recall()
    {
        if(saved is not {} p || mixer==null || p.Address!=mixer.Address || p.MixerName!=mixer.Name ||
           usb.SelectedItem is not UsbDevice d || d.Uid!=p.Usb || desk?.Pending==true)return;
        applying=true;
        try
        {
            bandName.Text=p.Band;venue.Text=p.Venue;stage.SelectedIndex=p.Stage;
            mic.SelectedIndex=p.Mic;mix.SelectedIndex=p.Main;delay.SelectedIndex=p.Delay;
            for(int i=0;i<6;i++)monitors[i].SelectedIndex=p.Buses[i];
            for(int i=0;i<16;i++){targets[i].SelectedIndex=p.Targets[i];inputs[i].use.IsChecked=p.Enabled[i];}
        }
        finally{applying=false;}
        Reset();
    }

    string? BlockStart()
    {
        if(!OneTouch)return "Chọn AI Live một nút trong Cài đặt.";
        if(desk?.Pending==true)return "Phiên trước chưa kết thúc. Mở bàn trộn để hoàn tác hoặc giữ bản phối.";
        if(player!=null)return "Đóng bản thu trong Thu & phát trước khi bắt đầu.";
        if(!Demo)
        {
            if(mixer==null)return interrupted?"Mất kết nối. Đã dừng AI, đang chờ XR18.":autoNetwork;
            if(Xr18Connection.WriteBlock(mixer) is {} block)return block;
            if(usb.SelectedItem is not UsbDevice d)return "Cắm USB XR18 hoặc chọn thiết bị trong Cài đặt.";
            try
            {
                CoreAudioCapture.Check(d);
                var buses=monitors.Where(b=>b.SelectedIndex>0).Select(b=>b.SelectedIndex).ToArray();
                var ports=LiveScan.Candidates(inputs.Where(x=>x.use.IsChecked==true).Select(x=>x.ch).ToArray(),
                    mic.SelectedIndex+1,mix.SelectedIndex+1,buses);
                new RoomRoute(mic.SelectedIndex+1,mix.SelectedIndex+1,delay.SelectedIndex,ports).Validate();
            }
            catch(Exception e){return e.Message;}
        }
        return start.IsEnabled?null:status.Text??"Kiểm tra Cài đặt.";
    }

    internal Control AutoPage(Action mixerPage,Action openSettings)
    {
        try
        {
            var p=JsonSerializer.Deserialize<AutoProfile>(File.ReadAllText(AutoFile));
            if(p is {Stage:>=0 and <8,Mic:>=0 and <18,Main:>=0 and <18,Delay:>=0 and <=100,
                Buses.Length:6,Targets.Length:16,Enabled.Length:16,Band.Length:<=60,Venue.Length:<=60}
                && p.Buses.All(x=>x is >=0 and <=18) && p.Targets.All(x=>x is >=0 and <=7))saved=p;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException){ }
        static TextBlock Label(string s,double size,IBrush color)=>new(){Text=s,FontSize=size,Foreground=color,
            TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,HorizontalAlignment=HorizontalAlignment.Center};
        var page=new StackPanel{Spacing=16,MaxWidth=990,Margin=new Thickness(0,14)};
        var cards=new UniformGrid{Columns=3,Rows=1};
        TextBlock Card(string heading)
        {
            var info=Label("",16,accent);info.FontWeight=FontWeight.SemiBold;
            var card=PanelCard(new StackPanel{Spacing=6,Children={Label(heading,12,dim),info}});
            card.Margin=new Thickness(5,0);cards.Children.Add(card);
            return info;
        }
        TextBlock lan=Card("BÀN TRỘN"),input=Card("ÂM THANH USB"),room=Card("MIC PHÒNG");
        page.Children.Add(cards);
        var title=Label("",29,Brushes.White);title.FontWeight=FontWeight.Bold;
        var sub=Label("",15,dim);
        var go=TabButton("");go.FontSize=20;go.MinWidth=265;go.MinHeight=68;go.CornerRadius=new(34);
        go.HorizontalAlignment=HorizontalAlignment.Center;go.VerticalContentAlignment=VerticalAlignment.Center;
        var note=Label("",15,Brushes.White);note.MaxWidth=750;
        var warning=Label("",14,Brushes.Gold);warning.MaxWidth=810;
        var pause=TabButton("Tạm giữ phối âm");
        Button change=TabButton(""),config=TabButton("Cài đặt"),detail=TabButton("Bàn trộn");
        var actions=Row(change,pause,detail,config);actions.HorizontalAlignment=HorizontalAlignment.Center;
        var hero=new StackPanel{Spacing=16,Margin=new Thickness(12,10),Children={title,sub,go,note,warning,actions}};
        page.Children.Add(PanelCard(hero));
        var meters=new UniformGrid{Columns=2};
        var data=new List<(TextBlock label,ProgressBar bar,TextBlock peak,TextBlock settings)>();
        for(int i=0;i<16;i++)
        {
            var label=Text("");label.Width=160;label.MaxLines=1;label.TextTrimming=TextTrimming.CharacterEllipsis;
            var bar=new ProgressBar{Minimum=-60,Maximum=0,Height=7,Background=surface2,Foreground=accent,ShowProgressText=false};
            var peak=Text("");peak.Width=84;peak.TextAlignment=TextAlignment.Right;
            DockPanel.SetDock(peak,Dock.Right);
            var settings=Text("");settings.Foreground=dim;settings.FontSize=13;
            meters.Children.Add(new StackPanel{Margin=new Thickness(14,6),Spacing=4,Children={
                new DockPanel{Children={label,peak,bar}},settings}});
            data.Add((label,bar,peak,settings));
        }
        var activity=Label("",14,accent);
        var live=PanelCard(new StackPanel{Spacing=9,Children={activity,meters}});
        page.Children.Add(live);
        bool opted=false;
        bool autoRecall=false;
        Mixer? shownMixer=null;
        bool shownDemo=true;
        DateTime readyAt=DateTime.MinValue;
        DateTime nextUsb=DateTime.MinValue;
        void Update()
        {
            if(!page.IsEffectivelyVisible)return;
            bool running=active!=null,pending=desk?.Pending==true;
            bool free=!AutoBusy && !pending && player==null && OneTouch;
            if(free && mixer!=null && Demo && !opted && !interrupted)
            {
                opted=true;mode.SelectedIndex=1;autoRecall=true;
                free=!AutoBusy && desk?.Pending!=true;
            }
            if(free && !Demo && autoRecall && mixer!=null && usb.SelectedItem!=null)
            {
                autoRecall=false;Recall();
            }
            if(free && !Demo && usb.SelectedItem==null && DateTime.UtcNow>=nextUsb)
            {
                nextUsb=DateTime.UtcNow.AddSeconds(5);
                try
                {
                    var devices=capture.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
                    if(devices.Length==1){usb.ItemsSource=devices;usb.SelectedIndex=0;if(autoRecall){Recall();autoRecall=mixer==null;}}
                }
                catch(Exception e){status.Text=e.Message;}
            }
            pending=desk?.Pending==true;
            if(shownDemo!=Demo || shownMixer!=mixer)
            {
                shownDemo=Demo;shownMixer=mixer;
                if(!Demo)readyAt=DateTime.UtcNow.AddSeconds(1);
            }
            var block=running?null:BlockStart();
            lan.Text=mixer==null?autoNetwork:$"{mixer.Name} · {mixer.Address}";
            lan.Foreground=mixer==null?dim:accent;
            input.Text=Demo?"Nguồn mẫu":usb.SelectedItem is UsbDevice d?$"{d.Inputs} kênh · {d.Rate/1000:0.#} kHz":"Chưa kết nối";
            input.Foreground=Demo?dim:usb.SelectedItem is UsbDevice {Rate:48000,Inputs:18,Outputs:18}?accent:Brushes.Gold;
            room.Text=Demo?"Mô phỏng":running && lastFrame is {} f?$"{f.Rta:F1} dBFS":$"USB {mic.SelectedIndex+1:00} · Chờ đo";
            room.Foreground=Demo || !running?dim:accent;
            title.Text=running?(paused?"Đang giữ bản phối":liveLocks?"AI đang phối âm":"Đang chuẩn bị") :
                pending?"Xem lại phiên vừa rồi":Demo?"Thử AI với ban nhạc mẫu":block==null?"Sẵn sàng biểu diễn":"Kiểm tra thiết bị";
            sub.Text=Demo?"MÔ PHỎNG    /    Không ghi lên XR18":$"{Band}   ·   {Venue}   ·   {stage.SelectedItem}   ·   Main USB {mix.SelectedIndex+1:00}";
            go.Content=running?"■    Dừng AI   ·   Esc":pending?"Xem và hoàn tất phiên":Demo?"▶    Chạy mô phỏng":desk?.HasSetup==true?"▶    Bắt đầu AI":"Đã tắt loa   ·   Bắt đầu AI";
            go.Background=running?Brush.Parse("#AF3546"):accent;go.Foreground=running?Brushes.White:Brush.Parse("#072722");
            go.IsEnabled=running || (!AutoBusy && (pending || (block==null && (Demo || DateTime.UtcNow>=readyAt))));
            note.Text=block??(Demo && status.Text?.StartsWith("Kéo fader")==true?"Ưu tiên giọng hát   ·   Tự cân nhạc cụ, hiệu ứng và chống hú":status.Text);
            if(running && liveLocks && status.Text?.StartsWith("Lượt ")==true)
                note.Text=status.Text.Split(" • FX 1 ")[0];
            warning.Text=running?(liveLocks?alarm.Text:""):Demo?"":
                block!=null?saveWarning:oneNotice.Text+" "+saveWarning;
            if(interrupted && !running && mixer!=null && !Demo)warning.Text="Đã kết nối lại. Kiểm tra mixer trước khi chạy lại. "+warning.Text;
            warning.IsVisible=!string.IsNullOrWhiteSpace(warning.Text);
            pause.IsVisible=running && liveLocks;pause.Content=paused?"Tiếp tục phối âm":"Tạm giữ phối âm";
            change.IsVisible=free && !pending;change.Content=Demo?"Dùng XR18 thật":"Thử mô phỏng";
            config.IsVisible=!AutoBusy && !Demo && block!=null && !pending;
            detail.IsVisible=running && liveLocks;
            actions.IsVisible=change.IsVisible || pause.IsVisible || detail.IsVisible || config.IsVisible;
            live.IsVisible=running && lastFrame!=null;
            if(!live.IsVisible)return;
            string latest=desk?.Recorded.LastOrDefault()??"Đang theo dõi các kênh";
            activity.Text=paused?"Tạm giữ từ lượt đo tiếp theo · Chống hú vẫn hoạt động":$"Main {lastFrame!.Main:F1} dBFS    ·    {lastFrame.Rows.Length} nguồn    ·    {latest}";
            for(int i=0;i<16;i++)
            {
                var row=lastFrame!.Rows.FirstOrDefault(x=>x.Source.Channel==i+1);
                meters.Children[i].IsVisible=row!=null;
                if(row==null)continue;
                var (label,bar,peak,settings)=data[i];
                var strip=liveStrips[i];
                var level=Demo?desk?.ConsoleFader(i+1):receivedFaders[i];
                settings.Text=strip==null?"Đang đọc thông số…":
                    $"Fader  {(level is float raw?LevelLabel(raw):"—")}     ·     EQ  {(EqualizerText(i) is {Length:>0} eq?eq:"—")}";
                label.Text=$"{i+1:00}   {row.Source.Kind.Name()}";
                var levels=Volatile.Read(ref peakFrame);
                double db=levels!=null && levels.Length>i?levels[i]:row.Source.Peak;
                if(!double.IsFinite(db))db=-60;
                bar.Value=Math.Clamp(db,-60,0);bar.Foreground=db>-12?Brushes.Gold:accent;
                peak.Text=$"{db:F0} dBFS";
            }
        }
        change.Click+=(_,_)=>{if(AutoBusy || desk?.Pending==true)return;opted=true;mode.SelectedIndex=Demo?1:0;autoRecall=!Demo;Update();};
        pause.Click+=(_,_)=>{if(liveLocks)paused=!paused;Update();};
        detail.Click+=(_,_)=>mixerPage();config.Click+=(_,_)=>openSettings();
        go.Click+=async (_,_)=>{
            if(active!=null){Stop();return;}
            if(desk?.Pending==true){mixerPage();return;}
            if(AutoBusy || BlockStart()!=null || shownDemo!=Demo || shownMixer!=mixer || !go.IsEnabled)return;
            if(!Demo)
            {
                try
                {
                    var selectedDevice=(UsbDevice)usb.SelectedItem!;
                    var current=capture.Discover().FirstOrDefault(d=>d.Id==selectedDevice.Id && d.Uid==selectedDevice.Uid);
                    if(current==null || current!=selectedDevice)
                    {
                        usb.SelectedIndex=-1;
                        status.Text="Thiết bị USB thay đổi. Kiểm tra lại trước khi chạy.";
                        Update();return;
                    }
                    CoreAudioCapture.Check(current);
                }
                catch(Exception e){status.Text=e.Message;Update();return;}
            }
            opted=true;interrupted=false;
            var run=Run(start);Update();await run;Update();
        };
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(200)};
        timer.Tick+=(_,_)=>Update();
        page.AttachedToVisualTree+=(_,_)=>timer.Start();
        page.DetachedFromVisualTree+=(_,_)=>timer.Stop();
        page.PropertyChanged+=(_,e)=>{if(e.Property==IsVisibleProperty && page.IsVisible)Update();};
        return page;
    }
}
