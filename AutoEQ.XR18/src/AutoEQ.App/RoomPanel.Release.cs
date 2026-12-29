using AutoEQ.Application;
using AutoEQ.Calibration;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using System.Net;

namespace AutoEQ.App;
internal sealed partial class RoomPanel
{
    readonly CheckBox armAudio=new(){Content="Được phép ghi 18 kênh USB khi chạy AI Live"};
    readonly Button recordOnly=Button("Chỉ thu USB"),syncProfiles=Button("Đồng bộ thư mục"),chooseAudio=Button("Thư mục thu"),renderAudio=Button("Xuất WAV stereo"),renderConcert=Button("Xuất cả buổi"),
        backupProfiles=Button("Sao lưu"),mergeProfiles=Button("Nhập hồ sơ còn thiếu");
    readonly TextBlock audioInfo=Text(""),syncInfo=Text(""),stageStatus=Text("");
    string? audioRoot;
    ConcertAudio? recorder;
    readonly DispatcherTimer recordClock=new(){Interval=TimeSpan.FromSeconds(1)};
    CancellationTokenSource? fileWork;
    bool profileBusy;
    readonly RemoteConsole?[] links=new RemoteConsole?[6];
    readonly CancellationTokenSource?[] revoke=new CancellationTokenSource?[6];
    readonly Button[] grant=new Button[6];
    readonly TextBox[] codes=new TextBox[6];
    readonly SemaphoreSlim stageWriter=new(1,1);
    readonly CheckBox permitStage=new(){Content="Tôi đã kiểm tra Bus mono dành cho Monitor, không dùng cho Sub. Cho phép chỉnh Send thật."};
    readonly DispatcherTimer lifetimeStage=new(){Interval=TimeSpan.FromMinutes(1)};
    readonly DateTimeOffset[] expiryStage=new DateTimeOffset[6];
    async Task<string?> PickFolder(string title)
    {
        var window=TopLevel.GetTopLevel(this);
        return window==null?null:(await window.StorageProvider.OpenFolderPickerAsync(new(){Title=title,AllowMultiple=false})).FirstOrDefault()?.TryGetLocalPath();
    }
    void BuildRelease()
    {
        var series=Box(["X32 / M32","X AIR / M AIR"],0,148);
        var ip=new TextBox{Watermark="IPv4 mixer",Width=200};
        var read=Button("Đọc kênh");var consoleText=Text("");
        read.Click+=async (_,_)=>{
            bool air=series.SelectedIndex==1;
            read.IsEnabled=false;consoleText.Text="Đang đọc OSC…";
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(12));
            try
            {
                var state=await ConsoleReading.Scan(ip.Text??"",limit.Token,air?10024:10023,air);
                consoleText.Text=$"{state.Model} • {state.Name} • chỉ đọc lúc {DateTime.Now:T}\n"+
                    string.Join("\n",Enumerable.Range(0,state.Faders.Length).Chunk(4).Select(group=>string.Join("      ",group.Select(i=>
                        $"CH {i+1:00}   {LevelLabel(state.Faders[i])} {(state.On[i]?"":"TẮT")}"))));
            }
            catch(OperationCanceledException){consoleText.Text="Không nhận được phản hồi. Kiểm tra LAN và địa chỉ mixer.";}
            catch(Exception ex){consoleText.Text=ex.Message;}
            finally{read.IsEnabled=true;}
        };
        var storage=new StackPanel{Spacing=6,Children={
            Text("Thu WAV 48 kHz • khoảng 12,4 GB/giờ • mỗi phần 5 phút. Bắt đầu sau khi quét nguồn. Dừng AI để chốt tệp."),
            Row(chooseAudio,armAudio,recordOnly),audioInfo,
            Text("Ở mô phỏng, mở WAV trong Virtual Soundcheck để xuất A/B. Xuất cả buổi ghép các phần USB theo thứ tự và dùng bản phối B hiện tại (CH 01–16)."),
            Row(renderAudio,renderConcert)}};
        advancedView.Children.Add(new Expander{Header="Sao lưu và đồng bộ hồ sơ",Content=new StackPanel{Spacing=6,Children={
            Row(backupProfiles,mergeProfiles,syncProfiles),syncInfo,
            Text("Chọn thư mục tin cậy. Nhập thêm hồ sơ hiệu chuẩn đã hoàn tất và cấu hình chưa có. Không ghi đè hoặc ghi lên mixer.")}}});
        advancedView.Children.Add(new Expander{Header="Đọc mức kênh từ mixer qua mạng",Content=new StackPanel{Children={Row(series,ip,read),consoleText}}});
        mediaView.Children.Add(storage);
        chooseAudio.Click+=async (_,_)=>{
            try{if(await PickFolder("Nơi lưu WAV đa kênh") is {} path){audioRoot=path;audioInfo.Text=path;}}
            catch(Exception e){audioInfo.Text=e.Message;}
        };
        armAudio.IsCheckedChanged+=(_,_)=>{if(armAudio.IsChecked==true && audioRoot==null)audioInfo.Text="Chọn thư mục trước khi chạy.";};
        recordClock.Tick+=(_,_)=>{
            RefreshWorkspace();
            if(recorder is {} r)audioInfo.Text=r.Error??$"● Đang thu {TimeSpan.FromSeconds(r.Frames/48000d):hh\\:mm\\:ss} • {r.DirectoryName}";
        };
        recordOnly.Click+=async (_,_)=>await Run(recordOnly);
        syncProfiles.Click+=async (_,_)=>await Transfer(true,true);
        backupProfiles.Click+=async (_,_)=>await Transfer(false);
        mergeProfiles.Click+=async (_,_)=>await Transfer(true);
        renderAudio.Click+=async (_,_)=>await RenderFile(false);
        renderConcert.Click+=async (_,_)=>await RenderFile(true);
        var personal=new StackPanel{Spacing=5,Children={Text("Chọn IP trong Điều khiển từ xa. Mỗi Bus có mã riêng trong 30 phút. Bàn thật chỉ chỉnh Send đang mở, mỗi lần tối đa 1 dB, tổng −12 đến +3 dB, không tăng qua −12 dB."),
            permitStage,stageStatus}};
        for(int k=0;k<6;k++)
        {
            int i=k;
            grant[i]=Button($"Mở Bus {i+1}");
            grant[i].Click+=async (_,_)=>await LinkBus(i);
            codes[i]=new TextBox{IsReadOnly=true,Width=690,IsVisible=false,TextWrapping=Avalonia.Media.TextWrapping.Wrap};
            personal.Children.Add(Row(grant[i],codes[i]));
        }
        monitorView.Children.Add(new Expander{Header="Monitor cá nhân   /   6 phiên HTTPS độc lập",Content=personal});
        lifetimeStage.Tick+=(_,_)=>{for(int i=0;i<6;i++)if(links[i]!=null && DateTimeOffset.UtcNow>=expiryStage[i])CloseBus(i);};
        permitStage.IsCheckedChanged+=(_,_)=>{if(permitStage.IsChecked!=true)CloseBuses();};
        mode.SelectionChanged+=(_,_)=>{CloseBuses();armAudio.IsChecked=false;};
    }
    void ReleaseButtons()
    {
        bool idle=active==null && fileWork==null && !profileBusy;
        chooseAudio.IsEnabled=armAudio.IsEnabled=idle && OneTouch && !Demo;
        recordOnly.IsEnabled=armAudio.IsEnabled && usb.SelectedItem!=null;
        renderAudio.IsEnabled=idle && Demo && player!=null;
        renderConcert.IsEnabled=idle && Demo;
        syncProfiles.IsEnabled=backupProfiles.IsEnabled=mergeProfiles.IsEnabled=idle;
        permitStage.IsVisible=!Demo;
        if(!showing && revoke.Any(r=>r!=null))CloseBuses();
    }
    async Task Transfer(bool import,bool exchange=false)
    {
        if(profileBusy || active!=null)return;
        profileBusy=true;ReleaseButtons();
        try
        {
            if(await PickFolder(exchange?"Chọn thư mục dùng chung để nhận và gửi hồ sơ":import?"Chọn bản sao SoundMan":"Lưu bản sao SoundMan") is not {} path)return;
            syncInfo.Text="Đang xử lý hồ sơ…";
            syncInfo.Text=await Task.Run(()=>{
                var store=new ProfileStore(folder);
                if(exchange)
                {
                    var totals=store.Exchange(folder,path);
                    return $"Đã nhập {totals.Added} mục và gửi bản sao mới. Giữ nguyên {totals.Conflicts} mục trùng khác nội dung.";
                }
                if(!import)return "Đã sao lưu • "+store.Snapshot(folder,path);
                var result=store.Merge(folder,path);
                return $"Đã nhập {result.Added} mục • giữ nguyên {result.Conflicts} xung đột. Mở lại ứng dụng để nạp.";
            });
        }
        catch(Exception e){syncInfo.Text=e.Message;}
        finally{profileBusy=false;ReleaseButtons();}
    }
    async Task RenderFile(bool whole)
    {
        if(active!=null || fileWork!=null || !Demo)return;
        using var cancel=new CancellationTokenSource();
        fileWork=cancel;ReleaseButtons();
        try
        {
            string[][] parts;
            if(whole)
            {
                if(await PickFolder("Chọn thư mục buổi thu USB") is not {} root)return;
                parts=Directory.GetFiles(root,"USB-????.wav").Order().Select(x=>new[]{x}).ToArray();
                if(parts.Length==0 || parts.Where((p,i)=>Path.GetFileName(p[0])!=$"USB-{i+1:0000}.wav").Any())
                    throw new IOException("Thiếu phần WAV liên tiếp từ USB-0001.");
            }
            else parts=[wavPaths];
            if(await PickFolder("Thư mục lưu stereo") is not {} dest)return;
            if(!Demo || active!=null)return;
            string path=Path.Combine(dest,$"Stereo-{DateTime.Now:yyyyMMdd-HHmmss}.wav");
            using var first=new SoundcheckRecording(parts[0]);
            var mix=PlaybackMix(first.Channels);
            bool wet=whole || player?.Processed==true;
            audioInfo.Text="Đang xuất • Esc để hủy";
            await Task.Run(()=>ConcertAudio.Export(parts,path,mix,wet,cancel.Token));
            audioInfo.Text="Đã xuất • "+path;
        }
        catch(OperationCanceledException){audioInfo.Text="Đã hủy xuất.";}
        catch(Exception e){audioInfo.Text=e.Message;}
        finally{fileWork=null;ReleaseButtons();}
    }
    public bool SavingAudio=>recorder!=null || fileWork!=null;
    void BeginConcert()
    {
        if(Demo || armAudio.IsChecked!=true)return;
        if(audioRoot==null)throw new IOException("Chọn thư mục thu.");
        recorder=new ConcertAudio(audioRoot);recordClock.Start();
    }
    async Task FinishConcert()
    {
        if(recorder is not {} r)return;
        recordClock.Stop();await r.DisposeAsync();recorder=null;armAudio.IsChecked=false;
        audioInfo.Text=(r.Error??$"Đã thu {r.Frames/48000d:F1} giây")+" • "+r.DirectoryName;
    }
    void CloseBuses()
    {
        lifetimeStage.Stop();
        for(int i=0;i<6;i++)if(revoke[i]!=null)CloseBus(i);
        if(permitStage.IsChecked==true)permitStage.IsChecked=false;
    }
    async void CloseBus(int i)
    {
        var session=links[i];links[i]=null;
        var cancel=revoke[i];revoke[i]=null;cancel?.Cancel();
        codes[i].IsVisible=false;codes[i].Text="";grant[i].Content=$"Mở Bus {i+1}";
        try{if(session!=null)await session.DisposeAsync();}
        catch(Exception e){stageStatus.Text=e.Message;}
        finally{cancel?.Dispose();}
    }
    async Task LinkBus(int i)
    {
        if(revoke[i]!=null){CloseBus(i);return;}
        if(network.SelectedItem is not IPAddress ip || observing || !showing)return;
        var device=mixer;bool demo=Demo;
        if(!demo && (device==null || permitStage.IsChecked!=true)){stageStatus.Text="Kết nối XR18 và xác nhận Bus trước.";return;}
        var cancel=revoke[i]=new CancellationTokenSource(TimeSpan.FromMinutes(30));
        var token=cancel.Token;
        grant[i].IsEnabled=false;
        try
        {
            var bus=demo?null:await StageBus.Open(device!,folder,i+1,token);
            token.ThrowIfCancellationRequested();
            async Task<RemoteView?> Handle(RemoteMove? change)
            {
                if(token.IsCancellationRequested || observing || !showing || demo!=Demo || !demo && device!=mixer)return null;
                if(demo)
                {
                    if(change!=null)change=change with{Value=Math.Min(change.Value,(int)(BandLevels.Raw(-12)*1000))};
                    return RemoteAction(RemoteRole.Monitor,i,change);
                }
                bool allowed=permitStage.IsChecked==true && Xr18Connection.WriteBlock(device!)==null &&
                    (active==null && desk?.Pending!=true || liveLocks);
                if(change!=null)
                {
                    if(!allowed || !stageWriter.Wait(0))return null;
                    try{await bus!.Adjust(change.Channel,change.Value/1000f,token);}
                    catch(Exception ex){stageStatus.Text=ex.Message;return null;}
                    finally{stageWriter.Release();}
                }
                return new($"XR18 • Bus {i+1} • lần đọc gần nhất",allowed,Enumerable.Range(0,16).Select(n=>
                    new RemoteChannel($"CH {n+1:00} • {Identity(n).Name}",(int)Math.Round(bus!.Level(n)*1000))).ToArray());
            }
            var session=links[i]=new RemoteConsole(ip,RemoteRole.Monitor,async m=>await Dispatcher.UIThread.InvokeAsync(()=>Handle(m)));
            await session.Start();
            token.ThrowIfCancellationRequested();
            expiryStage[i]=DateTimeOffset.UtcNow.AddMinutes(30);lifetimeStage.Start();
            codes[i].Text=$"{session.Address} • Mã {session.Code}\nSHA-256 {session.Fingerprint}";
            codes[i].IsVisible=true;grant[i].Content=$"Đóng Bus {i+1}";
            stageStatus.Text="Chỉ chia sẻ mã từng Bus cho đúng nhạc công. Kiểm tra dấu vân tay chứng chỉ.";
        }
        catch(Exception ex){if(revoke[i]==cancel){CloseBus(i);stageStatus.Text=ex.Message;}}
        finally{grant[i].IsEnabled=true;}
    }
}
