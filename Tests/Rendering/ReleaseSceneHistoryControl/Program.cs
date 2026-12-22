using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    static void Check(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
    static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static (int changed,int max,int over8) Difference(byte[] a,byte[] b)
    {
        Check(a.Length==b.Length,"Frame dimensions differ.");
        int changed=0,max=0,over8=0;
        for(int i=0;i<a.Length;i+=4)
        {
            int d=Math.Max(Math.Abs(a[i]-b[i]),Math.Max(Math.Abs(a[i+1]-b[i+1]),Math.Abs(a[i+2]-b[i+2])));
            if(d>0) changed++; if(d>8) over8++; max=Math.Max(max,d);
        }
        return (changed,max,over8);
    }
    static LevelData Scene(bool second) => new() { ClearColor=new(.08f,.11f,.15f,1),Objects=[
        new SceneObject {Id=1,Mesh="plane",Position=new(0,0,3),Scale=new(3,1,3),
            Material=new LitMaterial {BaseColor=new(.19f,.26f,.38f,1),DoubleSided=true}},
        new SceneObject {Id=2,Mesh="cube",Position=new(second ? .04f : 0,.6f,3),Scale=new(1,1,1),
            Rotation=Quaternion.CreateFromYawPitchRoll(.4f,0,0),
            Material=new LitMaterial {BaseColor=second?new(.64f,.24f,.11f,1):new(.7f,.21f,.08f,1)}},
        new SceneObject {Id=3,Mesh="cube",Position=new(1.5f,.35f,4),Scale=new(.7f,.7f,.7f),
            Material=new LitMaterial {BaseColor=new(.1f,.65f,.32f,1)}} ] };
    static byte[] Frame(Renderer renderer,LevelData level,CameraState camera,string root,object? key=null,bool reset=false)
    {
        if(reset) renderer.ResetTemporalHistory();
        renderer.RenderView(level,camera,root,options:new RenderOptions {UnlitObjects=new HashSet<uint>{1,2,3}},
            temporalHistoryKey:key);
        return renderer.ReadMainFrame().Rgba.ToArray();
    }
    static T WithRenderer<T>(string shader,Func<Renderer,T> run)
    {
        nint window=CreateWindowExW(0,"STATIC","Synthetic scene history",0,0,0,320,180,0,0,0,0);
        Check(window!=0,"Hidden window creation failed.");
        try
        {
            using var renderer=new Renderer(window,320,180,shader) {VSync=false};
            renderer.SetPostProcess(new PostSettings(Dithering:false));
            renderer.SetUpscalingMode(2); renderer.SetRenderScale(75);
            return run(renderer);
        }
        finally { DestroyWindow(window); }
    }
    static int Main(string[] args)
    {
        try
        {
            Check(args.Length==2,"Expected package and new output directory.");
            string package=Path.GetFullPath(args[0]),root=Path.GetFullPath(args[1]);
            Check(!Directory.Exists(root),"Output exists."); Directory.CreateDirectory(root);
            nint lib=NativeLibrary.Load(Path.Combine(package,"LuoNative.dll"));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,_,_)=>n=="LuoNative"?lib:0);
            string shader=Path.Combine(package,"Shaders","Lit.hlsl");
            var camera=new CameraState {Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100};
            var first=Scene(false); var second=Scene(true);
            byte[] fresh=WithRenderer(shader,r=>Frame(r,second,camera,root));
            byte[] returned=WithRenderer(shader,r=>{
                for(int i=0;i<4;i++) Frame(r,first,camera,root);
                byte[] switched=Frame(r,second,camera,root);
                Check(switched.SequenceEqual(fresh),"New level retained history.");
                return Frame(r,Scene(true),camera,root);
            });
            Check(returned.SequenceEqual(fresh),"Equivalent new level differs from fresh.");
            var sharedKey=new object();
            var collision=WithRenderer(shader,r=>{
                for(int i=0;i<4;i++) Frame(r,first,camera,root,sharedKey);
                byte[] reused=Frame(r,second,camera,root,sharedKey);
                byte[] reset=Frame(r,second,camera,root,sharedKey,true);
                return (reused,reset);
            });
            var reusedDiff=Difference(fresh,collision.reused);
            var resetDiff=Difference(fresh,collision.reset);
            Check(reusedDiff.changed>0,"Shared-key positive control did not change.");
            Check(resetDiff.changed==0,"Explicit reset differs from fresh.");
            var stableKey=new object();
            byte[][] stable=WithRenderer(shader,r=>Enumerable.Range(0,4)
                .Select(_=>Frame(r,first,camera,root,stableKey)).ToArray());
            byte[][] recreated=WithRenderer(shader,r=>Enumerable.Range(0,4)
                .Select(_=>Frame(r,Scene(false),camera,root,stableKey)).ToArray());
            Check(Enumerable.Range(0,4).All(i=>stable[i].SequenceEqual(recreated[i])),
                "Stable key did not preserve history across equivalent level wrappers.");
            var result=new {passed=true,syntheticOnly=true,automaticResetExact=true,stableKeyExact=true,
                sharedKeyChanged=reusedDiff.changed,sharedKeyMax=reusedDiff.max,sharedKeyOver8=reusedDiff.over8,
                explicitResetChanged=resetDiff.changed,freshSha256=Hash(fresh),resetSha256=Hash(collision.reset)};
            File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Synthetic scene history controls passed."); return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
