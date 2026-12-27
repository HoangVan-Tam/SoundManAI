using AutoEQ.Application;
using AutoEQ.Calibration;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed class CalibrationPanel : StackPanel
{
    private readonly ProfileStore store;
    private readonly CalibrationWorkflow workflow;
    private readonly Func<Setup> setup;
    private readonly TextBox name=new(){Watermark="Phòng / vị trí mic",Width=220};
    private readonly ComboBox sessions=new(){Width=345};
    private readonly ComboBox compare=new(){Width=330};
    private readonly ComboBox output=new(){ItemsSource=new[]{"Loa chính LR","Siêu trầm • Bus 1","Cả hai"},SelectedIndex=0};
    private readonly TextBlock heading=Label("");
    private readonly TextBlock status=Label("");
    private readonly TextBlock details=Label("");
    private readonly TextBlock reviewText=Label("");
    private readonly TextBlock comparison=Label("");
    private readonly Button next=new();
    private readonly Button start=new(){Content="Tạo mới • lưu hai EQ gốc"};
    private readonly Button stop=new(){Content="Dừng / hủy",Background=Brushes.DarkRed};
    private readonly Button recall=new(){Content="Xem EQ đã lưu"};
    private readonly Button original=new(){Content="Xem EQ gốc"};
    private readonly Button retry=new(){Content="Đo lại lượt này"};
    private readonly CheckBox arm=new();
    private readonly ProfileChart graph=new();
    private readonly StackPanel actions=new(){Spacing=8};
    private readonly StackPanel library=new(){Spacing=8};
    private Mixer? mixer;
    private Profile? current,other;
    private Review? review;
    private CancellationTokenSource? active;
    public event Action<bool>? Busy;
    public event Action? Writing;
    public event Action<int>? Navigate;
    private readonly ProgressBar steps=new(){Minimum=0,Maximum=8,Height=5};

    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static StackPanel Row(params Control[] children)
    {
        var line=new StackPanel{Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=10};
        foreach(var control in children) line.Children.Add(control);
        return line;
    }

    public CalibrationPanel(ProfileStore store,IMeasurementCapture audio,Func<Setup> setup)
    {
        this.store=store;
        this.setup=setup;
        workflow=new(store,audio,(m,path)=>new EqController(m,path));
        Spacing=10;
        heading.FontSize=19;
        heading.Foreground=Brushes.Turquoise;
        var load=new Button{Content="Mở / tiếp tục"};
        var close=new Button{Content="Đóng phiên"};
        var overlay=new Button{Content="So sánh"};
        var clear=new Button{Content="Bỏ lớp so sánh"};
        Button Link(string text,int tab)
        {
            var button=new Button{Content=text};
            button.Click+=(_,_)=>Navigate?.Invoke(tab);
            return button;
        }
        actions.Children.Add(Row(Link("1  Kiểm tra mic",1),Link("2  Định tuyến USB",2),Link("3  Phân tần",3),
            Link("4  EQ mục tiêu",4),Link("Phục hồi XR18",5)));
        actions.Children.Add(Row(name,start,close));
        actions.Children.Add(Row(sessions,load));
        actions.Children.Add(steps);
        actions.Children.Add(heading);
        actions.Children.Add(details);
        actions.Children.Add(Row(original,recall,retry));
        actions.Children.Add(reviewText);
        actions.Children.Add(arm);
        Children.Add(actions);
        Children.Add(Row(next,stop));
        Children.Add(status);
        library.Children.Add(Row(output,compare,overlay,clear));
        library.Children.Add(Label("Vàng   Trước khi chỉnh      Xanh ngọc   Đo lại      Tím   Hồ sơ so sánh sau chỉnh"));
        library.Children.Add(comparison);
        library.Children.Add(graph);
        Children.Add(library);
        arm.IsCheckedChanged+=(_,_)=>Enable();
        start.Click+=async (_,_)=>await Perform("start");
        load.Click+=async (_,_)=>await Perform("load");
        overlay.Click+=async (_,_)=>await Perform("overlay");
        clear.Click+=(_,_)=>{other=null; Draw();};
        output.SelectionChanged+=(_,_)=>Draw();
        stop.Click+=(_,_)=>Stop();
        close.Click+=(_,_)=>{current=other=null; Invalidate(); status.Text="Đã đóng phiên và giữ tiến độ. Bàn trộn không thay đổi."; Render();};
        original.Click+=async (_,_)=>await Perform("original");
        recall.Click+=async (_,_)=>await Perform("recall");
        retry.Click+=async (_,_)=>await Perform("restart");
        next.Click+=async (_,_)=>await Perform(review!=null?"commit":NeedsReview?"prepare":"measure");
        RefreshList();
        Render();
    }

    public void Stop()=>active?.Cancel();

    public void Invalidate()
    {
        review=null;
        arm.IsChecked=false;
        if (active==null) Render();
    }

    public void Connect(Mixer? device)
    {
        if (device==mixer) return;
        Stop();
        mixer=device;
        Invalidate();
    }

    private bool NeedsReview=>current is {Proposals.Length:2,Applied.Count:<2};
    private void Enable()
    {
        bool idle=active==null;
        bool same=mixer!=null && current?.Desk==mixer;
        start.IsEnabled=idle && mixer!=null && current==null;
        actions.IsEnabled=library.IsEnabled=idle;
        name.IsEnabled=current==null;
        stop.IsEnabled=!idle;
        next.IsEnabled=idle && same && (review!=null || current?.Complete==false) &&
            (!arm.IsVisible || arm.IsChecked==true);
        original.IsEnabled=idle && same;
        recall.IsEnabled=idle && same && current?.Complete==true;
    }

    private void RefreshList()
    {
        var list=store.List();
        sessions.ItemsSource=list;
        sessions.SelectedItem=list.FirstOrDefault(x=>x.Id==current?.Id)??list.FirstOrDefault();
        compare.ItemsSource=list.Where(x=>x.Stage=="Saved").ToArray();
        compare.SelectedItem=list.FirstOrDefault(x=>x.Id==other?.Id);
    }

    private static string Scores(Profile p)
    {
        string PathScore(int i)
        {
            var score=Verification.Compare(p,i);
            return $"{(i==0?"Loa chính":"Siêu trầm")} {score.Before:F2} → {score.After:F2} dB ({score.Cells}/{score.Available} ô)";
        }
        return $"{PathScore(0)}   •   {PathScore(1)}";
    }

    private void Draw()
    {
        if(active!=null) return;
        graph.ShowTraces(current,other,output.SelectedIndex);
        comparison.Text=other==null?"":$"{other.Name}   •   {Scores(other)}\nMỗi hồ sơ có đường mục tiêu riêng. Chỉ so sánh mức tuyệt đối khi đường tín hiệu và độ lợi giống nhau.";
    }

    private void Render()
    {
        if(active!=null) return;
        var p=current;
        steps.Value=p==null?0:p.Complete?8:1+p.Before.Count+(p.Applied.Count==2?1:0)+p.After.Count;
        heading.Text=p==null?"1   Chuẩn bị hệ thống":$"{p.Name}    /    {p.Stage.ViStage()}";
        details.Text="Mở Kết nối bàn trộn để kết nối XR18. Kiểm tra mic trong USB và RTA. Trong Đáp tuyến, chọn thiết bị, mic, tham chiếu, loa chính, loa siêu trầm và ngõ tham chiếu riêng. Đặt giới hạn ở EQ tự động và tần số phân tần ở Căn chỉnh. Quay lại đây để đặt tên hồ sơ.";
        bool verify=p?.Applied.Count==2;
        bool analyze=p!=null && !NeedsReview && (verify?p.After:p.Before).Count==3;
        if (p!=null)
        {
            var s=p.Setup;
            string msg=$"{p.Desk.Name} • {p.Desk.Address} • phiên bản {p.Desk.Firmware} • {s.Device.Name} • đỉnh {s.Peak} dBFS\n"+
                $"Chính {s.Main} / siêu trầm {s.Sub} / tham chiếu ra {s.Dry} • mic {s.Mic} / tham chiếu vào {s.Reference} • {s.Crossover} Hz • {s.Calibration.Length} điểm hiệu chuẩn";
            msg+=$"\nDải mục tiêu   Chính {s.MainEq.LowHz}–{s.MainEq.HighHz} Hz   •   Siêu trầm {s.SubEq.LowHz}–{s.SubEq.HighHz} Hz";
            if (p.Desk!=mixer) msg+="\nKết nối đúng bàn trộn để chạy hoặc phục hồi.";
            if (p.Complete)
            {
                msg+="\nSai số RMS so với mục tiêu • càng thấp càng tốt\n"+Scores(p);
                if (p.BaselineAlignment?.InteractionDb is {} before && p.FinalAlignment?.InteractionDb is {} after)
                    msg+=$"\nMức cộng gần điểm phân tần   {before:F1} → {after:F1} dB";
            }
            else if (p.Proposals.Length==2)
                msg+="\n"+string.Join("\n",p.Proposals.Select((q,i)=>$"{(i==0?"Loa chính":"Siêu trầm")} sai số dự đoán {q.BeforeRms:F2} → {q.AfterRms:F2} dB • {q.Filters.Length} dải"));
            var alignment=verify?p.FinalAlignment:p.BaselineAlignment;
            if (alignment!=null) msg+="\n"+alignment.Advice;
            if (p.Note.Length>0) msg+="\n"+p.Note;
            if (p.Applied.Count==1) msg+="\nĐã lưu tiến độ loa chính. Kiểm tra mục EQ XR18 để phục hồi đường siêu trầm nếu cần.";
            if (!p.Complete && !NeedsReview && !analyze)
            {
                int done=verify?p.After.Count:p.Before.Count;
                msg+="\nThứ tự phát • "+string.Join(" → ",new[]{"Loa chính","Siêu trầm","Cả hai"}.Skip(done))+" • mỗi lần 11 giây";
            }
            details.Text=msg;
        }
        reviewText.Text=review==null?"":string.Join("\n",review.Plans.Select(plan=>
        {
            var r=plan.Review;
            string path=plan.Index==0?"Loa chính LR":"Siêu trầm • Bus 1";
            if (r.Before.Same(r.Target)) return path+" • giữ nguyên";
            string Bands(EqState state)=>MixerEqPanel.Describe(state);
            return $"{path} • {review.Action.Vi()}\nHiện tại   {Bands(r.Before)}\nMục tiêu   {Bands(r.Target)}";
        }));
        arm.IsVisible=review!=null || p is {Complete:false} && !NeedsReview && !analyze;
        arm.Content=review!=null?"Tôi đã kiểm tra hai ngõ ra, khoảng dự phòng và EQ. Đã tắt tiếng loa.":
            "Tôi cho phép phát các lượt đo đã liệt kê. Đã kiểm tra định tuyến, cách ly tham chiếu, vị trí mic và mức phát thấp.";
        next.Content=review!=null?$"Xác nhận {review.Action.Vi()}":NeedsReview?"Xem thay đổi EQ":
            p?.Complete==true?"Đã lưu hồ sơ":analyze?"Phân tích dữ liệu đo":verify?"Đo kiểm sau chỉnh":"Đo ban đầu";
        retry.IsVisible=p is {Complete:false} && review==null && p.Applied.Count!=1 && (verify?p.After:p.Before).Count>0;
        next.IsVisible=p!=null && (review!=null || !p.Complete);
        library.IsVisible=p!=null;
        Enable();
        Draw();
    }

    private async Task Perform(string command)
    {
        if(active!=null) return;
        var selected=(command=="overlay"?compare:sessions).SelectedItem as ProfileItem;
        var p=current;
        var plan=review;
        var approved=arm.IsChecked==true;
        var desk=mixer;
        using var source=new CancellationTokenSource();
        active=source;
        var token=source.Token;
        review=null;
        arm.IsChecked=false;
        Enable();
        Busy?.Invoke(true);
        status.Text="Đang xử lý…";
        var progress=new Progress<string>(message=>{if(active==source && !token.IsCancellationRequested) status.Text=message;});
        try
        {
            if(command is "load" or "overlay")
            {
                if(selected==null) throw new ArgumentException("Chọn hồ sơ hoặc phiên đo đã lưu.");
                var loaded=await Task.Run(()=>store.Load(selected.Id),token);
                if(command=="load") { current=loaded; other=null; } else other=loaded;
                status.Text="Đã mở dữ liệu trên máy. Không phát âm thanh hay thay đổi bàn trộn.";
            }
            else if(command=="start")
            {
                if(desk==null) throw new IOException("Hãy kết nối bàn trộn trước.");
                var config=setup();
                var title=name.Text??"";
                current=await Task.Run(()=>workflow.Begin(title,desk,config,token),token);
                other=null;
                status.Text="Đã lưu EQ gốc. Kiểm tra cấu hình hiển thị trước khi cho phép phát.";
            }
            else
            {
                if(p==null || p.Desk!=desk) throw new IOException("Kết nối lại đúng XR18 đã lưu.");
                if (command=="restart")
                {
                    if(p.Complete || p.Applied.Count==1) throw new IOException("Không thể đo lại lượt này.");
                    if(p.Applied.Count==2) {p.After.Clear();p.FinalAlignment=null;}
                    else {p.Before.Clear();p.Proposals=[];p.BaselineAlignment=null;}
                    p.Note="";
                    await Task.Run(()=>store.Save(p),token);
                    status.Text="Đã xóa dữ liệu lượt đo. Hãy xác nhận lại trước khi đo.";
                }
                else if (command=="measure")
                {
                    bool analyzed=(p.Applied.Count==2?p.After:p.Before).Count==3;
                    await Task.Run(()=>workflow.Sequence(p,approved || analyzed,progress,token),token);
                    status.Text=p.Complete?"Đã lưu kết quả đo kiểm. Kiểm tra xem sai số ở đường nào tăng lên.":"Đã lưu lần đo ban đầu. Kiểm tra bộ lọc trước khi áp dụng.";
                }
                else if (command=="commit" && plan!=null)
                {
                    if (!approved) throw new IOException("Cần xác nhận.");
                    Writing?.Invoke();
                    await Task.Run(()=>workflow.Commit(p,plan,approved,progress,token),token);
                    status.Text=plan.Action==Operation.Apply?"Đã xác minh EQ. Mở tiếng ở mức an toàn và xác nhận lượt đo kiểm.":"Đã xác minh EQ trên bàn trộn. Chưa đo lại âm học.";
                }
                else
                {
                    var operation=command=="original"?Operation.Original:command=="recall"?Operation.Recall:Operation.Apply;
                    review=await Task.Run(()=>workflow.Prepare(p,operation,token),token);
                    token.ThrowIfCancellationRequested();
                    status.Text="Kiểm tra từng ngõ ra trước khi xác nhận. Chưa gửi thay đổi.";
                }
            }
        }
        catch(Exception e)
        {
            review=null;
            status.Text=(e is OperationCanceledException?"Đã dừng.":e.Message)+
                (command=="commit"?" Giữ loa ở trạng thái tắt tiếng. Vào EQ XR18 để phục hồi lệnh ghi dở rồi mở lại phiên.":"");
            if (p!=null && current==p)
            {
                try {current=await Task.Run(()=>store.Load(p.Id));}
                catch {current=null;status.Text+=" Không thể mở tiến độ đã lưu. Kiểm tra bàn trộn trước khi tiếp tục.";}
            }
        }
        finally
        {
            active=null;
            Busy?.Invoke(false);
            try { RefreshList(); Render(); }
            catch(Exception e) { current=other=null;review=null;status.Text=e.Message;Render(); }
        }
    }
}
