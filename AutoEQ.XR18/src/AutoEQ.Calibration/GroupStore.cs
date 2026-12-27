using AutoEQ.XR18;
using System.Text.Json;
using System.Net;

namespace AutoEQ.Calibration;

public sealed record GroupRecord(Guid Id,string Name,DateTimeOffset Created,bool Report)
{
    public override string ToString()=>$"{Created.LocalDateTime:dd/MM HH:mm:ss} • {Name}";
}
public sealed record GroupData(MicRoute[] Routes,string[] Events);
public sealed partial class ProfileStore
{
    private void EnsureGroups()
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="CREATE TABLE IF NOT EXISTS mic_groups(id TEXT PRIMARY KEY,title TEXT NOT NULL,created TEXT NOT NULL,report INTEGER NOT NULL,data TEXT NOT NULL)";
        cmd.ExecuteNonQuery();
    }

    public GroupRecord SaveGroup(string name,MicRoute[] routes,string[]? events=null)
    {
        MicRoute.Validate(routes);
        name=name.Trim();
        if(name.Length is <1 or >120 || name.Any(char.IsControl))throw new ArgumentException("Nhập tên từ 1 đến 120 ký tự.");
        EnsureGroups();
        var record=new GroupRecord(Guid.NewGuid(),name,DateTimeOffset.UtcNow,events!=null);
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="INSERT INTO mic_groups VALUES($id,$name,$time,$report,$data)";
        cmd.Parameters.AddWithValue("$id",record.Id.ToString());
        cmd.Parameters.AddWithValue("$name",name);
        cmd.Parameters.AddWithValue("$time",record.Created.ToString("O"));
        cmd.Parameters.AddWithValue("$report",record.Report);
        cmd.Parameters.AddWithValue("$data",JsonSerializer.Serialize(new GroupData(routes,events??[])));
        cmd.ExecuteNonQuery();
        return record;
    }

    public GroupRecord[] Groups(bool report)
    {
        EnsureGroups();
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT id,title,created FROM mic_groups WHERE report=$report ORDER BY created DESC";
        cmd.Parameters.AddWithValue("$report",report);
        using var rows=cmd.ExecuteReader();
        var result=new List<GroupRecord>();
        while(rows.Read())result.Add(new(Guid.Parse(rows.GetString(0)),rows.GetString(1),DateTimeOffset.Parse(rows.GetString(2)),report));
        return result.ToArray();
    }

    public GroupData LoadGroup(GroupRecord item)
    {
        using var db=Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT data FROM mic_groups WHERE id=$id AND report=$report";
        cmd.Parameters.AddWithValue("$id",item.Id.ToString());
        cmd.Parameters.AddWithValue("$report",item.Report);
        if(cmd.ExecuteScalar() is not string text || JsonSerializer.Deserialize<GroupData>(text) is not {} data)
            throw new IOException("Không tìm thấy bản lưu của nhóm.");
        MicRoute.Validate(data.Routes);
        return data;
    }

    public string ExportGroup(GroupRecord item,string folder)
    {
        if(!item.Report)throw new ArgumentException("Chọn một phiên trong lịch sử.");
        var data=LoadGroup(item);
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,$"AutoEQ-{item.Created.LocalDateTime:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.html");
        var html=new System.Text.StringBuilder("<!doctype html><html lang=vi><meta charset=utf-8><title>AutoEQ • Nhật ký nhóm</title><style>body{font:17px/1.6 system-ui;margin:5% auto;max-width:960px;color:#173441;padding:20px}h1{color:#00665f}table{width:100%;text-align:left}th,td{padding:8px;border-bottom:1px solid #bcc}li{margin-bottom:6px}</style><h1>AutoEQ XR18 • Nhật ký nhóm</h1>");
        html.Append($"<p>{WebUtility.HtmlEncode(item.ToString())}</p><table><tr><th>Mic</th><th>USB</th><th>Đích dự kiến</th></tr>");
        foreach(var r in data.Routes)html.Append($"<tr><td>{r.Mic:00}</td><td>{r.Usb:00}</td><td>{(r.Bus==0?$"EQ mic {r.Mic:00}":$"Bus {r.Bus}")}</td></tr>");
        html.Append("</table><h2>Diễn biến theo thời gian</h2><ol>");
        foreach(string e in data.Events)html.Append($"<li>{WebUtility.HtmlEncode(e)}</li>");
        html.Append("</ol><p>Nhận diện là ước đoán. Đọc lại EQ xác minh thông số, không chứng minh tiếng hú đã hết.</p></html>");
        File.WriteAllText(path,html.ToString());
        return path;
    }
}
