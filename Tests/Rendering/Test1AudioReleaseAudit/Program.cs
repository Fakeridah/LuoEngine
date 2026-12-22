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
    static void Require(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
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
        public AudioVoicePosition Last { get; private set; }
        public bool Valid { get; private set; }
        public int Queries { get; private set; }
        public MutedAudio(string root) => inner=new(root);
        public uint Load(string asset) => inner.Load(asset);
        public void Unload(uint sound) => inner.Unload(sound);
        public uint Play(uint sound,float volume=1,bool loop=false,Vector3? position=null,
            float maxDistance=20,AudioBus bus=AudioBus.Effects,float pitch=1) =>
            inner.Play(sound,0,loop,position,maxDistance,bus,pitch);
        public bool TryGetVoicePosition(uint voice,out AudioVoicePosition position)
        {
            Queries++; Valid=inner.TryGetVoicePosition(voice,out position);
            if(Valid) Last=position; return Valid;
        }
        public void Stop(uint voice) => inner.Stop(voice);
        public void SetVoicePosition(uint voice,Vector3 position) => inner.SetVoicePosition(voice,position);
        public void SetVoiceVolume(uint voice,float volume) => inner.SetVoiceVolume(voice,0);
        public void SetListener(Vector3 position,Vector3 right) => inner.SetListener(position,right);
        public void SetBusVolume(AudioBus bus,float volume) => inner.SetBusVolume(bus,0);
        public void Update() => inner.Update();
        public void Dispose() => inner.Dispose();
    }
    static FrameImage Capture(RendererBridge bridge,GameContext c,string root)
    {
        FrameImage? frame=null; Exception? error=null;
        c.FrameCaptures.Request(f=>frame=f,e=>error=e); bridge.Render(c,root);
        if(error is not null) throw new InvalidOperationException("capture",error);
        return frame ?? throw new InvalidOperationException("missing capture");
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
            window=CreateWindowExW(0,"STATIC","Luo Test1 audio audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            Require(window!=0,"hidden window");
            using var world=new NativePhysicsWorld();
            world.SetLayerCollisionMatrix(project.Data.LayerTags.CollisionMasks);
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
                Require(audio.Valid && audio.Last.Loop && audio.Last.SampleRate>0 && audio.Last.FrameCount>0,"audio device clock unavailable");
                var watch=Stopwatch.StartNew(); double previousTime=0,maxLag=0;
                ulong previousFrames=audio.Last.FramesPlayed;
                int before=0,after=0,frames=0; bool paused=false,resumed=false,captured=false;
                float frozen=0; var observations=new List<object>();
                while(watch.Elapsed.TotalSeconds<18)
                {
                    double time=watch.Elapsed.TotalSeconds;
                    audio.Update(); module.Update(c,(float)(time-previousTime)); previousTime=time;
                    Require(audio.Valid,"audio clock lost"); var pos=audio.Last;
                    Require(pos.FramesPlayed>=previousFrames,"audio clock moved backward"); previousFrames=pos.FramesPlayed;
                    double phase=(double)(pos.FramesPlayed%(ulong)pos.FrameCount)/pos.SampleRate;
                    Require(Math.Abs(c.Rendering.VideoTimeSeconds-phase)<1e-8,"video clock differs from audio");
                    float effect=c.Rendering.Main.SurfaceEffects.Values.First().TimeSeconds;
                    if(time>=2 && !paused) { module.Command(c,"pause"); paused=true; frozen=effect; }
                    if(paused && !resumed && time<3) Require(effect==frozen,"paused surface advanced");
                    if(paused && !resumed && time>=3) { module.Command(c,"pause"); resumed=true; }
                    bridge.Render(c,project.Root); frames++;
                    var video=(VideoTexture)((ITuple)Field<IDictionary>(bridge,"videos")["test1-video"]!)[2]!;
                    object frame=Field<object>(video,"current");
                    long stamp=(long)frame.GetType().GetProperty("Time")!.GetValue(frame)!;
                    double lag=phase-stamp/10_000_000.0;
                    if(lag>=-.05 && lag<=.5 && phase>=1 && phase<=9)
                    {
                        maxLag=Math.Max(maxLag,lag);
                        if(pos.FramesPlayed>=(ulong)pos.FrameCount) after++; else before++;
                        if(pos.FramesPlayed>=(ulong)pos.FrameCount && !captured)
                        {
                            var image=Capture(bridge,c,project.Root);
                            using var f=File.Create(Path.Combine(output,"after-loop.png")); image.WritePng(f);
                            observations.Add(new {audioFrames=pos.FramesPlayed,phaseSeconds=phase,videoSeconds=stamp/10_000_000.0});
                            captured=true;
                        }
                    }
                    if(after>=3 && captured && resumed) break;
                    Thread.Sleep(10);
                }
                Require(paused && resumed && captured && before>=3 && after>=3,"real audio/video did not converge across loop");
                File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                    scope="Published Test1, muted real source voice, production GPU bridge and hidden window",
                    frames,beforeLoopSamples=before,afterLoopSamples=after,maxObservedStableLagSeconds=maxLag,
                    audioQueries=audio.Queries,sampleRate=audio.Last.SampleRate,frameCount=audio.Last.FrameCount,
                    elapsedSeconds=watch.Elapsed.TotalSeconds,observations
                },new JsonSerializerOptions {WriteIndented=true}));
            }
            finally { module.Shutdown(c); }
            Require(Field<IDictionary>(bridge,"videos").Count>0,"video should remain until bridge sync");
            bridge.Render(c,project.Root);
            Require(Field<IDictionary>(bridge,"videos").Count==0,"video cleanup");
            Console.WriteLine("Test1 muted real audio clock and GPU loop passed"); return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
