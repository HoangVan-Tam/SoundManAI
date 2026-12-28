using AutoEQ.Application;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed class SyncPanel:StackPanel
{
    readonly ComboBox group=new(){Width=155},field=new(){Width=220};
    readonly Slider slider=new(){Width=300,Minimum=0};
    readonly TextBlock safety=new(){Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
    readonly TextBlock current=new(){Foreground=Brushes.Turquoise},proposal=new(),note=new(){TextWrapping=TextWrapping.Wrap};
    readonly Button read=new(){Content="Đọc lại"},send=new(){Content="Gửi một lần"},
        restore=new(){Content="Khôi phục"},keep=new(){Content="Giữ hiện tại"};
    readonly CheckBox allow=new(){Content="Đã tắt loa trên bàn thử và duyệt thay đổi này"};
    readonly string folder;
    Mixer? device;
    MixerSync? sync;
    bool painting,running,verified;
    static StackPanel Row(params Control[] controls)
    {
        var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=10};
        foreach(var c in controls){c.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(c);}
        return row;
    }
    public SyncPanel(string folder)
    {
        this.folder=folder;
        Spacing=8;
        Children.Add(new TextBlock{Text="Đồng bộ XR18   /   Theo dõi X AIR Edit",FontWeight=FontWeight.Bold});
        Children.Add(Row(group,field,read,current));
        Children.Add(Row(slider,proposal));
        Children.Add(Row(allow,send,restore,keep));
        Children.Add(safety);
        Children.Add(note);
        group.ItemsSource=SyncParameter.All.Select(p=>p.Group).Distinct().ToArray();
        group.SelectionChanged+=(_,_)=>{
            if(painting)return;
            painting=true;
            ListFields();
            field.SelectedIndex=0;
            painting=false;
            SelectField();
        };
        field.SelectionChanged+=(_,_)=>SelectField();
        slider.ValueChanged+=(_,_)=>{if(!painting){allow.IsChecked=false;UpdateButtons();}};
        allow.IsCheckedChanged+=(_,_)=>UpdateButtons();
        read.Click+=(_,_)=>Run(s=>s.Refresh(),"Đã đọc từ XR18.");
        send.Click+=(_,_)=>Run(s=>s.Apply((float)slider.Value,allow.IsChecked==true),"Đã xác minh. Giữ hoặc khôi phục trước khi chỉnh tiếp.");
        restore.Click+=(_,_)=>Run(s=>s.Restore(allow.IsChecked==true),"Đã xác minh khôi phục.");
        keep.Click+=(_,_)=>Run(s=>s.Keep(allow.IsChecked==true),"Đã giữ giá trị hiện tại và xóa bản lưu.");

        IsVisible=false;
    }
    public void Disarm()=>allow.IsChecked=false;
    void ListFields()=>field.ItemsSource=SyncParameter.All.Where(p=>p.Group==group.SelectedItem as string).Select(p=>p.Name).ToArray();
    void SelectField()
    {
        if(painting || running || sync==null || field.SelectedIndex<0)return;
        sync.Select(SyncParameter.All.Single(p=>p.Group==group.SelectedItem as string && p.Name==field.SelectedItem as string));
        verified=false;
        Run(s=>s.Refresh(),"Đang theo dõi thông số từ XR18.");
    }
    public void Disconnect()
    {
        sync?.Dispose();
        sync=null;device=null;
        running=verified=false;
        allow.IsChecked=false;
        IsVisible=false;
    }
    public void Receive(ConnectionEvent item)
    {
        if(item.Device!=device)
        {
            Disconnect();
            if(item.Device==null)return;
            device=item.Device;
            IsVisible=true;
            try
            {
                sync=new MixerSync(device,folder);
                painting=true;
                group.SelectedItem=sync.Parameter.Group;
                ListFields();
                field.SelectedItem=sync.Parameter.Name;
                painting=false;
                Run(s=>s.Refresh(),"Đã kết nối • chỉ đọc cho tới khi duyệt.");
            }
            catch(Exception e){current.Text=proposal.Text="";note.Text=e.Message;UpdateButtons();}
        }
        if(device!=null && Xr18Connection.WriteBlock(device)!=null){Disarm();UpdateButtons();}
        if(item.Path!=null && sync?.Observe(item.Path,item.Values)==true && !running)
        {
            note.Text="XR18 vừa cập nhật • đã bỏ đề xuất cũ.";
            Paint();
        }
    }
    async void Run(Func<MixerSync,Task> action,string success)
    {
        if(sync is not {} session || running)return;
        running=true;
        UpdateButtons();
        note.Text="Đang kiểm tra XR18…";
        try
        {
            await action(session);
            if(sync!=session)return;
            verified=true;
            note.Text=success;
        }
        catch(Exception e)
        {
            if(sync!=session)return;
            verified=false;
            note.Text=e.Message+" Hãy đọc lại.";
        }
        finally
        {
            if(sync==session){running=false;Paint();}
        }
    }
    void Paint()
    {
        if(sync==null)return;
        painting=true;
        allow.IsChecked=false;
        var p=sync.Parameter;
        current.Text=sync.Value is float value?$"{p.Path}   {p.Display(value)}":"Chưa đọc được";
        slider.Maximum=p.Maximum;
        slider.SmallChange=slider.TickFrequency=p.Integer?1:.001;
        slider.IsSnapToTickEnabled=p.Integer;
        slider.Value=sync.Value??0;
        painting=false;
        UpdateButtons();
    }
    void UpdateButtons()
    {
        bool idle=sync!=null && !running;
        string? block=device==null?null:Xr18Connection.WriteBlock(device);
        safety.Text=block!=null?$"Đã khóa ghi • {block} Kiểm tra bàn trộn và kết nối lại.":sync?.RecoveryStatus;
        safety.IsVisible=!string.IsNullOrEmpty(safety.Text);
        bool ready=idle && verified && sync?.Value!=null && block==null;
        bool pending=sync?.Pending!=null;
        group.IsEnabled=field.IsEnabled=idle && !pending;
        read.IsEnabled=idle;
        slider.IsEnabled=ready && !pending;
        bool changed=ready && (float)slider.Value!=sync!.Value;
        allow.IsEnabled=ready && (pending || changed);
        send.IsEnabled=allow.IsChecked==true && allow.IsEnabled && !pending;
        keep.IsVisible=restore.IsVisible=pending;
        keep.IsEnabled=allow.IsChecked==true && allow.IsEnabled && pending;
        restore.IsEnabled=keep.IsEnabled && sync?.CanRestore==true;
        if(sync==null)return;
        proposal.Text=sync.Pending is {} b?$"Bản lưu {sync.Parameter.Display(b.Before)}  →  {sync.Parameter.Display(b.Target)}":
            ready?$"Đề xuất   {sync.Parameter.Display((float)slider.Value)}":"Chỉ đọc";
    }
}
