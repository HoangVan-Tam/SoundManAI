namespace AutoEQ.XR18;
public static class VietnameseActions
{
    public static string Vi(this EqAction op) => op switch
    {
        EqAction.Apply => "Áp dụng", EqAction.Undo => "Hoàn tác", EqAction.Restore => "Khôi phục bản gốc",
        EqAction.Recover => "Phục hồi", EqAction.Recall => "Nạp hồ sơ", _ => throw new ArgumentOutOfRangeException(nameof(op))
    };
}
