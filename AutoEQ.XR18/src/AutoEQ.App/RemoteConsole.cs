using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace AutoEQ.App;

internal enum RemoteRole { Viewer,Monitor,Mixer }
internal record RemoteMove(int Channel,int Value);
internal record RemoteChannel(string Label,int Value);
internal record RemoteView(string Title,bool Writable,RemoteChannel[] Channels);

internal sealed class RemoteConsole : IAsyncDisposable
{
    readonly WebApplication host;
    readonly X509Certificate2 certificate;
    readonly DateTimeOffset expires=DateTimeOffset.UtcNow.AddMinutes(30);
    readonly SemaphoreSlim busy=new(1);
    volatile bool closed;
    public string Code {get;}=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    public string Fingerprint=>certificate.GetCertHashString(HashAlgorithmName.SHA256);
    public string Address=>host.Urls.Single();

    public RemoteConsole(IPAddress ip,RemoteRole role,Func<RemoteMove?,Task<RemoteView?>> dispatch)
    {
        if(!Enum.IsDefined(role) || !Local(ip))throw new ArgumentException();
        using var key=RSA.Create(2048);
        var request=new CertificateRequest("CN=SoundMan AI",key,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var san=new SubjectAlternativeNameBuilder();
        san.AddIpAddress(ip);
        request.CertificateExtensions.Add(san.Build());
        // Windows SChannel needs a key container for the duration of the TLS listener.
        using var issued=request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),expires.AddMinutes(5));
        var bundle=issued.Export(X509ContentType.Pkcs12);
        try{certificate=X509CertificateLoader.LoadPkcs12(bundle,null);}
        finally{CryptographicOperations.ZeroMemory(bundle);}
        var builder=WebApplication.CreateSlimBuilder(new WebApplicationOptions{Args=[],EnvironmentName="Production"});
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k=>{
            k.AddServerHeader=false;
            k.Limits.MaxConcurrentConnections=12;
            k.Limits.MaxRequestBodySize=256;
            k.Listen(ip,0,l=>l.UseHttps(certificate));
        });
        host=builder.Build();
        host.Run(async context=>{
            var res=context.Response;
            var req=context.Request;
            res.Headers.CacheControl="no-store";
            res.Headers.ContentSecurityPolicy="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'";
            if(closed || DateTimeOffset.UtcNow>=expires){res.StatusCode=410;return;}
            if(req.Path=="/" && HttpMethods.IsGet(req.Method))
            {
                res.ContentType="text/html; charset=utf-8";
                await res.WriteAsync(Page);return;
            }
            if(req.Headers.Authorization.ToString()!="Bearer "+Code){res.StatusCode=401;return;}
            RemoteMove? move=null;
            if(req.Path=="/set" && HttpMethods.IsPost(req.Method))
            {
                if(role==RemoteRole.Viewer){res.StatusCode=403;return;}
                if(!int.TryParse(req.Query["channel"],out int ch) || ch is <1 or >16 ||
                   !int.TryParse(req.Query["value"],out int value) || value is <0 or >750)
                {res.StatusCode=400;return;}
                move=new(ch,value);
            }
            else if(req.Path!="/state" || !HttpMethods.IsGet(req.Method)){res.StatusCode=404;return;}
            if(!busy.Wait(0)){res.StatusCode=429;return;}
            try
            {
                var view=await dispatch(move);
                if(view==null){res.StatusCode=409;return;}
                await res.WriteAsJsonAsync(view with{Writable=role!=RemoteRole.Viewer && view.Writable});
            }
            finally{busy.Release();}
        });
    }

    public static bool Local(IPAddress ip)=>ip.GetAddressBytes() is [127,0,0,1] or [10,_,_,_] or
        [192,168,_,_] or [172,>=16 and <=31,_,_];
    public Task Start()=>host.StartAsync();
    public async ValueTask DisposeAsync()
    {
        closed=true;
        try{await host.DisposeAsync();}
        finally{certificate.Dispose();}
    }

    const string Page="""
<!doctype html><html lang="vi"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>SoundMan AI</title>
<style>
body{background:#0c1822;color:#ecf7fa;font:16px system-ui;margin:20px auto;padding:0 14px;max-width:820px}
h2,output{color:#59e1d2}input,button{padding:12px;accent-color:#59e1d2}button{border:0;border-radius:8px}
label{display:grid;grid-template-columns:1fr auto;background:#192c39;padding:14px;border-radius:10px}
input[type=range]{grid-column:span 2;width:100%;box-sizing:border-box;min-height:46px}
main{display:grid;gap:10px;grid-template-columns:repeat(auto-fit,minmax(245px,1fr))}
</style><h2>SoundMan AI</h2>
<form><input type=password placeholder="Mã phiên" autocomplete=off required><button>Kết nối</button></form>
<p id="statusText">Nhập mã trên máy tính.</p><main></main>
<script>
const form=document.querySelector('form'),panel=document.querySelector('main'),msg=document.querySelector('p');
let code='',running=false,editing=false;
form.onsubmit=e=>{e.preventDefault();code=form.elements[0].value.trim().toUpperCase();form.reset();sync()};
async function sync(url='/state'){
 if(!code)return;
 if(running){if(url!=='/state')setTimeout(()=>sync(url),100);return;}
 running=true;
 try{
  const r=await fetch(url,{method:url==='/state'?'GET':'POST',headers:{Authorization:'Bearer '+code}});
  if(!r.ok)throw Error(r.status===409?'Bàn trộn đang khóa':'Kiểm tra mã hoặc phiên đã đóng');
  const v=await r.json();form.hidden=true;msg.textContent=v.title+(v.writable?' • Điều khiển':' • Chỉ xem');
  if(editing)return;
  panel.replaceChildren();
  v.channels.forEach((c,i)=>{
    const row=document.createElement('label'),s=document.createElement('input'),o=document.createElement('output');
    row.textContent=c.label;s.type='range';s.max=750;s.value=c.value;s.disabled=!v.writable;
    const show=()=>o.textContent=Math.round(s.value/7.5)+'%';
    s.onpointerdown=()=>editing=true;s.onpointercancel=s.onpointerup=()=>editing=false;s.onblur=()=>editing=false;
    s.oninput=show;s.onchange=()=>{editing=false;sync('/set?channel='+(i+1)+'&value='+s.value)};
    show();row.append(o,s);panel.append(row);
  });
 }catch(e){msg.textContent=e.message;form.hidden=false;panel.replaceChildren();code=''}
 finally{running=false}
}
setInterval(()=>{if(!editing)sync()},1500);
</script></html>
""";
}
