using AutoEQ.Domain;
using System.Text;
using System.Net;
using System.Text.RegularExpressions;
namespace AutoEQ.Calibration;

public sealed partial class ProfileStore
{
    public string CompareGroups(GroupRecord a,GroupRecord b)
    {
        if(!a.Report || !b.Report || a.Id==b.Id)throw new ArgumentException("Chọn hai phiên khác nhau.");
        var left=LoadGroup(a);var right=LoadGroup(b);
        var summary=new StringBuilder();
        summary.AppendLine($"A   {a}").AppendLine($"B   {b}");
        if(a.Name!=b.Name)summary.AppendLine("Khác chế độ hoặc thiết bị. Không dùng số lượt để đánh giá hiệu quả.");
        if(!left.Routes.OrderBy(r=>r.Mic).SequenceEqual(right.Routes.OrderBy(r=>r.Mic)))
            summary.AppendLine("Cấu hình mic, USB hoặc đích khác nhau.");
        if(left.Events.Length>=2048 || right.Events.Length>=2048)
            summary.AppendLine("Có thể thiếu phần đầu nhật ký.");
        static string Describe(GroupData data,int mic)
        {
            var route=data.Routes.SingleOrDefault(r=>r.Mic==mic);
            if(route==null)return "Không có trong nhóm";
            string key=$"Mic {mic:00}";
            var events=data.Events.Select(e=>Regex.Replace(e,@"^\d{2}:\d{2}:\d{2}\s+","")).ToArray();
            var hits=events.Where(e=>e.StartsWith("Nghi "+key+" • ")).ToArray();
            var cuts=events.Where(e=>e.StartsWith(key+" → ") && e.EndsWith(" • đã đọc lại")).ToArray();
            var ties=events.Count(e=>e.StartsWith(key+" • ") && e.Contains("chưa đủ chênh lệch"));
            string hz=string.Join(", ",hits.Select(e=>Regex.Match(e,@"\d+ Hz").Value).Distinct().Take(6));
            return $"USB {route.Usb:00} → {route.Path.Destination()}   |   nghi {hits.Length} {(hz==""?"":"("+hz+")")}   |   chưa rõ {ties}   |   ghi xác minh {cuts.Length}"+
                (cuts.Length==0?"":"\n       "+string.Join("\n       ",cuts));
        }
        foreach(int mic in left.Routes.Concat(right.Routes).Select(r=>r.Mic).Distinct().Order())
            summary.AppendLine($"Mic {mic:00}").AppendLine("   A   "+Describe(left,mic)).AppendLine("   B   "+Describe(right,mic));
        foreach(var (tag,data) in new[]{("A",left),("B",right)})
        {
            foreach(var e in data.Events.Where(e=>e.Contains("Đã trả và xác minh") || e.Contains("ghi dở") || e.Contains("Chưa trả được")))
                summary.AppendLine(tag+"   "+e);
        }
        return summary.Append("Đếm sự kiện có trong nhật ký, không tính theo thời lượng. Phiên trả EQ có thể chứa lại các sự kiện trước đó.").ToString();
    }
    public string ExportComparison(GroupRecord a,GroupRecord b,string folder)
    {
        var result=CompareGroups(a,b);
        Directory.CreateDirectory(folder);
        var path=Path.Combine(folder,$"So-sanh-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.html");
        File.WriteAllText(path,"<!doctype html><html lang=vi><meta charset=utf-8><title>AutoEQ • So sánh</title><style>body{margin:6%;color:#183745;font:17px system-ui}pre{white-space:pre-wrap;font:inherit;line-height:1.8}h1{color:#00665f}</style><h1>So sánh hai phiên nhiều mic</h1><pre>"+WebUtility.HtmlEncode(result)+"</pre></html>");
        return path;
    }
}
