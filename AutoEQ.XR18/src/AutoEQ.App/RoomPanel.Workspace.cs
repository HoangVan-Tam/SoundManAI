using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using AutoEQ.XR18;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    static readonly IBrush accent=Brush.Parse("#5BE2C2"),dim=Brush.Parse("#A1B3CA"),surface=Brush.Parse("#172231"),
        surface2=Brush.Parse("#223247"),selectedSurface=Brush.Parse("#173438"),lineBrush=Brush.Parse("#304255");
    readonly StackPanel mixerView=new(){Spacing=9},channelView=new(){Spacing=12},monitorView=new(){Spacing=10},
        stageView=new(){Spacing=10},mediaView=new(){Spacing=10},journalView=new(){Spacing=8},advancedView=new(){Spacing=10};
    readonly Button[] viewButtons=new Button[7];
    readonly TextBlock sourceBadge=Text(""),linkMode=Text("");
    readonly TextBlock[] readings=Enumerable.Range(0,5).Select(_=>Text("—")).ToArray();
    readonly Border[] topLines=new Border[16];
    bool advanced;
    int view;
    StackPanel[] Views=>[mixerView,channelView,monitorView,stageView,mediaView,journalView,advancedView];
    static Border PanelCard(Control child)=>new(){Child=child,Background=surface,CornerRadius=new(10),Padding=new(15)};
    static Button TabButton(string title)=>new(){Content=title,CornerRadius=new(6),Padding=new(12,7),
        HorizontalContentAlignment=HorizontalAlignment.Center,FontSize=13,FontWeight=FontWeight.SemiBold};
    void BuildViews()
    {
        var buttons=Row();buttons.Spacing=4;
        string[] names=["Bàn trộn","Kênh","Monitor","Buổi diễn","Thu & phát","Nhật ký","Tiện ích"];
        for(int i=0;i<names.Length;i++)
        {
            int index=i;
            var b=viewButtons[i]=TabButton(names[i]);buttons.Children.Add(b);
            b.Click+=(_,_)=>OpenView(index);
        }
        sourceBadge.FontWeight=FontWeight.Bold;sourceBadge.FontSize=12;
        var label=new Border{Background=surface2,Padding=new(12,6),CornerRadius=new(6),Child=sourceBadge,VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(label,Dock.Right);
        board.Children.Add(new DockPanel{Children={label,buttons}});
        foreach(var viewPanel in Views)
        {
            viewPanel.IsVisible=false;
            if(viewPanel==mixerView)board.Children.Add(viewPanel);
            else board.Children.Add(new ScrollViewer{Content=viewPanel,MaxHeight=520,
                HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,IsVisible=false});
        }
        var top=new DockPanel();
        stereo.Foreground=dim;stereo.FontSize=12;
        boardTitle.Foreground=dim;boardTitle.FontSize=12;
        first.Height=second.Height=32;
        first.CornerRadius=second.CornerRadius=new(6);
        var levels=Row(stereo);DockPanel.SetDock(levels,Dock.Right);
        top.Children.Add(levels);top.Children.Add(Row(first,second,destination,boardTitle));
        mixerView.Children.Add(top);
        var picker=Box(Enumerable.Range(1,16).Select(i=>$"CH {i:00}").ToArray(),0,110);
        picker.SelectionChanged+=(_,_)=>{if(picker.SelectedIndex>=0 && selected!=picker.SelectedIndex+1)Choose(picker.SelectedIndex+1);};
        channelView.PropertyChanged+=(_,e)=>{if(e.Property==IsVisibleProperty && channelView.IsVisible)picker.SelectedIndex=selected-1;};
        channelView.Children.Add(Row(picker,identityTitle,channelName,correction,applyIdentity));
        channelView.Children.Add(identityInfo);
        channelView.Children.Add(Row(groupPicker,members));
        channelView.Children.Add(gainDetail);
        stageView.Children.Add(openGuided);
        advancedView.Children.Add(learningPanel);
        stageView.Children.Add(nowPlaying);stageView.Children.Add(showPanel);
        var safety=Row(gainSummary,jumpHot);
        safety.Spacing=12;gainSummary.FontSize=12;
        journalView.Children.Add(resetGain);
        mixerView.Children.Add(safety);
        viewButtons[6].IsVisible=false;
    }
    void OpenView(int index)
    {
        if(index==6 && !advanced)index=0;
        if(view==3 && index!=3)CancelSpeech();
        view=index;
        var panels=Views;
        for(int i=0;i<panels.Length;i++)
        {
            bool visible=index==i;
            panels[i].IsVisible=visible;
            if(panels[i].Parent is ScrollViewer scroll)scroll.IsVisible=visible;
            viewButtons[i].Background=visible?surface2:Brushes.Transparent;
            viewButtons[i].Foreground=visible?accent:dim;
        }
        ViewExtras();
        logPanel.IsVisible=index==5;
        if(index==3)showPanel.IsExpanded=true;
        if(index==1)RefreshEditor();
        if(index==5)RefreshHistory();
    }
    void ViewExtras()
    {
        if(learnMix.Parent is Control prefs)prefs.IsVisible=!showing || (advanced && view==6);
        taste.IsVisible=!showing || (advanced && view==6);
        scores.IsVisible=!showing || view==5;
        if(history.Parent is ScrollViewer list)list.IsVisible=!showing || view==5;
    }
    readonly Slider selectedPan=new(){Minimum=-1,Maximum=1,Width=128,SmallChange=.05,TickFrequency=.05,IsSnapToTickEnabled=true};
    readonly TextBlock selectedPanLabel=Cell("",62);
    Control Inspector()
    {
        var content=new StackPanel{Spacing=10};
        focusTitle.FontSize=18;focusTitle.FontWeight=FontWeight.Bold;focusTitle.Foreground=accent;
        focusTitle.MaxLines=1;focusTitle.TextTrimming=TextTrimming.CharacterEllipsis;
        content.Children.Add(focusTitle);
        linkMode.FontSize=12;linkMode.Foreground=dim;content.Children.Add(linkMode);
        string[] labels=["Fader","FX Send","Ngưỡng nén","Ngưỡng Gate","EQ"];
        for(int i=0;i<labels.Length;i++)
        {
            var value=readings[i];value.FontWeight=FontWeight.SemiBold;
            DockPanel.SetDock(value,Dock.Right);
            var field=Text(labels[i]);field.Foreground=dim;
            content.Children.Add(new DockPanel{Children={value,field}});
        }
        selectedPan.ValueChanged+=(_,_)=>{
            if(updating || !Manual)return;
            console.Channels[selected-1].SetPan((float)selectedPan.Value);
            RefreshBoard();
        };
        selectedPan.DoubleTapped+=(_,_)=>{if(Manual)selectedPan.Value=0;};
        ToolTip.SetTip(selectedPan,"Cân bằng trái và phải • nhấn đúp để về giữa");
        content.Children.Add(Row(selectedPanLabel,selectedPan));
        var edit=TabButton("Chi tiết kênh");edit.HorizontalAlignment=HorizontalAlignment.Stretch;
        edit.Background=surface2;edit.Click+=(_,_)=>OpenView(1);
        content.Children.Add(edit);
        content.Children.Add(new Border{Height=1,Background=lineBrush});
        var title=Text("HOẠT ĐỘNG AI");title.FontSize=11;title.FontWeight=FontWeight.Bold;title.Foreground=accent;
        content.Children.Add(title);
        reason.FontSize=13;reason.LineHeight=18;reason.Foreground=Brush.Parse("#D5DFEE");
        content.Children.Add(new ScrollViewer{MaxHeight=82,Content=reason});
        var pane=PanelCard(content);pane.Margin=new Thickness(10,0,0,0);
        return pane;
    }
    void RefreshWorkspace()
    {
        sourceBadge.Text=observing?"SHADOW":player!=null?"WAV":Demo?"MÔ PHỎNG":mixer==null?"CHƯA KẾT NỐI":"XR18";
        sourceBadge.Foreground=Demo || observing?accent:Brushes.Gold;
        if(recorder!=null){sourceBadge.Text=recorder.Error==null?"●  ĐANG THU":"LỖI GHI ÂM";sourceBadge.Foreground=Brushes.Salmon;}
        linkMode.Text=chosenLocks.Contains((selected,LiveControl.Fader))?"Đã khóa fader với AI":
            Manual?"Kéo fader hoặc dùng ↑ ↓":"Fader chỉ đọc";
        var snap=desk?.Snapshot(selected);
        string Unit(string? n)=>string.IsNullOrWhiteSpace(n)?"—":double.TryParse(n,out _)?n+" dB":n;
        readings[0].Text=values[selected-1].Text;
        readings[1].Text=Unit(snap?.Fx);readings[2].Text=Unit(snap?.Compressor);readings[3].Text=Unit(snap?.Gate);readings[4].Text=EqualizerText(selected-1) is {Length:>0} eq?eq:"—";
        readings[4].MaxWidth=145;
        if(MonitorIndex>=0 && Demo && OneTouch)readings[0].Text="Bus "+(MonitorIndex+1)+" · "+values[selected-1].Text;
        ToolTip.SetTip(focusTitle,identityInfo.Text);
        if(view==5)RefreshHistory();
    }
}
