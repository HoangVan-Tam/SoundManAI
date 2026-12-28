using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;
internal sealed partial class RoomPanel
{
    bool Vocal=>direction.SelectedIndex==12;
    readonly ComboBox singerChannel=Box(Enumerable.Range(1,16).Select(i=>$"CH {i:00}").ToArray(),0,105),
        space=Box(["Tự nhiên","Ít vang","Rộng hơn"],0,148),
        voiceRun=Box(["Dừng sau đo lại","Tiếp tục Live"],0,179);
    readonly TextBox artist=new(){Width=160,MaxLength=60};
    readonly Button remember=Button("Lưu giọng"),recall=Button("Nạp giọng");
    readonly StackPanel voiceBar=Row();
    readonly TextBlock voiceInfo=Text("");
    readonly Dictionary<int,VoiceSample> takes=[];
    readonly string[] names=Enumerable.Range(1,16).Select(i=>$"Ca sĩ {i:00}").ToArray();
    readonly VoiceSpace[] spaces=new VoiceSpace[16];
    bool switching;
    readonly Button matchSinger=Button("Tìm giọng đã lưu");
    void SetupVoice()
    {
        foreach(var c in new Control[]{Text("Ca sĩ"),singerChannel,artist,Text("Vang"),space,remember,recall,voiceRun})
            voiceBar.Children.Add(c);
        voiceInfo.Foreground=Brushes.Turquoise;
        checkPanel.Children.Add(voiceBar);checkPanel.Children.Add(voiceInfo);
        checkPanel.Children.Add(matchSinger);
        matchSinger.Click+=(_,_)=>{
            int n=singerChannel.SelectedIndex+1;
            if(!takes.TryGetValue(n,out var sample))return;
            try
            {
                var match=SingerProfile.Match(folder,Demo,sample);
                if(match==null){voiceInfo.Text="Chưa có mẫu gần hoặc nhiều giọng tương tự. Chọn hồ sơ thủ công.";return;}
                artist.Text=match.Name;
                voiceInfo.Text=$"Gợi ý {match.Name} • {match.Role.Name()} • {match.Space}. Xác nhận bằng Nạp giọng hoặc sửa tên.";
            }
            catch(Exception ex){status.Text=ex.Message;}
        };
        artist.Text=names[0];
        singerChannel.SelectionChanged+=(_,_)=>{
            if(singerChannel.SelectedIndex<0)return;
            switching=true;
            artist.Text=names[singerChannel.SelectedIndex];space.SelectedIndex=(int)spaces[singerChannel.SelectedIndex];
            switching=false;if(!FxMode)VoiceSummary();Enable();
        };
        artist.TextChanged+=(_,_)=>{
            if(!switching && singerChannel.SelectedIndex>=0)names[singerChannel.SelectedIndex]=artist.Text?.Trim()??"";
        };
        space.SelectionChanged+=(_,_)=>{
            if(switching || singerChannel.SelectedIndex<0)return;
            spaces[singerChannel.SelectedIndex]=(VoiceSpace)space.SelectedIndex;
            preview=null;consent.IsChecked=false;Enable();
        };
        voiceRun.SelectionChanged+=(_,_)=>{consent.IsChecked=false;Enable();};
        remember.Click+=(_,_)=>SingerAction(true);
        recall.Click+=(_,_)=>SingerAction(false);
    }
    void SingerAction(bool save)
    {
        try
        {
            int n=singerChannel.SelectedIndex+1;
            string name=artist.Text?.Trim()??"";
            if(FxMode){FxProfile(save,n,name);return;}
            if(save)
            {
                new SingerProfile(name,solos[n].Role,spaces[n-1],takes[n]).Save(folder,Demo);
                status.Text=$"Đã lưu {name} • đặc tính giọng và mức vang, không lưu âm thanh.";
            }
            else
            {
                var p=SingerProfile.Load(folder,Demo,name);
                inputs[n-1].kind.SelectedIndex=(int)p.Role;space.SelectedIndex=(int)p.Space;
                Reset();voiceInfo.Text=$"Mẫu cũ • {p.Name} • {p.Reference.Describe}";
                status.Text="Đã nạp vai trò và kiểu vang. Kiểm tra mic, quét và hát lại.";
            }
        }
        catch(Exception e){status.Text=e.Message;}
    }
    void VoiceSummary()
    {
        int n=singerChannel.SelectedIndex+1;
        voiceInfo.Text=takes.TryGetValue(n,out var v)?$"CH {n:00}   •   {v.Describe}   •   thân giọng {v.Body:F1} dB   •   rõ lời {v.Presence:F1} dB":
            "Chọn kênh ca sĩ để đặt tên và kiểu vang • hát riêng một câu có nguyên âm dài và phụ âm S, SH, P.";
    }
    void VoiceButtons(bool idle,bool pending)
    {
        matchSinger.IsVisible=Vocal;
        matchSinger.IsEnabled=idle && !pending && takes.ContainsKey(singerChannel.SelectedIndex+1);
        voiceBar.IsVisible=voiceInfo.IsVisible=Vocal;
        if(!Vocal)return;
        limits.Text="EQ giọng −1 hoặc +0,5 dB • giảm FX tối đa 3 dB • hạ nguồn lấn tối đa 1,5 dB • Esc không tắt loa.";
        hint.Text=voiceRun.SelectedIndex==1?"Sau báo cáo vẫn chạy Live • Esc để dừng.":"Đo giọng và phòng • ưu tiên giọng chính • tự dừng sau báo cáo.";
        recall.IsEnabled=space.IsEnabled=voiceRun.IsEnabled=idle && !pending;
        singerChannel.IsEnabled=artist.IsEnabled=idle;
        remember.IsEnabled=idle && takes.ContainsKey(singerChannel.SelectedIndex+1);
        consent.Content=voiceRun.SelectedIndex==1?
            "Duyệt EQ giọng, nén, giảm vang, hạ nguồn lấn giọng, chống hú và TIẾP TỤC LIVE sau báo cáo. Đã kiểm tra đường loa.":
            "Duyệt EQ giọng, nén, giảm vang, hạ nguồn lấn giọng và chống hú. Đã kiểm tra FX POST, SELF, COMP và Bus không phải Sub.";
    }
    async Task AnalyzeSinger(int n,Instrument role,float[]? data,CancellationToken ct)
    {
        if(!Vocal || role is not (Instrument.Lead or Instrument.Backing))return;
        var sample=data==null?new VoiceSample(186,11,-6,2,1,9):await Task.Run(()=>{
            var mono=new float[RoomFusion.Frames];
            for(int i=0;i<mono.Length;i++)mono[i]=data[i*18+n-1];
            return VoiceAnalyzer.Measure(mono,ct);
        },ct);
        ct.ThrowIfCancellationRequested();
        if(sample.Pitch==0)throw new IOException($"CH {n:00} • chưa đủ giọng có cao độ. Hát rõ một câu rồi thử lại.");
        takes[n]=sample;
        singerChannel.SelectedIndex=n-1;VoiceSummary();
    }
    string VoiceReport(RoomFrame frame)
    {
        return string.Join("\n",frame.Rows.Where(x=>x.Voice!=null).Select(x=>{
            var s=x.Source;var v=s.Voice!;
            string eq=v.Allows(s.Excess)?$"xét {(s.Excess>0?"cắt":"bù")} {s.Tone.Hz} Hz":"giữ EQ";
            return $"{names[s.Channel-1]} • CH {s.Channel:00} • {x.Voice!.Describe} • {eq} • mốc gửi vang {v.Wet(s.Kind):F0} dB";
        }));
    }
}
