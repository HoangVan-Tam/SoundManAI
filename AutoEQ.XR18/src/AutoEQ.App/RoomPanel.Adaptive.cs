using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    RoomReading? emptyRoom,currentRoom;
    readonly TextBlock roomSummary=Text(""),roomChange=Text(""),styleAdvice=Text(""),monitorAdvice=Text("");
    readonly Button saveEmpty=Small("Lưu mốc phòng trống",180);
    readonly CheckBox audience=new(){Content="Mô phỏng có khán giả"};
    readonly PersonalMonitor?[] monitorMembers=new PersonalMonitor?[6];
    readonly PersonalMonitor?[] previousProfiles=new PersonalMonitor?[6];
    readonly float[]?[] previousSends=new float[]?[6];
    readonly TextBox member=new(){Watermark="Tên thành viên",Width=150,MaxLength=32};
    readonly ComboBox preference=Box(["Nghe rõ mình","Thêm giọng hát","Thêm bộ nhịp"],0,155);
    readonly Button balanceBus=Small("Cân Monitor",125),undoBus=Small("Hoàn tác Bus",125);
    StackPanel monitorTools=null!;
    double[] monitorSignal=new double[16];

    void BuildAdaptive()
    {
        saveEmpty.Click+=(_,_)=>{if(currentRoom!=null){emptyRoom=currentRoom;UpdateComparison();}};
        audience.IsCheckedChanged+=(_,_)=>{if(Demo && lastFrame!=null)ObserveRoom(lastFrame,true);};
        journalView.Children.Add(styleAdvice);
        journalView.Children.Add(roomSummary);
        journalView.Children.Add(Row(saveEmpty,audience,roomChange));
        monitorTools=new StackPanel{Children={Row(member,preference,balanceBus,undoBus),monitorAdvice}};
        monitorView.Children.Add(monitorTools);
        destination.SelectionChanged+=(_,_)=>{
            if(MonitorIndex<0)return;
            var saved=monitorMembers[MonitorIndex];
            member.Text=saved?.Member??"";
            preference.SelectedIndex=(int)(saved?.Focus??MonitorFocus.Self);
            RefreshBoard();
        };
        balanceBus.Click+=(_,_)=>{
            int b=MonitorIndex;
            if(!Manual || b<0)return;
            var levels=monitorSignal.Select(x=>x>0?20*Math.Log10(x):-120).ToArray();
            if(levels[selected-1] is not (>=-55 and <=0))
            {monitorAdvice.Text="Cần tín hiệu trên kênh của thành viên. Hãy phát hoặc chơi thử.";return;}
            var plan=new PersonalMonitor(string.IsNullOrWhiteSpace(member.Text)?$"CH {selected:00}":member.Text.Trim(),
                selected,(MonitorFocus)preference.SelectedIndex);
            previousSends[b]=plan.Balance(console,b,Enumerable.Range(0,16).Select(i=>Identity(i).Role).ToArray(),levels);
            previousProfiles[b]=monitorMembers[b];
            monitorMembers[b]=plan;
            RefreshBoard();
        };
        undoBus.Click+=(_,_)=>{
            int b=MonitorIndex;
            if(!Manual || b<0 || previousSends[b] is not {} saved)return;
            for(int i=0;i<16;i++)console.SetSend(i,b,saved[i]);
            previousSends[b]=null;
            monitorMembers[b]=previousProfiles[b];
            member.Text=monitorMembers[b]?.Member??"";
            preference.SelectedIndex=(int)(monitorMembers[b]?.Focus??MonitorFocus.Self);
            RefreshBoard();
        };
    }

    void ObserveRoom(RoomFrame frame,bool demo)
    {
        bool full=audience.IsChecked==true;
        currentRoom=demo?(full?new(-8,-10,-14,175,3.1,.22):new(-7,-8,-8,175,5,.32)):frame.Acoustics;
        var hint=StyleHint.Detect(frame.Rows.Where(r=>r.Source.Level>=-55).Select(r=>r.Source.Kind),
            demo?100:frame.Environment?.Bpm??0);
        styleAdvice.Text=hint==null?"Chưa đủ dữ liệu gợi ý thể loại":$"Gợi ý {hint.Genre} • {hint.Advice}";
        UpdateComparison();
    }

    void UpdateComparison()
    {
        roomSummary.Text=(Demo?"Phòng mô phỏng":"USB Main / RTA")+" • "+(currentRoom?.Summary??"Chờ tín hiệu đủ tin cậy");
        roomChange.Text=emptyRoom!=null && currentRoom!=null?currentRoom.Compare(emptyRoom):"";
        saveEmpty.IsEnabled=currentRoom!=null;
    }

    void RefreshAdaptive(double[] signal)
    {
        monitorSignal=signal;
        audience.IsVisible=Demo && player==null && lastFrame!=null;
        roomSummary.IsVisible=styleAdvice.IsVisible=saveEmpty.IsVisible=roomChange.IsVisible=player==null && lastFrame!=null;
        monitorTools.IsVisible=Demo && OneTouch && MonitorIndex>=0;
        if(!monitorTools.IsVisible)return;
        balanceBus.IsEnabled=Manual;
        undoBus.IsEnabled=Manual && previousSends[MonitorIndex]!=null;
        var profile=monitorMembers[MonitorIndex];
        monitorAdvice.Text=$"Bus {MonitorIndex+1} • Kênh của bạn CH {selected:00} • Cân lại 16 Send mô phỏng"+
            (profile==null?"":$" • Đã cân cho {profile.Member} (CH {profile.Channel:00})");
    }
}
