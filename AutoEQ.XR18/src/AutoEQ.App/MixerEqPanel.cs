using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed class MixerEqPanel : StackPanel
{
    internal static readonly SpeakerPath[] Routes=Enum.GetValues<SpeakerPath>().Where(p=>p!=SpeakerPath.Combined).ToArray();
    public void SelectRoute(SpeakerPath path)
    {
        output.SelectedIndex=Array.IndexOf(Routes,path);
        Reset();
    }
    private readonly ComboBox output = new() { ItemsSource=Routes.Select(p=>p.Destination()).ToArray(),SelectedIndex=0 };
    private readonly ComboBox action = new() { ItemsSource=Enum.GetValues<EqAction>().Where(a=>a!=EqAction.Recall).Select(a=>a.Vi()).ToArray(),SelectedIndex=0 };
    private readonly TextBlock status = Label();
    private readonly TextBlock state = Label();
    private readonly TextBlock diff = Label();
    private readonly CheckBox consent = new() { Content="Tôi đã kiểm tra bàn trộn, định tuyến, khoảng dự phòng và các thay đổi trên. Đã tắt tiếng loa." };
    private readonly Button commit = new() { Content="Xác nhận thay đổi",IsEnabled=false };
    private readonly Button stop = new() { Content="Dừng",IsEnabled=false };
    private readonly StackPanel tools = new() { Spacing=8 };
    private readonly EqualizerPanel[] panels;
    private Mixer? device;
    private EqController? controller;
    private EqReview? review;
    private CancellationTokenSource? active;
    public event Action<bool>? Busy;
    public event Action? Writing;
    private static TextBlock Label() => new() { TextWrapping=TextWrapping.Wrap };
    private static StackPanel Row(params Control[] items)
    {
        var row=new StackPanel { Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=10 };
        foreach (var item in items) row.Children.Add(item);
        return row;
    }

    public MixerEqPanel(EqualizerPanel main,EqualizerPanel sub)
    {
        panels=[main,sub];
        Spacing=12;
        var read=new Button {Content="Đọc EQ"};
        var save=new Button {Content="Lưu bản gốc"};
        var prepare=new Button {Content="Xem trước"};
        tools.Children.Add(Row(output,read,save));
        tools.Children.Add(Row(action,prepare));
        Children.Add(new TextBlock {Text="EQ KÊNH VÀ NGÕ RA   /   Đọc thông số bàn trộn trước khi xem thay đổi."});
        Children.Add(tools);
        Children.Add(status);
        Children.Add(state);
        Children.Add(diff);
        Children.Add(consent);
        Children.Add(Row(commit,stop));
        status.Foreground=Brushes.Turquoise;
        foreach (var panel in panels) panel.ProposalChanged+=()=> { if (active==null) Clear(); };
        output.SelectionChanged+=(_,_)=>Reset();
        action.SelectionChanged+=(_,_)=>Clear();
        consent.IsCheckedChanged+=(_,_)=>commit.IsEnabled=consent.IsChecked==true && review!=null && active==null;
        read.Click+=async (_,_)=>await Execute("read");
        save.Click+=async (_,_)=>await Execute("save");
        prepare.Click+=async (_,_)=>await Execute("review");
        commit.Click+=async (_,_)=>await Execute("commit");
        stop.Click+=(_,_)=>Stop();
        Reset();
    }

    public void Stop() => active?.Cancel();
    public void Connect(Mixer? mixer)
    {
        if (device==mixer) return;
        Stop();
        device=mixer;
        Reset();
    }
    private void Clear()
    {
        review=null;
        diff.Text="";
        consent.IsChecked=false;
        consent.IsEnabled=commit.IsEnabled=false;
    }
    private void Reset()
    {
        Clear();
        controller=null;
        state.Text="";
        tools.IsEnabled=device!=null && active==null;
        status.Text=device==null ? "Kết nối XR18 trong mục Kết nối bàn trộn." : $"{device.Name}   {device.Address}   Phiên bản {device.Firmware}";
    }

    internal static string Describe(EqState s)
    {
        string[] types=["LCut","LShv","PEQ","VEQ","HShv","HCut"];
        string[] modes=["PEQ","GEQ","TEQ"];
        string header=$"{modes[(int)s.Values.GetValueOrDefault("mode")]}   {(s.Values["on"]==1?"BẬT":"TẮT")}";
        if (s.Linked) header+="   •   Đang liên kết stereo";
        return header+"\n"+string.Join("\n",Enumerable.Range(1,s.Bands).Select(i=>
        {
            var b=s.Band(i);
            return $"{i}   {types[s.Type(i)]}     {b.Hz:F1} Hz     {b.Gain:F2} dB     Q {b.Q:F3}";
        }));
    }

    private async Task Execute(string command)
    {
        if (device==null || active!=null) return;
        var prior=review;
        bool confirmed=consent.IsChecked==true;
        Clear();
        using var cancel=new CancellationTokenSource();
        active=cancel;
        var token=cancel.Token;
        tools.IsEnabled=false;
        stop.IsEnabled=true;
        Busy?.Invoke(true);
        var panel=panels.ElementAtOrDefault(output.SelectedIndex);
        var path=Routes[output.SelectedIndex];
        var identity=device;
        state.Text="";
        status.Text=$"{identity.Name} • {path.Destination()} • đang {command.ViCommand()}…";
        try
        {
            var desk=controller??=new EqController(identity,path);
            if (command=="review")
            {
                var proposal=panel?.Candidate;
                var op=(EqAction)action.SelectedIndex;
                if(op==EqAction.Apply && panel==null) throw new IOException("Dùng thẻ Tự chống hú để áp dụng trên đường này.");
                var plan=await desk.PrepareAsync(op,proposal?.Filters??[],proposal?.Settings,token);
                token.ThrowIfCancellationRequested();
                review=plan;
                state.Text="Hiện tại   •   "+Describe(plan.Before);
                diff.Text=$"{op.Vi()}   →   {path.Destination()}   •   "+Describe(plan.Target);
                status.Text=$"{identity.Name}   {identity.Address}   Phiên bản {identity.Firmware}   •   Kiểm tra mọi dải trước khi duyệt.";
                commit.Content=$"Xác nhận {op.Vi()} • {path.Destination()}";
                consent.IsEnabled=true;
            }
            else
            {
                EqState live;
                if (command=="commit" && prior!=null && confirmed)
                {
                    Writing?.Invoke();
                    panel?.Consume();
                    live=await desk.CommitAsync(prior,true,token);
                    status.Text=$"Đã xác minh {prior.Action.Vi()} • {path.Destination()} • thông số đọc từ bàn trộn";
                }
                else if (command=="save")
                {
                    live=await desk.SnapshotAsync(token);
                    status.Text="Đã lưu bản gốc • "+desk.SnapshotFile;
                }
                else
                {
                    live=await desk.ReadAsync(token);
                    status.Text=desk.RecoveryNeeded?"Giao dịch dở dang. Xem mục Phục hồi.":$"{identity.Name} • {path.Destination()} • thông số hiện tại";
                }
                state.Text=Describe(live);
            }
        }
        catch (Exception e)
        {
            Clear();
            status.Text=(e is OperationCanceledException?"Đã dừng.":e.Message)+
                (command=="commit" || controller?.RecoveryNeeded==true?" Giữ loa tắt tiếng. Đọc EQ và xem mục Phục hồi nếu có lệnh ghi dở.":"");
        }
        finally
        {
            active=null;
            stop.IsEnabled=false;
            tools.IsEnabled=device!=null;
            Busy?.Invoke(false);
            if (identity!=device) Reset();
        }
    }
}
