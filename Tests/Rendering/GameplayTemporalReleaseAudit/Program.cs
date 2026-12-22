using System.Numerics;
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
    static void Require(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    static FrameImage Capture(RendererBridge bridge,GameContext c,string root)
    {
        FrameImage? frame=null; Exception? failure=null;
        c.Overlay.Clear(); c.HudLines.Clear(); c.Rendering.Main.ScreenSprites.Clear(); c.Rendering.Main.ScreenTexts.Clear();
        c.FrameCaptures.Request(f=>frame=f,e=>failure=e);
        bridge.Render(c,root);
        if(failure is not null) throw new InvalidOperationException("Frame capture failed",failure);
        return frame ?? throw new InvalidOperationException("Missing frame");
    }
    static object Difference(FrameImage a,FrameImage b)
    {
        var x=a.Rgba.Span; var y=b.Rgba.Span; long sum=0; int peak=0,over8=0;
        for(int i=0;i<x.Length;i+=4)
        {
            int r=Math.Abs(x[i]-y[i]),g=Math.Abs(x[i+1]-y[i+1]),bl=Math.Abs(x[i+2]-y[i+2]);
            int d=Math.Max(r,Math.Max(g,bl)); sum+=r+g+bl; peak=Math.Max(peak,d); if(d>8) over8++;
        }
        return new {meanAbsSrgb=sum/(Width*Height*3.0*255),maxChannelDifference=peak,pixelsOver8=over8};
    }
    static void Save(FrameImage frame,string path) { using var file=File.Create(path); frame.WritePng(file); }
    static int Main(string[] args)
    {
        if(args.Length!=4) {Console.Error.WriteLine("project native shaders output"); return 2;}
        nint window=0,freshWindow=0;
        try
        {
            var project=ProjectFile.Open(args[0]); string native=Path.GetFullPath(args[1]);
            string shaders=Path.GetFullPath(args[2]), output=Path.GetFullPath(args[3]); Directory.CreateDirectory(output);
            nint lib=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shaders,"Lit.hlsl"));
            window=CreateWindowExW(0,"STATIC","Luo camera audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            freshWindow=CreateWindowExW(0,"STATIC","Luo fresh camera audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            Require(window!=0 && freshWindow!=0,"Hidden window creation failed");
            using var game=new GameSession(project,"luo.first-level",new Saves(),_=>{});
            var c=game.Context; game.Update(0);
            for(int i=0;i<64;i++) game.FixedUpdate(new InputState(),1f/128);
            game.Update(0);
            var post=c.Rendering.PostProcess ?? new ScenePostProcess();
            c.Rendering.PostProcess=post with {Antialiasing=SceneAntialiasingMode.Taa,FastApproximateAntialiasing=false};
            c.Rendering.RenderScalePercent=50; c.Rendering.Upscaling=SceneUpscalingMode.Temporal;
            long initial=c.Camera.TemporalHistoryRevision;
            game.Command("loadloc"); Require(c.Camera.TemporalHistoryRevision==initial,"Failed restore reset history");
            game.Command("saveloc"); var savedPosition=c.Camera.Position;
            using var bridge=new RendererBridge(window,Width,Height);
            for(int i=0;i<8;i++) Capture(bridge,c,project.Root);
            long savedRevision=c.Camera.TemporalHistoryRevision;
            for(int i=0;i<32;i++)
            {
                game.FixedUpdate(new InputState {Move=new Vector2(0,1)},1f/128);
                Capture(bridge,c,project.Root);
            }
            Require(c.Camera.TemporalHistoryRevision==savedRevision,"Continuous movement reset history");
            float distance=Vector3.Distance(savedPosition,c.Camera.Position);
            Require(distance>.05f,"Movement did not move camera");
            game.Command("loadloc"); long restoredRevision=c.Camera.TemporalHistoryRevision;
            Require(restoredRevision>savedRevision,"Successful restore did not reset history");
            game.FixedUpdate(new InputState(),1f/128); game.Update(0);
            var restored=Capture(bridge,c,project.Root);
            using var freshBridge=new RendererBridge(freshWindow,Width,Height);
            var fresh=Capture(freshBridge,c,project.Root);
            Save(restored,Path.Combine(output,"restored.png")); Save(fresh,Path.Combine(output,"fresh.png"));
            var x=restored.Rgba.Span; var y=fresh.Rgba.Span;
            int max=0; for(int i=0;i<x.Length;i++) max=Math.Max(max,Math.Abs(x[i]-y[i]));
            Require(max<=1,"Restored history differs from fresh history by more than one color value");
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                scope="Actual first-level save and restore through the production bridge and published native renderer",
                nativeSha256=Sha(native),renderScalePercent=50,initialRevision=initial,savedRevision,
                restoredRevision,movementMeters=distance,restoredVsFresh=Difference(restored,fresh),
                failedRestorePreservedRevision=true,continuousMovementPreservedRevision=true
            },new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("First-level restore and temporal GPU comparison passed"); return 0;
        }
        catch(Exception error) {Console.Error.WriteLine(error); return 1;}
        finally {if(freshWindow!=0) DestroyWindow(freshWindow); if(window!=0) DestroyWindow(window);}
    }
}
