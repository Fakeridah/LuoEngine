using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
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
    static void Configure(GameContext c)
    {
        var post=c.Rendering.PostProcess ?? new ScenePostProcess();
        c.Rendering.PostProcess=post with { Antialiasing=SceneAntialiasingMode.Off,FastApproximateAntialiasing=false };
        c.Rendering.Upscaling=SceneUpscalingMode.Temporal;
        c.Rendering.RenderScalePercent=50;
        c.Overlay.Clear(); c.HudLines.Clear(); c.Rendering.Main.ScreenSprites.Clear(); c.Rendering.Main.ScreenTexts.Clear();
    }
    static FrameImage Capture(RendererBridge bridge,GameContext c,string root)
    {
        FrameImage? frame=null; Exception? failure=null;
        c.FrameCaptures.Request(f=>frame=f,e=>failure=e); bridge.Render(c,root);
        if(failure!=null) throw new InvalidOperationException("GPU capture failed",failure);
        return frame ?? throw new InvalidOperationException("Missing GPU capture");
    }
    static object Difference(FrameImage a,FrameImage b)
    {
        Require(a.Width==b.Width && a.Height==b.Height,"Frame dimensions differ");
        var x=a.Rgba.Span; var y=b.Rgba.Span;
        int max=0,over8=0; long total=0;
        for(int i=0;i<x.Length;i+=4)
        {
            int r=Math.Abs(x[i]-y[i]),g=Math.Abs(x[i+1]-y[i+1]),bl=Math.Abs(x[i+2]-y[i+2]);
            int d=Math.Max(r,Math.Max(g,bl)); max=Math.Max(max,d); total+=r+g+bl;
            if(d>8) over8++;
        }
        return new { maxChannelDifference=max,pixelsOver8=over8,meanAbsSrgb=total/(a.Width*a.Height*3.0*255) };
    }
    static void RequireEqual(FrameImage a,FrameImage b,string label)
    {
        Require(a.Width==b.Width && a.Height==b.Height && a.Rgba.Span.SequenceEqual(b.Rgba.Span),label);
    }
    static int Main(string[] args)
    {
        if(args.Length!=4) return 2;
        nint window=0,referenceWindow=0;
        try
        {
            var project=ProjectFile.Open(args[0]);
            nint native=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? native : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[2]),"Lit.hlsl"));
            string output=Path.GetFullPath(args[3]); Directory.CreateDirectory(output);
            window=CreateWindowExW(0,"STATIC","Luo level transition",0x00cf0000,0,0,Width,Height,0,0,0,0);
            referenceWindow=CreateWindowExW(0,"STATIC","Luo level reference",0x00cf0000,0,0,Width,Height,0,0,0,0);
            Require(window!=0 && referenceWindow!=0,"Hidden windows unavailable");
            using var game=new GameSession(project,"luo.first-level",new Saves(),_=>{});
            game.Update(0);
            using var bridge=new RendererBridge(window,Width,Height);
            var rows=new List<object>();
            foreach(string target in new[]{"test.coordinate.start","test.coordinate.checkpoint","luo.first-level"})
            {
                var before=game.Context;
                Configure(before);
                for(int i=0;i<12;i++) bridge.Render(before,project.Root);
                before.RequestLevel(target);
                Require(game.ApplyPendingLevel(),"Level transition failed: "+target);
                var context=game.Context;
                Require(!ReferenceEquals(before,context),"Level context did not change");
                Require(context.Level.Id==target,"Unexpected level id: "+context.Level.Id);
                Configure(context);
                using var reference=new RendererBridge(referenceWindow,Width,Height);
                var frames=new List<object>();
                for(int i=0;i<3;i++)
                {
                    var actual=Capture(bridge,context,project.Root);
                    var fresh=Capture(reference,context,project.Root);
                    if(!actual.Rgba.Span.SequenceEqual(fresh.Rgba.Span))
                    {
                        var field=typeof(RendererBridge).GetField("renderer",BindingFlags.Instance|BindingFlags.NonPublic)
                            ?? throw new MissingFieldException("renderer");
                        ((Renderer)field.GetValue(bridge)!).ResetTemporalHistory();
                        var reset=Capture(bridge,context,project.Root);
                        string prefix=Path.Combine(output,target+"-frame"+i);
                        using(var f=File.Create(prefix+"-actual.png")) actual.WritePng(f);
                        using(var f=File.Create(prefix+"-fresh.png")) fresh.WritePng(f);
                        using(var f=File.Create(prefix+"-reset.png")) reset.WritePng(f);
                        File.WriteAllText(Path.Combine(output,"failure-diagnostics.json"),JsonSerializer.Serialize(new {
                            target,frame=i,actualVsFresh=Difference(actual,fresh),resetVsFresh=Difference(reset,fresh)
                        },new JsonSerializerOptions {WriteIndented=true}));
                        throw new InvalidOperationException(target+" frame "+i+" differs from fresh history");
                    }
                    frames.Add(new {frame=i,difference=Difference(actual,fresh)});
                    if(i==0)
                        using(var f=File.Create(Path.Combine(output,target+"-first.png"))) actual.WritePng(f);
                }
                context.RequestLevel("missing-render-audit-level");
                Require(!game.ApplyPendingLevel() && ReferenceEquals(context,game.Context),"Failed load replaced context");
                string? loadError=game.TakeLoadError();
                var afterFailure=Capture(bridge,context,project.Root);
                var referenceAfterFailure=Capture(reference,context,project.Root);
                RequireEqual(afterFailure,referenceAfterFailure,target+" failed load changed history");
                rows.Add(new {target,frames,failedLoadHistoryPreserved=true,loadErrorReported=loadError!=null,
                              failedLoadDifference=Difference(afterFailure,referenceAfterFailure)});
            }
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                success=true,scope="Published level changes and failed load with temporal GPU readback",results=rows
            },new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Level transition temporal audit passed"); return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(referenceWindow!=0) DestroyWindow(referenceWindow); if(window!=0) DestroyWindow(window); }
    }
}

