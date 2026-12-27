namespace AutoEQ.Calibration;
public static class Vietnamese
{
    public static string ViStage(this string stage) => stage switch
    {
        "Saved" => "Đã lưu", "Compare" => "So sánh", "Analyze" => "Phân tích",
        _ => stage.Replace("Baseline ","Đo ban đầu ").Replace("Verify ","Đo kiểm ")
    };
    public static string Vi(this Operation value) => value switch
    {
        Operation.Apply => "áp dụng", Operation.Original => "khôi phục EQ gốc", _ => "nạp EQ đã lưu"
    };
}
