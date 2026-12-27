using AutoEQ.Audio;
using AutoEQ.DSP;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ScottPlot.Avalonia;

namespace AutoEQ.App;

internal sealed class AssistantPanel : StackPanel
{
    private readonly ComboBox source=new(){ItemsSource=new[]{"Phiên thẻ Nhạc","Ví dụ • Hai đỉnh dư","Ví dụ • Hõm sâu","Ví dụ • Nhiễu"},SelectedIndex=0};
    private readonly ComboBox target=new(){ItemsSource=new[]{"Phẳng","Dốc −0,5 dB/quãng tám","Mốc từ thẻ Nhạc"},SelectedIndex=0};
    private readonly ComboBox band=new(){Width=300,MaxDropDownHeight=270};
    private readonly TextBlock info=Label(""), summary=Label(""),filters=Label(""),detail=Label(""),hint=Label("");
    private readonly AvaPlot chart=new(){Height=225};
    private readonly Button open=new(){Content="Mở thẻ Nhạc"},reset=new(){Content="Thu lại 3 đoạn"};
    private readonly Queue<AdvisorSample[]> history=new();
    private AdvisorSample[]? mark;
    private Advice? report;
    private string? session;
    private int skipped;
    private bool demo;
    public event Action? Navigate;

    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static WrapPanel Row(params Control[] controls)
    {
        var row=new WrapPanel();
        foreach(var c in controls)
        {
            c.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;
            c.Margin=new Thickness(0,0,10,4);
            row.Children.Add(c);
        }
        return row;
    }

    public AssistantPanel()
    {
        Spacing=9;
        Children.Add(new TextBlock{Text="TRỢ LÝ EQ    /    CHỈ ĐỀ XUẤT    •    KHÔNG GHI LÊN BÀN TRỘN",FontSize=17,Foreground=Brushes.Turquoise});
        Children.Add(Row(Label("Nguồn"),source,Label("Mục tiêu"),target,open,reset));
        Children.Add(info);
        summary.FontSize=17;
        Children.Add(summary);
        Children.Add(Label("Vàng • lệch mục tiêu hiện tại     Xanh ngọc • dự đoán sau toàn bộ bộ lọc     0 dB • đúng mục tiêu"));
        Children.Add(chart);
        filters.Foreground=Brushes.Turquoise;
        Children.Add(filters);
        Children.Add(Row(Label("Giải thích từng vùng"),band));
        Children.Add(detail);
        Children.Add(hint);
        Children.Add(Label("Kiểm tra thêm ở vị trí mic khác. Nếu thử EQ ngoài giờ diễn, lưu bản gốc và đo lại cùng điều kiện. Không tự gán kết quả chung cho LR hay Bus 1."));
        var p=chart.Plot;
        p.FigureBackground.Color=ScottPlot.Color.FromHex("#202020");
        p.DataBackground.Color=ScottPlot.Color.FromHex("#101820");
        p.Axes.Color(ScottPlot.Color.FromHex("#B7C8D4"));
        p.Grid.MajorLineColor=ScottPlot.Color.FromHex("#2B3945");
        double[] ticks=[63,100,160,250,400,630,1000,1600,2500,4000,6300,10000];
        p.Axes.Bottom.SetTicks(ticks.Select(Math.Log10).ToArray(),["63","100","160","250","400","630","1k","1,6k","2,5k","4k","6,3k","10k"]);
        p.YLabel("Sai lệch (dB)");
        p.XLabel("Tần số (Hz)");
        chart.UserInputProcessor.Disable();
        open.Click+=(_,_)=>{source.SelectedIndex=0;Navigate?.Invoke();};
        reset.Click+=(_,_)=>ResetHistory(true);
        source.SelectionChanged+=(_,_)=>{
            if(source.SelectedIndex!=0 && target.SelectedIndex==2) target.SelectedIndex=0;
            Render();
        };
        target.SelectionChanged+=(_,_)=>Render();
        band.SelectionChanged+=(_,_)=>Explain();
        Render();
    }

    public void SetSession(string? description,bool simulated)
    {
        session=description;
        demo=simulated;
        mark=null;
        ResetHistory();
    }

    private void ResetHistory(bool waitForFresh=false)
    {
        history.Clear();
        skipped=waitForFresh ? MusicAnalyzer.MaxWindows : 0;
        Render();
    }

    private static AdvisorSample[] Samples(MusicTrace trace)=>trace.Bins.Where(b=>b.Valid)
        .Select(b=>new AdvisorSample(b.Hz,b.Db,b.Coherence)).ToArray();

    public void SetMark(MusicTrace? trace)
    {
        mark=trace==null?null:Samples(trace);
        ResetHistory(true);
    }

    public void Observe(MusicTrace trace)
    {
        if(trace.Windows<MusicAnalyzer.MaxWindows || trace.Accepted==0)
        {
            if(history.Count>0 || skipped>0) ResetHistory();
            return;
        }
        if(skipped>0){skipped--;return;}
        history.Enqueue(Samples(trace));
        if(history.Count>3) history.Dequeue();
        // A full Welch estimate spans 25 half-windows of audio, including the first FFT.
        skipped=MusicAnalyzer.MaxWindows;
        if(source.SelectedIndex==0) Render(true);
    }

    private void Render(bool follow=false)
    {
        bool sample=source.SelectedIndex>0;
        int selected=follow?band.SelectedIndex:-1;
        var goal=(AdvisorTarget)target.SelectedIndex;
        reset.IsEnabled=!sample && session!=null;
        info.Foreground=sample || demo?Brushes.Gold:Brushes.LightGray;
        info.Text=sample?(session==null?"MÔ PHỎNG • dữ liệu mẫu, không dùng mic.":"VÍ DỤ • phiên Nhạc vẫn chạy riêng. Nhấn Esc để dừng phiên."):
            session==null?"Chưa thu • mở thẻ Nhạc hoặc chọn Ví dụ trong mục Nguồn để thử không cần XR18.":
            $"{session}   •   {history.Count}/3 đoạn   •   cập nhật mỗi 4,27 giây khi đủ dữ liệu";
        report=null;
        if(goal==AdvisorTarget.Reference && (sample || mark==null))
            summary.Text="Cần chọn Phiên thẻ Nhạc và bấm Giữ mốc trong thẻ Nhạc.";
        else if(!sample && history.Count<3)
            summary.Text="Chờ ba đoạn đủ tín hiệu • khoảng 13 giây từ đầu phiên, lâu hơn khi nhạc ngắt.";
        else
        {
            var data=sample?Enumerable.Range(0,3).Select(i=>EqAdvisor.Example(i,source.SelectedIndex-1)).ToArray():history.ToArray();
            report=EqAdvisor.Analyze(data,goal,mark);
            summary.Text=$"{report.Summary}    •    {report.Coverage}/45 vùng"+
                (report.Coverage>0?$"    •    Sai số RMS {report.Before:F2} → {report.After:F2} dB":"");
        }

        var p=chart.Plot;
        p.Clear();
        var all=report?.Bands??[];
        var valid=all.Where(b=>b.Error.HasValue).ToArray();
        var chosen=valid.Where(b=>b.Filter!=null).ToArray();
        double range=6;
        if(valid.Length>0)
        {
            range=Math.Max(range,valid.Max(b=>Math.Max(Math.Abs(b.Error!.Value),Math.Abs(b.Predicted)))+1);
            var x=valid.Select(b=>Math.Log10(b.Hz)).ToArray();
            var before=p.Add.ScatterPoints(x,valid.Select(b=>b.Error!.Value).ToArray());
            before.Color=ScottPlot.Color.FromHex("#FFB954");before.MarkerSize=7;
            if(chosen.Length>0)
            {
                var after=p.Add.ScatterPoints(x,valid.Select(b=>b.Predicted).ToArray());
                after.Color=ScottPlot.Color.FromHex("#46DFCC");after.MarkerSize=4;
            }
        }
        p.Axes.SetLimits(Math.Log10(55),Math.Log10(11000),-range,range);
        chart.Refresh();
        filters.Text=string.Join("     •     ",chosen.Select(b=>$"PEQ   {b.Hz:F1} Hz     {b.Filter!.Gain:F1} dB     Q {b.Filter.Q:0.#}"));
        band.ItemsSource=all.Select(b=>$"{b.Hz:F1} Hz   /   "+(b.Error==null?"Thiếu dữ liệu":b.Filter!=null?"Đề xuất cắt":b.Error<=-6?"Bảo vệ hõm":"Giữ nguyên")).ToArray();
        band.IsEnabled=all.Length>0;
        var focus=chosen.FirstOrDefault()??valid.MinBy(b=>b.Error);
        band.SelectedIndex=all.Length==0?-1:selected>=0?selected:focus==null?0:Array.IndexOf(all,focus);
        Explain();
    }

    private void Explain()
    {
        int i=band.SelectedIndex;
        if(report==null || i<0){detail.Text=hint.Text="";return;}
        var b=report.Bands[i];
        detail.Text=(b.Error!=null?$"{b.Hz:F1} Hz   •   Lệch {b.Error:+0.0;-0.0;0.0} dB → {b.Predicted:+0.0;-0.0;0.0} dB   •   Tương quan ≥ {b.Quality:F2} (trung vị từng đoạn)   •   Dao động {b.Spread:F1} dB\n":"")+
            (b.Filter!=null?$"Thử {b.Filter.Gain:F1} dB, Q {b.Filter.Q:0.#}. ":"")+b.Reason;
        hint.Text=EqAdvisor.ListeningHint(b.Hz);
        if(b.Filter is {} f)
            hint.Text+=f.Q>=4?" Q cao tập trung vào đỉnh hẹp, hạn chế ảnh hưởng hai bên.":
                " Dải cắt tương đối rộng tác động cả hai bên đỉnh. Hãy nghe lại các vùng kế bên.";
    }
}
