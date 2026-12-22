using System.Collections;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Physics;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;

internal static class Program
{
    const int Width=640, Height=360;
    const int Rate=48000, AudioFrames=480256;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,
        int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)] static extern bool DestroyWindow(nint window);
    [StructLayout(LayoutKind.Sequential)]
    struct VideoInfo { public int Width,Height; public long Duration100ns; }
    [DllImport("LuoNative",CallingConvention=CallingConvention.Cdecl,CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint LuoVideoOpen(string path,out VideoInfo info);
    [DllImport("LuoNative",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int LuoVideoRead(nint reader,[Out] byte[] pixels,nuint capacity,out long timestamp);
    [DllImport("LuoNative",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void LuoVideoClose(nint reader);
    static void Require(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
    static T Field<T>(object value,string name) =>
        (T)(value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(value)
            ?? throw new MissingFieldException(value.GetType().Name,name));
    static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    sealed class Saves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key,T value) { }
    }
    // A controllable playback clock keeps the GPU test independent of audio hardware.
    sealed class ClockAudio : IAudioSystem
    {
        public ulong Frames;
        public bool Available=true;
        public int Loads,Plays,Stops,Unloads,Queries;
        public uint Load(string asset) { Require(asset.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase),"audio asset"); Loads++; return 1; }
        public uint Play(uint sound,float volume=1,bool loop=false,Vector3? position=null,
            float maxDistance=20,AudioBus bus=AudioBus.Effects,float pitch=1)
        {
            Require(sound==1 && loop && bus==AudioBus.Music,"audio playback settings"); Plays++; return 2;
        }
        public bool TryGetVoicePosition(uint voice,out AudioVoicePosition position)
        {
            Queries++; position=new(Frames,Rate,AudioFrames,true); return Available && voice==2;
        }
        public void Stop(uint voice) { Require(voice==2,"voice"); Stops++; }
        public void Unload(uint sound) { Require(sound==1,"sound"); Unloads++; }
        public void SetVoicePosition(uint voice,Vector3 position) { }
        public void SetVoiceVolume(uint voice,float volume) { }
        public void SetListener(Vector3 position,Vector3 right) { }
        public void SetBusVolume(AudioBus bus,float volume) { }
        public void Update() { }
        public void Dispose() { }
    }
    static VideoTexture Video(RendererBridge bridge)
    {
        var videos=Field<IDictionary>(bridge,"videos");
        return (VideoTexture)((ITuple)videos["test1-video"]!)[2]!;
    }
    static long Timestamp(VideoTexture video)
    {
        object frame=Field<object>(video,"current");
        return (long)(frame.GetType().GetProperty("Time")?.GetValue(frame)
            ?? throw new MissingMemberException("Frame.Time"));
    }
    static long Tick(double seconds) => (long)(seconds*10_000_000.0);
    // Read from the beginning without seeking to establish the frame at each requested time.
    static Dictionary<long,(long Time,string Hash)> ReferenceFrames(string path,IEnumerable<double> seconds)
    {
        nint reader=LuoVideoOpen(path,out var info); Require(reader!=0,"reference video open");
        try
        {
            int size=checked(info.Width*info.Height*4);
            byte[] next=new byte[size],previous=new byte[size];
            long[] targets=seconds.Select(Tick).Distinct().Order().ToArray();
            var frames=new Dictionary<long,(long,string)>();
            int index=0; long last=-1;
            while(index<targets.Length)
            {
                int status=LuoVideoRead(reader,next,(nuint)size,out long time);
                Require(status>=0,"reference decode failed");
                if(status==0)
                {
                    Require(last>=0,"empty reference video");
                    string hash=Convert.ToHexString(SHA256.HashData(previous));
                    while(index<targets.Length) frames.Add(targets[index++],(last,hash));
                    break;
                }
                Require(time>=last,"unordered reference timestamps");
                if(targets[index]<time)
                {
                    Require(last>=0,"reference starts after target");
                    string hash=Convert.ToHexString(SHA256.HashData(previous));
                    while(index<targets.Length && targets[index]<time) frames.Add(targets[index++],(last,hash));
                }
                (previous,next)=(next,previous); last=time;
            }
            return frames;
        }
        finally { LuoVideoClose(reader); }
    }
    static string FrameHash(VideoTexture video)
    {
        object frame=Field<object>(video,"current");
        byte[] pixels=(byte[])(frame.GetType().GetProperty("Pixels")?.GetValue(frame)
            ?? throw new MissingMemberException("Frame.Pixels"));
        return Convert.ToHexString(SHA256.HashData(pixels));
    }
    static FrameImage Capture(RendererBridge bridge,GameContext context,string root)
    {
        FrameImage? frame=null; Exception? failure=null;
        context.FrameCaptures.Request(f=>frame=f,e=>failure=e);
        bridge.Render(context,root);
        if(failure is not null) throw new InvalidOperationException("Frame capture",failure);
        return frame ?? throw new InvalidOperationException("Missing frame");
    }
    static void Save(FrameImage image,string path) { using var f=File.Create(path); image.WritePng(f); }
    static object Difference(FrameImage a,FrameImage b,out int over8)
    {
        var x=a.Rgba.Span; var y=b.Rgba.Span; long sum=0; int max=0; over8=0;
        for(int i=0;i<x.Length;i+=4)
        {
            int r=Math.Abs(x[i]-y[i]),g=Math.Abs(x[i+1]-y[i+1]),bl=Math.Abs(x[i+2]-y[i+2]);
            int d=Math.Max(r,Math.Max(g,bl)); sum+=r+g+bl; max=Math.Max(max,d); if(d>8) over8++;
        }
        return new {meanAbsSrgb=sum/(Width*Height*3.0*255),maxChannelDifference=max,pixelsOver8=over8};
    }
    static int Main(string[] args)
    {
        if(args.Length!=4) { Console.Error.WriteLine("project native shaders output"); return 2; }
        nint window=0;
        try
        {
            var project=ProjectFile.Open(args[0]); var level=project.ReadLevel(project.Data.EntryLevel);
            Require(level.Id=="diagnostic.test1","Test1 project");
            string native=Path.GetFullPath(args[1]),output=Path.GetFullPath(args[3]); Directory.CreateDirectory(output);
            nint lib=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            NativeLibrary.SetDllImportResolver(typeof(Program).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[2]),"Lit.hlsl"));
            window=CreateWindowExW(0,"STATIC","Luo Test1 video audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            Require(window!=0,"hidden window");
            using var world=new NativePhysicsWorld();
            world.SetLayerCollisionMatrix(project.Data.LayerTags.CollisionMasks);
            var bodies=new Dictionary<uint,uint>();
            foreach(var obj in level.Objects)
                if(obj.Collider is { Kind: not ShapeKind.None } col)
                    bodies.Add(obj.Id,world.AddBody(col,obj.Position,obj.Rotation,obj.Scale,obj.Id));
            using var audio=new ClockAudio();
            var c=new GameContext { Physics=world,Audio=audio,Level=level,LayerTags=project.Data.LayerTags,
                Bodies=bodies,Saves=new Saves(),RequestLevel=_=>throw new InvalidOperationException("level request"),
                RequestExit=()=>throw new InvalidOperationException("exit request"),Log=Console.WriteLine };
            double now=0;
            var type=project.LoadModule();
            var module=(IGameModule)Activator.CreateInstance(type,new object[]{(Func<double>)(()=>now)})!;
            double loopPhase=(Math.Round(10.02*Rate)%AudioFrames)/Rate;
            var references=ReferenceFrames(Path.Combine(project.Root,"Diagnostics/Test1/0c20a3f519ebcda4d837b01113bef7a5.mp4"),
                new double[]{0,1,1.5,2,9.98,loopPhase,loopPhase+.5});
            using var bridge=new RendererBridge(window,Width,Height);
            bool initialized=false;
            var samples=new List<object>();
            var images=new Dictionary<string,FrameImage>();
            VideoTexture? original=null;
            try
            {
                module.Initialize(c); initialized=true;
                Require(audio.Loads==1 && audio.Plays==1 && c.Rendering.Videos.Count==1 &&
                    c.Rendering.Videos[0].NonBlocking && !c.Rendering.Videos[0].Loop,"video initialization");
                Require(c.Rendering.Main.SurfaceEffects.Count>0,"surface effects missing");
                float EffectTime() => c.Rendering.Main.SurfaceEffects.Values.First().TimeSeconds;
                void Sample(string name,double seconds,float dt,bool fallback=false)
                {
                    now=seconds; audio.Frames=(ulong)Math.Round(seconds*Rate); audio.Available=!fallback;
                    module.Update(c,dt);
                    double target=c.Rendering.VideoTimeSeconds;
                    if(!fallback) Require(Math.Abs(target-(audio.Frames%AudioFrames)/(double)Rate)<1e-8,"audio phase");
                    var watch=Stopwatch.StartNew(); long stamp=0; VideoTexture? video=null;
                    var expected=references[Tick(target)];
                    while(true)
                    {
                        bridge.Render(c,project.Root); video=Video(bridge); stamp=Timestamp(video);
                        if(stamp==expected.Time)
                        {
                            Require(FrameHash(video)==expected.Hash,name+" decoded frame differs from sequential reference");
                            break;
                        }
                        if(watch.Elapsed.TotalSeconds>25) throw new TimeoutException($"{name}: target={target}, frame={stamp/1e7}, expected={expected.Time/1e7}");
                        Thread.Sleep(10);
                    }
                    original ??=video;
                    var image=Capture(bridge,c,project.Root); images.Add(name,image);
                    Save(image,Path.Combine(output,name+".png"));
                    samples.Add(new {name,clock=seconds,targetSeconds=target,frameSeconds=stamp/10_000_000.0,
                        frameSha256=expected.Hash,surfaceSeconds=EffectTime(),paused=c.Paused,
                        decodeWaitSeconds=watch.Elapsed.TotalSeconds});
                }
                Sample("start",0,0);
                Sample("playing",1,1);
                module.Command(c,"pause"); Require(c.Paused,"pause"); float frozen=EffectTime();
                Sample("paused",1.5,.5f);
                Require(EffectTime()==frozen && c.Rendering.VideoTimeSeconds>1,"pause clocks");
                module.Command(c,"pause"); Require(!c.Paused,"resume");
                Sample("resumed",2,.5f); Require(EffectTime()>frozen,"surface resume");
                Sample("before-loop",9.98,7.98f);
                Sample("after-loop",10.02,.04f);
                Require(c.Rendering.VideoTimeSeconds<.05,"audio loop");
                double last=c.Rendering.VideoTimeSeconds;
                Sample("fallback",10.52,.5f,true);
                Require(Math.Abs(c.Rendering.VideoTimeSeconds-(last+.5))<1e-8,"fallback anchor");
                var pauseDifference=Difference(images["playing"],images["paused"],out int changed);
                Require(changed>0,"paused video image did not change");
                var loopDifference=Difference(images["before-loop"],images["after-loop"],out _);
                module.Shutdown(c); initialized=false; bridge.Render(c,project.Root);
                Require(Field<IDictionary>(bridge,"videos").Count==0 && c.Rendering.Videos.Count==0 &&
                    audio.Stops==1 && audio.Unloads==1,"shutdown cleanup");
                now=20; audio.Frames=0; audio.Available=true; c.Paused=false;
                module.Initialize(c); initialized=true; module.Update(c,0); bridge.Render(c,project.Root);
                Require(!ReferenceEquals(original,Video(bridge)),"video reused after shutdown");
                module.Shutdown(c); initialized=false; bridge.Render(c,project.Root);
                Require(Field<IDictionary>(bridge,"videos").Count==0 && audio.Stops==2 && audio.Unloads==2,"second cleanup");
                File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                    scope="Published Test1 module, real video decode and production GPU bridge, controlled audio clock",
                    nativeSha256=Sha(native),width=Width,height=Height,samples,pauseDifference,loopDifference,
                    audioLoads=audio.Loads,audioPlays=audio.Plays,audioStops=audio.Stops,audioUnloads=audio.Unloads,
                    audioQueries=audio.Queries,reinitializedWithNewVideo=true
                },new JsonSerializerOptions {WriteIndented=true}));
            }
            finally { if(initialized) module.Shutdown(c); }
            Console.WriteLine("Test1 published video lifecycle passed"); return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
