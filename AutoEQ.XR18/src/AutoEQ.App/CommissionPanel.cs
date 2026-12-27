using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Calibration;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;
using System.Globalization;

namespace AutoEQ.App;

internal sealed class CommissionPanel : StackPanel
{
    private readonly IAudioCapture audio;
    private readonly DiagnosticLog log;
    private readonly ComboBox devices=new(){Width=440};
    private readonly ComboBox channel=new(){ItemsSource=Enumerable.Range(1,18).ToArray(),SelectedIndex=15};
    private readonly ComboBox path=new(){ItemsSource=new[]{"Loa chính LR","Bus 1"},SelectedIndex=0};
    private readonly TextBlock usb=Label("");
    private readonly TextBlock osc=Label("");
    private readonly TextBlock guide=Label("");
    private readonly TextBlock status=Label("");
    private readonly StackPanel controls=new(){Spacing=10};
    private readonly Button stop=new(){Content="Dừng / kết thúc chờ",IsEnabled=false,Background=Brushes.DarkRed};
    private readonly Button signal=new(){Content="Thu nguồn riêng",IsEnabled=false};
    private readonly Button read=new(){Content="Đọc EQ hai lần"};
    private readonly Button compare=new(){Content="Đối chiếu thông số"};
    private readonly Button prepare=new(){Content="Xem phép thử"};
    private readonly Button apply=new(){Content="Thử và hoàn tác"};
    private readonly TextBox hz=Field("Hz"),gain=Field("dB"),q=Field("Q");
    private readonly CheckBox arm=new(){Content="Thử ngoại tuyến • đã sao lưu cảnh và tắt tiếng ampli • cho phép thử và tự động hoàn tác"};
    private CancellationTokenSource? active;
    private CancellationTokenSource connection=new();
    private Mixer? mixer;
    private InputSample? quiet;
    private DeskProbe? probe;
    private EqState? baseline;
    private CheckPoint? plan;
    private CheckResult? observed;
    private int slot,stage;
    private bool deskBusy;
    private SpeakerPath Output=>path.SelectedIndex==0?SpeakerPath.MainLR:SpeakerPath.SubBus1;
    public event Action<bool>? Busy;
    public event Action? Writing;
    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static TextBox Field(string title)=>new(){Watermark=title,Width=105};
    private static StackPanel Row(params Control[] items)
    {
        var row=new StackPanel{Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=10};
        foreach(var item in items) row.Children.Add(item);
        return row;
    }

    public CommissionPanel(IAudioCapture audio,string folder)
    {
        this.audio=audio;
        log=new(Path.Combine(folder,"Diagnostics"));
        Spacing=10;
        status.Foreground=Brushes.Turquoise;
        var scan=new Button{Content="Quét lại USB"};
        var noise=new Button{Content="Thu nền • 3 giây"};
        Children.Add(Row(stop));
        Children.Add(status);
        Children.Add(controls);
        controls.Children.Add(Label("1    Thu USB • chỉ dùng ngõ vào. Giữ loa ở trạng thái tắt tiếng. Trong X AIR Edit, kiểm tra XLR 16 được gửi đến cổng USB nào rồi chọn đúng cổng ghi."));
        controls.Children.Add(Row(devices,scan,Label("USB vào"),channel));
        controls.Children.Add(Row(noise,signal));
        controls.Children.Add(usb);
        controls.Children.Add(new Separator());
        controls.Children.Add(Label("2    OSC • kết nối ở phía trên. Đối chiếu từng ngõ ra với X AIR Edit. Chỉ dùng cảnh thử nghiệm ngoài giờ diễn."));
        controls.Children.Add(Row(path,read));
        controls.Children.Add(osc);
        controls.Children.Add(guide);
        controls.Children.Add(Row(hz,gain,q,compare));
        controls.Children.Add(arm);
        controls.Children.Add(Row(prepare,apply));
        controls.Children.Add(Label("Nhật ký • "+log.FilePath));
        void ResetAudio()
        {
            quiet=null;
            signal.IsEnabled=false;
            usb.Text="Thu nền trước. Sau đó nói gần mic đã cách ly trong suốt lần thu thứ hai.";
        }
        devices.SelectionChanged+=(_,_)=>ResetAudio();
        channel.SelectionChanged+=(_,_)=>ResetAudio();
        path.SelectionChanged+=(_,_)=>ResetDesk();
        arm.IsCheckedChanged+=(_,_)=>Enable();
        scan.Click+=(_,_)=>Scan();
        noise.Click+=async (_,_)=>await Run("quiet");
        signal.Click+=async (_,_)=>await Run("signal");
        read.Click+=async (_,_)=>await Run("read");
        compare.Click+=async (_,_)=>await Run("compare");
        prepare.Click+=async (_,_)=>await Run("review");
        apply.Click+=async (_,_)=>await Run("trial");
        stop.Click+=(_,_)=>Stop();
        Scan();
        ResetDesk();
    }

    private void Scan()
    {
        try
        {
            var list=audio.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
            devices.ItemsSource=list;
            devices.SelectedIndex=list.Length==1?0:-1;
            quiet=null;
            signal.IsEnabled=false;
            usb.Text=list.Length==0?"Không thấy XR18 qua USB. Kiểm tra cáp và quét lại.":"Chọn XR18 rồi thu nền.";
            log.Record("Danh sách thiết bị USB",list.Length==0?"Chưa có thiết bị":"Đã phát hiện",list);
        }
        catch(Exception e){status.Text=e.Message;}
    }

    public void Connect(Mixer? current)
    {
        if(current==mixer) return;
        connection.Cancel();
        connection.Dispose();
        connection=new();
        mixer=current;
        if(deskBusy) Stop();
        else ResetDesk();
    }

    public void Stop()=>active?.Cancel();
    public void Disconnect() { connection.Cancel(); Stop(); }
    public void Disarm()
    {
        arm.IsChecked=false;
        plan=null;
        Enable();
    }

    private void ResetDesk()
    {
        baseline=null; probe=null; observed=null; stage=slot=0;
        hz.Text=gain.Text=q.Text="";
        osc.Text=mixer==null?"Mở Kết nối bàn trộn để đọc thông số.":$"{mixer.Name} • {mixer.Address} • {mixer.Firmware}";
        guide.Text="Khi đối chiếu, ứng dụng chỉ đọc thông số và không gửi lệnh ghi.";
        Disarm();
    }

    private void Enable()
    {
        read.IsEnabled=mixer!=null;
        compare.IsEnabled=slot>0 && (stage==0 || observed!=null);
        prepare.IsEnabled=stage is 1 or 2 && observed==null && plan==null;
        arm.IsEnabled=plan!=null;
        apply.IsEnabled=plan!=null && arm.IsChecked==true;
    }

    private async Task Run(string operation)
    {
        if(active!=null) return;
        bool approved=arm.IsChecked==true;
        var trial=plan;
        var identity=mixer;
        deskBusy=operation is not ("quiet" or "signal");
        using var cancel=deskBusy?CancellationTokenSource.CreateLinkedTokenSource(connection.Token):new CancellationTokenSource();
        active=cancel;
        var token=cancel.Token;
        var link=connection.Token;
        Disarm();
        controls.IsEnabled=false;
        stop.IsEnabled=true;
        Busy?.Invoke(true);
        status.Text="Đang "+operation.ViCommand()+"…";
        try
        {
            if(!deskBusy)
            {
                if(devices.SelectedItem is not UsbDevice device) throw new IOException("Chọn thiết bị USB XR18.");
                if(operation=="quiet") { quiet=null; signal.IsEnabled=false; }
                var sample=await InputProbe.Capture(audio,device,token);
                log.Record(operation.ViCommand(),"Đã thu",sample);
                if(operation=="quiet")
                {
                    quiet=sample;
                    signal.IsEnabled=true;
                    usb.Text="Đã thu nền. Cách ly XLR 16 rồi nói vào mic trong ba giây tiếp theo.";
                }
                else
                {
                    var result=InputProbe.Compare(quiet!,sample,channel.SelectedIndex+1);
                    log.Record("Ánh xạ USB",result.Outcome,new{device,result});
                    usb.Text=$"{result.Outcome} • dự kiến USB {result.Expected}, mạnh nhất USB {result.Detected} • tăng {result.Rise:F1} dB • chênh lệch {result.Separation:F1} dB\n"+
                        $"USB {result.Expected} • RMS {sample.Rms[result.Expected-1]:F1} • đỉnh {sample.Peak[result.Expected-1]:F1} dBFS. Kiểm tra từng cổng khác với nguồn riêng.";
                }
                status.Text="Đã thu 144.000 khung trên 18 kênh. Không lưu âm thanh.";
                return;
            }
            if(identity==null) throw new IOException("Kết nối XR18 trước.");
            if(operation=="read")
            {
                ResetDesk();
                probe=new(new EqController(identity,Output),Output);
                baseline=await probe.ReadStable(token);
                log.Record("Đọc lại qua OSC","Ổn định",new{identity,Output,baseline,probe.Pending});
                osc.Text=$"{identity.Name} • {identity.Address} • {identity.Firmware}\n"+MixerEqPanel.Describe(baseline);
                if(probe.Pending) throw new IOException("Còn thao tác dở dang. Giữ loa tắt tiếng và vào EQ XR18 → Phục hồi trước.");
                if(baseline.Values["on"]==1 && baseline.Values["mode"]==0 && baseline.Values.GetValueOrDefault(EqProtocol.Link)==0)
                    slot=Enumerable.Range(1,6).FirstOrDefault(i=>baseline.Flat(i) && baseline.Type(i)==2);
                guide.Text=slot==0?"Chỉ đọc. Phép thử cần bật PEQ, Bus 1 không liên kết và một dải PEQ đang ở 0 dB.":
                    $"Nhập các giá trị hiện tại trong X AIR Edit của dải PEQ {slot}. Dùng dấu chấm hoặc dấu phẩy thập phân.";
                status.Text="Hai lượt đọc EQ trùng khớp. Đối chiếu cả sáu dải với X AIR Edit.";
            }
            else if(operation=="compare")
            {
                static double Number(TextBox box)=>VietnameseUi.Number(box.Text);
                var editor=new Peq(Number(hz),Number(gain),Number(q));
                var state=observed?.Applied??baseline!;
                var decoded=state.Band(slot);
                bool match=DeskProbe.Matches(editor,decoded);
                log.Record("Đối chiếu độc lập với X AIR Edit",match?"Trùng khớp":"Không khớp",new{identity,Output,slot,stage,editor,decoded});
                if(!match) throw new IOException("Không khớp với X AIR Edit. Không ghi EQ. Kiểm tra thang đo, loại bộ lọc và điểm lấy tín hiệu rồi đọc lại.");
                stage++;
                observed=null;
                hz.Text=gain.Text=q.Text="";
                guide.Text=stage==3?"Cả hai điểm thử đều khớp và EQ gốc đã được khôi phục. Lặp lại với ngõ ra còn lại.":
                    $"Điểm {stage}/2 • xem mức cắt tạm thời ở dải {slot}. Giữ ampli tắt tiếng.";
                status.Text="Giá trị trong X AIR Edit khớp với kết quả giải mã OSC.";
            }
            else if(operation=="review")
            {
                plan=await probe!.Review(baseline!,stage,token);
                var f=plan.Plan.Target.Band(slot);
                guide.Text=$"{identity.Name} • {Output.Vi()} dải {slot} → {f.Hz:F1} Hz, {f.Gain:F2} dB, Q {f.Q:F3}. Ghi lại thông số trong X AIR Edit trong 20 giây chờ. Ứng dụng sẽ tự hoàn tác. Giữ loa tắt tiếng đến khi xác minh xong.";
                status.Text="Chỉ xem trước • kiểm tra bản sao lưu và cách ly tín hiệu trước khi xác nhận.";
            }
            else if(operation=="trial" && trial!=null && approved)
            {
                log.Record("Phép thử","Đã phê duyệt",new{identity,Output,slot,stage,trial.Plan.Before,trial.Plan.Target});
                Writing?.Invoke();
                observed=await probe!.Trial(trial,true,async hold=>
                {
                    for(int i=20;i>0;i--)
                    {
                        status.Text=$"Đọc dải {slot} trong X AIR Edit ngay • hoàn tác sau {i} giây";
                        await Task.Delay(1000,hold);
                    }
                },token,link);
                log.Record("Phép thử","Đã áp dụng và khôi phục",new{identity,Output,slot,stage,observed});
                guide.Text=$"Nhập Hz, mức tăng giảm và Q đã thấy TRONG LÚC THỬ ở dải {slot}. Kiểm tra riêng các thông số đã khôi phục.";
                status.Text="Hai lần đọc mới đã xác minh EQ gốc. Cần đối chiếu với X AIR Edit để xác nhận thang đo.";
            }
        }
        catch(Exception e)
        {
            string error=e is OperationCanceledException?"Đã dừng.":e.Message;
            if(deskBusy) ResetDesk();
            if(operation=="trial") error+=" Giữ loa tắt tiếng. Đọc EQ XR18. Phục hồi lệnh ghi dở hoặc hoàn tác phép thử đã hoàn thành trước khi tiếp tục.";
            status.Text=error;
            try {log.Record(operation.ViCommand(),"Chưa hoàn thành",new{identity,Output,error});}
            catch(IOException) {status.Text+=" Không thể ghi nhật ký.";}
        }
        finally
        {
            active=null;
            deskBusy=false;
            controls.IsEnabled=true;
            stop.IsEnabled=false;
            Busy?.Invoke(false);
            if(identity!=mixer) ResetDesk();
            Enable();
        }
    }
}
