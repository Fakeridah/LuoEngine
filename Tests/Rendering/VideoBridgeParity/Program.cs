using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Rendering;
using LuoPlayer;

public class Unused : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method,object?[]? args) => throw new NotSupportedException(method?.Name);
}
internal static class Program
{
    const int W=320,H=200;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint hwnd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Readback(nint renderer,uint target,nint data,nuint size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Arm(nint renderer);
    static void Require(bool ok,string msg) { if(!ok) throw new InvalidOperationException(msg); }
    static PropertyInfo Prop(Type t,string n) => t.GetProperty(n) ?? throw new MissingMemberException(t.FullName,n);
    static void Set(object o,string n,object? v) => Prop(o.GetType(),n).SetValue(o,v);
    static object? Get(object o,string n) => Prop(o.GetType(),n).GetValue(o);
    static T Field<T>(object o,string n) => (T)(o.GetType().GetField(n,BindingFlags.NonPublic|BindingFlags.Instance)!
        .GetValue(o) ?? throw new MissingFieldException(n));
    static Type Contract(string n) => typeof(GameContext).Assembly.GetType("Luo.Engine."+n,true)!;
    static object Create(string n,params object?[] args) => Activator.CreateInstance(Contract(n),args)!;
    static object EnumValue(string type,string value) => Enum.Parse(Contract(type),value);
    static int Diff(byte[] a,byte[] b)
    {
        int changed=0;
        for(int i=0;i<a.Length;i+=4) if(!a.AsSpan(i,4).SequenceEqual(b.AsSpan(i,4))) changed++;
        return changed;
    }
    static byte[] Read(Readback read,nint handle,uint target)
    {
        byte[] p=new byte[W*H*4];
        unsafe { fixed(byte* b=p) Require(read(handle,target,(nint)b,(nuint)p.Length)==1,"Readback failed."); }
        return p;
    }
    static int Main(string[] args)
    {
        if(args.Length!=3) { Console.Error.WriteLine("Usage: VideoBridgeParity <shaders> <capture-dll> <project-relative-fixture>"); return 2; }
        nint window=0;
        try
        {
            foreach(string n in new[]{"CameraBackground","SurfaceEffects"}) if(typeof(SceneRenderFeatures).GetProperty(n)==null)
            { Console.Error.WriteLine("Missing SceneRenderFeatures."+n); return 3; }
            foreach(string n in new[]{"Videos","VideoTimeSeconds"}) if(typeof(SceneRenderPlan).GetProperty(n)==null)
            { Console.Error.WriteLine("Missing SceneRenderPlan."+n); return 3; }
            string shaders=Path.GetFullPath(args[0]), root=Path.GetFullPath(Path.Combine(shaders,"..",".."));
            string fixture=Path.GetRelativePath(root,Path.GetFullPath(args[2]));
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shaders,"Lit.hlsl"));
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            var arm=Marshal.GetDelegateForFunctionPointer<Arm>(NativeLibrary.GetExport(module,"LuoCaptureArmMainReadback"));
            window=CreateWindowExW(0,"STATIC","Video bridge parity",0x00cf0000,0,0,W,H,0,0,0,0);
            Require(window!=0,"Hidden window failed.");
            using var bridge=new RendererBridge(window,W,H);
            var renderer=Field<Renderer>(bridge,"renderer"); nint handle=Field<nint>(renderer,"handle");
            var level=new LevelData { ClearColor=new(.02f,.03f,.04f,1) };
            level.Objects.Add(new SceneObject { Id=1,Mesh="cube",Position=new(0,0,4),
                Material=new LitMaterial { BaseTexture="video" } });
            var context=new GameContext { Physics=DispatchProxy.Create<IPhysicsWorld,Unused>(),Level=level,
                Bodies=new Dictionary<uint,uint>(),Saves=DispatchProxy.Create<ISaveStore,Unused>(),
                RequestLevel=_=>{},RequestExit=()=>{} };
            var plan=context.Rendering;
            ((IList)Get(plan,"Videos")!).Add(Create("SceneVideoTexture","video",fixture,true,0.0));
            plan.Targets.Add(new("offscreen",W,H));
            var view=new SceneRenderView { Target="offscreen",Level=level,Camera=context.Camera };
            plan.Views.Add(view);
            object bg=Create("SceneCameraBackground","video",.7f,null,null,
                EnumValue("SceneCameraBackgroundFit","FitHorizontally"),null);
            object effect=Create("SceneSurfaceEffect",EnumValue("SceneSurfaceEffectKind","Distort"),1.25f,new Vector4(.75f,1,.04f,-.03f));
            foreach(var f in new[]{plan.Main,view.Features})
            {
                Set(f,"CameraBackground",bg);
                ((IDictionary)Get(f,"SurfaceEffects")!).Add((uint)1,effect);
            }
            byte[] Run(double seconds,bool main)
            {
                Set(plan,"VideoTimeSeconds",seconds);
                if(main) Require(arm(handle)==1,"Cannot arm main capture.");
                bridge.Render(context,root);
                uint id=main ? 0 : Field<Dictionary<string,(int Width,int Height,uint Id)>>(bridge,"targets")["offscreen"].Id;
                byte[] actual=Read(read,handle,id);
                renderer.RenderView(level,context.Camera,root,id,options:new RenderOptions {
                    CameraBackground=new("video",.7f,Fit:CameraBackgroundFit.FitHorizontally),
                    SurfaceEffects=new Dictionary<uint,SurfaceEffect>{{1,new(SurfaceEffectKind.Distort,1.25f,new(.75f,1,.04f,-.03f))}} });
                if(main) { Require(arm(handle)==1,"Cannot arm direct capture."); renderer.Present(); }
                byte[] expected=Read(read,handle,id);
                int difference=Diff(actual,expected);
                Console.WriteLine($"{(main ? "main" : "offscreen")} at {seconds:F2}s: {difference} differing pixels");
                Require(difference==0,"Bridge differs from direct rendering.");
                return actual;
            }
            byte[] first=Run(.15,true), off=Run(.15,false), later=Run(.75,true), loop=Run(.95,true);
            Require(Diff(first,later)>1000,"Video clock did not advance.");
            Require(Diff(first,loop)==0,"Video loop did not return to the same frame.");
            Require(Diff(first,off)==0,"Equal-size main and offscreen views differ.");
            var videoType=Contract("SceneVideoTexture");
            var nonblocking=videoType.GetProperty("NonBlocking");
            if(nonblocking is not null)
            {
                object spec=Create("SceneVideoTexture","video",fixture,true,0.0);
                nonblocking.SetValue(spec,true);
                ((IList)Get(plan,"Videos")!)[0]=spec;
                Set(plan,"VideoTimeSeconds",.75);
                var timeout=System.Diagnostics.Stopwatch.StartNew();
                byte[] actual;
                do
                {
                    Require(arm(handle)==1,"Cannot arm progressive capture.");
                    bridge.Render(context,root);
                    actual=Read(read,handle,0);
                    if(Diff(actual,later)==0) break;
                    if(timeout.Elapsed.TotalSeconds>5) throw new TimeoutException("Progressive bridge did not catch up.");
                    Thread.Sleep(1);
                } while(true);
                Console.WriteLine($"Nonblocking bridge matched the synchronous frame in {timeout.Elapsed.TotalMilliseconds:F1}ms.");
            }
            foreach(var f in new[]{plan.Main,view.Features}) f.Clear();
            plan.Clear(); level.Objects[0].Material.BaseTexture=""; bridge.Render(context,root);
            var videos=Field<IDictionary>(bridge,"videos");
            Require(videos.Count==0,"Video was retained after plan clear.");
            Console.WriteLine("Video and surface bridge parity passed."); return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
