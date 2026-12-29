using AutoEQ.Calibration;
using System.ComponentModel;
using System.Net;
using System.Text.Json;
using AutoEQ.Application;
using AutoEQ.XR18;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace AutoEQ.App;

public sealed class Program : Avalonia.Application
{
    [STAThread]
    public static void Main(string[] args)
    {
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
        if(args.FirstOrDefault()=="--soak")
        {
            Environment.ExitCode=SoakCheck.Run(args).GetAwaiter().GetResult();
            return;
        }
        if (args.FirstOrDefault()=="--bench-read")
        {
            Environment.ExitCode=BenchCheck.Run(args).GetAwaiter().GetResult();
            return;
        }
        AppBuilder.Configure<Program>().UsePlatformDetect()
            .StartWithClassicDesktopLifetime(args);
    }

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var vm = new Dashboard(new Xr18Connection(monitorFaders:true));
        var host = new TextBox { Watermark = "Địa chỉ IPv4 của bàn trộn", FontSize = 17 };
        var button = new Button { Content = "Kết nối", Padding = new Thickness(24,10) };
        var status = new TextBlock { FontSize = 20, Foreground = Brushes.Turquoise };
        var details = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var change = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var capture = new AutoEQ.Audio.CoreAudioCapture();
        var audio = new AudioPanel(capture);
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AutoEQ");
        var ai=new RoomPanel(capture,folder);var aiTab=new TabItem{Header="AI Live",Content=ai};
        var band=new BandPanel(capture,folder);
        var bandTab=new TabItem{Header="Phối âm",Content=band};
        var stage=new StagePanel(capture,folder);
        var stageTab=new TabItem{Header="Buổi diễn",Content=stage};
        var multi=new GroupPanel(capture);
        var multiTab=new TabItem{Header="Nhiều mic",Content=multi};
        var anti = new AutoPanel(capture,true);
        var antiTab = new TabItem { Header="Tự chống hú", Content=anti };
        var auto = new AutoPanel(capture);
        var autoTab = new TabItem { Header="Auto EQ", Content=auto };
        var feedback = new FeedbackPanel(capture);
        var feedbackTab = new TabItem { Header="Chống hú", Content=feedback };
        var assistant = new AssistantPanel();
        var assistantTab = new TabItem { Header="Trợ lý", Content=assistant };
        var music = new MusicPanel(capture,assistant);
        var musicTab = new TabItem { Header="Nhạc", Content=music };
        var live = new LivePanel(capture);
        var liveTab = new TabItem { Header="Live", Content=live };
        var measurement = new MeasurementPanel(capture,capture);
        var mainEq = new EqualizerPanel(AutoEQ.Domain.SpeakerPath.MainLR);
        var subEq = new EqualizerPanel(AutoEQ.Domain.SpeakerPath.SubBus1);
        measurement.Measured += mainEq.Update;
        measurement.Measured += subEq.Update;
        var eqTab = new TabItem { Header = "EQ tự động", Content = new TabControl
        {
            ItemsSource = new[] { new TabItem { Header = "Loa chính LR", Content = mainEq },
                new TabItem { Header = "Siêu trầm • Bus 1", Content = subEq } }, SelectedIndex = 0
        }};
        var monitorTab = new TabItem { Header = "USB và RTA", Content = audio };
        var measureTab = new TabItem { Header = "Đáp tuyến", Content = measurement };
        var alignment=new AlignmentPanel(measurement.Alignment);
        var alignmentTab=new TabItem { Header="Căn chỉnh", Content=alignment };
        measurement.AlignmentChanged+=alignment.Refresh;
        var mixerEq=new MixerEqPanel(mainEq,subEq);
        var hardwareTab=new TabItem { Header="EQ XR18", Content=mixerEq };

        CalibrationPanel? wizard=null;
        var wizardTab=new TabItem { Header="Hiệu chuẩn" };
        try
        {
            wizard=new CalibrationPanel(new ProfileStore(folder),capture,()=>
                measurement.ReadSetup(mainEq.ReadSettings(),subEq.ReadSettings(),alignment.Crossover));
            wizardTab.Content=wizard;
            Console.WriteLine(JsonSerializer.Serialize(new { Profiles=folder, State="Sẵn sàng" }));
        }
        catch(Exception e)
        {
            Console.Error.WriteLine(e);
            wizardTab.Content=new TextBlock {Text="Không thể mở kho hồ sơ hiệu chuẩn. "+e.Message,TextWrapping=TextWrapping.Wrap};
        }
        var commission=new CommissionPanel(capture,folder);
        var benchTab=new TabItem { Header="Kiểm tra", Content=commission };
        commission.Writing+=()=>
        {
            measurement.ClearAlignment();
            wizard?.Invalidate();
            mainEq.Consume();
            subEq.Consume();
        };
        commission.Busy+=active=>aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=wizardTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=
            alignmentTab.IsEnabled=eqTab.IsEnabled=hardwareTab.IsEnabled=!active;
        mixerEq.Writing+=measurement.ClearAlignment;
        mixerEq.Writing+=commission.Disarm;
        if (wizard!=null)
        {
            mixerEq.Writing+=wizard.Invalidate;
            wizard.Writing+=()=>
            {
                measurement.ClearAlignment();
                mainEq.Consume();
                subEq.Consume();
            };
            wizard.Busy+=active=>aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=benchTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=alignmentTab.IsEnabled=
                eqTab.IsEnabled=hardwareTab.IsEnabled=!active;
        }
        mixerEq.Busy+=active=>aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=benchTab.IsEnabled=wizardTab.IsEnabled=alignmentTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=eqTab.IsEnabled=!active;
        audio.Busy += active => aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=benchTab.IsEnabled=wizardTab.IsEnabled=measureTab.IsEnabled = hardwareTab.IsEnabled = !active;
        bool watchMixer = false;
        measurement.Busy += active =>
        {
            aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=benchTab.IsEnabled=wizardTab.IsEnabled=alignmentTab.IsEnabled = monitorTab.IsEnabled = eqTab.IsEnabled = hardwareTab.IsEnabled = !active;
            watchMixer = active && vm.Current.Device != null;
        };
        live.Busy += active => aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=wizardTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=
            alignmentTab.IsEnabled=eqTab.IsEnabled=hardwareTab.IsEnabled=benchTab.IsEnabled=!active;
        music.Busy += active => aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=wizardTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=
            alignmentTab.IsEnabled=eqTab.IsEnabled=hardwareTab.IsEnabled=benchTab.IsEnabled=liveTab.IsEnabled=!active;
        feedback.Busy+=active=>aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=benchTab.IsEnabled=
            wizardTab.IsEnabled=alignmentTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=eqTab.IsEnabled=hardwareTab.IsEnabled=!active;
        feedback.Writing+=()=>
        {
            measurement.ClearAlignment();
            wizard?.Invalidate();
            mainEq.Consume();
            subEq.Consume();
            commission.Disarm();
        };
        auto.Busy+=active=>aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=
            benchTab.IsEnabled=wizardTab.IsEnabled=alignmentTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=
            eqTab.IsEnabled=hardwareTab.IsEnabled=!active;
        auto.Writing+=()=>
        {
            measurement.ClearAlignment();
            wizard?.Invalidate();
            mainEq.Consume();
            subEq.Consume();
            commission.Disarm();
        };
        anti.Busy+=active=>aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=
            benchTab.IsEnabled=wizardTab.IsEnabled=alignmentTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=
            eqTab.IsEnabled=hardwareTab.IsEnabled=!active;
        anti.Writing+=()=>
        {
            measurement.ClearAlignment();
            wizard?.Invalidate();
            mainEq.Consume();
            subEq.Consume();
            commission.Disarm();
        };
        multi.Busy+=active=>aiTab.IsEnabled=bandTab.IsEnabled=stageTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=
            benchTab.IsEnabled=wizardTab.IsEnabled=alignmentTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=
            eqTab.IsEnabled=hardwareTab.IsEnabled=!active;
        stage.Busy+=active=>aiTab.IsEnabled=bandTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=
            benchTab.IsEnabled=wizardTab.IsEnabled=alignmentTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=
            eqTab.IsEnabled=hardwareTab.IsEnabled=!active;
        band.Busy+=active=>aiTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=
            benchTab.IsEnabled=wizardTab.IsEnabled=alignmentTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=
            eqTab.IsEnabled=hardwareTab.IsEnabled=!active;
        ai.Busy+=active=>bandTab.IsEnabled=stageTab.IsEnabled=multiTab.IsEnabled=antiTab.IsEnabled=autoTab.IsEnabled=feedbackTab.IsEnabled=assistantTab.IsEnabled=musicTab.IsEnabled=liveTab.IsEnabled=
            benchTab.IsEnabled=wizardTab.IsEnabled=alignmentTab.IsEnabled=monitorTab.IsEnabled=measureTab.IsEnabled=
            eqTab.IsEnabled=hardwareTab.IsEnabled=!active;
        multi.Writing+=()=>
        {
            measurement.ClearAlignment();
            wizard?.Invalidate();
            mainEq.Consume();
            subEq.Consume();
            commission.Disarm();
        };
        band.Writing+=()=>
        {
            measurement.ClearAlignment();
            wizard?.Invalidate();
            mainEq.Consume();
            subEq.Consume();
            commission.Disarm();
        };
        ai.Writing+=()=>
        {
            measurement.ClearAlignment();
            wizard?.Invalidate();
            mainEq.Consume();
            subEq.Consume();
            commission.Disarm();
        };
        var tabs = new TabControl { ItemsSource = new[] { wizardTab, monitorTab, measureTab, alignmentTab, eqTab, hardwareTab, benchTab, liveTab, musicTab, assistantTab, feedbackTab, autoTab, antiTab, multiTab, stageTab, bandTab, aiTab }, SelectedIndex = Environment.GetCommandLineArgs().Contains("--commission")?6:Environment.GetCommandLineArgs().Contains("--live")?7:Environment.GetCommandLineArgs().Contains("--music")?8:Environment.GetCommandLineArgs().Contains("--assistant")?9:Environment.GetCommandLineArgs().Contains("--feedback")?10:Environment.GetCommandLineArgs().Contains("--auto")?11:Environment.GetCommandLineArgs().Contains("--anti")?12:Environment.GetCommandLineArgs().Contains("--multi")?13:Environment.GetCommandLineArgs().Contains("--stage")?14:Environment.GetCommandLineArgs().Contains("--band")?15:16 };
        multi.Navigate+=p=>{mixerEq.SelectRoute(p);tabs.SelectedIndex=5;};
        anti.Navigate+=()=>{mixerEq.SelectRoute(anti.Destination);tabs.SelectedIndex=5;};
        auto.Navigate+=()=>{mixerEq.SelectRoute(auto.Destination);tabs.SelectedIndex=5;};
        foreach(var tab in tabs.Items.OfType<TabItem>()) tab.FontSize=13;
        feedback.Navigate+=()=>{mixerEq.SelectRoute(AutoEQ.Domain.SpeakerPath.MainLR);tabs.SelectedIndex=5;};
        assistant.Navigate+=()=>tabs.SelectedIndex=8;
        if(wizard!=null) wizard.Navigate+=index=>tabs.SelectedIndex=index;
        tabs.SelectionChanged+=(_,args)=> { if (args.Source==tabs) { if(tabs.SelectedItem!=aiTab)ai.Leave(); if(tabs.SelectedItem!=bandTab)band.Leave(); if(tabs.SelectedItem!=multiTab) multi.Leave(); if(tabs.SelectedItem!=antiTab) anti.Leave(); if(tabs.SelectedItem!=autoTab) auto.Leave(); if(tabs.SelectedItem!=feedbackTab) feedback.Leave(); wizard?.Invalidate(); commission.Disarm(); } };
        var syncPanel=new SyncPanel(folder);
        var connection=new Expander { Header="Kết nối bàn trộn", HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch,
            Content=new StackPanel { Spacing=8, Children={host,button,status,details,change,syncPanel} } };
        connection.PropertyChanged+=(_,e)=>{
            if(e.Property==Expander.IsExpandedProperty || e.Property==Control.IsVisibleProperty)syncPanel.Disarm();
        };
        var shell=new UnifiedShell(tabs,ai,connection);
        var halt=new Button{Content="Dừng ghi XR18",Background=Brushes.DarkRed};
        shell.Children.Insert(1,halt);
        halt.Click+=(_,_)=>{
            if(vm.Current.Device is not {} device)return;
            Xr18Connection.StopWrites(device);
            Render();
        };
        var window = new Window
        {
            Title="SoundMan AI   /   XR18    •    1.1.1", Width=1280, Height=850, MinWidth=960,
            Background=Brush.Parse("#0C141F"),
            Content=new ScrollViewer { Content=shell }
        };
        void Render()
        {
            bool blocked=vm.Current.Device is {} connected && Xr18Connection.WriteBlock(connected)!=null;
            halt.IsVisible=vm.Current.Device!=null;
            halt.IsEnabled=!blocked;
            halt.Content=blocked?"Đã khóa ghi • Kiểm tra trong Cài đặt":"Dừng ghi XR18";
            shell.Connection.Text=blocked?"⚠ Đã khóa ghi":vm.Current.Device==null?"○  Chưa kết nối":"●  "+vm.Current.Device.Name;
            if(vm.Running && vm.Current.Device==null)ai.NetworkStatus(vm.Current.Status);
            ai.Connect(vm.Current.Device);band.Connect(vm.Current.Device);
            multi.Connect(vm.Current.Device);
            anti.Connect(vm.Current.Device);
            auto.Connect(vm.Current.Device);
            feedback.Connect(vm.Current.Device);
            commission.Connect(vm.Current.Device);
            wizard?.Connect(vm.Current.Device);
            mixerEq.Connect(vm.Current.Device);
            if (watchMixer && vm.Current.Device == null) measurement.Stop();
            host.IsEnabled = !vm.Running;
            button.Content = vm.Running ? "Ngắt kết nối" : "Kết nối";
            status.Text = blocked?"Đã khóa ghi • "+Xr18Connection.WriteBlock(vm.Current.Device!)+" Kiểm tra bàn trộn rồi ngắt và kết nối lại.":vm.Current.Status;
            details.Text = vm.Current.Device is {} m ? $"{m.Name}   /   {m.Model}   /   Phiên bản {m.Firmware}   /   {m.Address}" : "";
            change.Text = vm.LastChange;
            syncPanel.Receive(vm.Current);
            if(vm.Current.Path is {} path)ai.ObserveFader(path,vm.Current.Values);
        }
        vm.PropertyChanged += (_, _) => Render();
        bool manual=false,searching=false;
        var life=new CancellationTokenSource();
        var discover=new Avalonia.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(8)};
        async Task Search()
        {
            if(searching || manual || vm.Running || ai.AutoBusy || tabs.SelectedIndex!=16 || life.IsCancellationRequested)return;
            searching=true;
            try
            {
                var devices=await AutoDiscovery.Find(life.Token,ai.LastMixer);
                if(manual || vm.Running || life.IsCancellationRequested)return;
                if(ai.AutoBusy || tabs.SelectedIndex!=16)
                {
                    ai.NetworkStatus(devices.Length==1?"XR18 · chưa kết nối":"Chưa kết nối XR18");
                    return;
                }
                if(devices.Length!=1)
                {
                    ai.NetworkStatus(devices.Length>1?"Nhiều XR18 · chọn IP trong Cài đặt":"Chưa tìm thấy XR18");
                    return;
                }
                if(host.IsFocused || !string.IsNullOrWhiteSpace(host.Text))return;
                host.Text=devices[0].Address;
                ai.NetworkStatus("Đang kết nối XR18");
                await vm.ToggleAsync(devices[0].Address);
            }
            catch(OperationCanceledException) when(life.IsCancellationRequested){}
            catch(Exception){ai.NetworkStatus("Chưa thấy XR18 trên LAN");}
            finally{searching=false;}
        }
        discover.Tick+=async (_,_)=>await Search();
        window.Opened+=async (_,_)=>{discover.Start();await Search();};
        window.Closed+=(_,_)=>{discover.Stop();life.Cancel();};
        button.Click += async (_, _) => { manual=true; if(vm.Running)syncPanel.Disconnect(); await vm.ToggleAsync(host.Text);if(!vm.Running)ai.NetworkStatus(vm.Current.Status); };
        bool waitingForAudio=false;
        window.Closing+=async (_,e)=>{
            if(!ai.SavingAudio)return;
            e.Cancel=true;
            if(waitingForAudio)return;
            waitingForAudio=true;ai.Stop();
            while(ai.SavingAudio)await Task.Delay(100);
            window.Close();
        };
        window.Closed += (_, _) => { syncPanel.Disconnect(); ai.Shutdown();band.Shutdown(); stage.Stop(); multi.Shutdown(); anti.Shutdown(); auto.Shutdown(); feedback.Stop(); music.Stop(); live.Stop(); commission.Disconnect(); wizard?.Stop(); mixerEq.Stop(); mainEq.Stop(); subEq.Stop(); measurement.Stop(); audio.Stop(); vm.Stop(); };
        var launchArgs=Environment.GetCommandLineArgs();
        if(launchArgs.Length>2 && launchArgs[1]=="--soundcheck")
            window.Opened+=(_,_)=>ai.LoadSoundcheck(launchArgs.Skip(2));
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape) { ai.Stop();band.Stop(); stage.Stop(); multi.Stop(); anti.Stop(); auto.Stop(); feedback.Stop(); music.Stop(); live.Stop(); commission.Stop(); wizard?.Stop(); measurement.Stop(); mixerEq.Stop(); }
        };
        Render();
        ((IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!).MainWindow = window;
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class Dashboard(IMixerConnection connection) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private CancellationTokenSource? stop;
    public bool Running => stop != null;
    public ConnectionEvent Current { get; private set; } = new("Đã ngắt kết nối");
    public string LastChange { get; private set; } = "";
    public void Stop() => stop?.Cancel();

    private void Update(ConnectionEvent item)
    {
        if(item.Values?.OfType<float>().Any(v=>!float.IsFinite(v))==true)return;
        Current = item;
        if (item.Device == null) LastChange = "";
        if (item.Path != null) LastChange = $"Cập nhật gần nhất   {item.Path}   {JsonSerializer.Serialize(item.Values)}";
        else Console.WriteLine(JsonSerializer.Serialize(new { Time = DateTimeOffset.UtcNow, item.Status, item.Device }));
        PropertyChanged?.Invoke(this, new(null));
    }

    public async Task ToggleAsync(string? input)
    {
        if (Running) { Stop(); return; }
        if (!IPAddress.TryParse(input, out var address) || input != address.ToString())
        {
            Update(new("Nhập địa chỉ IPv4 hợp lệ"));
            return;
        }
        using var source = new CancellationTokenSource();
        stop = source;
        try
        {
            await foreach (var item in connection.WatchAsync(address, source.Token))
                Update(item);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { Update(new("Đã ngắt kết nối")); }
        catch (ArgumentException e) { Update(new(e.Message)); }
        finally
        {
            stop = null;
            PropertyChanged?.Invoke(this, new(null));
        }
    }
}
