using AutoEQ.Application;
using System.IO.Compression;
using System.Text.Json;
using Xunit;
namespace AutoEQ.Audio.Tests;

public sealed class StageTests
{
    static StageSession Show()=>new(){Title="Sân khấu <A>",Source="Mẫu",Inputs=[new(1,12,1,"MC"),new(2,16,1,"Ca sĩ")]};
    static MeterReading Frame(double peak=-18,double rms=-28)=>new([peak],rms,0,0,0){Frames=2400};

    [Fact]
    public void StageListsSharedBusAndRejectsDuplicates()
    {
        var s=Show();
        Assert.Contains("dùng chung",s.Audit());
        Assert.Contains("Sub",s.Audit());
        s.Inputs[1]=s.Inputs[1] with{Usb=12};
        Assert.Throws<IOException>(()=>s.Validate());
        s.Inputs[1]=new(1,18,2,"Tên");
        Assert.Throws<IOException>(()=>s.Validate());
    }
    [Theory]
    [InlineData(-45,-14,"Giữ mức")]
    [InlineData(-25,-14,"Kiểm tra cổng")]
    [InlineData(-45,-5,"Ít khoảng")]
    public void ProbeReportsLeakAndHeadroom(double other,double peak,string advice)
    {
        var p=new StageProbe(2,0);
        for(int i=0;i<80;i++)p.Add(i<20?[-70,-70]:[-23,other],peak);
        var t=p.Finish();
        Assert.Equal(-70,t.Noise);
        Assert.Equal(other+23,t.Relative(1));
        Assert.StartsWith(advice,t.Advice);
    }
    [Fact]
    public void IncompleteCheckDoesNotInventResults()
    {
        var p=new StageProbe(2,0);
        Assert.Throws<IOException>(()=>p.Add([-40,-60],-2));
        Assert.Throws<IOException>(()=>p.Finish());
    }
    [Fact]
    public void MetersUseEnergyAndPreserveLastPartialSecond()
    {
        var s=Show();var w=new StageWatch(s);
        for(int i=0;i<25;i++)w.Add([Frame(-10,i<10?-20:-40),Frame()]);
        w.Finish();
        Assert.Equal(2,s.Points.Count);
        Assert.Equal(-22.967,s.Points[0].Rms[0],3);
        Assert.Equal(-40,s.Points[1].Rms[0],4);
        Assert.Equal(1,s.Points[1].Second);
    }
    [Fact]
    public void PeakAndQuietAlertsAreDebouncedAndTimestamped()
    {
        var s=Show();var w=new StageWatch(s);
        for(int i=0;i<110;i++)w.Add([Frame(-5),Frame(-80,-90)]);
        w.Note("MC đổi mic");
        Assert.Equal(3,s.Events.Count);
        Assert.Equal("Đỉnh cao",s.Events[0].Kind);
        Assert.Equal("Tín hiệu nhỏ",s.Events[1].Kind);
        Assert.Equal(5,s.Events[2].Second);
        Assert.Throws<ArgumentException>(()=>w.Note(" "));
    }
    [Fact]
    public void DetectsOnlyDominantRisingTone()
    {
        var s=Show();var w=new StageWatch(s);
        var left=new FeedbackDemo(false);
        var right=new FeedbackDemo(true,2000);
        for(int i=0;i<60;i++)w.Add([left.Next(),right.Next()]);
        Assert.Contains(s.Events,e=>e.Kind=="Nghi hú" && e.Message.Contains("Mic 01"));
        Assert.DoesNotContain(s.Events,e=>e.Kind=="Nghi hú" && e.Message.Contains("Mic 02"));
    }
    [Fact]
    public void StageArchiveRoundTripsAndExportsEscapedOfflineFiles()
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            var s=Show();var w=new StageWatch(s);
            w.Note("<script>alert(1)</script>");w.Add([Frame(),Frame()]);w.Finish();
            var store=new StageFiles(temp.FullName);
            store.Save(s);var loaded=store.Load(Assert.Single(store.Files()));
            Assert.Equal(s.Inputs,loaded.Inputs);Assert.Single(loaded.Points);
            using var zip=ZipFile.OpenRead(store.Export(loaded));
            Assert.Equal(3,zip.Entries.Count);
            string FileText(string name){using var r=new StreamReader(zip.GetEntry(name)!.Open());return r.ReadToEnd();}
            Assert.Contains("&lt;script&gt;",FileText("Bao-cao.html"));
            Assert.DoesNotContain("<script>",FileText("Bao-cao.html"));
            Assert.Contains("0,1,12,-18.00,-28.00",FileText("Muc-theo-giay.csv"));
            Assert.Equal(s.Title,JsonSerializer.Deserialize<StageSession>(FileText("Phien.json"))!.Title);
        }
        finally{temp.Delete(true);}
    }
}
