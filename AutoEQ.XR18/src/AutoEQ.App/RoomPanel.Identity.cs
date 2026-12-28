using AutoEQ.Domain;
using AutoEQ.Audio;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    sealed record GroupStyle(string Label,IBrush Color,Geometry Symbol);
    static GroupStyle StyleFor(string label,string color,string path)=>new(label,Brush.Parse(color),Geometry.Parse(path));
    static readonly Dictionary<InstrumentGroup,GroupStyle> groupStyles=new()
    {
        [InstrumentGroup.Voice]=StyleFor("Giọng hát / MC","#55E0CF","M7 3 Q12 -2 17 3 L17 10 Q12 17 7 10 Z M4 8 H6 V11 Q12 20 18 11 V8 H20 V12 Q18 17 13 18 V21 H17 V23 H7 V21 H11 V18 Q6 17 4 12 Z"),
        [InstrumentGroup.Drums]=StyleFor("Bộ trống","#FFC35A","M2 8 H22 V11 H2 Z M3 12 H7 V19 H3 Z M9 12 H15 V19 H9 Z M17 12 H21 V19 H17 Z M2 20 H22 V22 H2 Z M4 1 L11 6 L9 7 L3 3 Z M20 1 L21 3 L15 7 L13 6 Z"),
        [InstrumentGroup.Strings]=StyleFor("Guitar / Bass","#AAB6FF","M2 14 Q3 11 7 11 Q7 6 12 8 L19 1 L23 5 L16 12 Q18 17 13 17 Q13 23 7 23 Q0 22 2 14 Z M7 15 H11 V19 H7 Z"),
        [InstrumentGroup.Keys]=StyleFor("Phím","#F2A9FF","M1 3 H23 V21 H1 Z M4 5 V14 H6 V5 Z M9 5 V14 H11 V5 Z M16 5 V14 H18 V5 Z"),
        [InstrumentGroup.Brass]=StyleFor("Kèn","#FF927B","M1 10 H12 L22 3 V21 L12 14 H1 Z M5 5 H7 V9 H5 Z M9 5 H11 V9 H9 Z"),
        [InstrumentGroup.Playback]=StyleFor("Nhạc nền","#A8E57B","M4 2 L22 12 L4 22 Z"),
        [InstrumentGroup.Unknown]=StyleFor("Chưa rõ","#A3B3C4","M2 10 H6 V14 H2 Z M10 10 H14 V14 H10 Z M18 10 H22 V14 H18 Z")
    };
    readonly string[] channelNames=Enumerable.Repeat("",16).ToArray();
    readonly PathIcon[] badges=new PathIcon[16];
    readonly TextBox channelName=new(){Width=174,MaxLength=ChannelIdentity.NameLimit,Watermark="Tên theo nhạc cụ"};
    readonly ComboBox correction=Box(Enum.GetValues<Instrument>().Select(k=>k==Instrument.Unknown?"AI tự nhận":k.Name()).ToArray(),0,158);
    readonly ComboBox groupPicker=Box(["Tất cả nhóm",..Enum.GetValues<InstrumentGroup>().Select(g=>groupStyles[g].Label)],0,170);
    readonly TextBlock identityTitle=Text(""),identityInfo=Text("");
    readonly Button applyIdentity=Small("Áp dụng",84);
    readonly StackPanel members=new(){Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=4};
    readonly Button[] shortcuts=new Button[16];
    int identityChannel;
    // Display only. Never reuse an earlier scan to authorize AI changes.
    readonly (Instrument role,InstrumentVote? vote)[] previousLabels=new (Instrument,InstrumentVote?)[16];
    void RememberLabels()
    {
        foreach(var row in lastFrame?.Rows??[])
        {
            int i=row.Source.Channel-1;
            if(i is >=0 and <16)previousLabels[i]=(row.Source.Kind,row.Vote);
        }
        foreach(var (n,result) in solos)
            previousLabels[n-1]=(inputs[n-1].kind.SelectedIndex==0?result.Role:result.Vote.Kind,result.Vote);
    }

    void BuildIdentity()
    {
        board.Children.Add(Row(groupPicker,identityTitle,channelName,correction,applyIdentity,showLog));
        board.Children.Add(members);
        board.Children.Add(identityInfo);
        for(int i=0;i<16;i++)
        {
            int ch=i+1;
            var button=shortcuts[i]=Small($"{ch:00}",42);
            button.Click+=(_,_)=>Choose(ch);
            members.Children.Add(button);
        }
        groupPicker.SelectionChanged+=(_,_)=>RefreshBoard();
        applyIdentity.Click+=(_,_)=>{
            if(active!=null || desk?.Pending==true || identityChannel!=selected)return;
            var input=inputs[selected-1];
            string alias=channelName.Text?.Trim()??"";
            if(!ChannelIdentity.ValidName(alias)){identityInfo.Text="Tên kênh không hợp lệ.";return;}
            if(correction.SelectedIndex<0)return;
            channelNames[selected-1]=alias;
            identityChannel=0;
            if(input.kind.SelectedIndex!=correction.SelectedIndex)
            {
                // Invalidate the scan, not the practice mixer or its manual faders.
                RememberLabels();
                applying=true;
                try{input.kind.SelectedIndex=correction.SelectedIndex;}
                finally{applying=false;}
                ClearCheck(keepLabels:true);
                consent.IsChecked=false;
                preview=lastFrame=null;
                peakFrame=null;
                watched=[];
                Enable();
            }
            RefreshBoard();
        };
    }

    ChannelIdentity Identity(int i)
    {
        var detected=solos.TryGetValue(i+1,out var solo)?solo.Role:
            lastFrame?.Rows.FirstOrDefault(r=>r.Source.Channel==i+1)?.Source.Kind??previousLabels[i].role;
        return ChannelIdentity.Resolve((Instrument)Math.Max(0,inputs[i].kind.SelectedIndex),detected,channelNames[i]);
    }

    void PaintIdentity(int i,ChannelIdentity identity)
    {
        var style=groupStyles[identity.Group];
        badges[i].Data=style.Symbol;
        badges[i].Foreground=sources[i].Foreground=style.Color;
        sources[i].Text=identity.Name;
        ToolTip.SetTip(sources[i],$"{identity.Name} • {identity.Role.Name()} • {style.Label}");
        shortcuts[i].IsVisible=groupPicker.SelectedIndex==(int)identity.Group+1;
        shortcuts[i].Foreground=style.Color;
        shortcuts[i].Background=i+1==selected?Brushes.Teal:BusBackground;
        ToolTip.SetTip(shortcuts[i],identity.Name);
    }

    void RefreshIdentity()
    {
        int i=selected-1;
        var id=Identity(i);
        var style=groupStyles[id.Group];
        identityTitle.Text=$"CH {selected:00}   /   {style.Label}";
        identityTitle.Foreground=style.Color;
        if(identityChannel!=selected)
        {
            identityChannel=selected;
            channelName.Text=channelNames[i];
            correction.SelectedIndex=inputs[i].kind.SelectedIndex;
        }
        bool idle=active==null && desk?.Pending!=true;
        channelName.IsEnabled=correction.IsEnabled=applyIdentity.IsEnabled=idle;
        members.IsVisible=groupPicker.SelectedIndex>0 && shortcuts.Any(s=>s.IsVisible);
        var vote=solos.TryGetValue(selected,out var solo)?solo.Vote:
            lastFrame?.Rows.FirstOrDefault(r=>r.Source.Channel==selected)?.Vote;
        var ai=vote is {} v?$"AI nhận diện {v.Kind.Name()} ({v.Score:P0})":
            previousLabels[i].vote is {} old?$"AI lần trước {old.Kind.Name()} ({old.Score:P0})":"Chưa có kết quả AI";
        var state=inputs[i].kind.SelectedIndex>0?"Đã chọn tay":"Tự động";
        string hint=!idle?"Dừng và xử lý lịch sử để sửa.":inputs[i].use.IsChecked!=true?"Kênh chưa được chọn quét.":"Vai trò áp dụng khi quét lại.";
        identityInfo.Text=$"{ai}   •   {state}   •   {id.Role.Name()}   •   {hint}";
        if(groupPicker.SelectedIndex>0 && !members.IsVisible)identityInfo.Text="Nhóm chưa có kênh.   "+identityInfo.Text;
    }
}
