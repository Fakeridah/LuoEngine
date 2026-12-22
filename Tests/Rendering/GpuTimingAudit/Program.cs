using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Luo.Engine;
using Luo.Physics;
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
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Begin(nint renderer,uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Finish(nint renderer,[Out] double[] values,uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate nint LastError();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl,CharSet=CharSet.Unicode)]
    delegate int Adapter(nint renderer,StringBuilder name,nuint capacity);
    static void Require(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    static T Export<T>(nint library,string name) where T:Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library,name));
    static nint Handle(RendererBridge bridge)
    {
        var renderer=(Renderer)(typeof(RendererBridge).GetField("renderer",BindingFlags.Instance|BindingFlags.NonPublic)
            ?.GetValue(bridge) ?? throw new MissingFieldException("renderer"));
        return (nint)(typeof(Renderer).GetField("handle",BindingFlags.Instance|BindingFlags.NonPublic)
            ?.GetValue(renderer) ?? throw new MissingFieldException("handle"));
    }
    static double Percentile(double[] values,double p) => values.OrderBy(x=>x).ElementAt((int)Math.Ceiling(p*values.Length)-1);
    static int Main(string[] args)
    {
        if(args.Length!=6) { Console.Error.WriteLine("mode project physics shaders renderer output"); return 2; }
        nint window=0;
        try
        {
            bool timing=args[0]=="timed"; Require(timing || args[0]=="reference","Invalid mode");
            string shader=Path.GetFullPath(args[3]), output=Path.GetFullPath(args[5]);
            Environment.SetEnvironmentVariable("LUO_NATIVE_DIR",Path.GetDirectoryName(Path.GetFullPath(args[2])));
            nint render=NativeLibrary.Load(Path.GetFullPath(args[4]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? render : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shader,"Lit.hlsl"));
            var project=ProjectFile.Open(args[1]);
            using var game=new GameSession(project,"luo.first-level",new Saves(),_=>{});
            game.Update(0); var c=game.Context;
            Directory.CreateDirectory(output);
            window=CreateWindowExW(0,"STATIC","Luo GPU timing audit",0x00cf0000,0,0,640,360,0,0,0,0);
            Require(window!=0,"Hidden window creation failed");
            RendererBridge Create(int w,int h)
            {
                var bridge=new RendererBridge(window,w,h);
                var renderer=(Renderer)typeof(RendererBridge).GetField("renderer",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(bridge)!;
                renderer.VSync=false; return bridge;
            }
            using(var bridge=Create(640,360))
            {
                FrameImage? image=null; Exception? failure=null;
                c.FrameCaptures.Request(f=>image=f,e=>failure=e); bridge.Render(c,project.Root);
                if(failure is not null) throw new InvalidOperationException("Frame capture failed",failure);
                Require(image is not null,"Missing parity frame");
                string hash=Convert.ToHexString(SHA256.HashData(image!.Rgba.Span));
                File.WriteAllText(Path.Combine(output,"parity.json"),JsonSerializer.Serialize(new {rgbaSha256=hash,width=640,height=360}));
            }
            if(!timing) return 0;
            var begin=Export<Begin>(render,"LuoGpuTimingBegin"); var finish=Export<Finish>(render,"LuoGpuTimingFinish");
            var adapter=Export<Adapter>(render,"LuoCaptureAdapterName");
            var error=Export<LastError>(render,"LuoLastError");
            void Check(int value) { if(value==0) throw new InvalidOperationException(Marshal.PtrToStringAnsi(error()) ?? "GPU timing failed"); }
            var initialRotation=c.Camera.Rotation; var position=c.Camera.Position;
            var originalPost=c.Rendering.PostProcess; var results=new List<object>(); string adapterName="";
            foreach(var (width,height) in new[]{(1280,720),(1920,1080)})
            foreach(bool temporal in new[]{false,true})
            {
                c.Rendering.RenderScalePercent=temporal ? 50 : 100;
                c.Rendering.Upscaling=temporal ? SceneUpscalingMode.Temporal : SceneUpscalingMode.Linear;
                c.Rendering.PostProcess=temporal ? (originalPost ?? new ScenePostProcess()) with {
                    Antialiasing=SceneAntialiasingMode.Off,FastApproximateAntialiasing=false } : originalPost;
                Require(c.Rendering.Views.Count==0,"Timing expects only the main view");
                using var bridge=Create(width,height); nint handle=Handle(bridge);
                var name=new StringBuilder(256); Check(adapter(handle,name,256)); adapterName=name.ToString();
                void Pose(int i)
                {
                    float yaw=MathF.Sin(i*.05f)*MathF.PI/18;
                    c.Camera.Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,yaw)*initialRotation;
                    c.Camera.Position=position;
                }
                const int warmup=30, count=120;
                for(int i=0;i<warmup;i++) { Pose(i); bridge.Render(c,project.Root); }
                var cpu=new double[count]; var gpu=new double[count];
                Check(begin(handle,count));
                for(int i=0;i<count;i++)
                {
                    Pose(i+warmup); long start=Stopwatch.GetTimestamp(); bridge.Render(c,project.Root);
                    cpu[i]=(Stopwatch.GetTimestamp()-start)*1000.0/Stopwatch.Frequency;
                }
                Check(finish(handle,gpu,count));
                Require(gpu.All(x=>double.IsFinite(x) && x>=0) && gpu.Any(x=>x>0),"Invalid GPU timestamps");
                results.Add(new {width,height,renderScale=temporal ? 50 : 100,warmupFrames=warmup,measuredFrames=count,
                    gpuMedianMs=Percentile(gpu,.5),gpuP95Ms=Percentile(gpu,.95),gpuMaxMs=gpu.Max(),
                    cpuMedianMs=Percentile(cpu,.5),cpuP95Ms=Percentile(cpu,.95),gpuMs=gpu,cpuMs=cpu});
            }
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                scope="D3D11 GPU timestamps around renderer End execution, hidden window, VSync off",adapterName,results
            },new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("GPU timing completed"); return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
