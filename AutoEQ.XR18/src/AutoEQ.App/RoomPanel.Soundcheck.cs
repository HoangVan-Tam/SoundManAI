using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly Button importWav=Button("Virtual Soundcheck • Mở WAV"),playWav=Button("Phát"),
        stopWav=Button("Về đầu"),closeWav=Button("Đóng bản thu"),
        dryWav=Button("A • Trước"),wetWav=Button("B • Sau");
    readonly Slider seekWav=new(){Width=475,Minimum=0,SmallChange=1,LargeChange=10},
        volumeWav=new(){Width=125,Minimum=-60,Maximum=0,Value=-18,SmallChange=1};
    readonly TextBlock timeWav=Text(""),fileWav=Text(""),gainWav=Text(""),playbackHint=Text("");
    readonly StackPanel soundcheckPanel=new(){Spacing=5},transport=new(){Spacing=4,IsVisible=false};
    readonly DispatcherTimer soundcheckClock=new(){Interval=TimeSpan.FromMilliseconds(85)};
    SoundcheckPlayer? player;
    bool movingClock;
    string? priorStatus;

    void BuildSoundcheck()
    {
        soundcheckPanel.Children.Add(Row(importWav,fileWav));
        transport.Children.Add(Row(playWav,stopWav,dryWav,wetWav,Text("Âm lượng"),volumeWav,gainWav,closeWav));
        transport.Children.Add(Row(seekWav,timeWav));
        transport.Children.Add(playbackHint);
        soundcheckPanel.Children.Add(transport);
        mediaView.Children.Add(soundcheckPanel);
        fileWav.MaxWidth=690;
        playbackHint.MaxWidth=970;
        fileWav.Text="WAV 48 kHz • một tệp đa kênh hoặc nhiều tệp cùng điểm bắt đầu";
        importWav.Click+=async (_,_)=>{
            var window=TopLevel.GetTopLevel(this);
            if(window==null)return;
            if(player!=null)player.Playing=false;
            try
            {
                var files=await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{
                    Title="Chọn bản thu 48 kHz • xếp kênh theo tên tệp",AllowMultiple=true,
                    FileTypeFilter=[new FilePickerFileType("WAV"){Patterns=["*.wav"]}]});
                if(files.Count>0)LoadSoundcheck(files.Select(f=>f.TryGetLocalPath()??throw new IOException("Cần tệp WAV trên máy.")));
            }
            catch(Exception e){fileWav.Text=e.Message;}
        };
        playWav.Click+=(_,_)=>{
            if(player==null)return;
            if(player.Position>=player.Length)player.Seek(0);
            player.Playing=!player.Playing;
        };
        stopWav.Click+=(_,_)=>StopSoundcheck();
        closeWav.Click+=(_,_)=>{CloseSoundcheck();Enable();};
        dryWav.Click+=(_,_)=>CompareWav(false);
        wetWav.Click+=(_,_)=>CompareWav(true);
        volumeWav.ValueChanged+=(_,_)=>PublishMix();
        seekWav.ValueChanged+=(_,_)=>{
            if(!movingClock)player?.Seek((long)Math.Round(seekWav.Value*SoundcheckRecording.Rate));
        };
        soundcheckClock.Tick+=(_,_)=>TickSoundcheck();
    }
    void CompareWav(bool processed)
    {
        if(player==null)return;
        player.Processed=processed;
        dryWav.Background=processed?BusBackground:Brushes.Teal;
        wetWav.Background=processed?Brushes.Teal:BusBackground;
    }
    SoundcheckMix PlaybackMix(int channels)=>new(console,processing,n=>desk?.ConsoleFader(n)??.5f,
        MixSend,volumeWav.Value<=-60?0:Math.Pow(10,volumeWav.Value/20),channels,
        n=>Identity(n-1).Role,n=>chosenLocks.Contains((n,LiveControl.Fader)));
    void PublishMix()
    {
        if(player==null)return;
        player.Mix=PlaybackMix(player.Labels.Count);
        gainWav.Text=volumeWav.Value<=-60?"Tắt":$"{volumeWav.Value:0} dB";
        playbackHint.Text=selected<=player.Labels.Count?$"CH {selected:00} • {player.Labels[selected-1]}":"Kênh trống";
        playbackHint.Text+="   /   A và B dùng chung fader, pan, mute, solo. Chỉnh EQ, nén, Gate hoặc FX Send để nghe khác biệt ở B.";
    }
    public void LoadSoundcheck(IEnumerable<string> paths)
    {
        if(!Demo || !OneTouch || !showing || active!=null || desk==null || desk.Pending)return;
        try
        {
            var files=paths.ToArray();
            var source=new SoundcheckRecording(files);
            try
            {
                CloseSoundcheck();
                volumeWav.Value=-18;
                player=new(source,PlaybackMix(source.Channels));wavPaths=files;
            }
            catch{source.Dispose();throw;}
            priorStatus=status.Text;
            status.Text="Virtual Soundcheck • Phát trên thiết bị mặc định, không ghi XR18.";
            transport.IsVisible=true;
            movingClock=true;
            seekWav.Value=0;
            seekWav.Maximum=source.Frames/(double)SoundcheckRecording.Rate;
            movingClock=false;
            fileWav.Text=$"{source.Channels} kênh • 48 kHz • theo thứ tự tên tệp"+
                (source.Channels>16?" • chỉ nghe CH 01–16, bỏ qua 17–18":"");
            ToolTip.SetTip(fileWav,string.Join("\n",source.Labels.Select((s,i)=>$"CH {i+1:00} • {s}")));
            CompareWav(false);
            Enable();
            TickSoundcheck();
            soundcheckClock.Start();
        }
        catch(Exception e){fileWav.Text="Không mở được bản thu • "+e.Message;}
    }
    void TickSoundcheck()
    {
        if(player==null)return;
        if(player.Error is {} error)
        {
            CloseSoundcheck();
            fileWav.Text="Không phát được • "+error;
            Enable();
            return;
        }
        static string Clock(double seconds)=>TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss");
        double now=player.Position/(double)SoundcheckRecording.Rate;
        movingClock=true;
        seekWav.Value=now;
        movingClock=false;
        timeWav.Text=$"{Clock(now)} / {Clock(seekWav.Maximum)}";
        playWav.Content=player.Playing?"Tạm dừng":player.Position>=player.Length?"Phát lại":"Phát";
        UpdateRisk(latestTones);
    }
    void StopSoundcheck()
    {
        if(player==null)return;
        player.Playing=false;
        player.Seek(0);
    }
    void CloseSoundcheck()
    {
        soundcheckClock.Stop();
        player?.Dispose();
        player=null;wavPaths=[];
        if(priorStatus!=null){status.Text=priorStatus;priorStatus=null;}
        transport.IsVisible=false;
        fileWav.Text="WAV 48 kHz • một tệp đa kênh hoặc nhiều tệp cùng điểm bắt đầu";
        ToolTip.SetTip(fileWav,null);
    }
}
