using Avalonia;
using Avalonia.Controls.Primitives;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Layout;

namespace AutoEQ.App;
internal sealed partial class RoomPanel
{
    readonly Button switchView=Button("Bảng điều khiển");
    readonly StackPanel board=new(){Spacing=4};
    readonly TextBlock boardTitle=Text(""),lockTitle=Text(""),reason=Text("");
    readonly Button[] select=new Button[16],lockButtons=new Button[19],busButtons=new Button[6];
    readonly TextBlock[] sources=new TextBlock[16],values=new TextBlock[16],warnings=new TextBlock[16],numbers=new TextBlock[16];
    readonly Border[] bars=new Border[16];
    readonly HashSet<(int channel,LiveControl key)> chosenLocks=[];
    readonly string[] captions=["EQ nhạc","Fader","FX Send","Ngưỡng nén","Ratio","Attack","Hold","Release","Makeup","Knee","Mix","Bộ dò","Đáp ứng",
        "Ngưỡng Gate","G.Attack","G.Hold","G.Release","Range","Chống hú"];
    static readonly IBrush BusBackground=Brush.Parse("#15232D");
    bool showing,liveLocks;
    int selected=1;
    double[]? peakFrame;
    ShieldRoute[] watched=[];
    RoomFrame? lastFrame;
    static Button Small(string name,double width)
    {
        var b=Button(name);
        b.FontSize=12;b.Padding=new Avalonia.Thickness(4,1);b.MinHeight=0;b.Height=25;b.Width=width;
        b.HorizontalContentAlignment=HorizontalAlignment.Center;
        return b;
    }
    static TextBlock Cell(string text,double width)=>new(){Text=text,Width=width,FontSize=12,TextTrimming=TextTrimming.CharacterEllipsis};
    readonly Slider[] sliders=new Slider[16];
    readonly Border[] strips=new Border[16];
    readonly TextBlock details=Text(""),focusTitle=Text("");
    readonly Button first=Small("CH 01 – 08",102),second=Small("CH 09 – 16",102);
    bool updating;
    public Action<bool>? HorizontalView;
    public void ShowMixer(bool live,bool expert)
    {
        if(!expert && setup.IsEnabled && !OneTouch)direction.SelectedIndex=19;
        direction.IsVisible=expert || !OneTouch;
        showing=live && Smart;
        BoardVisibility();
    }
    readonly float?[] receivedFaders=new float?[16];
    public void ObserveFader(string path,IReadOnlyList<object>? args)
    {
        if(mixer==null || args is not [float value] || value is not (>=0 and <=1) ||
           !path.StartsWith("/ch/") || !path.EndsWith("/mix/fader") || SyncParameter.Find(path)==null)return;
        int index=int.Parse(path.AsSpan(4,2))-1;
        if(receivedFaders[index]==value)return;
        receivedFaders[index]=value;
        if(!Demo && showing)RefreshBoard();
    }
    void Choose(int channel){selected=channel;RefreshBoard();}
    void CreateBoard()
    {
        switchView.Click+=(_,_)=>{showing=!showing;BoardVisibility();};
        board.Spacing=9;
        board.Children.Add(openGuided);
        BuildSoundcheck();
        BuildGain();
        BuildAdaptive();
        boardTitle.Foreground=Brushes.Turquoise;
        first.Click+=(_,_)=>Choose(1);second.Click+=(_,_)=>Choose(9);
        board.Children.Add(Row(first,second,openEditor,destination,boardTitle,stereo));
        BuildIdentity();
        BuildHistory();
        BuildEditor();
        var deck=new Grid{ColumnDefinitions=new("*,245")};
        var bank=new UniformGrid{Columns=8,Rows=1};
        deck.Children.Add(bank);
        for(int j=0;j<16;j++)
        {
            int i=j;
            var slider=sliders[i]=new Slider{Orientation=Orientation.Vertical,Minimum=0,Maximum=1,
                Width=35,Height=224,SmallChange=.0125,LargeChange=.025};
            slider.ValueChanged+=(_,_)=>MoveFader(i,slider.Value);
            var scale=new Canvas{Width=24,Height=224};
            foreach(int db in new[]{10,0,-10,-20,-30,-45,-60})
            {
                var tick=Cell(db>0?"+10":db.ToString(),24);
                tick.FontSize=10;tick.Foreground=db==0?Brushes.White:Brushes.LightSlateGray;
                Canvas.SetTop(tick,4+202*(1-BandLevels.Raw(db)));scale.Children.Add(tick);
            }
            var meter=new Border{Width=7,Height=202,Background=Brush.Parse("#344458"),CornerRadius=new(3),
                Child=bars[i]=new Border{Height=0,VerticalAlignment=VerticalAlignment.Bottom,CornerRadius=new(3)}};
            var rail=Row(scale,slider,meter);rail.Spacing=1;rail.HorizontalAlignment=HorizontalAlignment.Center;
            select[i]=Small($"CH {i+1:00}",64);
            select[i].HorizontalAlignment=HorizontalAlignment.Center;select[i].Click+=(_,_)=>Choose(i+1);
            var body=new StackPanel{Spacing=3,Margin=new Thickness(2,8),Children={
                select[i],(badges[i]=new PathIcon{Width=18,Height=18}),(sources[i]=Cell("",double.NaN)),rail,(values[i]=Cell("",double.NaN)),
                (numbers[i]=Cell("",double.NaN)),(gainBadges[i]=Cell("",double.NaN)),(warnings[i]=Cell("",double.NaN)),ChannelControls(i)}};
            foreach(var t in body.Children.OfType<TextBlock>())t.TextAlignment=TextAlignment.Center;
            values[i].FontSize=16;values[i].FontWeight=FontWeight.Bold;
            var strip=strips[i]=new Border{Margin=new Thickness(3,0),BorderThickness=new(1),CornerRadius=new(10),Child=body};
            strip.PointerPressed+=(_,_)=>Choose(i+1);
            bank.Children.Add(strip);
        }
        focusTitle.FontSize=17;focusTitle.Foreground=Brushes.Turquoise;
        reason.FontSize=13;reason.Foreground=Brushes.LightSkyBlue;
        details.LineHeight=21;
        var inspector=new Border{Background=BusBackground,CornerRadius=new(10),Padding=new Thickness(15),Margin=new Thickness(8,0,0,0),
            Child=new StackPanel{Spacing=12,Children={focusTitle,details,new Border{Height=1,Background=Brushes.DarkSlateGray},
                Text("VÌ SAO AI ĐIỀU CHỈNH?"),new ScrollViewer{MaxHeight=145,Content=reason}}}};
        Grid.SetColumn(inspector,1);deck.Children.Add(inspector);board.Children.Add(deck);
        BuildOutputs();
        board.Children.Add(Text("MONITOR    /    Bấm để ngăn AI cắt EQ trên Bus • màu vàng là đã khóa"));
        var buses=new UniformGrid{Columns=6};
        for(int j=0;j<6;j++)
        {
            int i=j;
            var bus=busButtons[i]=Small("",double.NaN);
            bus.HorizontalAlignment=HorizontalAlignment.Stretch;bus.Margin=new Thickness(2,0);bus.Height=32;
            bus.Click+=(_,_)=>Toggle(17+i,LiveControl.Protection);
            buses.Children.Add(bus);
        }
        board.Children.Add(buses);
        var locks=new WrapPanel();
        for(int j=0;j<19;j++)
        {
            int i=j;
            lockButtons[i]=Small(captions[i],112);
            lockButtons[i].Margin=new Thickness(2);
            lockButtons[i].Click+=(_,_)=>Toggle(selected,(LiveControl)i);
            locks.Children.Add(lockButtons[i]);
        }
        board.Children.Add(new Expander{Header=lockTitle,Content=locks,HorizontalAlignment=HorizontalAlignment.Stretch});
        Children.Add(board);
    }
    void BoardVisibility()
    {
        showing&=Smart;
        if(!showing && remote!=null)EndRemote();
        soundcheckPanel.IsVisible=showing && Demo && OneTouch;
        if(!soundcheckPanel.IsVisible && player!=null)
        {
            CloseSoundcheck();
            OneButtons(active==null,desk?.Pending==true);
        }
        importWav.IsEnabled=active==null && desk is {Pending:false};
        if(player!=null)start.IsEnabled=false;
        Children[1].IsVisible=!showing;
        oneNotice.IsVisible=OneTouch && (!showing || !Demo);
        HorizontalView?.Invoke(showing);
        if(confirm.Parent is Control row)row.IsVisible=!showing || desk?.Pending==true;
        switchView.IsVisible=Smart;switchView.Content=showing?"Về cấu hình":"Bảng điều khiển";
        checkPanel.IsVisible=Checking && !showing;board.IsVisible=showing;setup.IsVisible=!showing;
        chart.IsVisible=Smart && !showing;
        limits.IsVisible=quality.IsVisible=!showing;
        if(showing)RefreshBoard();
    }
    void Toggle(int n,LiveControl key)
    {
        if(active!=null)
        {
            if(!liveLocks || chosenLocks.Contains((n,key)) || desk?.TryLock(n,key)!=true)
            {
                lockTitle.Text="Không đổi khóa • chờ máy ghi xong để khóa thêm. Muốn mở khóa, kết thúc phiên trước.";
                return;
            }
        }
        else if(desk?.Pending==true){lockTitle.Text="Hãy hoàn tác hoặc giữ bản phối trước khi đổi khóa.";return;}
        if(!chosenLocks.Add((n,key)))chosenLocks.Remove((n,key));
        if(active==null)consent.IsChecked=false;
        RefreshBoard();
    }
    void RefreshBoard()
    {
        if(!showing)return;
        bool practice=Manual;
        destination.IsVisible=outputs.IsVisible=stereo.IsVisible=Demo && OneTouch;
        outputs.IsEnabled=destination.IsEnabled=practice;
        first.Background=selected<=8?Brushes.Teal:BusBackground;
        second.Background=selected>8?Brushes.Teal:BusBackground;
        boardTitle.Text=$"{(Demo?"MÔ PHỎNG":"XR18")}    /    {(practice?MonitorIndex>=0?"Mức gửi sau fader":"Chỉnh tay • AI nhường fader LR":"Fader chỉ đọc")}    •    Đỉnh {(player==null?"USB":"WAV")} (dBFS)    •    {chosenLocks.Count} khóa";
        updating=true;
        for(int i=0;i<16;i++)
        {
            int n=i+1;
            strips[i].IsVisible=i/8==(selected-1)/8;
            strips[i].Background=n==selected?Brush.Parse("#17343F"):BusBackground;
            strips[i].BorderBrush=n==selected?Brushes.Turquoise:Brushes.Transparent;
            select[i].Background=chosenLocks.Any(x=>x.channel==n)?Brushes.DarkGoldenrod:n==selected?Brushes.Teal:Brushes.DarkSlateGray;
            PaintIdentity(i,Identity(i));
            var raw=!Demo ? receivedFaders[i] : OneTouch && MonitorIndex>=0 ? console.Send(i,MonitorIndex) : desk?.ConsoleFader(n);
            var channel=console.Channels[i];
            var controls=(StackPanel)panLabels[i].Parent!;
            controls.IsVisible=Demo && OneTouch;
            controls.IsEnabled=practice;
            mutes[i].Background=channel.Mute?Brushes.Firebrick:Brushes.DarkSlateGray;
            soloButtons[i].Background=channel.Solo?Brushes.DarkGoldenrod:Brushes.DarkSlateGray;
            panLabels[i].Text=Math.Abs(channel.Pan)<.01?"Pan C":$"Pan {(channel.Pan<0?"L":"R")}{Math.Abs(channel.Pan)*100:0}";
            sliders[i].IsEnabled=practice;
            sliders[i].Opacity=raw!=null?1:0;
            sliders[i].IsHitTestVisible=sliders[i].Focusable=practice;
            sliders[i].Value=raw??0;
            values[i].Text=raw is float f?LevelLabel(f):"—";
        }
        updating=false;
        RefreshIdentity();
        RefreshHistory();
        PublishMix();
        RefreshEditor();
        var snapshot=desk?.Snapshot(selected);
        focusTitle.Text=$"CH {selected:00}   /   {sources[selected-1].Text}";
        details.Text=$"{(Demo && OneTouch && MonitorIndex>=0?$"Gửi Bus {MonitorIndex+1}":"Fader")}     {values[selected-1].Text}\nFX Send (dB)     {snapshot?.Fx??"—"}\nNgưỡng nén (dB)     {snapshot?.Compressor??"—"}\nNgưỡng Gate (dB)     {snapshot?.Gate??"—"}\nEQ     {snapshot?.Eq??"—"}";
        for(int i=0;i<19;i++)
        {
            bool locked=chosenLocks.Contains((selected,(LiveControl)i));
            lockButtons[i].Content=(locked?"× ":"")+captions[i];
            lockButtons[i].Background=locked?Brushes.DarkGoldenrod:Brushes.DarkSlateGray;
        }
        lockTitle.Text=$"CH {selected:00}   /   Khóa thông số AI • × vàng đã khóa • G. là Gate";
        var why=snapshot?.Explanation;
        reason.Text=string.IsNullOrEmpty(why)?"Chưa có thay đổi trên kênh này. Chọn kênh khác hoặc chạy AI Live để theo dõi.":why;
        UpdateRisk(latestTones);
    }
    ToneEvidence[] latestTones=[];
    void UpdateRisk(ToneEvidence[] tones)
    {
        if(!showing)return;
        latestTones=tones;
        var levels=Volatile.Read(ref peakFrame);
        (string text,IBrush color) Risk(IEnumerable<ShieldRoute> routes)
        {
            var links=routes.ToArray();
            if(links.Length==0)return ("—",Brushes.Gray);
            if(!liveLocks)return ("Chờ",Brushes.LightGray);
            var t=tones.Where(t=>links.Any(r=>r.Usb==t.Usb)).OrderByDescending(t=>t.Rising).ThenByDescending(t=>t.Warning).FirstOrDefault();
            return t?.Rising==true?($"Hú? {t.Hz:F0} Hz",Brushes.OrangeRed):t?.Warning==true?($"Sớm {t.Hz:F0}",Brushes.Gold):
                t?.Musical==true?("Có thể nhạc",Brushes.SkyBlue):("Đang dò",Brushes.Turquoise);
        }
        var signal=new double[16];
        var playback=player?.Peaks;
        for(int i=0;i<16;i++)
        {
            var src=lastFrame?.Rows.FirstOrDefault(x=>x.Source.Channel==i+1)?.Source;
            double db=levels!=null && i<levels.Length?levels[i]:src?.Peak??double.NaN;
            if(playback!=null)db=playback[i]>0?20*Math.Log10(playback[i]):double.NaN;
            if(Demo && liveLocks && src!=null)db-=5+5*Math.Sin(Environment.TickCount64*.006+i);
            if(Demo && OneTouch && double.IsFinite(db) && desk?.ConsoleFader(i+1) is float gain)
                signal[i]=Math.Pow(10,(processing[i].Output(db,src?.Tone.Hz??1000)+BandLevels.Db(gain))/20);
            numbers[i].Text=double.IsFinite(db)?$"Đỉnh {db:F0}":"—";
            bars[i].Height=double.IsFinite(db)?202*Math.Clamp((db+60)/60,0,1):0;
            bars[i].Background=db>=-3?Brushes.OrangeRed:db>-12?Brushes.Gold:Brushes.Turquoise;
            var risk=Risk(watched.Where(x=>x.Mic==i+1));
            warnings[i].Text=risk.text;warnings[i].Foreground=risk.color;
        }
        ShowOutputs(signal);
        RefreshAdaptive(signal);
        RefreshGain();
        for(int i=0;i<6;i++)
        {
            bool locked=chosenLocks.Contains((17+i,LiveControl.Protection));
            var risk=Risk(watched.Where(x=>x.Bus==i+1));
            var b=busButtons[i];
            b.Content=$"{(locked?"× ":"")}Bus {i+1}  {risk.text}  {desk?.BusCut(i+1)}";
            b.Foreground=risk.color;b.Background=locked?Brushes.DarkGoldenrod:BusBackground;
        }
    }
}
