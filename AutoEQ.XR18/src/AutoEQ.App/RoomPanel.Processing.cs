using AutoEQ.XR18;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly ChannelProcessing[] processing=Enumerable.Range(0,16).Select(_=>new ChannelProcessing()).ToArray();
    readonly Button openEditor=Small("Chỉnh kênh",100),resetEditor=Small("Đặt lại kênh",104);
    readonly StackPanel editor=new(){Spacing=5};
    readonly TextBlock editTitle=Text(""),axis=Text(""),editHint=Text("");
    readonly Button[] pages=new Button[4],bands=new Button[4];
    readonly Slider[] knobs=new Slider[4];
    readonly TextBlock[] labels=new TextBlock[4];
    readonly ResponsePlot response=new();
    readonly StackPanel bandRow=new(){Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=5};
    int page,band;
    bool editing,loadingEditor;
    ChannelProcessing CurrentStrip=>processing[selected-1];
    float MixSend(int channel,int slot)=>processing[channel-1].Send(slot-1,desk?.PracticeFxSend(channel,slot)??0);

    void BuildEditor()
    {
        response.SelectBand=i=>{band=i;RefreshEditor();};
        response.Edit=(index,value)=>{
            if(Manual)knobs[index].Value=Math.Clamp(value,knobs[index].Minimum,knobs[index].Maximum);
        };
        openEditor.Click+=(_,_)=>{editing=!editing;RefreshBoard();};
        var header=Row(editTitle);
        string[] names=["EQ","Compressor","Gate","FX Send"];
        var controls=new StackPanel{Spacing=3,Width=285};
        for(int i=0;i<4;i++)
        {
            int k=i;
            pages[i]=Small(names[i],105);
            pages[i].Click+=(_,_)=>{page=k;RefreshEditor();};
            header.Children.Add(pages[i]);
            bands[i]=Small($"Dải {i+1}",64);
            bands[i].Click+=(_,_)=>{band=k;RefreshEditor();};
            bandRow.Children.Add(bands[i]);
            labels[i]=Text("");
            knobs[i]=new Slider{Height=26,IsSnapToTickEnabled=true};
            knobs[i].ValueChanged+=(_,_)=>EditValue(k);
            controls.Children.Add(labels[i]);
            controls.Children.Add(knobs[i]);
        }
        resetEditor.Click+=(_,_)=>{
            if(!Manual || active!=null)return;
            processing[selected-1]=new();
            RefreshBoard();
        };
        header.Children.Add(resetEditor);
        editor.Children.Add(header);
        editor.Children.Add(Row(new StackPanel{Spacing=4,Children={response,axis}},controls));
        editor.Children.Add(bandRow);
        editor.Children.Add(editHint);
        board.Children.Add(editor);
    }

    void RefreshEditor()
    {
        openEditor.IsVisible=Demo && OneTouch;
        editor.IsVisible=editing && openEditor.IsVisible;
        openEditor.Content=editor.IsVisible?"Đóng chỉnh": "Chỉnh kênh";
        if(!editor.IsVisible)return;
        loadingEditor=true;
        editTitle.Text=$"CH {selected:00}   /   Mô phỏng";
        resetEditor.IsEnabled=Manual && active==null;
        bandRow.IsVisible=page==0;
        for(int i=0;i<4;i++)
        {
            pages[i].Background=i==page?Brushes.Teal:BusBackground;
            bands[i].Background=i==band?Brushes.Teal:BusBackground;
            labels[i].IsVisible=knobs[i].IsVisible=false;
        }
        void Param(int i,string name,double min,double max,double step,double value,string units="")
        {
            var knob=knobs[i];
            labels[i].IsVisible=knob.IsVisible=true;
            labels[i].Text=$"{name}    {value:0.##}{units}";
            knob.IsEnabled=Manual;
            if(knob.Minimum>max)knob.Minimum=min;
            knob.Maximum=max;
            knob.Minimum=min;
            knob.SmallChange=knob.TickFrequency=step;
            knob.Value=value;
        }
        var p=CurrentStrip;
        var eq=p.Band(band);
        switch(page)
        {
            case 0:
                Param(0,"Tần số",20,20000,1,eq.Hz," Hz");
                Param(1,"Gain",-6,2,.1,eq.Gain," dB");
                Param(2,"Q",.5,8,.1,eq.Q);
                axis.Text="20 Hz                 100                  1k                    10k     20k Hz    •    −24 … +8 dB";
                break;
            case 1:
                Param(0,"Ngưỡng",-60,0,1,p.Threshold," dB");
                Param(1,"Tỉ lệ",1,20,.1,p.Ratio," : 1");
                Param(2,"Bù mức",0,12,.5,p.Makeup," dB");
                axis.Text="Vào −80 … 0 dB    •    Ra −80 … +12 dB";
                break;
            case 2:
                Param(0,"Ngưỡng",-80,0,1,p.GateThreshold," dB");
                Param(1,"Mức giảm",0,60,1,p.Range," dB");
                axis.Text="Vào −80 … 0 dB    •    Ra −140 … 0 dB";
                break;
            default:
                for(int i=0;i<4;i++)
                {
                    float raw=MixSend(selected,i+1);
                    Param(i,$"FX {i+1}   {LevelLabel(raw)}   /",0,.75,.001,raw);
                }
                axis.Text="FX 1                        FX 2                        FX 3                        FX 4     •    −90 … 0 dB";
                break;
        }
        editHint.Text=Manual?"Kéo trên đồ thị hoặc chỉnh thanh trượt. Chỉnh tay sẽ khóa AI. Đặt lại kênh giữ các khóa AI.":"Chỉ xem • kết thúc phiên và xử lý lịch sử để chỉnh.";
        if(Manual && page is 1 or 2)editHint.Text="Kéo ngang để chỉnh ngưỡng. Dùng thanh trượt để chỉnh các thông số khác. Chỉnh tay sẽ khóa AI.";
        response.DrawCurve(page,band,p,i=>MixSend(selected,i+1));
        loadingEditor=false;
    }

    void EditValue(int index)
    {
        if(loadingEditor || !Manual)return;
        var key=page switch{
            0=>LiveControl.Eq,
            1=>index switch{0=>LiveControl.CompThreshold,1=>LiveControl.Ratio,_=>LiveControl.Makeup},
            2=>index==0?LiveControl.GateThreshold:LiveControl.Range,
            _=>LiveControl.Fx};
        if(!chosenLocks.Contains((selected,key)))
        {
            if(active!=null && desk?.TryLock(selected,key)!=true)
            {
                RefreshEditor();
                editHint.Text="AI đang ghi, thử lại sau.";
                return;
            }
            chosenLocks.Add((selected,key));
        }
        var p=CurrentStrip;
        double v=knobs[index].Value;
        switch(page)
        {
            case 0:
                var eq=p.Band(band);
                p.SetBand(band,index switch{0=>eq with{Hz=v},1=>eq with{Gain=v},_=>eq with{Q=v}});
                break;
            case 1:p.SetCompressor(knobs[0].Value,knobs[1].Value,knobs[2].Value);break;
            case 2:p.SetGate(knobs[0].Value,knobs[1].Value);break;
            case 3:p.SetSend(index,(float)v);break;
        }
        RefreshBoard();
    }
}
