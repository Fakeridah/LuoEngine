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
    static object Difference(FrameImage a,FrameImage b)
    {
        Require(a.Width==b.Width && a.Height==b.Height,"Frame dimensions differ");
        var x=a.Rgba.Span; var y=b.Rgba.Span; long sum=0; int peak=0,over8=0;
        for(int i=0;i<x.Length;i+=4)
        {
            int r=Math.Abs(x[i]-y[i]),g=Math.Abs(x[i+1]-y[i+1]),bl=Math.Abs(x[i+2]-y[i+2]);
            int d=Math.Max(r,Math.Max(g,bl)); sum+=r+g+bl; peak=Math.Max(peak,d);
            if(d>8) over8++;
        }
        return new {meanAbsSrgb=sum/(a.Width*a.Height*3.0*255),maxChannelDifference=peak,pixelsOver8=over8};
    }
    static bool Equal(FrameImage a,FrameImage b) =>
        a.Width==b.Width && a.Height==b.Height && a.Rgba.Span.SequenceEqual(b.Rgba.Span);
    static FrameImage Capture(RendererBridge bridge,GameContext c,string root)
    {
        FrameImage? frame=null; Exception? error=null;
        c.FrameCaptures.Request(f=>frame=f,e=>error=e); bridge.Render(c,root);
        if(error is not null) throw new InvalidOperationException("Capture failed",error);
        return frame ?? throw new InvalidOperationException("Missing capture");
    }
    static FrameImage[] Sequence(nint window,ProjectFile project,int fromW,int fromH,int fromScale,
        int toW,int toH,int toScale,bool reference,bool noOpControl)
    {
        using var game=new GameSession(project,"luo.first-level",new Saves(),_=>{});
        game.Update(0);
        var c=game.Context; var position=c.Camera.Position; var rotation=c.Camera.Rotation;
        var post=c.Rendering.PostProcess ?? new ScenePostProcess();
        c.Rendering.PostProcess=post with {Antialiasing=SceneAntialiasingMode.Off,FastApproximateAntialiasing=false};
        c.Rendering.Upscaling=SceneUpscalingMode.Temporal;
        c.Rendering.RenderScalePercent=reference ? toScale : fromScale;
        c.Overlay.Clear(); c.HudLines.Clear(); c.Rendering.Main.ScreenSprites.Clear(); c.Rendering.Main.ScreenTexts.Clear();
        using var bridge=new RendererBridge(window,reference ? toW : fromW,reference ? toH : fromH);
        void Pose(int i,bool cut)
        {
            var offset=cut ? new Vector3(1.5f+i*.01f,0,.5f) : new Vector3(i*.01f,0,0);
            c.Camera.Position=position+Vector3.Transform(offset,rotation);
            c.Camera.Rotation=Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitY,
                cut ? .65f+i*.001f : i*.001f)*rotation);
        }
        if(!reference)
        {
            for(int i=0;i<16;i++) { Pose(i,false); bridge.Render(c,project.Root); }
            if(!noOpControl)
            {
                bridge.Resize(toW,toH);
                c.Rendering.RenderScalePercent=toScale;
            }
        }
        var frames=new FrameImage[3];
        for(int i=0;i<frames.Length;i++) { Pose(i,true); frames[i]=Capture(bridge,c,project.Root); }
        return frames;
    }
    static int Main(string[] args)
    {
        if(args.Length!=4) return 2;
        nint window=0;
        try
        {
            var project=ProjectFile.Open(args[0]);
            nint native=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? native : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[2]),"Lit.hlsl"));
            string output=Path.GetFullPath(args[3]); Directory.CreateDirectory(output);
            window=CreateWindowExW(0,"STATIC","Luo temporal resize audit",0x00cf0000,0,0,800,450,0,0,0,0);
            Require(window!=0,"Hidden window creation failed");
            var cases=new[] {
                (name:"resize",fw:640,fh:360,fs:50,tw:800,th:450,ts:50,noOp:false),
                (name:"scale-up",fw:640,fh:360,fs:50,tw:640,th:360,ts:75,noOp:false),
                (name:"scale-down",fw:640,fh:360,fs:75,tw:640,th:360,ts:50,noOp:false),
                (name:"no-op",fw:640,fh:360,fs:50,tw:640,th:360,ts:50,noOp:true)
            };
            var results=new List<object>(); bool success=true;
            foreach(var t in cases)
            {
                var changed=Sequence(window,project,t.fw,t.fh,t.fs,t.tw,t.th,t.ts,false,false);
                var reference=Sequence(window,project,t.fw,t.fh,t.fs,t.tw,t.th,t.ts,!t.noOp,t.noOp);
                FrameImage[]? fresh=t.noOp
                    ? Sequence(window,project,t.fw,t.fh,t.fs,t.tw,t.th,t.ts,true,false) : null;
                bool matches=changed.Zip(reference,Equal).All(x=>x);
                bool historyRetained=!t.noOp || !Equal(changed[0],fresh![0]);
                success &= matches && historyRetained;
                for(int i=0;i<changed.Length;i++)
                    Require(changed[i].Width==t.tw && changed[i].Height==t.th,"Unexpected output dimensions");
                using(var f=File.Create(Path.Combine(output,t.name+"-actual.png"))) changed[0].WritePng(f);
                using(var f=File.Create(Path.Combine(output,t.name+"-reference.png"))) reference[0].WritePng(f);
                results.Add(new {t.name,from=new[]{t.fw,t.fh,t.fs},to=new[]{t.tw,t.th,t.ts},
                    matches,historyRetained,frames=changed.Select((f,i)=>new {frame=i,difference=Difference(f,reference[i])}),
                    noOpVsFresh=t.noOp ? Difference(changed[0],fresh![0]) : null});
            }
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                success,scope="Published first-level temporal resize and render-scale history",results
            },new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Temporal resize audit: "+success);
            return success ? 0 : 1;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}


