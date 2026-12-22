using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    private const int W=256,H=256;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Read(nint renderer,uint target,nint data,nuint size);
    private static void Check(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException(message);
    }
    private static void Save(string path,byte[] rgba)
    {
        byte[] bgra=(byte[])rgba.Clone();
        for(int i=0;i<bgra.Length;i+=4) (bgra[i],bgra[i+2])=(bgra[i+2],bgra[i]);
        using var bitmap=new Bitmap(W,H,PixelFormat.Format32bppArgb);
        var data=bitmap.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        try { Check(data.Stride==W*4,"Unexpected stride"); Marshal.Copy(bgra,0,data.Scan0,bgra.Length); }
        finally { bitmap.UnlockBits(data); }
        bitmap.Save(path,ImageFormat.Png);
    }
    private static void Fixture(string path)
    {
        using var bitmap=new Bitmap(512,512,PixelFormat.Format32bppArgb);
        for(int y=0;y<512;y++) for(int x=0;x<512;x++)
            bitmap.SetPixel(x,y,((x/8)&1)==0 ? Color.White : Color.Black);
        bitmap.Save(path,ImageFormat.Png);
    }
    private static object Difference(byte[] a,byte[] b,out int changed,out int peak)
    {
        changed=peak=0; long sum=0;
        for(int i=0;i<a.Length;i+=4)
        {
            int d=0;
            for(int c=0;c<3;c++) { int v=Math.Abs(a[i+c]-b[i+c]); sum+=v; d=Math.Max(d,v); }
            if(d>8) changed++;
            peak=Math.Max(peak,d);
        }
        return new { pixelsOver8=changed,maxChannelDifference=peak,meanAbsSrgb=sum/(W*H*3.0*255) };
    }
    private static unsafe int Main(string[] args)
    {
        if(args.Length!=3) { Console.Error.WriteLine("Usage: AnisotropyHost <shaders> <capture-native.dll> <new-output>"); return 2; }
        nint window=0;
        try
        {
            string shaders=Path.GetFullPath(args[0]),output=Path.GetFullPath(args[2]);
            if(Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Output must be empty");
            Directory.CreateDirectory(output);
            Fixture(Path.Combine(output,"stripes.png"));
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo anisotropy capture",0x00cf0000,0,0,W,H,0,0,0,0);
            Check(window!=0,"Hidden window failed");
            using var renderer=new Renderer(window,W,H,Path.Combine(shaders,"Lit.hlsl")) { VSync=false };
            nint handle=(nint)(typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)?.GetValue(renderer)
                ?? throw new MissingFieldException("Renderer handle"));
            uint target=renderer.CreateTarget(W,H);
            var camera=new CameraState { Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100 };
            var level=new LevelData { ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial { BaseColor=Vector4.One,BaseTexture="stripes.png",DoubleSided=true } }] };
            byte[] Render()
            {
                renderer.RenderView(level,camera,output,target,options:new RenderOptions { UnlitObjects=new HashSet<uint>{1} });
                byte[] bytes=new byte[W*H*4];
                fixed(byte* p=bytes) Check(read(handle,target,(nint)p,(nuint)bytes.Length)==1,"GPU readback failed");
                return bytes;
            }
            byte[] initial=Render();
            renderer.SetTextureAnisotropy("stripes.png",16,output);
            renderer.SetMaterialAnisotropy(1); byte[] linear=Render();
            Check(initial.SequenceEqual(linear),"Default or disabled filtering is not trilinear");
            renderer.SetMaterialAnisotropy(4); byte[] four=Render();
            renderer.SetMaterialAnisotropy(16); byte[] sixteen=Render();
            var diff4=Difference(linear,four,out int changed4,out int peak4);
            var diff16=Difference(linear,sixteen,out int changed16,out int peak16);
            Check(changed4>100 && peak4>20 && changed16>100 && peak16>20,"Grazing texture did not change");
            renderer.SetMaterialAnisotropy(16);
            Check(sixteen.SequenceEqual(Render()),"Repeated anisotropic rendering differs");
            foreach(int invalid in new[] {-1,0,17})
            {
                bool rejected=false;
                try { renderer.SetMaterialAnisotropy(invalid); } catch(InvalidOperationException) { rejected=true; }
                Check(rejected,"Invalid anisotropy accepted");
            }
            Check(sixteen.SequenceEqual(Render()),"Invalid setting changed sampler");
            File.Copy(Path.Combine(output,"stripes.png"),Path.Combine(output,"preconfigured.png"));
            renderer.SetTextureAnisotropy("preconfigured.png",16,output);
            level.Objects[0].Material.BaseTexture="preconfigured.png";
            Check(sixteen.SequenceEqual(Render()),"Metadata registered before loading differs");
            renderer.SetTextureAnisotropy("preconfigured.png",1,output);
            Check(linear.SequenceEqual(Render()),"Per-texture override did not restore trilinear");
            level.Objects[0].Material.BaseTexture="stripes.png";
            Check(sixteen.SequenceEqual(Render()),"One texture changed another texture's metadata");
            foreach(int invalid in new[] {0,17})
            {
                bool rejected=false;
                try { renderer.SetTextureAnisotropy("stripes.png",invalid,output); }
                catch(ArgumentOutOfRangeException) { rejected=true; }
                Check(rejected,"Invalid texture metadata accepted");
            }
            renderer.SetMaterialAnisotropy(1);
            Check(linear.SequenceEqual(Render()),"Restored trilinear image differs");
            Save(Path.Combine(output,"linear.png"),linear); Save(Path.Combine(output,"anisotropy-4.png"),four);
            Save(Path.Combine(output,"anisotropy-16.png"),sixteen);
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                width=W,height=H,defaultAndRestoreMatch=true,invalidRejected=true,linearVs4=diff4,linearVs16=diff16
            },new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine("Material anisotropy GPU checks passed. "+JsonSerializer.Serialize(new {diff4,diff16}));
            return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
