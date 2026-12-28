using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly Button showLog=Small("Nhật ký AI",110);
    readonly CheckBox wholeMix=new(){Content="Tất cả kênh, Bus và FX chung"};
    readonly StackPanel logPanel=new(){IsVisible=false,Spacing=5},logRows=new();
    readonly TextBlock logStatus=Text(""),lockSummary=Text("");
    readonly ScrollViewer logScroll=new(){MaxHeight=252};
    AiAdjustment[]? renderedLog;

    static Grid HistoryRow(string[] values,IBrush[] colors)
    {
        var grid=new Grid{ColumnDefinitions=new("135,138,*,*,1.45*,105"),Margin=new(6,5)};
        for(int i=0;i<values.Length;i++)
        {
            var cell=Text(values[i]);
            cell.FontSize=13;
            cell.Foreground=colors[i];
            cell.Margin=new(4,2);
            Grid.SetColumn(cell,i);
            grid.Children.Add(cell);
        }
        return grid;
    }
    void BuildHistory()
    {
        showLog.Click+=(_,_)=>{
            logPanel.IsVisible=!logPanel.IsVisible;
            showLog.Content=logPanel.IsVisible?"Đóng nhật ký":"Nhật ký AI";
            RefreshHistory();
        };
        wholeMix.IsCheckedChanged+=(_,_)=>RefreshHistory();
        logPanel.Children.Add(Row(wholeMix,logStatus));
        logPanel.Children.Add(HistoryRow(["Bước / Đích","Thông số","Trước","Sau","Lý do AI chỉnh","Khóa hiện tại"],
            Enumerable.Repeat<IBrush>(Brushes.LightSkyBlue,6).ToArray()));
        logScroll.Content=logRows;
        logPanel.Children.Add(logScroll);
        logPanel.Children.Add(lockSummary);
        board.Children.Add(logPanel);
    }
    void RefreshHistory()
    {
        if(!logPanel.IsVisible)return;
        bool all=wholeMix.IsChecked==true;
        var rows=desk?.Adjustments(all?null:selected,(n,key)=>chosenLocks.Contains((n,key)))??[];
        string scope=all?"Toàn bàn":$"CH {selected:00} • {sources[selected-1].Text}";
        logStatus.Text=rows.Length==0?$"{scope}   /   Chưa có thay đổi trong phiên.":
            $"{scope}   /   {rows.Length} thay đổi • mới nhất ở trên";
        var held=chosenLocks.Where(x=>x.channel==selected).OrderBy(x=>x.key)
            .Select(x=>captions[(int)x.key]).ToArray();
        lockSummary.Text=$"CH {selected:00}   /   "+(held.Length==0?"Không khóa thông số AI.":"Đã khóa: "+string.Join(", ",held))+
            "   •   Mở mục Khóa thông số AI dưới bảng mixer để chỉnh.";
        // Keep the older rows mounted as new changes arrive during AI Live.
        var previous=renderedLog??[];
        int keep=0;
        while(keep<Math.Min(previous.Length,rows.Length) && previous[^(keep+1)]==rows[^(keep+1)])keep++;
        if(keep==previous.Length && keep==rows.Length)return;
        renderedLog=rows;
        while(logRows.Children.Count>keep)logRows.Children.RemoveAt(0);
        for(int i=rows.Length-keep-1;i>=0;i--)
        {
            var row=rows[i];
            string after=row.Verified?row.After:$"Mục tiêu {row.After}\nChưa xác minh";
            var grid=HistoryRow([$"#{row.Step}  {row.Target}",row.Parameter,row.Before,after,row.Reason,row.Locked?"Đã khóa":"Mở"],
                [Brushes.LightGray,Brushes.White,Brushes.LightGray,row.Verified?Brushes.Turquoise:Brushes.Gold,
                 Brushes.White,row.Locked?Brushes.Gold:Brushes.LightSkyBlue]);
            logRows.Children.Insert(0,new Border{Background=row.Step%2==1?BusBackground:Brushes.Transparent,Child=grid});
        }
        if(keep==0)logScroll.Offset=default;
    }
}
