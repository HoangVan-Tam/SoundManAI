using AutoEQ.Domain;

namespace AutoEQ.XR18;

// The practice controller uses the real transaction code, but has no network transport.
public sealed class PracticeMixer : IDisposable
{
    private sealed class MemoryWire(SpeakerPath path) : IEqWire
    {
        private readonly Dictionary<string,float> values=new EqProtocol(path).Keys
            .ToDictionary(k=>k,k=>k switch{"on"=>1f,"mode"=>0f,_ when EqProtocol.IsLink(k)=>0f,_ when k.EndsWith("/type")=>2f,_=>.5f});
        public Task Identify(CancellationToken token) {token.ThrowIfCancellationRequested();return Task.CompletedTask;}
        public Task<float> Read(string key,CancellationToken token)=>Task.FromResult(values[key]);
        public Task Write(string key,float value,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            values[key]=value;
            return Task.CompletedTask;
        }
    }
    private readonly DirectoryInfo folder=Directory.CreateTempSubdirectory("autoeq-demo-");
    public EqController Controller {get;}
    public PracticeMixer(SpeakerPath path=SpeakerPath.MainLR)
    {
        Controller=new(new Mixer("127.0.0.1","Mô phỏng","XR18","Demo"),path,folder.FullName,new MemoryWire(path));
    }
    public void Dispose()
    {
        try {folder.Delete(true);} catch(IOException){} catch(UnauthorizedAccessException){}
    }
}
