using AutoEQ.XR18;
using Xunit;
namespace AutoEQ.Calibration.Tests;

public sealed class GroupStoreTests:IDisposable
{
    private readonly string folder=Directory.CreateTempSubdirectory("group-test-").FullName;
    private static readonly MicRoute[] Routes=[new(3,16,0),new(5,12,6)];
    public void Dispose()=>Directory.Delete(folder,true);
    [Fact]
    public void StoredMappingsSurviveReloadAndDoNotOverwrite()
    {
        var store=new ProfileStore(folder);
        var a=store.SaveGroup("Sân khấu A",Routes);
        store.SaveGroup("Sân khấu A",Routes);
        var second=new ProfileStore(folder);
        Assert.Equal(2,second.Groups(false).Length);
        Assert.Equal(Routes,second.LoadGroup(a).Routes);
        Assert.Empty(second.Groups(true));
        Assert.Throws<ArgumentException>(()=>store.ExportGroup(a,folder));
        Assert.Throws<ArgumentException>(()=>store.SaveGroup(" ",Routes));
        Assert.Throws<ArgumentException>(()=>store.SaveGroup("Trùng",[Routes[0],Routes[0]]));
    }

    [Fact]
    public void ReportEscapesMarkupAndKeepsOrder()
    {
        var store=new ProfileStore(folder);
        store.SaveGroup("Nhật ký",Routes,["Đầu <script>","Sau & cuối"]);
        var r=Assert.Single(store.Groups(true));
        Assert.Empty(store.Groups(false));
        var html=File.ReadAllText(store.ExportGroup(r,folder));
        Assert.Contains("&lt;script&gt;",html);
        Assert.DoesNotContain("<script>",html);
        Assert.Contains("Bus 6",html);
        Assert.True(html.IndexOf("&lt;",StringComparison.Ordinal)<html.IndexOf("&amp;",StringComparison.Ordinal));
    }

    [Fact]
    public void CompareSeparatesSuspicionsFromVerifiedCuts()
    {
        var s=new ProfileStore(folder);
        var a=s.SaveGroup("A",Routes,["09:20:00    Nghi Mic 03 • 1000 Hz • chỉ nghe, giữ nguyên"]);
        var b=s.SaveGroup("B",Routes,["Mic 05 → Bus 6 • 800 Hz • -1,0 dB • đã đọc lại","Mic 03 • 1000 Hz • chưa đủ chênh lệch, giữ nguyên."]);
        var comparison=s.CompareGroups(a,b);
        Assert.Contains("nghi 1 (1000 Hz)",comparison);
        Assert.Contains("chưa rõ 1   |   ghi xác minh 0",comparison);
        Assert.Contains("ghi xác minh 1",comparison);
        Assert.Contains("Bus 6 • 800 Hz",comparison);
        Assert.Throws<ArgumentException>(()=>s.CompareGroups(a,a));
    }

    [Fact]
    public void CompareTracksChangedRoutesAndEscapesNames()
    {
        var s=new ProfileStore(folder);
        var a=s.SaveGroup("<A>",Routes,[]);
        var b=s.SaveGroup("B",[new(2,16,0),new(5,11,6)],[]);
        var html=File.ReadAllText(s.ExportComparison(a,b,folder));
        Assert.Contains("Không có trong nhóm",System.Net.WebUtility.HtmlDecode(html));
        Assert.Contains("&lt;A&gt;",html);
        Assert.Contains("khác nhau",System.Net.WebUtility.HtmlDecode(html));
    }
}
