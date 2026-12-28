using AutoEQ.Application;
using NAudio.Wave;
using System.Runtime.Versioning;

namespace AutoEQ.Audio;

// One ASIO producer, one analysis thread. Never block the driver waiting for analysis.
public sealed class AsioQueue
{
    readonly float[][] slots;
    int write,read;
    public AsioQueue(int frames)
    {
        if(frames is <1 or >8192)throw new IOException("Kích thước bộ đệm ASIO không hỗ trợ.");
        slots=Enumerable.Range(0,Math.Clamp(4800/frames,3,64)).Select(_=>new float[frames*18]).ToArray();
    }

    public void Push(AsioAudioAvailableEventArgs block)
    {
        int next=(write+1)%slots.Length;
        if(next==Volatile.Read(ref read))throw new IOException("Mất khối ASIO vì xử lý chậm.");
        var samples=slots[write];
        if(block.InputBuffers.Length!=18 || block.SamplesPerBuffer*18!=samples.Length)
            throw new IOException("Định dạng ASIO đã thay đổi.");
        block.GetAsInterleavedSamples(samples);
        Volatile.Write(ref write,next);
    }

    public bool Consume(Action<float[],int> receive)
    {
        if(read==Volatile.Read(ref write))return false;
        var samples=slots[read];
        receive(samples,samples.Length/18);
        Volatile.Write(ref read,(read+1)%slots.Length);
        return true;
    }
}

internal static class WindowsAsioName
{
    public static bool Match(string name)
    {
        string id=name.Replace(" ","").Replace("-","").ToUpperInvariant();
        return id.Contains("XR18") || id.Contains("XAIR");
    }

}

[SupportedOSPlatform("windows")]
internal static class WindowsAsio
{
    static int busy;
    public static UsbDevice[] Discover()
    {
        // Driver registration is only a candidate. Validate the actual device at open.
        return AsioOut.GetDriverNames().Where(WindowsAsioName.Match).Select((name,i)=>
            new UsbDevice((uint)i+1,"asio:"+name,name,48000,18,18)).ToArray();
    }

    public static Task Capture(UsbDevice device,Action<float[],int> consume,CancellationToken token)
    {
        var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread=new Thread(()=>{
            try
            {
                token.ThrowIfCancellationRequested();
                if(Interlocked.Exchange(ref busy,1)!=0)throw new IOException("ASIO đang được sử dụng.");
                try{Run(device,consume,token);}
                finally{Volatile.Write(ref busy,0);}
                done.TrySetResult();
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){done.TrySetCanceled(token);}
            catch(Exception e){done.TrySetException(new IOException("ASIO • "+e.Message,e));}
        }){IsBackground=true,Name="XR18 ASIO"};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    static void Run(UsbDevice device,Action<float[],int> consume,CancellationToken token)
    {
        if(!Discover().Contains(device))throw new IOException("Driver X AIR đã thay đổi. Quét lại.");
        using var ready=new AutoResetEvent(false);
        using var driver=new AsioOut(device.Name);
        if(driver.DriverInputChannelCount!=18 || driver.DriverOutputChannelCount!=18 ||
            !driver.IsSampleRateSupported(48000))throw new IOException("Cần XR18 18 vào / 18 ra, 48 kHz.");
        driver.InitRecordAndPlayback(null,18,48000);
        var queue=new AsioQueue(driver.FramesPerBuffer);
        Exception? failed=null;
        void Fail(Exception e){Interlocked.CompareExchange(ref failed,e,null);ready.Set();}
        driver.AudioAvailable+=(_,block)=>{
            try{queue.Push(block);ready.Set();}
            catch(Exception e){Fail(e);}
        };
        driver.DriverResetRequest+=(_,_)=>Fail(new IOException("Driver yêu cầu đặt lại. Quét lại XR18."));
        // The two-second watchdog also handles drivers that silently stop callbacks.
        WaitHandle[] handles=[token.WaitHandle,ready];
        token.ThrowIfCancellationRequested();
        driver.Play();
        try
        {
            while(true)
            {
                token.ThrowIfCancellationRequested();
                if(Volatile.Read(ref failed) is {} error)throw error;
                if(queue.Consume(consume))continue;
                if(WaitHandle.WaitAny(handles,2000)==WaitHandle.WaitTimeout)
                    throw new IOException("Không nhận được dữ liệu ASIO trong 2 giây.");
            }
        }
        finally{driver.Stop();}
    }
}
