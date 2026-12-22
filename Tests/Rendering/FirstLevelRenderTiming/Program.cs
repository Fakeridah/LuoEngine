using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Physics;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;

internal static class Program
{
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
    static FrameImage Capture(RendererBridge bridge,GameContext c,string root)
    {
        FrameImage? frame=null; Exception? error=null;
        c.FrameCaptures.Request(f=>frame=f,e=>error=e); bridge.Render(c,root);
        if(error is not null) throw new InvalidOperationException("capture",error);
        return frame ?? throw new InvalidOperationException("missing frame");
    }
    static double Milliseconds(long ticks) => ticks*1000.0/Stopwatch.Frequency;
    static int Main(string[] args)
    {
        if(args.Length!=4) return 2;
        nint window=0;
        try
        {
            var project=ProjectFile.Open(args[0]); var level=project.ReadLevel("luo.first-level");
            nint native=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? native : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[2]),"Lit.hlsl"));
            string output=Path.GetFullPath(args[3]); Directory.CreateDirectory(output);
            window=CreateWindowExW(0,"STATIC","Luo render timing",0x00cf0000,0,0,1280,720,0,0,0,0);
            Require(window!=0,"hidden window");
            using var world=new NativePhysicsWorld(); world.SetLayerCollisionMatrix(project.Data.LayerTags.CollisionMasks);
            var bodies=new Dictionary<uint,uint>();
            foreach(var obj in level.Objects)
                if(obj.Collider is { Kind: not ShapeKind.None } col)
                    bodies.Add(obj.Id,world.AddBody(col,obj.Position,obj.Rotation,obj.Scale,obj.Id));
            var c=new GameContext { Physics=world,Audio=SilentAudioSystem.Instance,Level=level,LayerTags=project.Data.LayerTags,
                Bodies=bodies,Saves=new Saves(),AvailableLevelIds=project.Data.Levels.Keys.ToHashSet(StringComparer.Ordinal),
                RequestLevel=_=>throw new InvalidOperationException("level request"),
                RequestExit=()=>throw new InvalidOperationException("exit request"),Log=Console.WriteLine };
            var module=(IGameModule)Activator.CreateInstance(project.LoadModule())!;
            using var bridge=new RendererBridge(window,1280,720);
            Field<Renderer>(bridge,"renderer").VSync=false;
            module.Initialize(c);
            try
            {
                module.Update(c,0); var position=c.Camera.Position; var rotation=c.Camera.Rotation;
                var originalPost=c.Rendering.PostProcess; var results=new List<object>();
                foreach(var (width,height) in new[]{(1280,720),(1920,1080)})
                foreach(bool temporal in new[]{false,true})
                {
                    bridge.Resize(width,height);
                    c.Rendering.RenderScalePercent=temporal ? 50 : 100;
                    c.Rendering.Upscaling=temporal ? SceneUpscalingMode.Temporal : SceneUpscalingMode.Linear;
                    c.Rendering.PostProcess=temporal
                        ? (originalPost ?? new ScenePostProcess()) with { Antialiasing=SceneAntialiasingMode.Off,FastApproximateAntialiasing=false }
                        : originalPost;
                    void Pose(int i)
                    {
                        float yaw=MathF.Sin(i*.05f)*MathF.PI/18;
                        c.Camera.Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw)*rotation;
                        c.Camera.Position=position;
                    }
                    for(int i=0;i<30;i++) { Pose(i); bridge.Render(c,project.Root); }
                    var times=new double[120]; long allocated=GC.GetAllocatedBytesForCurrentThread();
                    for(int i=0;i<times.Length;i++)
                    {
                        Pose(i+30); long start=Stopwatch.GetTimestamp(); bridge.Render(c,project.Root);
                        times[i]=Milliseconds(Stopwatch.GetTimestamp()-start);
                    }
                    allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
                    Array.Sort(times);
                    var readbacks=new double[3]; FrameImage? image=null;
                    for(int i=0;i<readbacks.Length;i++)
                    {
                        Pose(150+i); long start=Stopwatch.GetTimestamp(); image=Capture(bridge,c,project.Root);
                        readbacks[i]=Milliseconds(Stopwatch.GetTimestamp()-start);
                        Require(image.Width==width && image.Height==height,"readback dimensions");
                    }
                    string name=$"{width}x{height}-"+(temporal ? "temporal50" : "default100");
                    using(var file=File.Create(Path.Combine(output,name+".png"))) image!.WritePng(file);
                    results.Add(new {width,height,renderScale=c.Rendering.RenderScalePercent,
                        upscaling=c.Rendering.Upscaling.ToString(),warmupFrames=30,measuredFrames=times.Length,
                        submitMedianMs=times[59],submitP95Ms=times[113],submitMaxMs=times[^1],
                        managedBytesPerFrame=allocated/(double)times.Length,renderAndReadbackMs=readbacks});
                }
                File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                    scope="Hidden-window first-level bridge timing, VSync off; CPU wall time includes Present",
                    gpuTimestampMeasured=false,results
                },new JsonSerializerOptions {WriteIndented=true}));
            }
            finally { module.Shutdown(c); }
            Console.WriteLine("First-level timing audit completed"); return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
