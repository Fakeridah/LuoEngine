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
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Inspect(nint renderer,
        out int width,out int height,out int samples,out int precise,out int draws);
    static T Field<T>(object obj,string name) => (T)(obj.GetType()
        .GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(obj)
        ?? throw new MissingFieldException(obj.GetType().FullName,name));

    static int Main(string[] args)
    {
        if(args.Length!=5 || args[4] is not ("production" or "inspect"))
        { Console.Error.WriteLine("project native shaders output production|inspect"); return 2; }
        nint window=0;
        try
        {
            string mode=args[4], output=Path.GetFullPath(args[3]);
            Directory.CreateDirectory(output);
            var project=ProjectFile.Open(args[0]);
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[2]),"Lit.hlsl"));
            window=CreateWindowExW(0,"STATIC","Luo path audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            if(window==0) throw new InvalidOperationException("Hidden window creation failed.");
            using var game=new GameSession(project,"luo.first-level",new Saves(),_=>{});
            game.Update(0);
            var ctx=game.Context; var plan=ctx.Rendering;
            int visible=ctx.Level.Objects.Count(o=>o.Visible && !string.IsNullOrWhiteSpace(o.Mesh));
            int submitted=ctx.Level.Objects.Count(o=>o.Visible && !string.IsNullOrWhiteSpace(o.Mesh) && !plan.Main.HiddenObjects.Contains(o.Id));
            using var bridge=new RendererBridge(window,Width,Height);
            var renderer=Field<Renderer>(bridge,"renderer");
            bridge.Render(ctx,project.Root);
            var frame=renderer.ReadMainFrame();
            using(var png=File.Create(Path.Combine(output,"first-level.png"))) frame.WritePng(png);
            File.WriteAllBytes(Path.Combine(output,"first-level.rgba"),frame.Rgba.ToArray());
            int? w=null,h=null,samples=null,precision=null,draws=null;
            bool inspectionSucceeded=true;
            if(mode=="inspect")
            {
                var inspect=Marshal.GetDelegateForFunctionPointer<Inspect>(NativeLibrary.GetExport(lib,"LuoCaptureGetMainGBuffer"));
                nint handle=Field<nint>(renderer,"handle");
                inspectionSucceeded=inspect(handle,out int iw,out int ih,out int iss,out int ip,out int id)==1;
                w=iw; h=ih; samples=iss; precision=ip; draws=id;
            }
            int expectedW=Math.Max(1,(Width*plan.RenderScalePercent+50)/100);
            int expectedH=Math.Max(1,(Height*plan.RenderScalePercent+50)/100);
            var light=ctx.Level.LightDirection; var cam=ctx.Camera;
            int colors=0; var unique=new HashSet<int>(); var pixels=frame.Rgba.Span;
            for(int i=0;i<pixels.Length;i+=4) unique.Add((pixels[i]<<16)|(pixels[i+1]<<8)|pixels[i+2]);
            colors=unique.Count;
            bool passed=ctx.Level.Id=="luo.first-level" && visible>0 && submitted>0 && colors>32 &&
                light.LengthSquared()>.5f && ctx.Level.LightIntensity>0 && inspectionSucceeded &&
                (mode!="inspect" || (w==expectedW && h==expectedH && samples==plan.Samples && draws==submitted));
            var report=new { mode,passed,level=ctx.Level.Id,visible,submitted,distinctRgb=colors,
                expected=new {width=expectedW,height=expectedH,samples=plan.Samples,draws=submitted},
                measured=new {width=w,height=h,samples,fullPrecision=precision,draws,inspectionSucceeded},
                renderScalePercent=plan.RenderScalePercent,post=plan.PostProcess,upscaling=plan.Upscaling.ToString(),
                light=new {light.X,light.Y,light.Z,intensity=ctx.Level.LightIntensity},
                camera=new {cam.Position.X,cam.Position.Y,cam.Position.Z,cam.VerticalFov,cam.Near,cam.Far} };
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine(JsonSerializer.Serialize(report));
            return passed ? 0 : 3;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
