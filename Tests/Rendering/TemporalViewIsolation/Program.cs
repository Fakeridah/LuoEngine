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
    static void Check(bool ok,string message)
    {
        if(!ok) throw new InvalidOperationException(message);
    }
    static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static string FileHash(string path)
    {
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    static int Changed(byte[] a,byte[] b)
    {
        Check(a.Length==b.Length,"Different image sizes");
        int count=0;
        for(int i=0;i<a.Length;i+=4)
            if(a[i]!=b[i] || a[i+1]!=b[i+1] || a[i+2]!=b[i+2]) count++;
        return count;
    }
    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            Check(args.Length==3,"Expected native DLL, shader path and new report path.");
            Check(!File.Exists(args[2]),"Report exists.");
            var inputs=new {nativeSha256=FileHash(args[0]),shaderSha256=FileHash(args[1]),
                renderingSha256=FileHash(typeof(Renderer).Assembly.Location),
                engineSha256=FileHash(typeof(LevelData).Assembly.Location)};
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[0]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,_,_)=>name=="LuoNative"?lib:0);
            window=CreateWindowExW(0,"STATIC","Synthetic temporal views",0,0,0,320,180,0,0,0,0);
            Check(window!=0,"Hidden window creation failed.");
            using var renderer=new Renderer(window,320,180,Path.GetFullPath(args[1])) {VSync=false};
            renderer.SetAntialiasingMode(3);
            uint target=renderer.CreateTarget(320,180);
            renderer.BindTarget("view",target);
            var camera=new CameraState {Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100};
            var scene=new LevelData {ClearColor=new(.08f,.11f,.15f,1),Objects=[
                new SceneObject {Id=1,Mesh="plane",Position=new(0,0,3),Scale=new(3,1,3),
                    Material=new LitMaterial {BaseColor=new(.19f,.26f,.38f,1),DoubleSided=true}},
                new SceneObject {Id=2,Mesh="cube",Position=new(0,.6f,3),Scale=Vector3.One,
                    Rotation=Quaternion.CreateFromYawPitchRoll(.4f,0,0),
                    Material=new LitMaterial {BaseColor=new(.7f,.21f,.08f,1)}}]};
            var sample=new LevelData {ClearColor=new(0,0,0,1),Objects=[
                new SceneObject {Id=3,Mesh="plane",Position=new(0,0,3),Scale=new(4,1,4),
                    Material=new LitMaterial {BaseColor=Vector4.One,BaseTexture="view",DoubleSided=true}}]};
            var options=new RenderOptions {UnlitObjects=new HashSet<uint>{1,2,3}};
            void Off() => renderer.RenderView(scene,camera,"",target,options:options);
            byte[] Read()
            {
                renderer.ResetTemporalHistory();
                renderer.RenderView(sample,camera,"",options:options);
                return renderer.ReadMainFrame().Rgba.ToArray();
            }
            void Replay()
            {
                renderer.ResetTemporalHistory(target);
                for(int i=0;i<4;i++) Off();
            }
            Replay(); Off(); byte[] reference=Read();
            Replay(); renderer.SetRenderScale(75); renderer.SetRenderScale(100); Off(); byte[] scaled=Read();
            Check(Changed(reference,scaled)==0,"Main render scale changed offscreen history.");
            Replay(); renderer.Resize(400,225); renderer.Resize(320,180); Off(); byte[] resized=Read();
            Check(Changed(reference,resized)==0,"Main resize changed offscreen history.");
            Replay(); renderer.ResetTemporalHistory(target); Off(); byte[] reset=Read();
            int resetChanges=Changed(reference,reset);
            Check(resetChanges>0,"Reset positive control did not change the image.");
            var result=new {passed=true,syntheticOnly=true,inputs,scaleChangedPixels=Changed(reference,scaled),
                resizeChangedPixels=Changed(reference,resized),resetChangedPixels=resetChanges,
                referenceSha256=Hash(reference),scaleSha256=Hash(scaled),resizeSha256=Hash(resized),resetSha256=Hash(reset)};
            File.WriteAllText(args[2],JsonSerializer.Serialize(result,new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Temporal view isolation passed.");
            return 0;
        }
        catch(Exception error) {Console.Error.WriteLine(error); return 1;}
        finally {if(window!=0) DestroyWindow(window);}
    }
}
