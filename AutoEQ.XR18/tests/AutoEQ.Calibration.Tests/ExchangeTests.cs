using AutoEQ.XR18;
using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.Calibration.Tests;
public class ExchangeTests
{
    [Fact]
    public void SharedDirectoryMergesNewProfilesAndKeepsLocalConflicts()
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            string a=Path.Combine(temp.FullName,"A"),b=Path.Combine(temp.FullName,"B");
            string file(string root)=>Path.Combine(root,"Shows","demo.json");
            var source=new ProfileStore(a);var target=new ProfileStore(b);
            var first=new ShowSong("One",Genre.Pop,100,VoiceSpace.Dry,10);
            ShowPlan.Save(file(a),[first]);
            File.WriteAllText(Path.Combine(a,"sync-local.json"),"excluded");
            source.Exchange(a,temp.FullName);
            Assert.Equal(1,target.Exchange(b,temp.FullName).Added);
            Assert.Equal(first,ShowPlan.Load(file(b))[0]);
            Assert.Empty(Directory.GetFiles(Path.Combine(temp.FullName,"SoundMan-Sync"),"sync-local.json",SearchOption.AllDirectories));
            ShowPlan.Save(file(b),[first with{Name="Two"}]);
            Assert.True(target.Exchange(b,temp.FullName).Conflicts>0);
            Assert.Equal("Two",ShowPlan.Load(file(b))[0].Name);
        }
        finally{temp.Delete(true);}
    }
}
