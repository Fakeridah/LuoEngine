using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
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
    static void Save(FrameImage frame,string path) { using var file=File.Create(path); frame.WritePng(file); }
    static object Difference(FrameImage a,FrameImage b,out int max)
    {
        Require(a.Width==b.Width && a.Height==b.Height,"capture sizes differ");
        var x=a.Rgba.Span; var y=b.Rgba.Span; long sum=0; max=0; int over1=0;
        for(int i=0;i<x.Length;i+=4)
        {
            int r=Math.Abs(x[i]-y[i]),g=Math.Abs(x[i+1]-y[i+1]),b2=Math.Abs(x[i+2]-y[i+2]);
            int d=Math.Max(r,Math.Max(g,b2)); max=Math.Max(max,d); sum+=r+g+b2; if(d>1) over1++;
        }
        return new {meanAbsSrgb=sum/(a.Width*a.Height*3.0*255),maxChannelDifference=max,pixelsOver1=over1};
    }
    static (Vector4 Rect,Vector4 Uv) HorizontalFit(int width,int height,int sourceWidth,int sourceHeight)
    {
        double scaledHeight=width*(double)sourceHeight/sourceWidth;
        if(scaledHeight<=height)
        {
            float h=(float)(scaledHeight/height);
            return (new(0,(1-h)/2,1,h),new(0,0,1,1));
        }
        float uvHeight=(float)(height/scaledHeight);
        return (new(0,0,1,1),new(0,(1-uvHeight)/2,1,uvHeight));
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
            window=CreateWindowExW(0,"STATIC","Luo Test1 resize audit",0x00cf0000,0,0,640,360,0,0,0,0);
            Require(window!=0,"hidden window");
            using var world=new NativePhysicsWorld(); world.SetLayerCollisionMatrix(project.Data.LayerTags.CollisionMasks);
            var bodies=new Dictionary<uint,uint>();
            foreach(var obj in level.Objects)
                if(obj.Collider is { Kind: not ShapeKind.None } col)
                    bodies.Add(obj.Id,world.AddBody(col,obj.Position,obj.Rotation,obj.Scale,obj.Id));
            var c=new GameContext { Physics=world,Audio=SilentAudioSystem.Instance,Level=level,LayerTags=project.Data.LayerTags,
                Bodies=bodies,Saves=new Saves(),RequestLevel=_=>throw new InvalidOperationException("level request"),
                RequestExit=()=>throw new InvalidOperationException("exit request") };
            var module=(IGameModule)Activator.CreateInstance(project.LoadModule(),new object[]{(Func<double>)(()=>0)})!;
            using var bridge=new RendererBridge(window,640,360); module.Initialize(c);
            try
            {
                module.Update(c,0); c.Rendering.PostProcess=null; c.Rendering.Samples=1; c.Rendering.RenderScalePercent=100;
                var original=c.Rendering.Main.CameraBackground ?? throw new InvalidOperationException("background");
                var results=new List<object>(); bool passed=true;
                foreach(var (w,h) in new[]{(640,360),(640,480),(960,405),(360,640),(640,360)})
                {
                    bridge.Resize(w,h); c.Rendering.Main.CameraBackground=original;
                    var fit=Capture(bridge,c,project.Root);
                    Require(fit.Width==w && fit.Height==h,"resize capture dimensions");
                    var video=(VideoTexture)((ITuple)Field<IDictionary>(bridge,"videos")["test1-video"]!)[2]!;
                    var layout=HorizontalFit(w,h,video.Width,video.Height);
                    c.Rendering.Main.CameraBackground=original with { Fit=SceneCameraBackgroundFit.Stretch,Rect=layout.Rect,Uv=layout.Uv };
                    var manual=Capture(bridge,c,project.Root);
                    var difference=Difference(fit,manual,out int max); passed &= max<=1;
                    string id=results.Count+"-"+w+"x"+h;
                    Save(fit,Path.Combine(output,id+"-fit.png")); Save(manual,Path.Combine(output,id+"-manual.png"));
                    results.Add(new {width=w,height=h,sourceWidth=video.Width,sourceHeight=video.Height,
                        manualRect=new[]{layout.Rect.X,layout.Rect.Y,layout.Rect.Z,layout.Rect.W},
                        manualUv=new[]{layout.Uv.X,layout.Uv.Y,layout.Uv.Z,layout.Uv.W},difference});
                }
                File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                    scope="Published Test1, repeated hidden-window resize, video fit versus explicit layout",passed,results
                },new JsonSerializerOptions {WriteIndented=true}));
                Require(passed,"fit differs from explicit layout");
            }
            finally { module.Shutdown(c); }
            bridge.Render(c,project.Root); Console.WriteLine("Test1 resized video fit passed"); return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
