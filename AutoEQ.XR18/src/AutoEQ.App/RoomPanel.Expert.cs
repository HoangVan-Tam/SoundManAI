using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly Button shadow=Button("Shadow • Chỉ quan sát"),approveTake=Button("Duyệt và học"),discardTake=Button("Bỏ phiên");
    readonly CheckBox recordTake=new(){Content="Được phép ghi thao tác và dùng bản thu"};
    readonly ComboBox expertStyle=Box(["Cân bằng","Giọng nổi","Ballad","Rock","Acoustic","Tùy chỉnh"],0,146);
    readonly ComboBox expertRole=Box(Enum.GetValues<Instrument>().Select(k=>k==Instrument.Unknown?"Tự nhận":k.Name()).ToArray(),0,146);
    readonly TextBlock learningInfo=Text(""),comparison=Text(""),learningState=Text("");
    readonly StackPanel options=new(){Spacing=5};
    readonly Expander learningPanel=new(){Header="Học từ chuyên gia   /   Shadow Mode   •   Gu âm thanh   •   So sánh"};
    readonly Slider[] flavor=Enumerable.Range(0,6).Select(_=>new Slider{Minimum=-1,Maximum=1,SmallChange=.1,Width=125}).ToArray();
    string[] wavPaths=[];
    string TrainingFile=>Path.Combine(folder,"Expert","approved.json");
    bool observing;
    ExpertTake? review;
    readonly List<ExpertMove> moves=[];
    readonly CheckBox liveAdvice=new(){Content="Hiện gợi ý đã học khi AI Live chạy • chỉ xem"};
    readonly TextBlock moveSummary=Text("");
    readonly UniformGrid comparisonGrid=new(){Columns=3};
    readonly TextBlock[] valueCells=ExpertMix.Labels.Select(_=>Text("")).ToArray();
    ExpertTake[] examples=[];
    MixTaste Personality=>new(flavor[0].Value,flavor[1].Value,flavor[2].Value,flavor[3].Value,flavor[4].Value,flavor[5].Value);

    void BuildExpert()
    {
        liveAdvice.IsCheckedChanged+=(_,_)=>{
            if(liveAdvice.IsChecked!=true)return;
            try{examples=ExpertMix.Load(TrainingFile);}
            catch(Exception ex){liveAdvice.IsChecked=false;learningState.Text=ex.Message;}
        };
        comparisonGrid.IsVisible=false;
        var grid=new UniformGrid{Columns=3};
        string[] labels=["Ấm áp","Nổi giọng","Bass","Không gian","Mềm tiếng","Hiệu ứng"];
        bool loading=false;
        for(int i=0;i<6;i++)
        {
            var slider=flavor[i];
            var caption=Text(labels[i]);caption.Width=100;
            var score=Text("0");
            slider.ValueChanged+=(_,_)=>{
                score.Text=slider.Value.ToString("+0.0;-0.0;0");
                if(!loading)expertStyle.SelectedIndex=5;
            };
            grid.Children.Add(Row(caption,slider,score));
        }
        void SetTaste(MixTaste t)
        {
            loading=true;
            double[] values=[t.Warmth,t.Vocal,t.Bass,t.Space,t.Soft,t.Effects];
            for(int i=0;i<6;i++)flavor[i].Value=values[i];
            loading=false;
        }
        expertStyle.SelectionChanged+=(_,_)=>{
            if(expertStyle.SelectedIndex==5)return;
            SetTaste(expertStyle.SelectedIndex switch{
                1=>new(.2,1,-.2,0,.2,-.2),2=>new(.6,.5,0,.7,.4,.3),
                3=>new(-.2,.3,.7,-.3,-.6,-.4),4=>new(.3,.2,-.3,.1,.3,-.5),_=>new()});
        };
        var recallTaste=Button("Nạp gu đã duyệt");
        recallTaste.Click+=(_,_)=>{
            try
            {
                var last=ExpertMix.Load(TrainingFile).LastOrDefault(e=>e.Scope==CurrentScope());
                if(last==null){learningState.Text="Chưa có phiên đã duyệt cho hồ sơ và nguồn này.";return;}
                SetTaste(last.Taste);
                learningState.Text=$"Đã nạp gu từ phiên {last.At.LocalDateTime:g}.";
            }
            catch(Exception ex){learningState.Text=ex.Message;}
        };
        options.Children.Add(Row(Text("Gu"),expertStyle,Text("Vai trò"),expertRole,recallTaste,recordTake));
        options.Children.Add(grid);
        foreach(var cell in valueCells)
        {
            cell.Margin=new Avalonia.Thickness(3,2);
            cell.FontSize=13;
            comparisonGrid.Children.Add(cell);
        }
        options.Children.Add(liveAdvice);
        var body=new StackPanel{Spacing=5,Children={
            Text("Chọn CH trước khi bắt đầu. Với WAV, mở Virtual Soundcheck và chọn đoạn 4 giây. Với XR18, chọn USB, Main và RTA trong cấu hình. Chỉ ghi số đo và thông số khi được phép."),
            options,Row(shadow,approveTake,discardTake),learningState,learningInfo,comparison,comparisonGrid,moveSummary}};
        learningInfo.Foreground=Brushes.Turquoise;
        comparison.LineHeight=20;
        learningPanel.Content=body;

        shadow.Click+=async (_,_)=>await ObserveExpert();
        discardTake.Click+=(_,_)=>{ClearReview();learningState.Text="Đã bỏ dữ liệu chờ duyệt.";ExpertButtons();};
        approveTake.Click+=(_,_)=>{
            if(review==null || active!=null)return;
            try
            {
                var sample=review;
                sample=sample with{Moves=moves.ToArray()};
                ExpertMix.Approve(TrainingFile,sample,true);
                var previous=examples.Append(sample).Where(x=>x.Scope==sample.Scope && x.Signal.Role==sample.Signal.Role).ToArray();
                learningState.Text=$"Đã học • sai số trước học {sample.Error:F2} dB • "+
                    $"{previous.Length} phiên • TB chưa học {previous.Average(x=>x.BaselineError):F2} dB / có học {previous.Average(x=>x.Error):F2} dB";
                examples=[..examples,sample];
                review=null;ExpertButtons();
            }
            catch(Exception ex){learningState.Text=ex.Message;}
        };
        mode.SelectionChanged+=(_,_)=>{ClearReview();learningState.Text="";ExpertButtons();};
    }
    MixScope CurrentScope()=>new(Band,Venue,artist.Text?.Trim()??"",expertStyle.SelectedItem?.ToString()??"",
        !Demo?"XR18":player==null?"Mẫu":"WAV");
    void ClearReview()
    {
        review=null;moves.Clear();recordTake.IsChecked=false;
        learningInfo.Text=comparison.Text=moveSummary.Text="";comparisonGrid.IsVisible=false;
    }
    void ExpertButtons()
    {
        learningPanel.IsVisible=OneTouch;
        bool idle=active==null;
        options.IsEnabled=idle && review==null;
        shadow.IsEnabled=idle && review==null && desk?.Pending!=true;
        discardTake.IsEnabled=idle && review!=null;
        approveTake.IsEnabled=idle && review is {} t && ExpertMix.Changed(t.Before,t.After)
            && t.Signal.Role!=Instrument.Unknown && t.Signal.Level>=-55 && t.Signal.Peak< -3;
        closeWav.IsEnabled=switchView.IsEnabled=!observing;
        if(observing){start.IsEnabled=false;oneNotice.IsVisible=false;}
    }
    double[] PracticeValues(int ch)
    {
        var strip=processing[ch-1];
        var x=new double[15];
        x[0]=ExpertMix.Db(desk!.ConsoleFader(ch)??0);
        for(int i=0;i<4;i++)
        {
            x[i+1]=strip.Band(i).Gain;
            x[i+11]=strip.Band(i).Hz;
            x[i+7]=ExpertMix.Db(MixSend(ch,i+1));
        }
        x[5]=strip.Threshold;x[6]=strip.GateThreshold;
        return x;
    }
    void CompareExpert(int ch,MixScope scope,MixSignal signal,double[] initial,double[] now,bool record)
    {
        var prediction=ExpertMix.Predict(examples,scope,signal,initial,Personality);

        var error=ExpertMix.Error(prediction.Values,now);
        if(record)
        {
            var time=DateTimeOffset.Now;
            foreach(var change in ExpertMix.Changes(review?.After??initial,now,time))
            {
                if(moves.Count>0 && moves[^1].Index==change.Index && (time-moves[^1].Time).TotalMilliseconds<350)
                    moves[^1]=change with{From=moves[^1].From};
                else if(moves.Count<2048)moves.Add(change);
            }
            var baseline=ExpertMix.Predict([],scope,signal,initial,Personality);
            review=new(review?.Id??Guid.NewGuid(),time,scope,ch,signal,initial,now,Personality,error)
                {BaselineError=ExpertMix.Error(baseline.Values,now)};
            moveSummary.Text=$"{moves.Count} thao tác • "+string.Join("   /   ",moves.TakeLast(3).Select(m=>$"{m.Time:HH:mm:ss} {ExpertMix.Labels[m.Index]} {m.From:0.#} → {m.To:0.#}"));
            if(moves.Count>=2048)moveSummary.Text+=" • Đã đầy nhật ký";
        }
        learningInfo.Text=$"CH {ch:00} • {scope.Origin} / {scope.Band} / {scope.Venue} / {scope.Artist} / {scope.Style} • {prediction.Reason}\n"+
            $"Tin cậy {prediction.Confidence}/100 (điểm tham khảo, không phải xác suất) • "+(record?$"Sai số trung bình {error:F2} dB":"Không ghi thao tác");
        comparison.Text="Mức đầu → AI"+(record?" → người chỉnh":"")+" (dB) • −90 là tắt";
        comparisonGrid.IsVisible=true;
        for(int i=0;i<11;i++)
        {
            valueCells[i].Text=ExpertMix.Labels[i]+(i is >=1 and <=4?$" ({now[i+10]:F0} Hz)":"")+
                $"   {initial[i]:0.#} → {prediction.Values[i]:0.#}"+(record?$" → {now[i]:0.#}":"");
            valueCells[i].Foreground=record && Math.Abs(now[i]-prediction.Values[i])>=1?Brushes.Gold:Brushes.White;
        }
    }
    string LearnedAdvice()
    {
        if(observing || active==null || !OneTouch || liveAdvice.IsChecked!=true ||
           lastFrame?.Rows.FirstOrDefault(r=>r.Source.Channel==selected) is not {} row ||
           desk?.ConsoleFader(selected) is not float raw)return "";
        var s=row.Source;
        var signal=new MixSignal(s.Kind,s.Level,s.Peak,s.Excess,row.Points,row.Vote.Kind==s.Kind?row.Vote.Score:0,
            lastFrame.Valid>0?lastFrame.Rta:null);
        if(!double.IsFinite(s.Level+s.Peak+s.Excess+row.Vote.Score+(signal.Room??0)))return "";
        var values=PracticeValues(selected);
        var advice=ExpertMix.Predict(examples,CurrentScope(),signal,values,Personality);
        return $"Gợi ý Fader • {ExpertMix.Db(raw):0.#} → {advice.Values[0]:0.#} dB • tin cậy {advice.Confidence}/100 • {advice.Examples} phiên • chỉ xem\n";
    }
    void ManualExample()
    {
        if(observing && Demo && review is {} t)
            CompareExpert(t.Channel,t.Scope,t.Signal,t.Before,PracticeValues(t.Channel),true);
    }
    async Task ObserveExpert()
    {
        if(active!=null || !shadow.IsEnabled || !OneTouch)return;
        if(desk==null){learningState.Text="Cần kết nối XR18 hoặc chọn mô phỏng.";return;}
        int ch=selected;
        var device=mixer;
        var scope=CurrentScope();
        bool record=recordTake.IsChecked==true;
        var role=(Instrument)expertRole.SelectedIndex;
        using var cancellation=new CancellationTokenSource();
        var ct=cancellation.Token;
        CloseBuses();observing=true;active=cancellation;Busy?.Invoke(true);Enable();
        try
        {
            moves.Clear();comparisonGrid.IsVisible=false;moveSummary.Text=comparison.Text=learningInfo.Text="";
            status.Text=$"SHADOW • CH {ch:00} • không ghi mixer • Dừng / Esc để kết thúc";
            learningState.Text="Đang đọc tín hiệu…";
            examples=ExpertMix.Load(TrainingFile);
            if(Demo)
            {
                var firstInput=PracticeValues(ch);
                MixSignal signal;
                if(player!=null)
                {
                    if(!record)throw new IOException("Xác nhận quyền dùng bản thu trước khi phân tích WAV.");
                    var paths=wavPaths;
                    long position=player.Position;
                    signal=await Task.Run(()=>ExpertAudio.Measure(paths,position,ch,role,ct),ct);
                }
                else signal=new(role==Instrument.Unknown?(ch==1?Instrument.Lead:Instrument.Electric):role,-24,-14,4,30,.84,-28);
                ct.ThrowIfCancellationRequested();
                CompareExpert(ch,scope,signal,firstInput,PracticeValues(ch),record);
                learningState.Text=record?$"Chỉnh fader Main hoặc mở Chỉnh kênh cho CH {ch:00}, sau đó bấm Dừng để duyệt.":"Đang xem gợi ý. Bấm Dừng để kết thúc.";
                await Task.Delay(Timeout.Infinite,ct);
            }
            else
            {
                if(device==null || usb.SelectedItem is not UsbDevice input)throw new IOException("Cần kết nối LAN và chọn USB XR18.");
                var route=new RoomRoute(mic.SelectedIndex+1,mix.SelectedIndex+1,delay.SelectedIndex,[ch]);
                route.Validate();
                using var model=await Task.Run(()=>new YamnetModel(),ct);
                var before=await ExpertMix.Observe(device,ch,ct);
                await capture.ListenRoom(input,route,async (data,token)=>{
                    var frame=await Task.Run(()=>RoomFusion.Measure(data,route,model.Predict,[role],token),token);
                    var row=frame.Rows.Single();
                    var now=await ExpertMix.Observe(device,ch,token);
                    token.ThrowIfCancellationRequested();
                    var s=row.Source;
                    var signal=new MixSignal(s.Kind,s.Level,s.Peak,s.Excess,row.Points,row.Vote.Kind==s.Kind?row.Vote.Score:0,frame.Valid>0?frame.Rta:null);
                    CompareExpert(ch,scope,signal,before,now,record);
                    learningState.Text=$"Chỉ đọc mỗi 4 giây • {DateTime.Now:T} • thay đổi có thể đến từ bất kỳ bộ điều khiển nào.";
                    receivedFaders[ch-1]=BandLevels.Raw(now[0]);RefreshBoard();
                    return true;
                },ct);
            }
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested)
        {
            learningState.Text=review==null?"Đã dừng. Không lưu dữ liệu.":"Đã dừng. Xem lại mức cuối và duyệt hoặc bỏ phiên.";
        }
        catch(Exception ex){ClearReview();learningState.Text="Đã ngừng quan sát • "+ex.Message;}
        finally
        {
            active=null;observing=false;recordTake.IsChecked=false;
            if(!Demo && device!=mixer){ClearReview();Reset();}
            status.Text="Đã dừng Shadow • không ghi mixer.";
            Enable();Busy?.Invoke(false);
        }
    }
}
