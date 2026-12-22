using System.Drawing;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class FilterHost
{
    const int Width=256, Height=256;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Read(nint r,uint t,nint p,nuint n);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Sampler(nint r,uint t,out uint aniso);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int SetFilter(nint r,uint t,int f);
    static void Check(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
    static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    static int Changed(byte[] a,byte[] b)
    {
        int count=0;
        for(int i=0;i<a.Length;i+=4)
            if(Math.Max(Math.Abs(a[i]-b[i]),Math.Max(Math.Abs(a[i+1]-b[i+1]),Math.Abs(a[i+2]-b[i+2])))>8) count++;
        return count;
    }
    static unsafe int Main(string[] args)
    {
        nint window=0;
        try
        {
            Check(args.Length==3,"Expected shader directory, native DLL and new output.");
            string output=Path.GetFullPath(args[2]);
            Check(!Directory.Exists(output),"Output already exists.");
            Directory.CreateDirectory(output);
            using(var bitmap=new Bitmap(512,512))
            {
                for(int y=0;y<512;y++) for(int x=0;x<512;x++)
                {
                    int value=((x/8+y/23)&1)==0 ? 255 : 0;
                    bitmap.SetPixel(x,y,Color.FromArgb(value,value,value));
                }
                bitmap.Save(Path.Combine(output,"pattern.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            File.Copy(Path.Combine(output,"pattern.png"),Path.Combine(output,"alternate.png"));
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,_,_) => n=="LuoNative" ? lib : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib,"LuoCaptureReadback"));
            var sampler=Marshal.GetDelegateForFunctionPointer<Sampler>(NativeLibrary.GetExport(lib,"LuoTestGetMaterialSampler"));
            var set=Marshal.GetDelegateForFunctionPointer<SetFilter>(NativeLibrary.GetExport(lib,"LuoRendererSetTextureFilter"));
            window=CreateWindowExW(0,"STATIC","Luo texture filter test",0,0,0,Width,Height,0,0,0,0);
            Check(window!=0,"Window creation failed.");
            using var renderer=new Renderer(window,Width,Height,Path.Combine(args[0],"Lit.hlsl")) { VSync=false };
            nint handle=(nint)(typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)?.GetValue(renderer)
                ?? throw new MissingFieldException("Renderer handle"));
            var textures=(Dictionary<(string,bool),uint>)(typeof(Renderer).GetField("textures",
                BindingFlags.NonPublic|BindingFlags.Instance)?.GetValue(renderer) ?? throw new MissingFieldException("Texture cache"));
            uint target=renderer.CreateTarget(Width,Height);
            var camera=new CameraState { Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100 };
            var level=new LevelData { ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial { BaseColor=Vector4.One,BaseTexture="pattern.png",NormalTexture="pattern.png",DoubleSided=true } }] };
            byte[] Render()
            {
                renderer.RenderView(level,camera,output,target,options:new RenderOptions { UnlitObjects=new HashSet<uint>{1} });
                byte[] bytes=new byte[Width*Height*4];
                fixed(byte* p=bytes) Check(read(handle,target,(nint)p,(nuint)bytes.Length)==1,"GPU readback failed.");
                return bytes;
            }
            void Expect(string file,int filter,uint? anisotropy=null)
            {
                string path=Path.GetFullPath(Path.Combine(output,file));
                foreach(bool srgb in new[] { false,true })
                {
                    Check(textures.TryGetValue((path,srgb),out uint id),"Missing texture view.");
                    int actual=sampler(handle,id,out uint aniso);
                    Check(actual==filter && (anisotropy==null || aniso==anisotropy),"Unexpected sampler descriptor.");
                }
            }
            byte[] initial=Render();
            Expect("pattern.png",0x15);
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Bilinear,output);
            Expect("pattern.png",0x14); byte[] bilinear=Render();
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Point,output);
            Expect("pattern.png",0); byte[] point=Render();
            Check(Changed(initial,bilinear)>0 && Changed(bilinear,point)>0,"Fixture does not distinguish the filters.");
            renderer.SetTextureAnisotropy("pattern.png",4,output);
            Expect("pattern.png",0); Check(point.SequenceEqual(Render()),"Point filter used anisotropy.");
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Bilinear,output);
            Expect("pattern.png",0x55,4); byte[] aniso=Render();
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Trilinear,output);
            Expect("pattern.png",0x55,4); Check(aniso.SequenceEqual(Render()),"Anisotropic filters differ.");
            renderer.SetMaterialAnisotropy(1);
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Bilinear,output);
            Expect("pattern.png",0x14); Check(bilinear.SequenceEqual(Render()),"Cap did not restore bilinear.");
            renderer.SetMaterialAnisotropy(16);
            renderer.SetTextureAnisotropy("pattern.png",1,output);
            renderer.SetTextureFilter("pattern.png",TextureFilterMode.Trilinear,output);
            Check(initial.SequenceEqual(Render()),"Trilinear reset failed.");
            renderer.SetTextureFilter("alternate.png",TextureFilterMode.Bilinear,output);
            level.Objects[0].Material.BaseTexture="alternate.png";
            level.Objects[0].Material.NormalTexture="alternate.png";
            Check(bilinear.SequenceEqual(Render()),"Preloaded filter differs.");
            Expect("alternate.png",0x14); Expect("pattern.png",0x15);
            string path=Path.GetFullPath(Path.Combine(output,"alternate.png"));
            uint texture=textures[(path,true)];
            Check(set(handle,texture,-1)==0 && set(handle,texture,3)==0 && set(handle,uint.MaxValue,1)==0,
                "Invalid native filter accepted.");
            bool rejected=false;
            try { renderer.SetTextureFilter("alternate.png",(TextureFilterMode)3,output); }
            catch(ArgumentOutOfRangeException) { rejected=true; }
            Check(rejected,"Invalid managed filter accepted.");
            Expect("alternate.png",0x14);
            var result=new { passed=true,width=Width,height=Height,triVsBilinear=Changed(initial,bilinear),
                bilinearVsPoint=Changed(bilinear,point),trilinearSha256=Hash(initial),bilinearSha256=Hash(bilinear),
                pointSha256=Hash(point),anisotropicSha256=Hash(aniso),descriptorsVerified=true,resetVerified=true };
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine("Texture filtering GPU checks passed.");
            return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
