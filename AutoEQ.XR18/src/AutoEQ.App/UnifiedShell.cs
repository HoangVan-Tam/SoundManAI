using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed class UnifiedShell : StackPanel
{
    public TextBlock Connection {get;}=new(){VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.LightSkyBlue,MaxWidth=165,TextTrimming=TextTrimming.CharacterEllipsis};

    public UnifiedShell(TabControl tabs,RoomPanel ai,Expander connection)
    {
        Margin=new Thickness(20,14);Spacing=12;
        var pages=tabs.Items.OfType<TabItem>().ToArray();
        foreach(var page in pages)
        {
            page.Width=page.Height=page.MinWidth=page.MinHeight=0;
            page.Margin=page.Padding=new Thickness(0);
            page.Focusable=false;
        }
        tabs.Padding=new Thickness(0);
        var expert=new CheckBox{Content="Chuyên gia"};
        var header=new DockPanel{LastChildFill=false};
        var nav=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};
        var controls=new StackPanel{Orientation=Orientation.Horizontal,Spacing=16,Children={Connection,expert}};
        DockPanel.SetDock(controls,Dock.Right);
        header.Children.Add(controls);
        header.Children.Add(new TextBlock{Text="SoundMan AI",FontWeight=FontWeight.Bold,FontSize=23,
            VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.Turquoise,Margin=new Thickness(0,0,32,0)});
        header.Children.Add(nav);
        var tools=new ComboBox{MinWidth=260};
        Children.Add(header);
        Children.Add(new Border{Background=Brush.Parse("#29394C"),Height=1});
        Children.Add(tools);Children.Add(connection);
        var viewport=new ScrollViewer{Content=tabs,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        Children.Add(viewport);
        void Fit(bool mixer)=>viewport.HorizontalScrollBarVisibility=mixer?Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled:Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        ai.HorizontalView=visible=>{if(tabs.SelectedIndex==16)Fit(visible);};

        int[][] groups=[[16,15,11,12,13],[1,2,3,8,7,9,10],[0,14],[16,6,4,5]];
        int[] simple=[1,4,2,2];
        string[] labels=["AI Live","Phân tích","Hồ sơ","Cài đặt"];
        int group=0;
        int[] available=[];
        bool syncing=false;
        void Sync()
        {
            syncing=true;
            int index=tabs.SelectedIndex;
            if(!groups[group].Contains(index))group=Array.FindIndex(groups,g=>g.Contains(index));
            if(Array.IndexOf(groups[group],index)>=simple[group])expert.IsChecked=true;
            bool advanced=expert.IsChecked==true;
            available=advanced?groups[group]:groups[group].Take(simple[group]).ToArray();
            tools.ItemsSource=available.Select(i=>i==16?(group==0?"Bàn trộn AI Live":"Cấu hình AI Live"):i==0?"Hiệu chuẩn và hồ sơ":pages[i].Header?.ToString()).ToArray();
            tools.SelectedIndex=Array.IndexOf(available,index);
            tools.IsVisible=available.Length>1;
            connection.IsVisible=group==3;
            for(int i=0;i<4;i++)((Button)nav.Children[i]).Background=i==group?Brush.Parse("#116962"):Brushes.Transparent;
            Fit(false);
            if(index==16)ai.ShowMixer(group==0,advanced);
            syncing=false;
        }
        void Open(int g,int index)
        {
            if(!pages[index].IsEnabled)return;
            group=g;
            if(tabs.SelectedIndex==index)Sync();
            else tabs.SelectedIndex=index;
            if(Parent is ScrollViewer scroll)scroll.Offset=default;
        }
        for(int i=0;i<4;i++)
        {
            int g=i;
            var button=new Button{Content=labels[i],Padding=new Thickness(17,9),CornerRadius=new CornerRadius(8)};
            button.Click+=(_,_)=>Open(g,groups[g][0]);
            nav.Children.Add(button);
        }
        tools.SelectionChanged+=(_,_)=>{if(!syncing && tools.SelectedIndex>=0)Open(group,available[tools.SelectedIndex]);};
        expert.IsCheckedChanged+=(_,_)=>{if(!syncing)Open(group,groups[group][0]);};
        tabs.SelectionChanged+=(_,e)=>{if(e.Source==tabs)Sync();};
        foreach(var page in pages)page.PropertyChanged+=(_,e)=>{
            if(e.Property==IsEnabledProperty)nav.IsEnabled=expert.IsEnabled=tools.IsEnabled=pages.All(p=>p.IsEnabled);
        };
        Sync();
    }
}
