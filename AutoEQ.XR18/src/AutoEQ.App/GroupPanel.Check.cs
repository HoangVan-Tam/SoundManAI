using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Calibration;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;
using System.Threading.Channels;

namespace AutoEQ.App;

internal sealed partial class GroupPanel
{
    private bool checking;
    private readonly ComboBox testMic=new(){Width=190},second=new(){Width=345};
    private readonly Button check=new(){Content="Thử cổng • 4 giây"},abort=new(){Content="Dừng thử"},
        compare=new(){Content="So sánh A/B"},saveDiff=new(){Content="Xuất so sánh"};
    private readonly TextBlock prompt=Label(""),diff=Label("");
    private readonly ProgressBar elapsed=new(){Maximum=MicCheck.Total,Height=6};
    private void CheckControls()
    {
        Children.Add(Label("M19    /    THỬ TỪNG MIC    •    1 giây im lặng rồi nói 3 giây    •    không ghi EQ"));
        Children.Add(Row(testMic,check,abort,prompt));
        Children.Add(elapsed);
        Children.Add(Label("M20    /    SO SÁNH    •    chọn A ở Lịch sử phiên phía trên"));
        Children.Add(Row(Label("Phiên B"),second,compare,saveDiff));
        Children.Add(diff);
        prompt.Foreground=Brushes.Turquoise;
        check.Click+=async (_,_)=>await CheckPort();
        abort.Click+=(_,_)=>Stop();
        compare.Click+=(_,_)=>Attempt(()=>{
            if(reports.SelectedItem is GroupRecord a && second.SelectedItem is GroupRecord b)
                diff.Text=store!.CompareGroups(a,b);
        });
        saveDiff.Click+=(_,_)=>Attempt(()=>{
            if(reports.SelectedItem is GroupRecord a && second.SelectedItem is GroupRecord b)
                fileInfo.Text="Đã xuất • "+store!.ExportComparison(a,b,Path.Combine(folder,"Bao-cao"));
        });
        second.SelectionChanged+=(_,_)=>{diff.Text="";Enable();};
        reports.SelectionChanged+=(_,_)=>{diff.Text="";Enable();};
        testMic.SelectionChanged+=(_,_)=>ClearCheck();
        devices.SelectionChanged+=(_,_)=>ClearCheck();
    }
    private void ClearCheck()
    {
        prompt.Text=Demo?"Mẫu hai đỉnh → đúng cổng. Trùng âm → khó phân biệt.":"Chỉ nói vào mic được chọn khi có nhắc.";
        elapsed.Value=0;
    }
    private void UpdateMics()
    {
        int i=testMic.SelectedIndex;
        testMic.ItemsSource=lines.Select(l=>$"Mic {l.Route.Mic:00} • USB {l.Route.Usb:00}").ToArray();
        testMic.SelectedIndex=Math.Clamp(i,0,lines.Count-1);
        ClearCheck();
    }
    private async Task CheckPort()
    {
        if(!check.IsEnabled || active!=null || group!=null)return;
        int index=testMic.SelectedIndex;
        using var cancel=new CancellationTokenSource();
        var token=cancel.Token;
        checking=true;active=cancel;Busy?.Invoke(true);Enable();
        elapsed.Value=0;
        var routes=lines.Select(l=>l.Route).ToArray();
        var q=Channel.CreateBounded<(double[] data,long at)>(8);
        async Task Pump()
        {
            try
            {
                await capture.ListenArrayAsync((UsbDevice)devices.SelectedItem!,routes.Select(r=>r.Usb).ToArray(),frames=>{
                    if(!q.Writer.TryWrite((frames.Select(f=>f.Rms).ToArray(),Environment.TickCount64)))
                        throw new IOException("Dữ liệu trễ, hãy thử lại.");
                },token).ConfigureAwait(false);
            }
            finally{q.Writer.TryComplete();cancel.Cancel();}
        }
        Task reader=Task.CompletedTask;
        try
        {
            MicRoute.Validate(routes);
            var engine=new MicCheck(routes.Length,index);
            if(!Demo)reader=Pump();
            try
            {
                while(engine.Count<MicCheck.Total)
                {
                    bool quiet=engine.Count<MicCheck.QuietBlocks;
                    prompt.Text=quiet?"Giữ im lặng • đang đo nền…":$"Nói đều vào Mic {routes[index].Mic:00} • còn {(80-engine.Count+19)/20} giây";
                    if(Demo)
                    {
                        await Task.Delay(50,token);
                        engine.Add(routes.Select((_,i)=>quiet?-72d:i==index?-24:mode.SelectedIndex==1?-26:-45).ToArray());
                    }
                    else
                    {
                        var item=await q.Reader.ReadAsync(token);
                        if(Environment.TickCount64-item.at>250)throw new IOException("Dữ liệu trễ. Thử lại.");
                        engine.Add(item.data);
                    }
                    elapsed.Value=engine.Count;
                }
                token.ThrowIfCancellationRequested();
                var r=engine.Finish();
                prompt.Text=$"{(Demo?"Mẫu • ":"")}{r.Result} • USB {routes[r.Strongest].Usb:00} cao nhất {r.Level:F1} dBFS • vượt nền {r.Rise:F1} dB • chênh {r.Margin:F1} dB";
            }
            finally
            {
                cancel.Cancel();
                try{await reader;}catch(OperationCanceledException) when(token.IsCancellationRequested){}
            }
        }
        catch(Exception e){prompt.Text=e is OperationCanceledException?"Đã dừng thử, chưa kết luận.":e.Message;}
        finally{checking=false;active=null;Enable();Busy?.Invoke(false);}
    }
}
