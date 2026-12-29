using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;
using System.Diagnostics;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly ComboBox songs=new(){Width=355},showGenre=Box(Enum.GetNames<Genre>(),0,115),
        showSpace=Box(["Tự nhiên","Khô","Rộng"],0,115),speechMic=new(){Width=230};
    readonly TextBox titleSong=new(){Width=180,MaxLength=80,Watermark="Tên bài"},
        beats=new(){Width=60,Text="0"},duration=new(){Width=74,Text="0"},
        prompt=new(){Width=360,MaxLength=200,Watermark="Ví dụ: Vì sao giọng hát không rõ?"};
    readonly CheckBox followSongs=new(){Content="Tự chuyển theo thời lượng khi chạy AI Live"};
    readonly TextBlock nowPlaying=Text("Chưa chọn bài • dùng cấu hình AI Live hiện tại"),reply=Text(""),voiceStatus=Text("");
    readonly Button micButton=Button("Nói • 5 giây"),scanSpeech=Button("Quét mic"),fetch=Button("Tải Whisper • 148 MB"),
        confirmCommand=Button("Xác nhận"),previousSong=Button("Bài trước"),nextSong=Button("Bài sau"),useSong=Button("Dùng bài này");
    readonly StackPanel songEditor=new(){Spacing=5};
    readonly Expander showPanel=new(){Header="Chương trình   /   Danh sách bài hát   •   Ra lệnh và hỏi trợ lý tiếng Việt"};
    readonly Stopwatch songTime=new();
    string SpeechFile=>Path.Combine(folder,"Speech","ggml-base.bin");
    string SongFile=>Path.Combine(folder,"Shows",Demo?"demo.json":"xr18.json");
    ShowSong[] queue=[];
    int playing=-1,queued=-1;
    bool showRunning;
    readonly ComboBox roundLimit=Box(["Không giới hạn lượt","4 lượt","10 lượt","20 lượt"],0,195);
    readonly CheckBox holdMix=new(){Content="Tạm giữ phối âm • vẫn dò hú"};
    readonly ShowBudget showBudget=new();
    CancellationTokenSource? listening;
    (ShowCommand Command,long Deadline)? proposed;
    ShowSong? Scene=>showRunning && playing>=0?queue[playing]:null;
    void BuildShow()
    {
        var add=Button("Thêm");var replace=Button("Sửa");var remove=Button("Xóa");
        var up=Button("Lên");var down=Button("Xuống");var clear=Button("Dùng mặc định");
        var submit=Button("Gửi");var cancel=Button("Hủy lệnh");
        reply.Foreground=Brushes.Turquoise;nowPlaying.Foreground=Brushes.LightSkyBlue;
        songEditor.Children.Add(Row(songs,up,down,remove,clear));
        songEditor.Children.Add(Row(titleSong,showGenre,showSpace,Text("BPM"),beats,Text("Giây"),duration,add,replace));
        songEditor.Children.Add(Text("0 BPM = tự đo • 0 giây = chuyển tay. Cảnh đổi thể loại, nhịp và không gian giọng hát. Giữ nguyên đường tín hiệu, mute và khóa."));
        songEditor.Children.Add(Row(followSongs,Text("Mỗi phiên"),roundLimit));
        var content=new StackPanel{Spacing=6,Children={songEditor,Row(previousSong,useSong,nextSong,holdMix),
            Text("Chọn mic riêng cho lệnh thoại. Whisper nhận tiếng Việt trên máy. Không lưu âm thanh."),
            Row(scanSpeech,speechMic,micButton,fetch),voiceStatus,Row(prompt,submit,confirmCommand,cancel),reply,
            Text("Thử “chọn kênh hai”, “khóa âm lượng kênh hai”, “bài tiếp theo”, “tại sao bị hú?”. Dừng ngay bằng Esc, không cần chờ nhận giọng.")}};
        showPanel.Content=content;
        showPanel.PropertyChanged+=(_,e)=>{if(e.Property==Expander.IsExpandedProperty && !showPanel.IsExpanded)CancelSpeech();};

        songs.SelectionChanged+=(_,_)=>{
            if(songs.SelectedItem is not ShowSong s)return;
            titleSong.Text=s.Name;beats.Text=s.Bpm.ToString();duration.Text=s.Seconds.ToString();
            showGenre.SelectedIndex=(int)s.Genre;showSpace.SelectedIndex=(int)s.Space;
        };
        foreach(var b in new[]{add,replace,remove,up,down})b.Click+=(_,_)=>{
            if(!songEditor.IsEnabled)return;
            try
            {
                var list=queue.ToList();
                int i=songs.SelectedIndex;
                if(i<0 && b!=add)return;
                if(b==add || b==replace)
                {
                    if(!int.TryParse(beats.Text,out int bpm)||!int.TryParse(duration.Text,out int seconds))
                        throw new IOException("BPM và giây phải là số nguyên.");
                    var song=new ShowSong(titleSong.Text?.Trim()??"",(Genre)showGenre.SelectedIndex,bpm,(VoiceSpace)showSpace.SelectedIndex,seconds);
                    if(b==add){i=list.Count;list.Add(song);}else list[i]=song;
                }
                else if(b==remove)list.RemoveAt(i);
                else
                {
                    int j=i+(b==up?-1:1);
                    if(j<0||j>=list.Count)return;
                    (list[j],list[i])=(list[i],list[j]);i=j;
                }
                ShowPlan.Save(SongFile,list.ToArray());
                LoadSongs(i);reply.Text="Đã lưu trên máy. Chọn Dùng bài này trước khi chạy.";
            }
            catch(Exception ex){reply.Text=ex.Message;}
        };
        clear.Click+=(_,_)=>{playing=queued=-1;followSongs.IsChecked=false;DescribeSong();};
        nextSong.Click+=(_,_)=>RequestSong(playing+1);
        previousSong.Click+=(_,_)=>RequestSong(playing-1);
        useSong.Click+=(_,_)=>RequestSong(songs.SelectedIndex);
        mode.SelectionChanged+=(_,_)=>{CancelSpeech();LoadSongs();};
        direction.SelectionChanged+=(_,_)=>CancelSpeech();
        submit.Click+=(_,_)=>Dispatch(prompt.Text??"");
        prompt.KeyDown+=(_,e)=>{if(e.Key==Avalonia.Input.Key.Enter){e.Handled=true;Dispatch(prompt.Text??"");}};
        prompt.TextChanging+=(_,_)=>ForgetCommand();
        confirmCommand.Click+=(_,_)=>{
            var p=proposed;ForgetCommand();
            if(p is {} value && Environment.TickCount64<value.Deadline)ExecuteCommand(value.Command);
            else reply.Text="Lệnh đã hết hạn. Hãy nhập lại.";
        };
        cancel.Click+=(_,_)=>{CancelSpeech();reply.Text="Đã hủy lệnh.";};
        scanSpeech.Click+=(_,_)=>{
            try
            {
                var inputs=LocalVietnamese.Inputs();speechMic.ItemsSource=inputs;
                speechMic.SelectedIndex=inputs.Length==1?0:-1;
                voiceStatus.Text=inputs.Length>0?"Chọn mic, bấm Nói rồi nói một lệnh.":"Không thấy mic riêng. Có thể gõ lệnh.";
            }
            catch(Exception ex){voiceStatus.Text=ex.Message;}
        };
        fetch.Click+=async (_,_)=>await Speech(true);
        micButton.Click+=async (_,_)=>await Speech(false);
        LoadSongs();
    }
    void LoadSongs(int selectedIndex=0)
    {
        playing=queued=-1;followSongs.IsChecked=false;ForgetCommand();
        try{queue=ShowPlan.Load(SongFile);songEditor.IsEnabled=true;}
        catch(Exception ex){queue=[];reply.Text=ex.Message;}
        songs.ItemsSource=queue;songs.SelectedIndex=Math.Min(queue.Length-1,selectedIndex);
        DescribeSong();
    }
    void DescribeSong()
    {
        nowPlaying.Text=playing<0?"Chưa chọn bài • dùng cấu hình AI Live hiện tại":
            $"{(showRunning?"Đang chạy":"Đã chọn")}   {playing+1}/{queue.Length}   {queue[playing]} • {showSpace.Items[(int)queue[playing].Space]}";
        if(queued>=0)nowPlaying.Text+="   →   Lượt sau: "+queue[queued].Name;
        ShowButtons();
    }
    void ShowButtons()
    {
        showPanel.IsVisible=nowPlaying.IsVisible=OneTouch;
        bool idle=active==null && desk?.Pending!=true && player==null;
        songEditor.IsEnabled=idle;
        holdMix.IsEnabled=active!=null && liveLocks && !observing;

        bool canChange=idle || showRunning && active?.IsCancellationRequested==false;
        previousSong.IsEnabled=canChange && playing>0 && queued<0;
        nextSong.IsEnabled=canChange && playing+1<queue.Length && queued<0;
        useSong.IsEnabled=idle && queue.Length>0;
        fetch.IsVisible=!File.Exists(SpeechFile);
    }
    void RequestSong(int index)
    {
        if(index<0||index>=queue.Length||queued>=0||(!songEditor.IsEnabled && !showRunning))
        {reply.Text="Không thể chuyển bài lúc này.";return;}
        if(showRunning)queued=index;
        else {playing=index;songs.SelectedIndex=index;}
        ForgetCommand();DescribeSong();reply.Text=nowPlaying.Text;
    }
    void StartShow()
    {
        showBudget.Reset(roundLimit.SelectedIndex switch{1=>4,2=>10,3=>20,_=>0});
        showRunning=playing>=0;queued=-1;songTime.Restart();ForgetCommand();DescribeSong();
    }
    void SceneBoundary()
    {
        if(!showRunning)return;
        int target=queued>=0?queued:ShowPlan.Advance(queue,playing,songTime.Elapsed.TotalSeconds,followSongs.IsChecked==true);
        if(target==playing)return;
        desk?.PauseLive();
        playing=target;queued=-1;songTime.Restart();songs.SelectedIndex=playing;ForgetCommand();DescribeSong();
    }
    void EndShow()
    {
        CancelSpeech();holdMix.IsChecked=false;
        showRunning=false;queued=-1;songTime.Reset();ForgetCommand();DescribeSong();
    }
    void ForgetCommand(){proposed=null;confirmCommand.IsEnabled=false;}
    void CancelSpeech(){listening?.Cancel();ForgetCommand();}
    async Task Speech(bool download)
    {
        if(listening!=null){CancelSpeech();return;}
        using var stopVoice=new CancellationTokenSource();
        listening=stopVoice;
        var token=stopVoice.Token;
        ForgetCommand();scanSpeech.IsEnabled=speechMic.IsEnabled=fetch.IsEnabled=false;
        micButton.Content="Hủy nghe";
        try
        {
            if(download)
            {
                voiceStatus.Text="Đang tải và kiểm tra Whisper…";
                await LocalVietnamese.Download(SpeechFile,token);
                voiceStatus.Text="Whisper đã sẵn sàng.";return;
            }
            if(!File.Exists(SpeechFile))throw new IOException("Tải Whisper trước khi nói.");
            if(speechMic.SelectedItem is not string name)throw new IOException("Quét và chọn mic ra lệnh trước.");
            voiceStatus.Text="Đang nghe…";
            var audio=await Task.Run(()=>LocalVietnamese.Capture(name,token),token);
            voiceStatus.Text="Đang nhận tiếng Việt…";
            string transcript=await Task.Run(()=>LocalVietnamese.Recognize(SpeechFile,audio,token),token);
            token.ThrowIfCancellationRequested();
            voiceStatus.Text="Đã nghe: "+transcript;
            if(transcript.Length is >0 and <=200){prompt.Text=transcript;Dispatch(transcript);}
        }
        catch(OperationCanceledException){voiceStatus.Text="Đã hủy.";}
        catch(Exception ex){voiceStatus.Text=ex.Message;}
        finally
        {
            listening=null;micButton.Content="Nói • 5 giây";
            scanSpeech.IsEnabled=speechMic.IsEnabled=fetch.IsEnabled=true;ShowButtons();
        }
    }
    void Dispatch(string text)
    {
        ForgetCommand();
        var c=ShowCommand.Parse(text);
        if(!c.Confirm){ExecuteCommand(c);return;}
        if(c.Kind is ShowIntent.Raise or ShowIntent.Lower && !Demo)
        {reply.Text="Lệnh chỉnh fader chỉ dùng cho mô phỏng. XR18 không thay đổi.";return;}
        string action=c.Kind switch{
            ShowIntent.Next=>"Sang bài sau",ShowIntent.Previous=>"Quay lại bài trước",
            ShowIntent.Lock=>$"Khóa {c.Key} trên CH {c.Channel:00}",
            _=>$"Mô phỏng • {(c.Kind==ShowIntent.Raise?"tăng":"giảm")} fader CH {c.Channel:00} 0,5 dB"};
        if(c.Kind==ShowIntent.Lock)action=c.Key switch{
            LiveControl.Fx=>$"Khóa FX Send trên CH {c.Channel:00}",LiveControl.Eq=>$"Khóa EQ trên CH {c.Channel:00}",_=>action};
        proposed=(c,Environment.TickCount64+15000);
        confirmCommand.IsEnabled=true;reply.Text=action+" • Xác nhận trong 15 giây.";
    }
    void ExecuteCommand(ShowCommand c)
    {
        switch(c.Kind)
        {
            case ShowIntent.Stop:Stop();reply.Text="Đã yêu cầu dừng AI. Không tắt loa.";return;
            case ShowIntent.Next:RequestSong(playing+1);return;
            case ShowIntent.Previous:RequestSong(playing-1);return;
            case ShowIntent.Select:Choose(c.Channel);reply.Text=$"Đã chọn CH {selected:00}.";return;
            case ShowIntent.Lock:
                if(observing){reply.Text="Shadow chỉ quan sát.";return;}
                if(!chosenLocks.Contains((c.Channel,c.Key)))Toggle(c.Channel,c.Key);
                reply.Text=chosenLocks.Contains((c.Channel,c.Key))?$"Đã khóa {c.Key} trên CH {c.Channel:00}.":lockTitle.Text;return;
            case ShowIntent.Raise:case ShowIntent.Lower:
                if(!Manual || observing || MonitorIndex>=0 || desk?.ConsoleFader(c.Channel) is not float raw || raw==0)
                {reply.Text="Chỉ chỉnh được fader Main mô phỏng đang mở. Không ghi XR18.";return;}
                var db=BandLevels.Db(raw)+(c.Kind==ShowIntent.Raise?.5:-.5);
                if(db is < -45 or >0 || !desk.TakeFader(c.Channel,BandLevels.Raw(db))){reply.Text="Đã giữ mức vì giới hạn hoặc kênh bận.";return;}
                chosenLocks.Add((c.Channel,LiveControl.Fader));Choose(c.Channel);
                reply.Text=$"Mô phỏng • CH {c.Channel:00} ở {db:0.#} dB • AI nhường fader.";return;
        }
        if(observing){reply.Text=learningInfo.Text;return;}
        var row=lastFrame?.Rows.FirstOrDefault(r=>r.Source.Channel==selected);
        if(c.Kind==ShowIntent.Explain && liveAdvice.IsChecked==true && LearnedAdvice() is {Length:>0} advice)
        {reply.Text=advice+"Gợi ý dựa trên mức đầu vào, vai trò và các phiên tương tự đã duyệt.";return;}
        reply.Text=(Demo?"Mô phỏng • ":"")+$"CH {selected:00} • số đo gần nhất • "+
            ShowCoach.Answer(c.Kind,row?.Source,row?.Points??0,desk?.Snapshot(selected)?.Explanation,alarm.Text??"",fxHint.Text??"");
    }
}
