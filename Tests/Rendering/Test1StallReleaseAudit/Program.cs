using System.Collections;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Audio;
using Luo.Engine;
using Luo.Physics;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;

internal static class Program
{
    const int Width=640,Height=360;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,
        int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)] static extern bool DestroyWindow(nint window);
    static void Require(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    static T Field<T>(object value,string name) =>
        (T)(value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(value)
            ?? throw new MissingFieldException(value.GetType().Name,name));
    sealed class Saves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key,T value) { }
    }
    sealed class MutedAudio : IAudioSystem
    {
        readonly AudioSystem inner;
        public AudioVoicePosition Position { get; private set; }
        public bool Valid { get; private set; }
        public MutedAudio(string root) => inner=new(root);
        public uint Load(string asset) => inner.Load(asset);
        public void Unload(uint sound) => inner.Unload(sound);
        public uint Play(uint sound,float volume=1,bool loop=false,Vector3? position=null,
            float maxDistance=20,AudioBus bus=AudioBus.Effects,float pitch=1) =>
            inner.Play(sound,0,loop,position,maxDistance,bus,pitch);
        public bool TryGetVoicePosition(uint voice,out AudioVoicePosition position)
        {
            Valid=inner.TryGetVoicePosition(voice,out position); if(Valid) Position=position; return Valid;
        }
        public void Stop(uint voice) => inner.Stop(voice);
        public void SetVoicePosition(uint voice,Vector3 position) => inner.SetVoicePosition(voice,position);
        public void SetVoiceVolume(uint voice,float volume) => inner.SetVoiceVolume(voice,0);
        public void SetListener(Vector3 position,Vector3 right) => inner.SetListener(position,right);
        public void SetBusVolume(AudioBus bus,float volume) => inner.SetBusVolume(bus,0);
        public void Update() => inner.Update();
        public void Dispose() => inner.Dispose();
    }
    static void Capture(RendererBridge bridge,GameContext c,string root,string path)
    {
        FrameImage? frame=null; Exception? error=null;
        c.FrameCaptures.Request(f=>frame=f,e=>error=e); bridge.Render(c,root);
        if(error is not null) throw new InvalidOperationException("capture",error);
        using var file=File.Create(path); (frame ?? throw new InvalidOperationException("missing frame")).WritePng(file);
    }
    static int Main(string[] args)
    {
        if(args.Length!=4) return 2;
        nint window=0;
        try
        {
            var project=ProjectFile.Open(args[0]); var level=project.ReadLevel(project.Data.EntryLevel);
            Require(level.Id=="diagnostic.test1","Test1 project");
            nint native=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? native : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[2]),"Lit.hlsl"));
            string output=Path.GetFullPath(args[3]); Directory.CreateDirectory(output);
            window=CreateWindowExW(0,"STATIC","Luo Test1 stall audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            Require(window!=0,"hidden window");
            using var world=new NativePhysicsWorld(); world.SetLayerCollisionMatrix(project.Data.LayerTags.CollisionMasks);
            var bodies=new Dictionary<uint,uint>();
            foreach(var obj in level.Objects)
                if(obj.Collider is { Kind: not ShapeKind.None } col)
                    bodies.Add(obj.Id,world.AddBody(col,obj.Position,obj.Rotation,obj.Scale,obj.Id));
            using var audio=new MutedAudio(project.Root);
            var c=new GameContext { Physics=world,Audio=audio,Level=level,LayerTags=project.Data.LayerTags,
                Bodies=bodies,Saves=new Saves(),RequestLevel=_=>throw new InvalidOperationException("level request"),
                RequestExit=()=>throw new InvalidOperationException("exit request"),Log=Console.WriteLine };
            var module=(IGameModule)Activator.CreateInstance(project.LoadModule())!;
            using var bridge=new RendererBridge(window,Width,Height);
            module.Initialize(c);
            try
            {
                Require(audio.Valid && audio.Position.Loop,"real audio clock unavailable");
                var clock=Stopwatch.StartNew(); double last=0;
                void Update(double dt)
                {
                    audio.Update(); module.Update(c,(float)Math.Min(dt,.1));
                    Require(audio.Valid,"audio clock lost"); var p=audio.Position;
                    double phase=(double)(p.FramesPlayed%(ulong)p.FrameCount)/p.SampleRate;
                    Require(Math.Abs(c.Rendering.VideoTimeSeconds-phase)<1e-8,"video clock differs from audio");
                }
                while(true)
                {
                    double now=clock.Elapsed.TotalSeconds; Update(now-last); last=now; bridge.Render(c,project.Root);
                    if(c.Rendering.VideoTimeSeconds>=.75) break;
                    Require(now<5,"audio did not advance"); Thread.Sleep(10);
                }
                ulong before=audio.Position.FramesPlayed;
                var stall=Stopwatch.StartNew(); Thread.Sleep(2000); double stallSeconds=stall.Elapsed.TotalSeconds;
                double resumedAt=clock.Elapsed.TotalSeconds; Update(resumedAt-last); last=resumedAt;
                ulong after=audio.Position.FramesPlayed;
                double audioAdvance=(double)(after-before)/audio.Position.SampleRate;
                Require(audioAdvance>=1.5,"audio did not advance during stall");
                var renderWatch=Stopwatch.StartNew(); bridge.Render(c,project.Root); renderWatch.Stop();
                double firstRenderMs=renderWatch.Elapsed.TotalMilliseconds;
                Capture(bridge,c,project.Root,Path.Combine(output,"resumed.png"));
                var samples=new List<object>(); double? catchupSeconds=null,firstLag=null;
                while(clock.Elapsed.TotalSeconds-resumedAt<6)
                {
                    double now=clock.Elapsed.TotalSeconds; Update(now-last); last=now;
                    bridge.Render(c,project.Root);
                    var video=(VideoTexture)((ITuple)Field<IDictionary>(bridge,"videos")["test1-video"]!)[2]!;
                    object frame=Field<object>(video,"current");
                    long stamp=(long)frame.GetType().GetProperty("Time")!.GetValue(frame)!;
                    double lag=c.Rendering.VideoTimeSeconds-stamp/10_000_000.0;
                    firstLag ??=lag;
                    samples.Add(new {secondsAfterResume=now-resumedAt,target=c.Rendering.VideoTimeSeconds,
                        frameSeconds=stamp/10_000_000.0,lagSeconds=lag});
                    if(lag>=-.05 && lag<=.15) { catchupSeconds=now-resumedAt; break; }
                    Thread.Sleep(10);
                }
                Require(catchupSeconds.HasValue,"video did not catch up after stall");
                Capture(bridge,c,project.Root,Path.Combine(output,"caught-up.png"));
                File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                    scope="Real muted audio, hidden GPU bridge, skipped updates followed by capped dt",
                    stallSeconds,audioAdvanceSeconds=audioAdvance,firstRenderMilliseconds=firstRenderMs,
                    firstObservedLagSeconds=firstLag,catchupSeconds,samples
                },new JsonSerializerOptions {WriteIndented=true}));
            }
            finally { module.Shutdown(c); }
            bridge.Render(c,project.Root);
            Require(Field<IDictionary>(bridge,"videos").Count==0,"video cleanup");
            Console.WriteLine("Test1 stalled update recovery passed"); return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
