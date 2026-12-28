using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly ConsoleMix console=new();
    readonly Button[] mutes=new Button[16],soloButtons=new Button[16];
    readonly TextBlock[] panLabels=new TextBlock[16],outputMeters=new TextBlock[11];
    readonly ComboBox destination=Box(["Main LR","Monitor 1","Monitor 2","Monitor 3","Monitor 4","Monitor 5","Monitor 6"],0,135);
    readonly Expander outputs=new(){Header="Main LR   /   6 Monitor Bus   /   4 FX Return   •   Mức ước tính sau fader"};
    readonly TextBlock stereo=Text("");
    int MonitorIndex=>destination.SelectedIndex-1;
    bool Manual=>Demo && OneTouch && desk!=null && (active==null ? !desk.Pending : liveLocks);

    StackPanel ChannelControls(int i)
    {
        var channel=console.Channels[i];
        var mute=mutes[i]=Small("Mute",40);
        var solo=soloButtons[i]=Small("Solo",38);
        mute.Click+=(_,_)=>{channel.Mute=!channel.Mute;Choose(i+1);};
        solo.Click+=(_,_)=>{channel.Solo=!channel.Solo;Choose(i+1);};
        var pan=new Slider{Minimum=-1,Maximum=1,Value=0,Height=25,SmallChange=.05,TickFrequency=.05,IsSnapToTickEnabled=true};
        var label=panLabels[i]=Cell("Pan C",double.NaN);
        label.TextAlignment=Avalonia.Media.TextAlignment.Center;
        pan.ValueChanged+=(_,_)=>{
            if(updating || !Manual)return;
            channel.SetPan((float)pan.Value);
            Choose(i+1);
        };
        pan.DoubleTapped+=(_,_)=>pan.Value=0;
        var pair=Row(mute,solo);
        pair.Spacing=2;
        pair.HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Center;
        return new StackPanel{Children={pair,pan,label}};
    }

    void BuildOutputs()
    {
        destination.SelectionChanged+=(_,_)=>RefreshBoard();
        var grid=new UniformGrid{Columns=6,Rows=2};
        var masters=new[]{console.Main}.Concat(console.Buses).Concat(console.Returns).ToArray();
        for(int i=0;i<masters.Length;i++)
        {
            var strip=masters[i];
            string name=i==0?"Main LR":i<=6?$"Bus {i}":$"FX Return {i-6}";
            var level=Text("0 dB");
            var mute=Small("Mute",48);
            var slider=new Slider{Maximum=.75,Value=.75,SmallChange=.01};
            var meter=outputMeters[i]=Text("—");
            slider.ValueChanged+=(_,_)=>{
                strip.SetLevel((float)slider.Value);
                level.Text=LevelLabel(strip.Level);
                RefreshBoard();
            };
            mute.Click+=(_,_)=>{
                strip.Mute=!strip.Mute;
                mute.Background=strip.Mute?Brushes.Firebrick:Brushes.DarkSlateGray;
                RefreshBoard();
            };
            grid.Children.Add(new Border{Background=BusBackground,Margin=new(3),Padding=new(8),
                Child=new StackPanel{Children={Text(name),Row(mute,level),slider,meter}}});
        }
        outputs.Content=grid;
        board.Children.Add(outputs);
    }

    static string LevelLabel(float raw)=>raw==0?"−∞ dB":$"{BandLevels.Db(raw):0.#} dB";
    void MoveFader(int i,double value)
    {
        if(updating || !Manual)return;
        selected=i+1;
        if(MonitorIndex>=0)console.SetSend(i,MonitorIndex,(float)Math.Clamp(value,0,.75));
        else if(desk!.TakeFader(selected,(float)Math.Clamp(value,BandLevels.Raw(-45),.75)))
            chosenLocks.Add((selected,LiveControl.Fader));
        RefreshBoard();
    }

    void ShowOutputs(double[] signal)
    {
        if(!Demo || !OneTouch || desk==null)return;
        static string Meter(double x)=>x<=0?"−∞":$"{20*Math.Log10(x):0.#}";
        var mix=console.Measure(signal,MixSend);
        if(player is {} audition)
        {
            var peaks=audition.Peaks;
            mix.Left=peaks[16];
            mix.Right=peaks[17];
            if(!audition.Processed)Array.Clear(mix.FxReturns);
        }
        stereo.Text=$"{(console.Channels.Any(c=>c.Solo)?"SOLO":"LR")}  L {Meter(mix.Left)}   R {Meter(mix.Right)} dBFS";
        outputMeters[0].Text=$"L {Meter(mix.Left)}  R {Meter(mix.Right)}";
        for(int b=0;b<6;b++)outputMeters[b+1].Text=Meter(mix.Monitor[b])+" dBFS";
        for(int f=0;f<4;f++)outputMeters[f+7].Text=Meter(mix.FxReturns[f])+" dBFS";
    }
}
