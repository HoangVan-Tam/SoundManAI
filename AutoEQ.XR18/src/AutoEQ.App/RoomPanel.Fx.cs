using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;
namespace AutoEQ.App;
internal sealed partial class RoomPanel
{
    bool AutoFour=>direction.SelectedIndex==18 || OneTouch;
    bool Integrated=>direction.SelectedIndex==17 || AutoFour;
    readonly StackPanel autoPanel=new(){Spacing=5};
    readonly CheckBox muteFour=new(){Content="Đã tắt loa ngoài, dừng Live và các bộ điều khiển khác. Duyệt thay 4 FX hoặc khôi phục bản sao."};
    readonly Button setupFour=Button("2B  Tự thiết lập 4 FX"),restoreFour=Button("Khôi phục 4 FX gốc");
    readonly TextBlock setupInfo=Text("");
    bool CombineFx=>direction.SelectedIndex==16 || Integrated;
    bool RackMode=>direction.SelectedIndex==15 || CombineFx;
    readonly StackPanel clockPanel=new(){Spacing=4};
    readonly ComboBox rackSlot=Box(["FX 1 Decay","FX 2 Decay","FX 3 Time","FX 4 Time"],0,148),rackParam=Param();
    readonly TextBox rackMs=new(){Width=95,Watermark="ms"};
    readonly Button learnRackTime=Button("Đọc thời gian"),resetRackTime=Button("Xóa mốc thời gian");
    readonly TextBlock clockInfo=Text("");
    readonly StackPanel rackPanel=new(){Spacing=5};
    readonly ComboBox repeatSlot=Box(["FX 3","FX 4"],0,100),repeatParam=Param();
    readonly TextBox percent=new(){Width=85,Watermark="0–20%"};
    readonly Button learnRepeat=Button("Đọc Feedback"),clearRepeat=Button("Xóa mốc lặp");
    readonly TextBlock repeatInfo=Text("");
    bool DirectFx=>direction.SelectedIndex==14;
    bool FxMode=>direction.SelectedIndex==13 || DirectFx || RackMode;
    readonly ComboBox delaySlot=Box(["FX 1","FX 2","FX 3","FX 4"],1,105);
    static ComboBox Param()=>Box(Enumerable.Range(1,16).Select(n=>$"P{n:00}").ToArray(),1,92);
    readonly ComboBox timeParam=Param(),decayParam=Param();
    readonly TextBox timeValue=new(){Width=85,Watermark="ms"},decayValue=new(){Width=85,Watermark="ms"};
    readonly Button learnDecay=Button("Đọc Decay"),learnTime=Button("Đọc Time"),clearMarks=Button("Xóa mốc");
    readonly StackPanel sharedPanel=new(){Spacing=5};
    readonly TextBlock marksInfo=Text("");
    readonly ComboBox genre=Box(Enum.GetNames<Genre>(),0,142);
    readonly StackPanel fxBar=Row();
    readonly TextBlock fxHint=Text("");
    readonly List<string> fxTimeline=[];
    Genre Style=>Scene?.Genre??(Genre)genre.SelectedIndex;
    void SetupFx()
    {
        fxHint.Foreground=Brushes.LightSkyBlue;
        foreach(var c in new Control[]{Text("Thể loại"),genre,feeling,fxHint})fxBar.Children.Add(c);
        checkPanel.Children.Add(fxBar);
        checkPanel.Children.Add(sharedPanel);
        checkPanel.Children.Add(rackPanel);
        checkPanel.Children.Add(autoPanel);

        autoPanel.Children.Add(Text("Sau bước 2 • FX 1 Hall, 2 Room, 3 Stereo Delay, 4 Triple Delay. Ghi POST cho mic, ngắt gửi trước Live. Trần gửi vang −21 dB, Delay −27 dB. FX dùng chung ảnh hưởng các kênh khác."));
        autoPanel.Children.Add(Text("Tạm tắt FX Return khi đo. Fader Return và FX Send chính đang ở −∞ sẽ được đặt về −18 và −10 dB. Giữ nguyên các nút mute."));
        autoPanel.Children.Add(muteFour);
        autoPanel.Children.Add(Row(setupFour,restoreFour,setupInfo));
        muteFour.IsCheckedChanged+=(_,_)=>Enable();
        foreach(var b in new[]{setupFour,restoreFour})b.Click+=async (_,_)=>await Run(b);
        rackPanel.Children.Add(Text("Nạp sẵn FX 1 Hall • FX 2 Room • FX 3 Stereo Delay • FX 4 Triple Delay. Dùng POST, từng Send −40 đến −15 dB. Tắt X-FEED và các đường hồi lặp khác."));
        rackPanel.Children.Add(Text("Sau bước 2, tắt tiếng loa. Trên X AIR Edit chỉ đổi Feedback của từng Delay. Chọn đúng P, đọc mốc 0% rồi các mốc cách nhau ≤ 5 điểm, tối đa 20%."));
        rackPanel.Children.Add(Row(repeatSlot,repeatParam,percent,learnRepeat,clearRepeat,repeatInfo));
        rackPanel.Children.Add(clockPanel);
        clockPanel.Children.Add(Text("Đọc ít nhất 2 mốc mỗi FX. Decay 700–2500 ms cách ≤ 300 ms. Time 80–800 ms cách ≤ 100 ms. Dùng P khác Feedback. Trả từng nút về mốc đã đọc trước bước 3."));
        clockPanel.Children.Add(Row(rackSlot,rackParam,rackMs,learnRackTime,resetRackTime));
        clockPanel.Children.Add(clockInfo);
        learnRackTime.Click+=async (_,_)=>await Run(learnRackTime);
        resetRackTime.Click+=(_,_)=>{desk?.ClearMarks();preview=null;consent.IsChecked=false;Enable();};
        learnRepeat.Click+=async (_,_)=>await Run(learnRepeat);
        clearRepeat.Click+=(_,_)=>{desk?.ClearRepeats();preview=null;consent.IsChecked=false;Enable();};
        sharedPanel.Children.Add(Text("FX phía trên là Reverb. Chọn Delay riêng. Sau bước 2, tắt tiếng loa để lấy mốc trước bước 3. Trong X AIR Edit chỉ đổi đúng nút P, nhập ms rồi đọc từng mốc."));
        sharedPanel.Children.Add(Row(Text("Decay"),decayParam,decayValue,learnDecay,Text("Delay"),delaySlot,timeParam,timeValue,learnTime,clearMarks));
        sharedPanel.Children.Add(marksInfo);
        void Clear()
        {
            desk?.ClearMarks();preview=null;consent.IsChecked=false;Enable();
        }
        clearMarks.Click+=(_,_)=>Clear();
        foreach(var box in new[]{delaySlot,timeParam,decayParam})box.SelectionChanged+=(_,_)=>Clear();
        foreach(var b in new[]{learnDecay,learnTime})b.Click+=async (_,_)=>await Run(b);
        feeling.SelectionChanged+=(_,_)=>{if(CombineFx){preview=null;consent.IsChecked=false;Enable();}};
        genre.SelectionChanged+=(_,_)=>{if(FxMode){preview=null;consent.IsChecked=false;voiceInfo.Text="Đã đổi thể loại • đo cả ban lại.";Enable();}};
    }
    void FxButtons(bool idle,bool pending)
    {
        fxBar.IsVisible=FxMode;
        slot.IsVisible=!RackMode;
        rackPanel.IsVisible=RackMode && !AutoFour;
        autoPanel.IsVisible=AutoFour;
        if(AutoFour)
        {
            bool available=idle && !pending && desk!=null && muteFour.IsChecked==true;
            setupFour.IsEnabled=available && !desk!.HasSetup && detected.Length>0 && solos.Count==detected.Length;
            restoreFour.IsEnabled=available && desk!.HasSetup;
            if(idle && desk?.HasSetup==true && setupInfo.Text=="")setupInfo.Text="Có bản sao • kiểm tra ở bước 3 hoặc khôi phục.";
        }
        clockPanel.IsVisible=CombineFx;
        if(CombineFx)
        {
            foreach(var c in new Control[]{rackSlot,rackParam,rackMs,learnRackTime,resetRackTime})
                c.IsEnabled=!Demo && detected.Length>0 && detected.Length==solos.Count;
            clockInfo.Text=Demo?"Mô phỏng • tự nạp mốc thời gian":desk?.MarkSummary??"";
        }
        if(RackMode)
        {
            foreach(var c in new Control[]{repeatSlot,repeatParam,percent,learnRepeat,clearRepeat})
                c.IsEnabled=!Demo && detected.Length>0 && detected.Length==solos.Count;
            repeatInfo.Text=Demo?"Mô phỏng 0–20%":desk?.RepeatSummary??"";
        }
        sharedPanel.IsVisible=DirectFx;
        if(DirectFx)
        {
            foreach(var c in new Control[]{learnDecay,learnTime,clearMarks,timeParam,decayParam,timeValue,decayValue})c.IsEnabled=!Demo && detected.Length>0 && solos.Count==detected.Length;
            marksInfo.Text=Demo?"Mô phỏng tự tạo mốc khi đo cả ban.":(desk?.MarkSummary??"")+" • Mỗi bộ ≥ 2 mốc. Decay 700–2500 ms cách ≤ 300 ms, Delay 80–800 ms cách ≤ 100 ms. Đặt về mốc đã đọc.";
        }
        feeling.IsVisible=CombineFx;
        feeling.IsEnabled=genre.IsEnabled=idle && !pending;
        remember.Content=FxMode?"Lưu FX":"Lưu giọng";recall.Content=FxMode?"Nạp FX":"Nạp giọng";
        remember.IsVisible=recall.IsVisible=!RackMode;
        if(!FxMode)return;
        voiceBar.IsVisible=voiceInfo.IsVisible=true;
        singerChannel.IsEnabled=artist.IsEnabled=idle;
        recall.IsEnabled=voiceRun.IsEnabled=idle && !pending;
        space.IsEnabled=(!RackMode || CombineFx) && idle && !pending;
        remember.IsEnabled=idle && solos.TryGetValue(singerChannel.SelectedIndex+1,out var s) && IsMic(s.Role);
        fxHint.Text=CombineFx?"Chọn FX • Decay • Time • Feedback • Send":RackMode?"Chuyển Send theo mic • Feedback chung theo mốc":DirectFx?"Ghi Decay và Time theo mốc • ưu tiên hát chính":"Reverb và Delay là gợi ý chung • tự chỉnh lượng gửi POST từng mic.";
        hint.Text=voiceRun.SelectedIndex==1?"Tiếp tục Live sau báo cáo • Esc để dừng.":"Đo nhịp và đuôi phòng • tự dừng sau báo cáo.";
        limits.Text="Hai lượt xác nhận • tối đa −6 dB so với đầu phiên • không vượt mức gốc • sau hú chỉ giảm.";
        if(RackMode)limits.Text="Hai lượt xác nhận • chuyển đường gửi trong mức đầu phiên • sau hú chỉ giảm Send, giữ Feedback.";
        if(CombineFx)limits.Text="Ưu tiên Decay ngắn và Feedback thấp khi dùng chung. Delay lệch nhịp trên 8% sẽ ngắt gửi. Sau hú chỉ giảm Send.";
        if(Integrated)
        {
            fxHint.Text="EQ • Fader • Compressor • Noise Gate • chống hú • 4 FX";
            limits.Text="Chỉ chỉnh bộ xử lý phù hợp đang bật. Sau hú chỉ giảm. Dừng không hoàn tác. Xem từng kênh và khóa thông số trên bảng điều khiển.";
        }
        consent.Content=AutoFour?"Duyệt phối âm toàn diện, chống hú, tự tiếp tục và các mốc FX tự đo. Đã kiểm tra loa, Bus và SELF • "+voiceRun.SelectedItem:Integrated?"Duyệt EQ, fader, nén, Gate, chống hú, tự tiếp tục và 4 FX. Đã kiểm tra SELF, Bus, POST, Decay, Time, Feedback và các kênh dùng chung • "+voiceRun.SelectedItem:CombineFx?"Đã xác minh 4 FX, POST, P và các mốc. Duyệt ghi Decay, Time, Feedback chung, chuyển Send từng mic và chống hú • "+voiceRun.SelectedItem:RackMode?"Đã kiểm tra cả 4 loại FX, POST, P Feedback và mọi kênh dùng chung. Duyệt chuyển Send, Feedback và chống hú • "+voiceRun.SelectedItem:DirectFx?"Tôi đã xác minh P Decay, Time, FX POST, Bus và mọi kênh dùng chung. Duyệt ghi cả hai FX, Send và chống hú • "+voiceRun.SelectedItem:"Đã kiểm tra FX POST là vang, Bus không phải Sub. Duyệt FX Send, phục hồi khi hát và chống hú • "+voiceRun.SelectedItem;
    }
    static bool IsMic(Instrument role)=>role is Instrument.Lead or Instrument.Backing or Instrument.Speech;
    void FxProfile(bool save,int n,string name)
    {
        if(save)
        {
            new FxPreset(name,Style,solos[n].Role,spaces[n-1],slot.SelectedIndex).Save(folder,Demo);
            status.Text=$"Đã lưu FX • {name} • {Style} • {slot.SelectedItem}";return;
        }
        var p=FxPreset.Load(folder,Demo,name,Style);
        inputs[n-1].kind.SelectedIndex=(int)p.Role;space.SelectedIndex=(int)p.Space;slot.SelectedIndex=p.Slot;
        Reset();
        status.Text=$"Đã nạp {name} • {Style} • kiểm tra lại {slot.SelectedItem} dùng chung và quét nguồn.";
    }
    readonly ComboBox feeling=Box(["Theo nhịp","Nhẹ nhàng","Sôi động","Trung tính"],0,145);
    FxCue[] AnalyzeFx(RoomFrame f,FxAcoustics env,int cycle,bool auto,bool demo,VoiceSpace[] sceneSpaces)
    {
        var mood=feeling.SelectedIndex switch{
            1=>Feel.Gentle,2=>Feel.Energetic,3=>Feel.Neutral,
            _=>env.Bpm switch{>=125=>Feel.Energetic,>=60 and <=88=>Feel.Gentle,_=>Feel.Neutral}};
        var cues=new List<FxCue>();
        var lines=new List<string>();
        foreach(var row in f.Rows.Where(x=>IsMic(x.Source.Kind)))
        {
            int n=row.Source.Channel;
            var recipe=FxRecipe.Choose(Style,row.Source.Kind,sceneSpaces[n-1],env);
            var state=FxAnalysis.Classify(row);
            if(demo && row.Source.Kind==Instrument.Speech)state=VocalActivity.Speech;
            var cue=FxAnalysis.Expression(row,state,recipe.Target,env.Bpm) with{Mood=mood};
            cues.Add(cue);
            string label=FxAnalysis.Part(row,f.Rows);
            var advice=CombineFx?VocalFxPlan.Choose(Style,row.Source.Kind,state,env,sceneSpaces[n-1])?.Adapt(mood,env).Show??"Giữ • chưa rõ giọng, nhịp hoặc phòng":RackMode?FxSelection.Choose(Style,row.Source.Kind,state,env)?.Show??"Giữ • thiếu dữ liệu":recipe.Show;
            if(cue.Pause)label="Ngắt câu";
            if(cue.Pause && RackMode)advice="Tạm đóng Send sau hai lượt";
            else if(cue.SendCut>0 && RackMode)advice+=$" • Giảm gửi {cue.SendCut:F0} dB";
            lines.Add($"CH {n:00} {names[n-1]} • {row.Source.Kind.Name()} • {label} • {advice}");
        }
        string bpm=env.Bpm>0?$"{env.Bpm:F0} BPM":"chưa rõ nhịp";
        fxHint.Text=$"{Style}   •   {bpm}   •   {env.Room}   •   {(CombineFx?"Mục tiêu từng mic":RackMode?"Chọn FX theo mic":DirectFx?"Decay + Time theo mốc":"Reverb / Delay chỉ gợi ý")}";
        voiceInfo.Text=string.Join("\n",lines);
        if(auto && cycle<=(CombineFx?20:12))fxTimeline.Add($"Lượt {cycle} • {fxHint.Text}\n{voiceInfo.Text}");
        return cues.ToArray();
    }
}
