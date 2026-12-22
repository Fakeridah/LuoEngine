using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll", ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    static void Check(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static int Changed(byte[] a,byte[] b)
    {
        Check(a.Length==b.Length,"Frame size changed.");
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
            Check(args.Length==2,"Expected package and new output.");
            string package=Path.GetFullPath(args[0]),root=Path.GetFullPath(args[1]);
            Check(!Directory.Exists(root),"Output exists."); Directory.CreateDirectory(root);
            var pixels=new byte[512*512*4];
            for(int y=0;y<512;y++) for(int x=0;x<512;x++)
            {
                int i=(y*512+x)*4; byte c=(((x/8)+(y/23))&1)==0?(byte)255:(byte)0;
                pixels[i]=pixels[i+1]=pixels[i+2]=c; pixels[i+3]=255;
            }
            using(var stream=File.Create(Path.Combine(root,"pattern.png"))) new FrameImage(512,512,pixels).WritePng(stream);
            File.Copy(Path.Combine(root,"pattern.png"),Path.Combine(root,"alternate.png"));
            nint lib=NativeLibrary.Load(Path.Combine(package,"LuoNative.dll"));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,_,_)=>n=="LuoNative"?lib:0);
            window=CreateWindowExW(0,"STATIC","Published filter test",0,0,0,256,256,0,0,0,0);
            Check(window!=0,"Window creation failed.");
            using var renderer=new Renderer(window,256,256,Path.Combine(package,"Shaders","Lit.hlsl")) { VSync=false };
            var camera=new CameraState { Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100 };
            var level=new LevelData { ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial { BaseColor=Vector4.One,BaseTexture="pattern.png",DoubleSided=true } }] };
            byte[] Render()
            {
                renderer.RenderView(level,camera,root,options:new RenderOptions { UnlitObjects=new HashSet<uint>{1} });
                return renderer.ReadMainFrame().Rgba.ToArray();
            }
            byte[] initial=Render();
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Trilinear,root);
            Check(initial.SequenceEqual(Render()),"Default differs from trilinear.");
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Bilinear,root);
            byte[] bilinear=Render();
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Point,root);
            byte[] point=Render();
            Check(Changed(initial,bilinear)>0 && Changed(bilinear,point)>0,"Published filters did not change the image.");
            renderer.SetTextureAnisotropy("pattern.png",4,root);
            Check(point.SequenceEqual(Render()),"Point used anisotropy.");
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Bilinear,root);
            byte[] aniso=Render();
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Trilinear,root);
            Check(aniso.SequenceEqual(Render()),"Anisotropic modes differ.");
            renderer.SetMaterialAnisotropy(1);
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Bilinear,root);
            Check(bilinear.SequenceEqual(Render()),"Anisotropy cap did not restore bilinear.");
            renderer.SetMaterialAnisotropy(16);
            renderer.SetTextureAnisotropy("pattern.png",1,root);
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Trilinear,root);
            renderer.SetTextureFilter("alternate.png",TextureFilterMode.Bilinear,root);
            level.Objects[0].Material.BaseTexture="alternate.png";
            Check(bilinear.SequenceEqual(Render()),"Preloaded filter did not apply.");
            renderer.SetTextureFilter("alternate.png",TextureFilterMode.Trilinear,root);
            Check(initial.SequenceEqual(Render()),"Filter reset did not restore the image.");
            var result=new { passed=true,syntheticOnly=true,triVsBilinear=Changed(initial,bilinear),
                bilinearVsPoint=Changed(bilinear,point),trilinearSha256=Hash(initial),bilinearSha256=Hash(bilinear),
                pointSha256=Hash(point),anisotropicSha256=Hash(aniso),resetRestored=true };
            File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Published texture filter smoke passed."); return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
