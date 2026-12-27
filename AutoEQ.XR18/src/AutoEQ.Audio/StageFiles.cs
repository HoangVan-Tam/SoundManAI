using System.IO.Compression;
using System.Text.Json;
using System.Net;
namespace AutoEQ.Audio;

public sealed class StageFiles(string folder)
{
    public string Save(StageSession session)
    {
        session.Validate();
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,$"{session.Started:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        File.WriteAllBytes(path+".part",JsonSerializer.SerializeToUtf8Bytes(session));
        File.Move(path+".part",path);
        return path;
    }
    public string[] Files()=>Directory.Exists(folder)?Directory.GetFiles(folder,"*.json").OrderDescending().ToArray():[];
    public StageSession Load(string path)
    {
        var s=JsonSerializer.Deserialize<StageSession>(File.ReadAllBytes(path))??throw new IOException("Thiếu dữ liệu phiên.");
        s.Validate();return s;
    }
    public string Export(StageSession s)
    {
        s.Validate();
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,$"Buoi-dien-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.zip");
        using var zip=ZipFile.Open(path,ZipArchiveMode.Create);
        StreamWriter Entry(string file)=>new(zip.CreateEntry(file).Open());
        static string H(string value)=>WebUtility.HtmlEncode(value);
        using(var w=Entry("Bao-cao.html"))
        {
            w.Write("<!doctype html><html lang=vi><meta charset=utf-8><title>Buổi diễn • AutoEQ</title><style>body{font:17px/1.65 system-ui;color:#173541;margin:5%}table{border-collapse:collapse}td,th{padding:8px;border:1px solid #ccd}h1,h2{color:#066}</style>");
            w.Write($"<h1>{H(s.Title)}</h1><p>{s.Started:dd/MM/yyyy HH:mm:ss} • {H(s.Source)}</p><h2>Danh sách và mức cao nhất</h2>");
            foreach(var (input,i) in s.Inputs.Select((x,i)=>(x,i)))
                w.Write($"<p>{H(input.Label)} → {input.Destination} • {(s.Points.Count==0?"Chưa đo trực tiếp":s.Points.Max(p=>p.Peak[i]).ToString("F1")+" dBFS")}</p>");
            w.Write("<h2>Thử mic và âm lọt</h2><p>Mỗi hàng là mic được nói vào. Các cột tính theo dB so với đường dự kiến.</p><table><tr><th>Mic</th>");
            foreach(var input in s.Inputs)w.Write($"<th>USB {input.Usb}</th>");
            w.Write("<th>Kết quả</th></tr>");
            foreach(var t in s.Tests)
            {
                w.Write($"<tr><td>{s.Inputs[t.Index].Mic}</td>");
                for(int i=0;i<s.Inputs.Length;i++)w.Write($"<td>{t.Relative(i):F1}</td>");
                w.Write($"<td>{H(t.Check.Result)} • {H(t.Advice)} • nền {t.Noise:F1} / đỉnh {t.Peak:F1} dBFS</td></tr>");
            }
            w.Write("</table><h2>Nhật ký</h2>");
            foreach(var e in s.Events)w.Write($"<p>{H(e.ToString())}</p>");
            w.Write("<p>Mức số không phải mức âm tại tai. Không có bản ghi âm.</p></html>");
        }
        using(var w=Entry("Muc-theo-giay.csv"))
        {
            w.WriteLine("Giay,Mic,USB,Dinh_dBFS,RMS_dBFS");
            foreach(var p in s.Points)
                for(int i=0;i<s.Inputs.Length;i++)w.WriteLine(FormattableString.Invariant($"{p.Second},{s.Inputs[i].Mic},{s.Inputs[i].Usb},{p.Peak[i]:F2},{p.Rms[i]:F2}"));
        }
        using(var w=Entry("Phien.json"))w.Write(JsonSerializer.Serialize(s));
        return path;
    }
}
