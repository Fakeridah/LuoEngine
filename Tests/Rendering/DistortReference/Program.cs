using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int Readback(nint renderer,uint target,nint data,nuint capacity);
    static int Main(string[] args)
    {
        if(args.Length!=4) { Console.Error.WriteLine("Usage: DistortReference <shaders> <capture-dll> <fixture-root> <new-output-dir>"); return 2; }
        try
        {
            string root=Path.GetFullPath(args[2]), output=Path.GetFullPath(args[3]);
            Directory.CreateDirectory(output);
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            foreach(var (width,height) in new[]{(256,256),(317,181)})
            {
                nint window=CreateWindowExW(0,"STATIC","Distort reference",0x00cf0000,0,0,width,height,0,0,0,0);
                if(window==0) throw new InvalidOperationException("Hidden window creation failed.");
                try
                {
                    using var renderer=new Renderer(window,width,height,Path.Combine(args[0],"Lit.hlsl"));
                    nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
                    uint target=renderer.CreateTarget(width,height);
                    var level=new LevelData { ClearColor=new(0,0,0,1) };
                    level.Objects.Add(new SceneObject { Id=1,Mesh="quad.obj",Rotation=Quaternion.Identity,
                        Scale=Vector3.One,Material=new LitMaterial { BaseColor=Vector4.One,BaseTexture="opaque.png",DoubleSided=true } });
                    var camera=new CameraState { Near=.1f,Far=20 };
                    float[] times={0,.051f,.53f,1.001f,3.33f,20.77f};
                    for(int i=0;i<times.Length;i++)
                    {
                        Vector4 uv=(i%2==0) ? new(1,1,0,0) : new(.75f,1,.04f,-.03f);
                        var options=new RenderOptions { OrthographicSize=1,UnlitObjects=new HashSet<uint>{1},
                            SurfaceEffects=new Dictionary<uint,SurfaceEffect>{{1,new(SurfaceEffectKind.Distort,times[i],uv)}} };
                        renderer.RenderView(level,camera,root,target,options:options);
                        byte[] pixels=new byte[width*height*4];
                        unsafe { fixed(byte* p=pixels)
                            if(read(handle,target,(nint)p,(nuint)pixels.Length)!=1) throw new InvalidOperationException("Readback failed."); }
                        string path=Path.Combine(output,$"{width}x{height}-case{i}.rgba");
                        using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
                        file.Write(pixels);
                    }
                }
                finally { DestroyWindow(window); }
            }
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
