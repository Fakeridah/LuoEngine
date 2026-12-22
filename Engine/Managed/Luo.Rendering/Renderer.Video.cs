using System.Numerics;
using System.Runtime.InteropServices;

namespace Luo.Rendering;

// Frames are decoded on a dedicated thread and uploaded on the render thread.
// Update uses an absolute playback clock. The queue is bounded to three frames.
public sealed class VideoTexture : IDisposable
{
    private sealed record Frame(byte[] Pixels,long Time);
    internal readonly Renderer Owner;
    internal uint Texture;
    internal bool Closed { get; private set; }
    private readonly object gate=new();
    private readonly Queue<Frame> ready=new();
    private readonly Stack<byte[]> free=new();
    private Thread? decoder;
    private Frame? current;
    private Exception? error;
    private bool initialized,stopping,eof,seekRequested,seekPending,seekFramePending,progressiveMode;
    private long generation,lastRequested,duration100ns,progressiveTarget;
    private int byteCount;
    public string Name { get; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public double DurationSeconds => duration100ns/10_000_000.0;
    public bool Loop { get; }
    internal byte[] CurrentPixels => current!.Pixels;
    internal VideoTexture(Renderer owner,string name,bool loop) { Owner=owner; Name=name; Loop=loop; }
    private static unsafe bool Read(nint reader,byte[] data,out long time)
    {
        fixed(byte* p=data)
        {
            int result=VideoNative.LuoVideoRead(reader,p,(nuint)data.Length,out time);
            if(result<0) throw new InvalidOperationException(Native.Error());
            return result==1;
        }
    }
    private static void CheckNative(int result)
    {
        if(result==0) throw new InvalidOperationException(Native.Error());
    }
    private void ThrowIfFaulted()
    {
        if(error is not null) throw new InvalidOperationException(error.Message,error);
    }
    internal void Start(string path)
    {
        decoder=new Thread(()=>Decode(path)) { IsBackground=true, Name="Luo video: "+Name };
        decoder.Start();
        lock(gate)
        {
            while((!initialized || (ready.Count==0 && !eof)) && error is null) Monitor.Wait(gate);
            ThrowIfFaulted();
        }
    }
    private void Decode(string path)
    {
        nint reader=0;
        try
        {
            reader=VideoNative.LuoVideoOpen(path,out var info);
            if(reader==0) throw new InvalidOperationException(Native.Error());
            if(info.Width<=0 || info.Height<=0 || (long)info.Width*info.Height>16_777_216 ||
                (Loop && info.Duration100ns<=0)) throw new InvalidDataException("Invalid video dimensions or duration.");
            int bytes=checked(info.Width*info.Height*4);
            byte[] first=new byte[bytes];
            if(!Read(reader,first,out long firstTime)) throw new InvalidDataException("Video contains no frames.");
            lock(gate)
            {
                Width=info.Width; Height=info.Height; duration100ns=info.Duration100ns; byteCount=bytes;
                current=new(first,firstTime); initialized=true; Monitor.PulseAll(gate);
            }
            while(true)
            {
                byte[] pixels; long version; bool seek;
                lock(gate)
                {
                    while(!stopping && !seekRequested && (ready.Count>=3 || eof)) Monitor.Wait(gate);
                    if(stopping) return;
                    seek=seekRequested; seekRequested=false; version=generation;
                    pixels=free.Count!=0 ? free.Pop() : new byte[byteCount];
                }
                if(seek) CheckNative(VideoNative.LuoVideoSeek(reader,0));
                bool hasFrame=Read(reader,pixels,out long time);
                lock(gate)
                {
                    if(stopping) return;
                    if(version!=generation) { free.Push(pixels); continue; }
                    if(hasFrame)
                    {
                        // Progressive playback only needs the latest frame at or before its clock.
                        if(progressiveMode && time<=progressiveTarget)
                            while(ready.Count!=0 && ready.Peek().Time<=time) free.Push(ready.Dequeue().Pixels);
                        ready.Enqueue(new(pixels,time));
                    }
                    else { eof=true; free.Push(pixels); }
                    if(seek) seekPending=false;
                    Monitor.PulseAll(gate);
                }
            }
        }
        catch(Exception e)
        {
            lock(gate) { error=e; Monitor.PulseAll(gate); }
        }
        finally { if(reader!=0) VideoNative.LuoVideoClose(reader); }
    }
    private long RequestedTime(double seconds)
    {
        if(!double.IsFinite(seconds) || seconds<0 || seconds>=long.MaxValue/10_000_000.0)
            throw new ArgumentOutOfRangeException(nameof(seconds));
        long requested=(long)(seconds*10_000_000.0);
        return Loop ? requested%duration100ns : requested;
    }

    // Called with gate held. The decoder owns the native reader and performs the seek.
    private void RequestSeek()
    {
        generation++; seekRequested=true; seekPending=true; seekFramePending=true; eof=false;
        while(ready.Count!=0) free.Push(ready.Dequeue().Pixels);
        Monitor.PulseAll(gate);
    }

    private void SelectSeekFrame()
    {
        if(ready.Count==0) throw new InvalidDataException("Video contains no frames after seeking.");
        free.Push(current!.Pixels); current=ready.Dequeue(); seekFramePending=false;
        Monitor.PulseAll(gate);
    }

    internal byte[] Advance(double seconds,out bool changed)
    {
        long requested=RequestedTime(seconds);
        lock(gate)
        {
            ThrowIfFaulted(); changed=false; progressiveMode=false;
            if(requested<lastRequested) RequestSeek();
            if(seekFramePending)
            {
                while(seekPending && error is null) Monitor.Wait(gate);
                ThrowIfFaulted();
                SelectSeekFrame(); changed=true;
            }
            while(true)
            {
                ThrowIfFaulted();
                if(ready.Count!=0)
                {
                    if(ready.Peek().Time>requested) break;
                    free.Push(current!.Pixels); current=ready.Dequeue(); changed=true; Monitor.PulseAll(gate);
                }
                else if(eof || requested<=current!.Time) break;
                else Monitor.Wait(gate);
            }
            lastRequested=requested; return current!.Pixels;
        }
    }
    // Return the newest decoded frame at or before the requested time without waiting.
    internal byte[] AdvanceAvailable(double seconds,out bool changed)
    {
        long requested=RequestedTime(seconds);
        lock(gate)
        {
            ThrowIfFaulted(); changed=false; progressiveMode=true; progressiveTarget=requested;
            if(requested<lastRequested) RequestSeek();
            lastRequested=requested;
            if(seekFramePending)
            {
                if(seekPending) return current!.Pixels;
                SelectSeekFrame(); changed=true;
            }
            while(ready.Count!=0 && ready.Peek().Time<=requested)
            {
                free.Push(current!.Pixels); current=ready.Dequeue(); changed=true;
                Monitor.PulseAll(gate);
            }
            return current!.Pixels;
        }
    }

    internal void Stop()
    {
        lock(gate) { stopping=true; Monitor.PulseAll(gate); }
        if(decoder is not null && (decoder.ThreadState & ThreadState.Unstarted)==0) decoder.Join();
        decoder=null; Closed=true;
        lock(gate) { ready.Clear(); free.Clear(); current=null; }
    }
    public void Update(double elapsedSeconds) => Owner.UpdateVideo(this,elapsedSeconds);
    // Keep the previous texture until a newer frame has been decoded.
    public bool UpdateAvailable(double elapsedSeconds) => Owner.UpdateVideoAvailable(this,elapsedSeconds);
    public void Dispose() => Owner.CloseVideo(this);
}

[StructLayout(LayoutKind.Sequential)]
internal struct VideoInfo { public int Width, Height; public long Duration100ns; }

internal static unsafe class VideoNative
{
    const string Library="LuoNative";
    const CallingConvention Call=CallingConvention.Cdecl;
    [DllImport(Library,CallingConvention=Call,ExactSpelling=true,CharSet=CharSet.Unicode)]
    internal static extern nint LuoVideoOpen(string path,out VideoInfo info);
    [DllImport(Library,CallingConvention=Call,ExactSpelling=true)]
    internal static extern int LuoVideoRead(nint video,byte* rgba,nuint capacity,out long time);
    [DllImport(Library,CallingConvention=Call,ExactSpelling=true)]
    internal static extern int LuoVideoSeek(nint video,long position);
    [DllImport(Library,CallingConvention=Call,ExactSpelling=true)]
    internal static extern void LuoVideoClose(nint video);
    [DllImport(Library,CallingConvention=Call,ExactSpelling=true)]
    internal static extern uint LuoRendererCreateMutableTexture(nint renderer,int width,int height,byte* rgba,int srgb);
    [DllImport(Library,CallingConvention=Call,ExactSpelling=true)]
    internal static extern int LuoRendererUpdateMutableTexture(nint renderer,uint texture,byte* rgba,nuint capacity);
    [DllImport(Library,CallingConvention=Call,ExactSpelling=true)]
    internal static extern int LuoRendererSetCameraBackground(nint renderer,in ScreenSpriteData background);
    [DllImport(Library,CallingConvention=Call,ExactSpelling=true,EntryPoint="LuoRendererSetCameraBackground")]
    internal static extern int ClearCameraBackground(nint renderer,nint background);
}

public sealed partial class Renderer
{
    private readonly HashSet<VideoTexture> videos=new();
    // Name is used as a material BaseTexture, screen sprite texture, or camera background texture.
    // Video is silent. Route any audio track through the audio system separately.
    public unsafe VideoTexture OpenVideo(string name,string path,bool loop=true)
    {
        CheckThread();
        if(string.IsNullOrWhiteSpace(name) || targetNames.ContainsKey(name))
            throw new ArgumentException("A unique texture name is required.",nameof(name));
        if(string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A video path is required.",nameof(path));
        if(Marshal.SizeOf<VideoInfo>()!=16) throw new TypeLoadException("Invalid video ABI layout.");
        var video=new VideoTexture(this,name,loop);
        uint texture=0;
        try
        {
            video.Start(Path.GetFullPath(path));
            fixed(byte* p=video.CurrentPixels)
                texture=CheckHandle(VideoNative.LuoRendererCreateMutableTexture(handle,video.Width,video.Height,p,1));
            video.Texture=texture;
            targetNames.Add(name,texture); videos.Add(video);
            return video;
        }
        catch
        {
            video.Stop();
            if(texture!=0) Native.LuoRendererDestroyTexture(handle,texture);
            throw;
        }
    }
    internal unsafe void UpdateVideo(VideoTexture video,double seconds)
    {
        CheckThread();
        if(!videos.Contains(video) || video.Closed) throw new ObjectDisposedException(nameof(VideoTexture));
        byte[] pixels=video.Advance(seconds,out bool changed);
        if(changed)
            fixed(byte* p=pixels)
                Check(VideoNative.LuoRendererUpdateMutableTexture(handle,video.Texture,p,(nuint)pixels.Length));
    }
    internal unsafe bool UpdateVideoAvailable(VideoTexture video,double seconds)
    {
        CheckThread();
        if(!videos.Contains(video) || video.Closed) throw new ObjectDisposedException(nameof(VideoTexture));
        byte[] pixels=video.AdvanceAvailable(seconds,out bool changed);
        if(changed)
            fixed(byte* p=pixels)
                Check(VideoNative.LuoRendererUpdateMutableTexture(handle,video.Texture,p,(nuint)pixels.Length));
        return changed;
    }
    internal void CloseVideo(VideoTexture video)
    {
        if(video.Closed) return;
        CheckThread();
        if(!videos.Remove(video)) throw new ArgumentException("Unknown video.",nameof(video));
        video.Stop(); targetNames.Remove(video.Name);
        Native.LuoRendererDestroyTexture(handle,video.Texture); CheckNativeVoid();
        video.Texture=0;
    }
    private void SetCameraBackground(CameraBackground? background,string root,int width,int height)
    {
        if(background is null) { Check(VideoNative.ClearCameraBackground(handle,0)); return; }
        if(string.IsNullOrWhiteSpace(background.Texture) || !float.IsFinite(background.Opacity) ||
            background.Opacity<0 || background.Opacity>1) throw new ArgumentException("Invalid camera background.");
        Vector2? source=background.SourceSize;
        if (source is null)
        {
            var video=videos.FirstOrDefault(v=>v.Name==background.Texture);
            if (video is not null) source=new(video.Width,video.Height);
        }
        var layout=CameraBackgroundLayout.Resolve(background.Rect ?? new(0,0,1,1),
            background.Uv ?? new(0,0,1,1),background.Fit,source,width,height);
        var sprite=new ScreenSpriteData {
            Rect=layout.Rect, Uv=layout.Uv, Color=new(1,1,1,background.Opacity),
            Texture=Texture(background.Texture,root,true)
        };
        Check(VideoNative.LuoRendererSetCameraBackground(handle,in sprite));
    }
}
