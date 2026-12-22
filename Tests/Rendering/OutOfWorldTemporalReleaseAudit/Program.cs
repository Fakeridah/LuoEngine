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
    static void Require(bool value,string message)
    {
        if(!value) throw new InvalidOperationException(message);
    }
    static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    static FrameImage Capture(RendererBridge bridge,GameContext c,string root)
    {
        c.Overlay.Clear(); c.HudLines.Clear(); c.Rendering.Main.ScreenSprites.Clear(); c.Rendering.Main.ScreenTexts.Clear();
        FrameImage? frame=null; Exception? failure=null;
        c.FrameCaptures.Request(f=>frame=f,e=>failure=e);
        bridge.Render(c,root);
        if(failure!=null) throw new InvalidOperationException("GPU capture failed",failure);
        return frame ?? throw new InvalidOperationException("Missing GPU capture");
    }
    static object Difference(FrameImage a,FrameImage b,out int peak,out int over8)
    {
        Require(a.Width==b.Width && a.Height==b.Height,"Frame size differs");
        var x=a.Rgba.Span; var y=b.Rgba.Span; long sum=0; peak=0; over8=0;
        for(int i=0;i<x.Length;i+=4)
        {
            int r=Math.Abs(x[i]-y[i]),g=Math.Abs(x[i+1]-y[i+1]),bl=Math.Abs(x[i+2]-y[i+2]);
            int d=Math.Max(r,Math.Max(g,bl)); sum+=r+g+bl; peak=Math.Max(peak,d); if(d>8) over8++;
        }
        return new {meanAbsSrgb=sum/(a.Width*a.Height*3.0*255),peak,over8};
    }
    static void Save(FrameImage frame,string path) { using var file=File.Create(path); frame.WritePng(file); }
    static void MovePlayerOutside(GameSession game)
    {
        var field=typeof(GameSession).GetField("module",BindingFlags.Instance|BindingFlags.NonPublic)
            ?? throw new MissingFieldException("module");
        var module=field.GetValue(game) ?? throw new InvalidOperationException("Missing module");
        var player=module.GetType().GetProperty("Player")?.GetValue(module)
            ?? throw new InvalidOperationException("Missing player");
        var method=player.GetType().GetMethod("RestorePose")
            ?? throw new MissingMethodException("RestorePose");
        method.Invoke(player,new object[]{new Vector3(10001,0,0),Quaternion.Identity,Vector3.Zero,1,false,0f,Vector3.Zero});
    }
    static int Main(string[] args)
    {
        if(args.Length!=4) { Console.Error.WriteLine("project native shaders output"); return 2; }
        nint actualWindow=0,controlWindow=0,freshWindow=0;
        try
        {
            var project=ProjectFile.Open(args[0]); string native=Path.GetFullPath(args[1]);
            string shaders=Path.GetFullPath(args[2]),output=Path.GetFullPath(args[3]); Directory.CreateDirectory(output);
            nint lib=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shaders,"Lit.hlsl"));
            actualWindow=CreateWindowExW(0,"STATIC","Luo return audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            controlWindow=CreateWindowExW(0,"STATIC","Luo control audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            freshWindow=CreateWindowExW(0,"STATIC","Luo fresh audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            Require(actualWindow!=0 && controlWindow!=0 && freshWindow!=0,"Hidden windows unavailable");
            using var game=new GameSession(project,"luo.first-level",new Saves(),_=>{});
            var c=game.Context; game.Update(0);
            for(int i=0;i<64;i++) game.FixedUpdate(new InputState(),1f/128);
            game.Update(0);
            var post=c.Rendering.PostProcess ?? new ScenePostProcess();
            c.Rendering.PostProcess=post with {Antialiasing=SceneAntialiasingMode.Off,
                FastApproximateAntialiasing=false,Dithering=false};
            c.Rendering.RenderScalePercent=50; c.Rendering.Upscaling=SceneUpscalingMode.Temporal;
            object controlDifference;
            using(var control=new RendererBridge(controlWindow,Width,Height))
            {
                for(int i=0;i<16;i++) Capture(control,c,project.Root);
                var pos=c.Camera.Position; var rot=c.Camera.Rotation;
                try
                {
                    c.Camera.Position=pos+Vector3.Transform(new Vector3(1.5f,0,.5f),rot);
                    c.Camera.Rotation=Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY,.65f)*rot);
                    var retained=Capture(control,c,project.Root);
                    using var fresh=new RendererBridge(freshWindow,Width,Height);
                    var clean=Capture(fresh,c,project.Root);
                    controlDifference=Difference(retained,clean,out _,out int changed);
                    Require(changed>0,"Positive control did not show temporal history");
                }
                finally { c.Camera.Position=pos; c.Camera.Rotation=rot; }
            }
            using var bridge=new RendererBridge(actualWindow,Width,Height);
            var spawnCamera=c.Camera.Position;
            long initial=c.Camera.TemporalHistoryRevision;
            for(int i=0;i<16;i++) Capture(bridge,c,project.Root);
            for(int i=0;i<32;i++)
            {
                game.FixedUpdate(new InputState {Move=new Vector2(0,1)},1f/128);
                Capture(bridge,c,project.Root);
            }
            Require(c.Camera.TemporalHistoryRevision==initial,"Continuous movement reset history");
            var before=c.Camera.Position;
            Require(Vector3.Distance(spawnCamera,before)>.05f,"Camera did not move");
            MovePlayerOutside(game);
            game.FixedUpdate(new InputState(),1f/128);
            long returned=c.Camera.TemporalHistoryRevision;
            Require(returned==initial+1,"Return did not request exactly one history reset");
            game.Update(0);
            Require(Vector3.Distance(before,c.Camera.Position)>.05f,"Camera did not return");
            var actual=Capture(bridge,c,project.Root);
            using var freshBridge=new RendererBridge(freshWindow,Width,Height);
            var freshFrame=Capture(freshBridge,c,project.Root);
            var difference=Difference(actual,freshFrame,out int peak,out int over8);
            Save(actual,Path.Combine(output,"returned.png")); Save(freshFrame,Path.Combine(output,"fresh.png"));
            game.FixedUpdate(new InputState(),1f/128);
            Require(c.Camera.TemporalHistoryRevision==returned,"Reset repeated on following tick");
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                scope="Published first-level out-of-world return and temporal GPU history",
                nativeSha256=Sha(native),renderScalePercent=50,dithering=false,initialRevision=initial,
                returnedRevision=returned,cameraReturnDistance=Vector3.Distance(before,c.Camera.Position),
                positiveControl=controlDifference,returnedVsFresh=difference,followingTickPreservedRevision=true
            },new JsonSerializerOptions {WriteIndented=true}));
            Require(peak<=1,"Returned frame differs from fresh history by more than one RGB value");
            Console.WriteLine("Out-of-world temporal history audit passed"); return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally
        {
            if(freshWindow!=0) DestroyWindow(freshWindow);
            if(controlWindow!=0) DestroyWindow(controlWindow);
            if(actualWindow!=0) DestroyWindow(actualWindow);
        }
    }
}
