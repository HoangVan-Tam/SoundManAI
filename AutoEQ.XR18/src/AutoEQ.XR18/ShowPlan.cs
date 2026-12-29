using AutoEQ.Domain;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AutoEQ.XR18;

public sealed record ShowSong(string Name,Genre Genre,int Bpm,VoiceSpace Space,int Seconds)
{
    public void Validate()
    {
        if(string.IsNullOrWhiteSpace(Name)||Name.Length>80||Name.Any(char.IsControl)||!Enum.IsDefined(Genre)||
            !Enum.IsDefined(Space)|| Bpm!=0 && Bpm is <60 or >180 || Seconds!=0 && Seconds is <10 or >7200)
            throw new InvalidDataException("Nhập tên bài, BPM 60–180 và thời lượng 10–7200 giây. 0 là tự đo BPM hoặc chuyển bài thủ công.");
    }
    public override string ToString()=>$"{Name} • {Genre} • {(Bpm==0?"tự đo":Bpm+" BPM")} • {(Seconds==0?"thủ công":Seconds+" s")}";
}

public static class ShowPlan
{
    public static ShowSong[] Load(string file)
    {
        if(!File.Exists(file))return [];
        var songs=JsonSerializer.Deserialize<ShowSong[]>(File.ReadAllBytes(file));
        Validate(songs);
        return songs!;
    }
    static void Validate(ShowSong[]? songs)
    {
        if(songs==null || songs.Length>200 || songs.Any(s=>s==null))throw new InvalidDataException("Danh sách không hợp lệ hoặc vượt 200 bài.");
        foreach(var song in songs)song.Validate();
    }
    public static void Save(string file,ShowSong[] songs)
    {
        Validate(songs);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        var temp=file+"."+Guid.NewGuid()+".tmp";
        File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(songs));
        File.Move(temp,file,true);
    }
    // Only advance at a processing boundary. Never skip songs after a stalled measurement.
    public static int Advance(ShowSong[] songs,int index,double elapsed,bool enabled)
        =>enabled && index>=0 && index+1<songs.Length && songs[index].Seconds>0 && elapsed>=songs[index].Seconds?index+1:index;
}

public enum ShowIntent { Help,Stop,Next,Previous,Select,Lock,Levels,Feedback,Clarity,Reverb,Explain,Raise,Lower }
public record ShowCommand(ShowIntent Kind,int Channel=0,LiveControl Key=LiveControl.Fader)
{
    public bool Confirm=>Kind is ShowIntent.Next or ShowIntent.Previous or ShowIntent.Lock or ShowIntent.Raise or ShowIntent.Lower;
    public static ShowCommand Parse(string text)
    {
        string s=Regex.Replace(text.Normalize().Replace(", "," ").Trim().TrimEnd('.','?','!').ToLowerInvariant(),@"\s+"," ");
        if(s is "dừng" or "dừng ai" or "dừng toàn bộ ai" or "dừng tự động" or "dừng a i" or "dừng lại")return new(ShowIntent.Stop);
        if(s is "bài tiếp theo" or "chuyển bài" or "bài sau" or "qua bài tiếp theo")return new(ShowIntent.Next);
        if(s is "bài trước" or "quay lại bài trước")return new(ShowIntent.Previous);
        string[] numbers=["","một","hai","ba","bốn","năm","sáu","bảy","tám","chín","mười","mười một","mười hai","mười ba","mười bốn","mười lăm","mười sáu"];
        for(int i=1;i<=16;i++)
        foreach(var suffix in new[]{"kênh "+i,"kênh "+numbers[i],"micro "+i,"micro "+numbers[i]})
        {
            if(s=="chọn "+suffix)return new(ShowIntent.Select,i);
            if(s=="tăng "+suffix)return new(ShowIntent.Raise,i);
            if(s=="giảm "+suffix)return new(ShowIntent.Lower,i);
            if(s=="khóa fader "+suffix || s=="khóa âm lượng "+suffix)return new(ShowIntent.Lock,i);
            if(s=="khóa eq "+suffix)return new(ShowIntent.Lock,i,LiveControl.Eq);
            if(s=="khóa vang "+suffix)return new(ShowIntent.Lock,i,LiveControl.Fx);
        }
        if(s.Contains("hú")||s.Contains("rít"))return new(ShowIntent.Feedback);
        if(s.Contains("vang")||s.Contains("delay"))return new(ShowIntent.Reverb);
        if(s.Contains("rõ")||s.Contains("đục")||s.Contains("lấn"))return new(ShowIntent.Clarity);
        if(s.Contains("mức")||s.Contains("tín hiệu")||s.Contains("quá tải"))return new(ShowIntent.Levels);
        if(s.Contains("vì sao")||s.Contains("tại sao")||s.Contains("giải thích"))return new(ShowIntent.Explain);
        return new(ShowIntent.Help);
    }
}

public static class ShowCoach
{
    public static string Answer(ShowIntent question,BandSource? source,int points,string? why,string alert,string fx)
    {
        if(question==ShowIntent.Feedback)return alert+" • Nếu đang rít, hạ ngay đường loa gây hú trên mixer. Dừng AI không tắt loa.";
        if(question==ShowIntent.Help)return "Thử nói “chọn kênh hai”, “bài tiếp theo”, “khóa vang kênh một”, “giảm kênh một”, “dừng AI” hoặc hỏi “Vì sao giọng hát không rõ?”";
        if(question==ShowIntent.Explain)return string.IsNullOrWhiteSpace(why)?"Chưa có thao tác AI trên kênh này.":why;
        if(question==ShowIntent.Reverb)return (string.IsNullOrWhiteSpace(fx)?"Chưa có số đo FX.":fx)+" Nếu đuôi vang che lời, thử giảm FX Send của mic trước khi đổi FX dùng chung.";
        if(source==null)return "Chưa đo kênh này. Chọn kênh đang có tín hiệu rồi đo lại.";
        var s=source;
        string level=$"{s.Label} • {s.Kind.Name()} • trung bình {s.Level:F1}, đỉnh {s.Peak:F1} dBFS. ";
        if(s.Peak> -12)return level+"Đỉnh vượt ngưỡng dự phòng của AI. Kiểm tra Gain đầu vào trước khi tăng fader.";
        if(s.Level< -55)return level+"Tín hiệu quá nhỏ. Kiểm tra nguồn, dây và cổng USB.";
        if(question==ShowIntent.Levels)return level+"Đỉnh nằm trong mức dự phòng của AI.";
        if(points<8 || s.Kind==Instrument.Unknown)return level+"Chưa đủ dữ liệu để kết luận. Kiểm tra mic RTA và Main.";
        return level+(s.Excess>=3?$"Dư {s.Excess:F1} dB quanh {s.Tone.Hz} Hz. Thử giảm nhẹ dải này để {s.Tone.Why}, rồi nghe lại.":
            "Chưa thấy dải dư rõ rệt. Nghe thử giọng riêng và kiểm tra nhạc nền có lấn lời hay không.");
    }
}

// A round is one admitted mix cycle. Feedback protection runs independently.
public sealed class ShowBudget
{
    int remaining;
    public void Reset(int rounds)=>remaining=rounds switch{
        <0=>throw new ArgumentOutOfRangeException(nameof(rounds)),0=>-1,_=>rounds};
    public bool Admit(bool paused)
    {
        if(paused || remaining==0)return false;
        if(remaining>0)remaining--;
        return true;
    }
}
