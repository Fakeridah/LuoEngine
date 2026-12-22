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
    static void Check(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static (int changed,int max,int over8) Difference(byte[] a,byte[] b)
    {
        Check(a.Length==b.Length,"Frame dimensions differ.");
        int changed=0,max=0,over8=0;
        for(int i=0;i<a.Length;i+=4)
        {
            int d=Math.Max(Math.Abs(a[i]-b[i]),Math.Max(Math.Abs(a[i+1]-b[i+1]),Math.Abs(a[i+2]-b[i+2])));
            if(d>0) changed++;
            if(d>8) over8++;
            max=Math.Max(max,d);
        }
        return (changed,max,over8);
    }
    static byte[] Render(Renderer renderer,LevelData level,CameraState camera,string root,bool reset)
    {
        if(reset) renderer.ResetTemporalHistory();
        renderer.RenderView(level,camera,root,options:new RenderOptions { UnlitObjects=new HashSet<uint>{1,2,3} });
        return renderer.ReadMainFrame().Rgba.ToArray();
    }
    static CameraState Camera(float x=0) => new() {
        Position=new(x,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100 };
    static LevelData Scene() => new() { ClearColor=new(.08f,.11f,.15f,1),Objects=[
        new SceneObject {Id=1,Mesh="plane",Position=new(0,0,3),Scale=new(3,1,3),
            Material=new LitMaterial {BaseColor=new(.19f,.26f,.38f,1),DoubleSided=true}},
        new SceneObject {Id=2,Mesh="cube",Position=new(0,.6f,3),Scale=new(1,1,1),
            Rotation=Quaternion.CreateFromYawPitchRoll(.4f,0,0),
            Material=new LitMaterial {BaseColor=new(.7f,.21f,.08f,1)}},
        new SceneObject {Id=3,Mesh="cube",Position=new(1.5f,.35f,4),Scale=new(.7f,.7f,.7f),
            Material=new LitMaterial {BaseColor=new(.1f,.65f,.32f,1)}} ] };
    static T WithRenderer<T>(string shader,bool dither,Func<Renderer,T> run)
    {
        nint window=CreateWindowExW(0,"STATIC","Synthetic temporal control",0,0,0,320,180,0,0,0,0);
        Check(window!=0,"Hidden window creation failed.");
        try
        {
            using var renderer=new Renderer(window,320,180,shader) { VSync=false };
            renderer.SetPostProcess(new PostSettings(Dithering:dither));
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
            var level=Scene(); var camera=Camera();
            byte[][] Sequence(bool dither) => WithRenderer(shader,dither,r =>
                Enumerable.Range(0,4).Select(_=>Render(r,level,camera,root,true)).ToArray());
            byte[][] off=Sequence(false),onA=Sequence(true),onB=Sequence(true);
            var offDiff=Difference(off[0],off[3]);
            var onDiff=Difference(onA[0],onA[3]);
            bool phaseMatched=Enumerable.Range(0,4).All(i=>onA[i].SequenceEqual(onB[i]));
            Check(off.All(f=>f.SequenceEqual(off[0])),"Dither-off reset frames differ.");
            Check(phaseMatched,"Matching dither phases differ.");
            Check(onDiff.changed>0 && onDiff.max<=4 && onDiff.over8==0,"Dither phase did not produce bounded changes.");
            var reference=WithRenderer(shader,false,r=>Render(r,level,Camera(.08f),root,true));
            var history=WithRenderer(shader,false,r=>{
                for(int i=0;i<4;i++) Render(r,level,camera,root,i==0);
                byte[] continued=Render(r,level,Camera(.08f),root,false);
                byte[] reset=Render(r,level,Camera(.08f),root,true);
                return (continued,reset);
            });
            var continuedDiff=Difference(reference,history.continued);
            var resetDiff=Difference(reference,history.reset);
            Check(resetDiff.changed==0,"Reset differs from fresh history.");
            Check(continuedDiff.changed>0,"Temporal positive control did not change.");
            var result=new {passed=true,syntheticOnly=true,offChanged=offDiff.changed,
                ditherChanged=onDiff.changed,ditherMax=onDiff.max,ditherOver8=onDiff.over8,phaseMatched,
                continuedChanged=continuedDiff.changed,continuedMax=continuedDiff.max,resetChanged=resetDiff.changed,
                offSha256=Hash(off[0]),ditherFirstSha256=Hash(onA[0]),ditherFourthSha256=Hash(onA[3]),
                freshSha256=Hash(reference),resetSha256=Hash(history.reset)};
            File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Synthetic dither and temporal controls passed."); return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
