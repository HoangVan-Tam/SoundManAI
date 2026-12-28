using Xunit;
using AutoEQ.Domain;
namespace AutoEQ.XR18.Tests;
public class CheckProfileTests
{
    readonly CheckProfile p=new("Ban / A","Hội trường",1,16,17,5,1,[1,2],[Instrument.Lead,Instrument.Electric],
        [new(1,1,0),new(0,18,1)],[new(2,LiveControl.Fx)]);
    [Fact]
    public void ProfileIsScopedAndKeepsRoutesAndLocks()
    {
        var folder=Directory.CreateTempSubdirectory().FullName;
        p.Save(folder,true);
        var copy=CheckProfile.Load(folder,true,p.Band,p.Venue,1);
        Assert.Equal(p.Paths,copy.Paths);Assert.Equal(p.Locks,copy.Locks);Assert.Equal(p.Roles,copy.Roles);
        Assert.Throws<IOException>(()=>CheckProfile.Load(folder,false,p.Band,p.Venue,1));
        Assert.Throws<IOException>(()=>CheckProfile.Load(folder,true,p.Band,p.Venue,2));
        Assert.Throws<IOException>(()=>CheckProfile.Load(folder,true,p.Band,"Khác",1));
    }
    [Fact]
    public void NamesFollowPhysicalChannelsAndOldFilesStillLoad()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var names=Enumerable.Repeat("",16).ToArray();
            names[1]="Đàn bass";
            names[15]="MC phụ";
            (p with{ChannelNames=names}).Save(dir.FullName,true);
            CheckProfile Read()=>CheckProfile.Load(dir.FullName,true,p.Band,p.Venue,1);
            Assert.Equal(names,Read().ChannelNames);
            var path=CheckProfile.FileFor(dir.FullName,true,p.Band,p.Venue,1);
            var json=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            Assert.True(json.Remove("ChannelNames"));
            File.WriteAllText(path,json.ToJsonString());
            Assert.All(Read().ChannelNames,name=>Assert.Empty(name));
        }
        finally{dir.Delete(true);}
    }

    [Fact]
    public void InvalidNamesAreRejected()
    {
        Assert.Throws<IOException>(()=>(p with{ChannelNames=["A"]}).Validate());
        Assert.False(ChannelIdentity.ValidName("MC\n1"));
        Assert.False(ChannelIdentity.ValidName(new string('a',25)));
        Assert.False(ChannelIdentity.ValidName(null));
    }

    [Fact]
    public void InvalidProfilesBlocked()
    {
        Assert.Throws<IOException>(()=>(p with{Rta=1}).Validate());
        Assert.Throws<IOException>(()=>(p with{Roles=[]}).Validate());
        Assert.Throws<IOException>(()=>(p with{Locks=[new(18,LiveControl.Fader)]}).Validate());
    }
    [Fact]
    public void BalanceChecksRelativeToLead()
    {
        BandSource[] pair=[new(1,Instrument.Lead,-32,-15,-4),new(2,Instrument.Electric,-21,-15,5)];
        Assert.Contains("Nghe lại",BandDesk.Balance(pair,[-42,-26],[-41,-27]));
        Assert.Contains("±3",BandDesk.Balance(pair,[-42,-26],[-41,-40]));
    }
}
