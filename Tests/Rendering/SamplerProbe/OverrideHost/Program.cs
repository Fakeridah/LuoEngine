using System.Drawing;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    const int Width = 256, Height = 256;
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h,
        nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int Read(nint renderer, uint target, nint data, nuint size);
    static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
    static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static int Changed(byte[] a, byte[] b)
    {
        int count=0;
        for (int i=0; i<a.Length; i+=4)
            if (Math.Max(Math.Abs(a[i]-b[i]), Math.Max(Math.Abs(a[i+1]-b[i+1]),Math.Abs(a[i+2]-b[i+2]))) > 8) count++;
        return count;
    }
    static unsafe int Main(string[] args)
    {
        nint window=0;
        try
        {
            Check(args.Length==3, "Expected shaders, native library and new output directory.");
            string shaders=Path.GetFullPath(args[0]), output=Path.GetFullPath(args[2]);
            Check(!Directory.Exists(output), "Output already exists.");
            Directory.CreateDirectory(output);
            using (var bitmap=new Bitmap(512,512))
            {
                for (int y=0; y<512; y++) for (int x=0; x<512; x++)
                    bitmap.SetPixel(x,y,((x/8)&1)==0 ? Color.White : Color.Black);
                bitmap.Save(Path.Combine(output,"stripes.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            File.Copy(Path.Combine(output,"stripes.png"),Path.Combine(output,"alternate.png"));
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,_,_) => name=="LuoNative" ? lib : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo sampler test",0,0,0,Width,Height,0,0,0,0);
            Check(window!=0,"Window creation failed.");
            using var renderer=new Renderer(window,Width,Height,Path.Combine(shaders,"Lit.hlsl")) { VSync=false };
            nint handle=(nint)(typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)?.GetValue(renderer)
                ?? throw new MissingFieldException("Renderer handle"));
            uint target=renderer.CreateTarget(Width,Height);
            var camera=new CameraState { Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100 };
            var level=new LevelData { ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial { BaseColor=Vector4.One,BaseTexture="stripes.png",DoubleSided=true } }] };
            byte[] Render()
            {
                renderer.RenderView(level,camera,output,target,options:new RenderOptions { UnlitObjects=new HashSet<uint>{1} });
                byte[] bytes=new byte[Width*Height*4];
                fixed(byte* p=bytes) Check(read(handle,target,(nint)p,(nuint)bytes.Length)==1,"GPU readback failed.");
                return bytes;
            }
            byte[] original=Render();
            renderer.SetMaterialAnisotropyOverride(0);
            Check(original.SequenceEqual(Render()),"Default override changed output.");
            renderer.SetTextureAnisotropy("stripes.png",16,output);
            byte[] authored16=Render();
            Check(Changed(original,authored16)>100,"Synthetic fixture does not exercise filtering.");
            renderer.SetTextureAnisotropy("stripes.png",1,output);
            renderer.SetMaterialAnisotropyOverride(16);
            byte[] forced16=Render();
            Check(authored16.SequenceEqual(forced16),"Override 16 differs from authored 16.");
            renderer.SetMaterialAnisotropy(4);
            byte[] capped4=Render();
            renderer.SetMaterialAnisotropyOverride(0);
            renderer.SetMaterialAnisotropy(16);
            renderer.SetTextureAnisotropy("stripes.png",4,output);
            Check(capped4.SequenceEqual(Render()),"Cap 4 differs from authored 4.");
            renderer.SetTextureAnisotropy("stripes.png",1,output);
            renderer.SetMaterialAnisotropyOverride(8);
            byte[] forced8=Render();
            renderer.SetTextureAnisotropy("stripes.png",8,output);
            Check(forced8.SequenceEqual(Render()),"Override 8 differs from authored 8.");
            renderer.SetTextureAnisotropy("stripes.png",1,output);
            foreach (int invalid in new[] {-1,17})
            {
                bool rejected=false;
                try { renderer.SetMaterialAnisotropyOverride(invalid); }
                catch(InvalidOperationException) { rejected=true; }
                Check(rejected,"Invalid override was accepted.");
                Check(forced8.SequenceEqual(Render()),"Invalid override changed output.");
            }
            renderer.SetTextureAnisotropy("alternate.png",4,output);
            level.Objects[0].Material.BaseTexture="alternate.png";
            Check(forced8.SequenceEqual(Render()),"Override did not apply to a second texture.");
            renderer.SetMaterialAnisotropyOverride(0);
            Check(capped4.SequenceEqual(Render()),"Override changed the second texture's authored level.");
            renderer.SetTextureAnisotropy("alternate.png",1,output);
            Check(original.SequenceEqual(Render()),"Reset did not restore authored level.");
            var result=new { passed=true,width=Width,height=Height,changedPixels=Changed(original,forced16),
                originalSha256=Hash(original),authored16Sha256=Hash(authored16),forced16Sha256=Hash(forced16),
                capped4Sha256=Hash(capped4),forced8Sha256=Hash(forced8),invalidRejected=true,resetRestored=true };
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine("Material anisotropy override GPU checks passed.");
            return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
