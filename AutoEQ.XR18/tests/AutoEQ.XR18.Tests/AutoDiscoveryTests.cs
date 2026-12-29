using System.Net;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class AutoDiscoveryTests
{
    [Theory]
    [InlineData("192.168.1.8","XR18","1.2",10024,true)]
    [InlineData("192.168.1.7","XR18","1.2",10024,false)]
    [InlineData("192.168.1.8","X32","1.2",10024,false)]
    [InlineData("192.168.1.8","XR18","",10024,false)]
    [InlineData("192.168.1.8","XR18","1.2",10023,false)]
    public void OnlyMatchedXr18(string ip,string model,string version,int port,bool expected)
    {
        var packet=new Osc("/xinfo","ip="+ip,"name=Live","model="+model,"version="+version).Encode();
        var result=AutoDiscovery.Identify(packet,new(IPAddress.Parse("192.168.1.8"),port));
        Assert.Equal(expected,result!=null);
        if(expected)Assert.Equal("Live",result!.Name);
    }

    [Fact]
    public void RejectsMalformedPacket()=>Assert.Null(AutoDiscovery.Identify([1,2,3],new(IPAddress.Loopback,10024)));
}
