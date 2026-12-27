using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed class BandPanel:StackPanel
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
    private sealed class Input(int channel)
    {
        public readonly int Channel=channel;
        public readonly CheckBox Use=new(){Content=channel==17?"Aux 17/18":$"CH {channel:00}",Width=110};
        public readonly ComboBox Port=channel==17?Box(["USB 17/18"],0,132):Box(Enumerable.Range(1,16).Select(i=>$"USB {i:00}").ToArray(),channel-1,132);
        public readonly ComboBox Kind=Box(Enum.GetValues<Instrument>().Select(i=>i.Name()).ToArray(),0,155);
        public readonly TextBlock Detail=Text("Chưa đo");
        public InstrumentScan? Scan;
        public BandSource Source()=>Scan!.Source(Channel,(Instrument)Kind.SelectedIndex);
    }
    private readonly ComboBox mode=Box(["Mô phỏng","XR18 thật"],0,145),device=new(){Width=300},
        slot=Box(["Giữ FX","FX 1","FX 2","FX 3","FX 4"],1,110);
    private readonly CheckBox eq=new(){Content="EQ",IsChecked=true},balance=new(){Content="Fader",IsChecked=true},
        consent=new(),confirm=new(){Content="Đã tắt tiếng loa và xác nhận thao tác với bản phối đã ghi."};
    private readonly Button scan=Button("Quét USB"),measure=Button("Phân tích 6 giây"),preview=Button("Tính bản phối"),
        apply=Button("Áp dụng nhóm"),back=Button("Sửa lựa chọn"),stop=Button("Dừng • Esc"),undo=Button("Hoàn tác nhóm"),keep=Button("Giữ bản phối");
    private readonly StackPanel list=new(){Spacing=4};
    private readonly ScrollViewer scroller=new(){MaxHeight=340};
    private readonly TextBlock status=Text(""),plan=Text(""),log=Text(""),explain=Text("");
    private readonly Input[] inputs=Enumerable.Range(1,17).Select(i=>new Input(i)).ToArray();
    private readonly CoreAudioCapture capture;
    private readonly string folder;
    private Mixer? mixer;
    private BandDesk? desk;
    private CancellationTokenSource? active;
    private bool reviewing;
    private bool Demo=>mode.SelectedIndex==0;
    public event Action<bool>? Busy;
    public event Action? Writing;
    public BandPanel(CoreAudioCapture input,string folder)
    {
        capture=input;this.folder=folder;Spacing=10;
        Children.Add(new TextBlock{Text="PHỐI BAN NHẠC LIVE    /    ƯU TIÊN HÁT CHÍNH    •    CH 01–16 + AUX 17/18",FontSize=18,Foreground=Brushes.Turquoise});
        Children.Add(Text("Đo khi thử âm, sau đó duyệt một lượt. Không đổi gain, mute hoặc preset FX. Kiểm tra nguồn USB trước EQ và fader."));
        stop.Background=Brushes.DarkRed;
        Children.Add(Row(mode,device,scan,measure,stop));
        Children.Add(Row(eq,balance,Text("Gửi vang chung qua"),slot,preview,back));
        status.Foreground=Brushes.Gold;Children.Add(status);
        Children.Add(explain);
        foreach(var i in inputs)
        {
            list.Children.Add(Row(i.Use,i.Port,i.Kind,i.Detail));
            i.Port.SelectionChanged+=(_,_)=>Clear();
            i.Kind.SelectionChanged+=(_,_)=>Enable();
            i.Use.IsCheckedChanged+=(_,_)=>Enable();
        }
        scroller.Content=list;Children.Add(scroller);
        Children.Add(consent);Children.Add(Row(apply,undo,keep));Children.Add(confirm);
        log.Foreground=Brushes.Turquoise;Children.Add(log);
        mode.SelectionChanged+=(_,_)=>{Clear();if(!Demo){Scan();Recover();}};
        device.SelectionChanged+=(_,_)=>Clear();
        scan.Click+=(_,_)=>Scan();
        foreach(var b in new[]{consent,confirm,eq,balance})b.IsCheckedChanged+=(_,_)=>Enable();
        measure.Click+=async (_,_)=>await Run("measure");
        preview.Click+=async (_,_)=>await Run("preview");
        apply.Click+=async (_,_)=>await Run("apply");
        undo.Click+=async (_,_)=>await Run("undo");
        keep.Click+=async (_,_)=>await Run("keep");
        back.Click+=(_,_)=>Edit();stop.Click+=(_,_)=>Stop();
        Clear();
    }
    public void Stop()=>active?.Cancel();
    public void Connect(Mixer? current)
    {
        if(current==mixer)return;
        mixer=current;
        if(!Demo)
        {
            if(active!=null){Stop();return;}
            Clear();Recover();
        }
    }
    public void Leave()
    {
        consent.IsChecked=confirm.IsChecked=false;
        if(reviewing && desk?.Pending!=true && active==null)Edit();
    }
    public void Shutdown(){Stop();if(active==null)desk?.Dispose();}
    private void Scan()
    {
        device.ItemsSource=null;
        try
        {
            var devices=capture.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
            device.ItemsSource=devices;device.SelectedIndex=devices.Length==1?0:-1;
            if(devices.Length==0)status.Text="Không thấy XR18 qua USB. Kiểm tra 48 kHz, 18 vào / 18 ra.";
        }
        catch(Exception e){status.Text=e.Message;}
        Enable();
    }
    private void Recover(bool duringPreview=false)
    {
        if(Demo || mixer==null || active!=null && !duringPreview)return;
        try
        {
            desk?.Dispose();desk=new BandDesk(mixer,folder);
            if(desk.Pending)
            {
                reviewing=true;scroller.Content=plan;
                plan.Text=$"{mixer.Name} • {mixer.Address}\n"+string.Join("\n",desk.Recorded);
                status.Text="Có thay đổi trước đây. Tắt tiếng loa, kiểm tra đúng bàn trước khi hoàn tác hoặc giữ.";
            }
        }
        catch(Exception e){desk=null;status.Text=e.Message;}
        Enable();
    }
    private void Edit()
    {
        reviewing=false;consent.IsChecked=confirm.IsChecked=false;
        scroller.Content=list;scroller.Offset=default;
        explain.Text="Tích kênh muốn chỉnh • kiểm tra USB • sửa loại âm nếu nhận nhầm. Cuộn để xem đủ 17 dòng.";
        Enable();
    }
    private void Clear()
    {
        if(active!=null)return;
        desk?.Dispose();desk=null;
        foreach(var i in inputs)
        {
            i.Use.IsChecked=false;i.Scan=null;i.Kind.SelectedIndex=0;i.Detail.Text="Chưa đo";
        }
        log.Text=plan.Text="";
        status.Text=Demo?"MÔ PHỎNG • ví dụ dữ liệu 6 giây • không phát âm, không gửi OSC.":"Đo USB riêng từng nguồn. Chọn sẵn reverb dùng chung trên XR18, đặt FX Send ở POST.";
        consent.Content=Demo?"Tôi duyệt áp dụng trên bàn mô phỏng.":"Đã sao lưu cảnh, tắt tiếng loa, kiểm tra đúng bàn, USB, thang fader, FX Send và đường trả vang. Tôi duyệt một lượt.";
        Edit();
    }
    private void Enable()
    {
        bool idle=active==null,pending=desk?.Pending==true,edit=idle && !reviewing && !pending;
        mode.IsEnabled=eq.IsEnabled=balance.IsEnabled=slot.IsEnabled=edit;
        scan.IsEnabled=device.IsEnabled=edit && !Demo;
        measure.IsEnabled=edit && (Demo || device.SelectedItem is UsbDevice);
        foreach(var i in inputs)
        {
            i.Port.IsEnabled=edit && !Demo && i.Channel!=17;
            i.Kind.IsEnabled=i.Use.IsEnabled=edit && i.Scan?.Active==true;
        }
        preview.IsEnabled=edit && (Demo || mixer!=null) && inputs.Any(i=>i.Use.IsChecked==true);
        back.IsEnabled=idle && reviewing && !pending;
        consent.IsEnabled=idle && reviewing && desk?.Ready==true;
        apply.IsEnabled=consent.IsEnabled && consent.IsChecked==true;
        confirm.IsEnabled=idle && pending;
        undo.IsEnabled=keep.IsEnabled=confirm.IsEnabled && confirm.IsChecked==true;
        stop.IsEnabled=!idle;
    }
    private void Log(string s)=>log.Text=s+"\n"+string.Join("\n",(log.Text??"").Split('\n').Take(5));
    private async Task Run(string action)
    {
        if(active!=null)return;
        var original=mixer;
        if(action=="measure")Clear();
        using var c=new CancellationTokenSource();
        var token=c.Token;
        active=c;Enable();Busy?.Invoke(true);
        try
        {
            if(action=="measure")
            {
                var ports=inputs.Take(16).Select(i=>i.Port.SelectedIndex+1).Concat([17,18]).ToArray();
                if(ports.Distinct().Count()!=18)throw new IOException("USB bị trùng. Gán riêng 16 kênh, giữ USB 17/18 cho Aux.");
                status.Text="Đang đo • chơi một đoạn đại diện, không thay đổi gain…";
                var scans=Demo?Enumerable.Range(1,18).Select(InstrumentScan.Example).ToArray():
                    await capture.ScanBand((UsbDevice)device.SelectedItem!,ports,token);
                token.ThrowIfCancellationRequested();
                foreach(var i in inputs)
                {
                    var s=scans[i.Channel-1];
                    if(i.Channel==17 && scans[17].Level>s.Level)s=scans[17];
                    i.Scan=s;var guess=s.Guess();
                    i.Kind.SelectedIndex=(int)guess.Kind;
                    i.Use.IsChecked=guess.Kind!=Instrument.Unknown;
                    i.Detail.Text=s.Active?$"{guess.Reason}    •    mức {s.Level:F1}    •    đỉnh {s.Peak:F1} dBFS":"Thiếu tín hiệu • không ghi";
                }
                status.Text="Ước đoán theo phổ • xác nhận ai hát chính, ai hát bè. Không phân biệt chắc chắn nhạc cụ.";
            }
            else if(action=="preview")
            {
                var sources=inputs.Where(i=>i.Use.IsChecked==true).Select(i=>i.Source()).ToArray();
                if(!Demo && mixer==null)throw new IOException("Kết nối XR18 trước.");
                desk?.Dispose();desk=new BandDesk(Demo?null:mixer,folder);
                if(desk.Pending){Recover(true);return;}
                status.Text="Đang đọc toàn bộ kênh đã chọn…";
                var details=await desk.Prepare(sources,slot.SelectedIndex,eq.IsChecked==true,balance.IsChecked==true,token);
                token.ThrowIfCancellationRequested();
                status.Text=(Demo?"MÔ PHỎNG":$"{mixer!.Name} • {mixer.Address}")+" • "+details;
                plan.Text=string.Join("\n\n",desk.Preview);
                explain.Text="Trước → sau • đơn vị dB. −∞ là tắt gửi. Giữ EQ nếu không dư, EQ tắt, thiếu dải trống hoặc gần bộ lọc cũ.";
                reviewing=true;scroller.Content=plan;scroller.Offset=default;
            }
            else if(desk!=null)
            {
                if(!Demo && action!="keep")Writing?.Invoke();
                if(action=="apply")
                {
                    status.Text="Đang ghi và xác minh từng kênh…";
                    await desk.Apply(consent.IsChecked==true,Log,token);
                    status.Text="Đã xác minh. Kiểm tra ở mức thấp trước khi quyết định giữ hoặc hoàn tác.";
                }
                else
                {
                    if(action=="undo")await desk.Undo(confirm.IsChecked==true,Log,token);
                    else desk.Keep(confirm.IsChecked==true);
                    Edit();
                    status.Text=action=="undo"?"Đã hoàn tác nhóm.":"Đã giữ bản phối • không còn hoàn tác nhóm.";
                }
            }
        }
        catch(Exception e)
        {
            status.Text=(e is OperationCanceledException?"Đã dừng.":e.Message)+(desk?.Pending==true?" Giữ loa tắt tiếng. Kiểm tra và hoàn tác nhóm.":"");
        }
        finally
        {
            active=null;consent.IsChecked=confirm.IsChecked=false;
            if(!Demo && original!=mixer){Clear();Recover();}
            Enable();Busy?.Invoke(false);
        }
    }
}
