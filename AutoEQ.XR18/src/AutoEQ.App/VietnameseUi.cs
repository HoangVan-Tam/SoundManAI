using System.Globalization;
namespace AutoEQ.App;
internal static class VietnameseUi
{
    public static string ViCommand(this string command) => command switch
    {
        "read"=>"đọc EQ","save"=>"lưu bản gốc","review"=>"xem trước","commit"=>"ghi EQ",
        "quiet"=>"thu nền","signal"=>"thu nguồn riêng","compare"=>"đối chiếu","trial"=>"thử EQ", _=>command
    };
    public static bool TryNumber(string? input,out double n) =>
        double.TryParse(input?.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out n) && double.IsFinite(n);
    public static double Number(string? input) => TryNumber(input,out var n) ? n : throw new FormatException("Hãy nhập số hợp lệ, ví dụ 0,5.");
}
