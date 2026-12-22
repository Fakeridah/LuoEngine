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
    static int Changed(byte[] a,byte[] b)
    {
        Check(a.Length==b.Length,"Different frame dimensions.");
        int count=0;
        for(int i=0;i<a.Length;i+=4)
            if(Math.Max(Math.Abs(a[i]-b[i]),Math.Max(Math.Abs(a[i+1]-b[i+1]),Math.Abs(a[i+2]-b[i+2])))>8) count++;
        return count;
    }
    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            Check(args.Length==2,"Expected package and new output directory.");
            string package=Path.GetFullPath(args[0]), output=Path.GetFullPath(args[1]);
            Check(!Directory.Exists(output),"Output exists."); Directory.CreateDirectory(output);
            var pixels=new byte[64*64*4];
            for(int y=0;y<64;y++) for(int x=0;x<64;x++)
            {
                int i=(y*64+x)*4; byte c=(byte)((((x/4)+(y/8))&1)==0?255:0);
                pixels[i]=pixels[i+1]=pixels[i+2]=c; pixels[i+3]=255;
            }
            using(var stream=File.Create(Path.Combine(output,"pattern.png"))) new FrameImage(64,64,pixels).WritePng(stream);
            nint lib=NativeLibrary.Load(Path.Combine(package,"LuoNative.dll"));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,_,_)=>n=="LuoNative"?lib:0);
            window=CreateWindowExW(0,"STATIC","Luo synthetic release test",0,0,0,256,256,0,0,0,0);
            Check(window!=0,"Window creation failed.");
            using var renderer=new Renderer(window,256,256,Path.Combine(package,"Shaders","Lit.hlsl")) { VSync=false };
            var camera=new CameraState { Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100 };
            var level=new LevelData { ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial { BaseColor=Vector4.One,BaseTexture="pattern.png",DoubleSided=true } }] };
            byte[] Render()
            {
                renderer.RenderView(level,camera,output,options:new RenderOptions { UnlitObjects=new HashSet<uint>{1} });
                FrameImage frame=renderer.ReadMainFrame();
                Check(frame.Width>0 && frame.Height>0,"Invalid frame.");
                return frame.Rgba.ToArray();
            }
            byte[] baseline=Render();
            Check(baseline.Length==256*256*4 && baseline.Where((v,i)=>i%4!=3 && v>16).Count()>100,"Empty frame.");
            Check(baseline.SequenceEqual(Render()),"Repeated frame differs.");
            level.Objects[0].Material.BaseColor=new(1,0,0,1);
            byte[] red=Render(); int changed=Changed(baseline,red);
            Check(changed>100,"Material change did not reach the main view.");
            level.Objects[0].Material.BaseColor=Vector4.One;
            renderer.SetRenderScale(75);
            byte[] scaled=Render();
            Check(scaled.Length==baseline.Length && !scaled.SequenceEqual(baseline),"Render scale did not affect the output.");
            renderer.SetRenderScale(100);
            renderer.Resize(192,128);
            byte[] resized=Render();
            Check(resized.Length==192*128*4,"Resize did not update the main view.");
            renderer.Present();
            renderer.Resize(256,256);
            byte[] restored=Render();
            Check(restored.SequenceEqual(baseline),"Resize restore did not reproduce the original frame.");
            using(var stream=File.Create(Path.Combine(output,"baseline.png"))) new FrameImage(256,256,baseline).WritePng(stream);
            var result=new {passed=true,baselineSha256=Hash(baseline),redSha256=Hash(red),scaledSha256=Hash(scaled),
                restoredSha256=Hash(restored),changedPixels=changed,resizeAndPresent=true,syntheticOnly=true};
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Published renderer synthetic smoke passed."); return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
