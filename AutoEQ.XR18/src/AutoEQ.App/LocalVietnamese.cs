using System.Runtime.InteropServices;
using System.Security.Cryptography;
using SDL2;
using Whisper.net;

namespace AutoEQ.App;

internal static class LocalVietnamese
{
    const string Digest="60ED5BC3DD14EEA856493D334349B405782DDCAF0028D4B5DF4088345FBA2EFE";
    const string Url="https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin";
    static async Task Check(string file,CancellationToken ct)
    {
        await using var stream=File.OpenRead(file);
        if(Convert.ToHexString(await SHA256.HashDataAsync(stream,ct))!=Digest)
            throw new IOException("Tệp Whisper không khớp. Hãy tải lại.");
    }
    public static async Task Download(string file,CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var tmp=file+"."+Guid.NewGuid()+".part";
        try
        {
            using var http=new HttpClient();
            await using(var source=await http.GetStreamAsync(Url,ct))
            await using(var output=File.Create(tmp))
            {
                var buffer=new byte[81920];
                int n;
                while((n=await source.ReadAsync(buffer,ct))>0)
                {
                    if(output.Length+n>147951465)throw new IOException("Tệp Whisper quá lớn.");
                    await output.WriteAsync(buffer.AsMemory(0,n),ct);
                }
            }
            await Check(tmp,ct);
            File.Move(tmp,file,true);
        }
        finally{File.Delete(tmp);}
    }
    static void Init()
    {
        if(SDL.SDL_InitSubSystem(SDL.SDL_INIT_AUDIO)!=0)throw new IOException(SDL.SDL_GetError());
    }
    public static string[] Inputs()
    {
        Init();
        try
        {
            var list=new List<string>();
            for(int i=0;i<SDL.SDL_GetNumAudioDevices(1);i++)
            {
                var name=SDL.SDL_GetAudioDeviceName(i,1);
                if(!string.IsNullOrEmpty(name) && !name.Contains("XR18",StringComparison.OrdinalIgnoreCase)
                    && !name.Contains("X AIR",StringComparison.OrdinalIgnoreCase))list.Add(name);
            }
            return list.ToArray();
        }
        finally{SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);}
    }
    public static async Task<float[]> Capture(string name,CancellationToken ct)
    {
        Init();
        uint id=0;
        try
        {
            var format=new SDL.SDL_AudioSpec{freq=16000,channels=1,format=SDL.AUDIO_F32SYS,samples=512};
            id=SDL.SDL_OpenAudioDevice(name,1,ref format,out _,0);
            if(id==0)throw new IOException(SDL.SDL_GetError());
            SDL.SDL_PauseAudioDevice(id,0);
            var data=new float[80000];
            var pin=GCHandle.Alloc(data,GCHandleType.Pinned);
            try
            {
                int bytes=0,quiet=0,speech=0;
                long deadline=Environment.TickCount64+9000;
                while(bytes<data.Length*4 && Environment.TickCount64<deadline)
                {
                    await Task.Delay(50,ct);
                    int first=bytes/4;
                    bytes+=(int)SDL.SDL_DequeueAudio(id,pin.AddrOfPinnedObject()+bytes,(uint)(data.Length*4-bytes));
                    for(int j=first;j<bytes/4;j++)
                        if(Math.Abs(data[j])>.015){speech++;quiet=0;}else quiet++;
                    if(speech>120 && quiet>12800)break;
                }
                if(speech<120)throw new IOException("Không nghe rõ. Kiểm tra mic ra lệnh và quyền thu âm.");
                return data[..(bytes/4)];
            }
            finally{pin.Free();}
        }
        finally{if(id!=0)SDL.SDL_CloseAudioDevice(id);SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);}
    }
    public static async Task<string> Recognize(string file,float[] audio,CancellationToken ct)
    {
        await Check(file,ct);
        using var model=WhisperFactory.FromPath(file,new WhisperFactoryOptions{UseGpu=false});
        using var processor=model.CreateBuilder().WithLanguage("vi").WithThreads(2).WithSingleSegment().WithPrompt("Bàn trộn âm thanh. Chọn kênh, micro, âm lượng, khóa vang, chuyển bài, tín hiệu, EQ và trợ lý AI.").Build();
        var segments=new List<string>();
        await foreach(var part in processor.ProcessAsync(audio,ct))segments.Add(part.Text.Trim());
        return string.Join(" ",segments).Trim();
    }
}
