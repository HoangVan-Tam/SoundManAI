using AutoEQ.Audio;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly GainMonitor liveGain=new();
    readonly GainReading[] gainReadings=new GainReading[16];
    readonly TextBlock[] gainBadges=new TextBlock[16];
    readonly TextBlock studioInfo=Text("");
    readonly TextBlock maskingInfo=Text("");
    readonly TextBlock passageInfo=Text("");
    readonly TextBlock gainSummary=Text(""),gainDetail=Text("");
    readonly Button jumpHot=Small("Xem kênh",105),resetGain=Small("Đo lại Gain",110);
    int priorityChannel;

    void BuildGain()
    {
        gainSummary.MaxWidth=675;
        gainSummary.FontWeight=Avalonia.Media.FontWeight.SemiBold;
        gainDetail.MaxWidth=990;
        gainDetail.FontSize=13;
        jumpHot.Click+=(_,_)=>{if(priorityChannel!=0)Choose(priorityChannel);};
        resetGain.Click+=(_,_)=>{
            (player?.Gains??liveGain).Reset();
            RefreshGain();
        };
        board.Children.Add(Row(Text("GAIN"),gainSummary,jumpHot,resetGain));
        board.Children.Add(gainDetail);
        board.Children.Add(passageInfo);
        studioInfo.TextWrapping=Avalonia.Media.TextWrapping.Wrap;
        studioInfo.MaxWidth=980;
        studioInfo.Foreground=Brushes.Gold;
        board.Children.Add(studioInfo);
        maskingInfo.Foreground=Brushes.Gold;
        maskingInfo.TextWrapping=Avalonia.Media.TextWrapping.Wrap;
        maskingInfo.MaxWidth=980;
        board.Children.Add(maskingInfo);
    }

    static IBrush GainColor(GainState state)=>state switch{
        GainState.Invalid or GainState.Overload or GainState.FullScale=>Brushes.OrangeRed,
        GainState.Hot=>Brushes.Gold,GainState.Good=>Brushes.Turquoise,
        GainState.Low=>Brushes.LightSkyBlue,_=>Brushes.LightSlateGray};

    void RefreshGain()
    {
        string parts=lastFrame==null?"":string.Join(" / ",lastFrame.Rows.Where(r=>IsMic(r.Source.Kind))
            .Select(r=>$"CH {r.Source.Channel:00} {FxAnalysis.Part(r,lastFrame.Rows)}"));
        studioInfo.Text=player?.Studio??string.Join(" • ",new[]{liveGain.FeedbackHint,lastFrame?.PhaseHint,parts,
            lastFrame==null?"":string.Join(" / ",lastFrame.Rows.Where(r=>r.Fault!=AutoEQ.Domain.SignalFault.Clear)
                .Select(r=>$"CH {r.Source.Channel:00} {AutoEQ.Domain.SignalInspection.Describe(r.Fault)}"))}.Where(x=>!string.IsNullOrEmpty(x)));
        studioInfo.IsVisible=!string.IsNullOrWhiteSpace(studioInfo.Text);
        var risk=(player?.Gains??liveGain).Masking;
        maskingInfo.IsVisible=risk!=null;
        if(risk!=null)
        {
            string Name(int n)=>$"CH {n:00} ({Identity(n-1).Name})";
            maskingInfo.Text=$"Đầu vào {risk.LowHz}–{risk.HighHz} Hz • {Name(risk.Louder)} có thể che {Name(risk.Quieter)} • chênh {risk.DifferenceDb:F1} dB • Nghe Solo để kiểm tra.";
        }
        var section=desk?.Passage;
        passageInfo.IsVisible=player!=null || section!=null && section.Label!="Chờ tín hiệu";
        passageInfo.Text="Đoạn nhạc • "+(player?.Passage ??
            $"{section?.Label} • Bù ngưỡng giảm nhạc đệm {section?.TrimDb:F1} dB");
        double main=(player?.Gains??liveGain).Snapshot(gainReadings);
        int count=0;
        priorityChannel=0;
        for(int i=0;i<16;i++)
        {
            var reading=gainReadings[i];
            var badge=gainBadges[i];
            badge.Text=reading.State==GainState.Waiting?"—":reading.Label;
            badge.Foreground=GainColor(reading.State);
            if(!reading.Warning)continue;
            count++;
            if(priorityChannel==0 || reading.Peak>gainReadings[priorityChannel-1].Peak)priorityChannel=i+1;
        }
        jumpHot.IsVisible=count>0;
        string headline=count==0?"Chưa có cảnh báo đầu vào":$"{count} kênh cần kiểm tra";
        IBrush color=Brushes.LightGray;
        if(priorityChannel!=0)
        {
            var worst=gainReadings[priorityChannel-1];
            jumpHot.Content=$"Xem CH {priorityChannel:00}";
            headline+=$" • CH {priorityChannel:00} {worst.Label}";
            color=GainColor(worst.State);
        }
        if(main> -12)
        {
            headline+=$" • Main LR {main:F1} dBFS • giảm mức trộn";
            if(main>=-3)color=Brushes.OrangeRed;
            else if(color==Brushes.LightGray)color=Brushes.Gold;
        }
        gainSummary.Text=headline;
        gainSummary.Foreground=color;
        var r=gainReadings[selected-1];
        string mode=player!=null?"WAV • tham khảo cho lần thu sau":Demo?"Mô phỏng":"USB • trước xử lý";
        string measurement=r.Peak<=-120?"":$"Đỉnh giữ {r.Peak:F1} • RMS {r.Rms:F1} dBFS   /   ";
        gainDetail.Text=$"CH {selected:00}   /   {mode}   /   {measurement}{r.Advice}";
        gainDetail.Foreground=r.Warning?GainColor(r.State):Brushes.LightGray;
    }
}
