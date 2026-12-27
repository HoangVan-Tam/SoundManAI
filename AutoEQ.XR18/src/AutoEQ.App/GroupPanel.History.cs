using AutoEQ.Calibration;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class GroupPanel
{
    private readonly TextBox groupName=new(){Watermark="Tên nhóm, ví dụ Sân khấu A",Width=240,MaxLength=60};
    private readonly ComboBox saved=new(){Width=290},reports=new(){Width=345};
    private readonly Button save=new(){Content="Lưu cấu hình"},load=new(){Content="Nạp vào mô phỏng"},
        listen=new(){Content="Chỉ nghe • không ghi"},show=new(){Content="Xem phiên"},export=new(){Content="Xuất HTML"};
    private readonly TextBlock fileInfo=Label(""),history=Label("");
    private readonly List<string> timeline=[];
    private readonly string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AutoEQ");
    private ProfileStore? store;
    private bool listening;
    private void HistoryControls()
    {
        Children.Add(Label("CẤU HÌNH NHÓM    /    chỉ lưu cách ghép mic, USB và đích EQ"));
        Children.Add(Row(groupName,save,saved,load,listen));
        Children.Add(Label("LỊCH SỬ PHIÊN    /    chỉ lưu sự kiện trên máy, không lưu âm thanh"));
        Children.Add(Row(reports,show,export));
        fileInfo.Foreground=Brushes.Gold;
        Children.Add(fileInfo);CheckControls();Children.Add(history);
        Attempt(()=>{
            store=new ProfileStore(folder);
            Refresh(false);Refresh(true);
        });
        listen.Click+=async (_,_)=>await Run("listen");
        save.Click+=(_,_)=>Attempt(()=>{
            var item=store!.SaveGroup(groupName.Text??"",lines.Select(l=>l.Route).ToArray());
            Refresh(false,item);
            fileInfo.Text="Đã lưu bản mới • "+item;
        });
        load.Click+=(_,_)=>Attempt(()=>{
            if(saved.SelectedItem is not GroupRecord record || active!=null || group!=null)return;
            var data=store!.LoadGroup(record);
            mode.SelectedIndex=0;
            Reset();
            lines.Clear();rows.Children.Clear();
            foreach(var r in data.Routes)
            {
                Append();
                lines[^1].Mic.SelectedIndex=r.Mic-1;
                lines[^1].Usb.SelectedIndex=r.Usb-1;
                lines[^1].Target.SelectedIndex=r.Bus;
            }
            groupName.Text=record.Name;
            fileInfo.Text="Đã nạp vào mô phỏng. Kiểm tra lại từng dòng trước khi dùng thật.";
        });
        show.Click+=(_,_)=>Attempt(()=>{
            if(reports.SelectedItem is not GroupRecord item)return;
            var data=store!.LoadGroup(item);
            history.Text=item+"\n"+string.Join("    |    ",data.Routes.Select(r=>$"Mic {r.Mic:00} / USB {r.Usb:00} → {r.Path.Destination()}"))
                +"\n"+string.Join("\n",data.Events);
        });
        export.Click+=(_,_)=>Attempt(()=>{
            if(reports.SelectedItem is GroupRecord item)
                fileInfo.Text="Đã xuất • "+store!.ExportGroup(item,Path.Combine(folder,"Bao-cao"));
        });
        saved.SelectionChanged+=(_,_)=>Enable();
        reports.SelectionChanged+=(_,_)=>{history.Text="";Enable();};
    }
    private void Attempt(Action op)
    {
        try{op();}catch(Exception e){fileInfo.Text="Lỗi dữ liệu trên máy • "+e.Message;}
    }
    private void Refresh(bool report,GroupRecord? pick=null)
    {
        var box=report?reports:saved;
        var list=store!.Groups(report);
        box.ItemsSource=list;
        box.SelectedItem=pick??list.FirstOrDefault();
        if(report)
        {
            second.ItemsSource=list;
            second.SelectedItem=list.FirstOrDefault(r=>!Equals(r,box.SelectedItem));
        }
    }
    private void Archive(string op,MicRoute[] routes)
    {
        Attempt(()=>{
            if(store==null)throw new IOException("Không lưu được lịch sử.");
            var label=(Demo?"Mô phỏng":$"XR18 • {mixer?.Address??owner?.Address}")+
                (op=="listen"?" • chỉ nghe":op=="restore"?" • trả EQ":" • tự động");
            var item=store.SaveGroup(label,routes,timeline.ToArray());
            Refresh(true,item);
            fileInfo.Text="Đã lưu nhật ký • "+item;
        });
    }
}
