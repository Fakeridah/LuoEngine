using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;

internal static class Program
{
    const int Width=640, Height=360;
    sealed class Saves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key,T value) { }
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,
        int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)] static extern bool DestroyWindow(nint window);
    static Renderer GetRenderer(RendererBridge bridge) => (Renderer)(typeof(RendererBridge)
        .GetField("renderer",BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(bridge)
        ?? throw new MissingFieldException("renderer"));
    static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    static object Measure(FrameImage a,FrameImage b)
    {
        var x=a.Rgba.Span; var y=b.Rgba.Span; long sum=0; int peak=0,over8=0;
        for(int i=0;i<x.Length;i+=4)
        {
            int r=Math.Abs(x[i]-y[i]),g=Math.Abs(x[i+1]-y[i+1]),bl=Math.Abs(x[i+2]-y[i+2]);
            int d=Math.Max(r,Math.Max(g,bl)); sum+=r+g+bl; peak=Math.Max(peak,d); if(d>8) over8++;
        }
        return new {meanAbsSrgb=sum/(Width*Height*3.0*255),maxChannelDifference=peak,pixelsOver8=over8};
    }
    static Dictionary<int,FrameImage> Sequence(nint window,ProjectFile project,bool reset,bool freshAtCut,string output)
    {
        using var game=new GameSession(project,"luo.first-level",new Saves(),_=>{});
        game.Update(0);
        var c=game.Context; var camera=c.Camera; var position=camera.Position; var rotation=camera.Rotation;
        var post=c.Rendering.PostProcess ?? new ScenePostProcess();
        c.Rendering.PostProcess=post with {Antialiasing=SceneAntialiasingMode.Taa,FastApproximateAntialiasing=false};
        c.Rendering.RenderScalePercent=50; c.Rendering.Upscaling=SceneUpscalingMode.Temporal;
        c.Overlay.Clear(); c.HudLines.Clear(); c.Rendering.Main.ScreenSprites.Clear(); c.Rendering.Main.ScreenTexts.Clear();
        using var bridge=new RendererBridge(window,Width,Height);
        var frames=new Dictionary<int,FrameImage>();
        for(int i=freshAtCut ? 16 : 0;i<32;i++)
        {
            bool cut=i>=16; int step=cut ? i-16 : i;
            Vector3 offset=cut ? new Vector3(1.5f+step*.01f,0,.5f) : new Vector3(step*.01f,0,0);
            camera.Position=position+Vector3.Transform(offset,rotation);
            camera.Rotation=Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY,
                cut ? .65f+step*.001f : step*.001f)*rotation);
            if(i==16 && reset) GetRenderer(bridge).ResetTemporalHistory();
            if(i is 15 or 16 or 23 or 31)
                c.FrameCaptures.Request(f=>frames.Add(i,f),e=>throw new InvalidOperationException("Capture failed",e));
            bridge.Render(c,project.Root);
        }
        foreach(var (i,frame) in frames)
        {
            string path=Path.Combine(output,(freshAtCut?"fresh-":reset?"reset-":"continuous-")+i+".png");
            using var file=File.Create(path); frame.WritePng(file);
        }
        if(frames.Count!=(freshAtCut ? 3 : 4)) throw new InvalidOperationException("Missing captured frames");
        return frames;
    }
    static int Main(string[] args)
    {
        if(args.Length!=4) {Console.Error.WriteLine("project native shaders output"); return 2;}
        nint window=0;
        try
        {
            var project=ProjectFile.Open(args[0]); string native=Path.GetFullPath(args[1]);
            string shaders=Path.GetFullPath(args[2]), output=Path.GetFullPath(args[3]);
            Directory.CreateDirectory(output);
            nint lib=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shaders,"Lit.hlsl"));
            window=CreateWindowExW(0,"STATIC","Luo temporal scene audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            if(window==0) throw new InvalidOperationException("Hidden window creation failed");
            var continuous=Sequence(window,project,false,false,output); var reset=Sequence(window,project,true,false,output);
            var fresh=Sequence(window,project,false,true,output);
            var rows=continuous.Keys.Order().Select(i=>new {frame=i,continuousVsReset=Measure(continuous[i],reset[i]),
                resetVsFresh=fresh.ContainsKey(i) ? Measure(reset[i],fresh[i]) : null}).ToArray();
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                scope="First-level camera motion and a cut with and without explicit temporal history reset",
                nativeSha256=Sha(native),renderScalePercent=50,cutFrame=16,frames=rows},new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Temporal camera-cut sequences captured"); return 0;
        }
        catch(Exception error) {Console.Error.WriteLine(error); return 1;}
        finally {if(window!=0) DestroyWindow(window);}
    }
}
