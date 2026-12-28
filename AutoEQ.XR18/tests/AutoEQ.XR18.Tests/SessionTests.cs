using AutoEQ.App;
using AutoEQ.Domain;
using System.Net;
using System.Security.Cryptography;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class SessionTests
{
    [Fact]
    public void ApprovedSessionsVoteOncePerInstrument()
    {
        var p=MixPreferences.Empty();
        Assert.Same(p,p.Learn(false,Genre.Pop,[(Instrument.Bass,-15)]));
        p=p.Learn(true,Genre.Pop,[(Instrument.Lead,-10),(Instrument.Lead,-14)]);
        p=p.Learn(true,Genre.Rock,[(Instrument.Lead,-8)]);
        p=p.Learn(true,Genre.Pop,[(Instrument.Bass,-16)]);
        Assert.Equal(3,p.Sessions);
        Assert.Equal(Genre.Pop,p.Preferred);
        Assert.Equal(-10,p.Levels[Instrument.Lead]);
    }

    [Fact]
    public void ProfilesRemainLocalAndSeparate()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            string PathFor(bool demo,string venue)=>MixPreferences.FileName(dir.FullName,demo,"Band",venue);
            var p=MixPreferences.Empty().Learn(true,Genre.Ballad,[(Instrument.Keys,-9)]);
            p.Save(PathFor(true,"Room"));
            Assert.Equal(-9,MixPreferences.Load(PathFor(true,"Room")).Levels[Instrument.Keys]);
            Assert.Equal(0,MixPreferences.Load(PathFor(false,"Room")).Sessions);
            Assert.Equal(0,MixPreferences.Load(PathFor(true,"Other")).Sessions);
        }
        finally{dir.Delete(true);}
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task HttpsAuthorizesBeforeDispatch(int permission)
    {
        int writes=0;
        await using var server=new RemoteConsole(IPAddress.Loopback,(RemoteRole)permission,move=>{
            if(move!=null)writes++;
            return Task.FromResult<RemoteView?>(new("Demo",true,[new("CH 01",500)]));
        });
        await server.Start();
        using var http=new HttpClient(new HttpClientHandler{UseProxy=false,
            ServerCertificateCustomValidationCallback=(_,cert,_,_)=>cert?.GetCertHashString(HashAlgorithmName.SHA256)==server.Fingerprint})
            {BaseAddress=new Uri(server.Address)};
        Assert.Contains("SoundMan AI",await http.GetStringAsync("/"));
        Assert.Equal(HttpStatusCode.Unauthorized,(await http.GetAsync("/state")).StatusCode);
        http.DefaultRequestHeaders.Authorization=new("Bearer",server.Code);
        Assert.Contains("CH 01",await http.GetStringAsync("/state"));
        var post=await http.PostAsync("/set?channel=2&value=500",null);
        Assert.Equal(permission==0?HttpStatusCode.Forbidden:HttpStatusCode.OK,post.StatusCode);
        Assert.False((await http.PostAsync("/set?channel=0&value=751",null)).IsSuccessStatusCode);
        Assert.Equal(permission==0?0:1,writes);
    }

    [Fact]
    public void OnlyPrivateAddressesOrLoopback()
    {
        Assert.True(RemoteConsole.Local(IPAddress.Parse("192.168.1.14")));
        Assert.False(RemoteConsole.Local(IPAddress.Any));
        Assert.False(RemoteConsole.Local(IPAddress.Parse("203.0.113.1")));
    }
}
