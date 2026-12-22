using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,
        int x,int y,int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll", ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Readback(nint renderer,uint target,nint data,nuint capacity);

    private static (double X,double Y,int Count) Centroid(Readback read,nint handle,uint target,int width,int height)
    {
        int size=checked(width*height*4);
        nint buffer=Marshal.AllocHGlobal(size);
        try
        {
            if (read(handle,target,buffer,(nuint)size)!=1) throw new Exception("GPU readback failed.");
            byte[] pixels=new byte[size];
            Marshal.Copy(buffer,pixels,0,size);
            double sx=0,sy=0; int count=0;
            for (int y=0;y<height;y++)
            for (int x=0;x<width;x++)
            {
                int i=(y*width+x)*4;
                if (pixels[i]>200 && pixels[i+1]<40 && pixels[i+2]<40)
                { sx+=(x+.5)/width; sy+=(y+.5)/height; count++; }
            }
            if (count<20) throw new Exception("Missing red test object.");
            return (sx/count,sy/count,count);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    private static double Distance((double X,double Y,int Count) a,(double X,double Y,int Count) b,int w,int h) =>
        Math.Sqrt(Math.Pow((a.X-b.X)*w,2)+Math.Pow((a.Y-b.Y)*h,2));

    private static LevelData Surface(string texture)
    {
        var surface=new SceneObject
        {
            Id=2, Mesh="cube", Position=new(0,0,2), Scale=new(200,200,.01f),
            Material=new LitMaterial { BaseTexture=texture, DoubleSided=true }
        };
        surface.Properties["baseTextureProjection"]="screen";
        return new LevelData { ClearColor=new(0,0,0,1), Objects=[surface] };
    }
    private static int Main(string[] args)
    {
        if (args.Length!=2) { Console.Error.WriteLine("Usage: ViewportProjection <shaders> <capture native DLL>"); return 2; }
        nint window=0;
        try
        {
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,path)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo projection test",0x00cf0000,0,0,800,600,0,0,0,0);
            if (window==0) throw new Exception("Hidden window creation failed.");
            using var renderer=new Renderer(window,800,600,Path.Combine(args[0],"Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            var camera=new CameraState();
            static SceneObject Object(uint id,Vector3 position,Quaternion rotation,Vector3 scale,Vector4 color) =>
                new() { Id=id, Mesh="cube", Position=position, Rotation=rotation, Scale=scale,
                    Material=new LitMaterial { BaseColor=color } };
            var scene=new LevelData { ClearColor=new(0,0,0,1), Objects=[
                Object(1,new(1.25f,.4f,5),Quaternion.Identity,new(.7f),new(1,0,0,1))] };
            var unlit=new HashSet<uint> {1,2,3};
            var ordinary=new RenderOptions { UnlitObjects=unlit };
            var matched=new RenderOptions { UnlitObjects=unlit, MatchMainViewportAspect=true };
            foreach (var (w,h) in new[] { (800,600),(1280,720),(900,900) })
            {
                renderer.Resize(w,h);
                uint reference=renderer.CreateTarget(w,h), child=renderer.CreateTarget(320,180);
                uint middle=renderer.CreateTarget(256,256), output=renderer.CreateTarget(w,h);
                renderer.BindTarget("child",child); renderer.BindTarget("middle",middle);
                renderer.RenderView(scene,camera,"",reference,options:ordinary);
                var expected=Centroid(read,handle,reference,w,h);
                foreach (bool transformed in new[] { false,true })
                {
                    Quaternion rotation=transformed
                        ? Quaternion.CreateFromYawPitchRoll(1.1f,-.2f,.1f) : Quaternion.Identity;
                    Vector3 offset=transformed ? new(10,-3,8) : Vector3.Zero;
                    Vector3 Map(Vector3 p) => Vector3.Transform(p,rotation)+offset;
                    var virtualCamera=new CameraState { Position=offset, Rotation=rotation };
                    var remote=new LevelData { ClearColor=new(0,0,0,1), Objects=[
                        Object(1,Map(new(1.25f,.4f,5)),rotation,new(.7f),new(1,0,0,1)),
                        Object(3,Map(new(0,0,1)),rotation,new(.8f),new(0,0,1,1))] };
                    Vector3 normal=Vector3.Transform(Vector3.UnitZ,rotation);
                    var clip=new Vector4(normal,-Vector3.Dot(normal,Map(new(0,0,2))));
                    renderer.RenderView(remote,virtualCamera,"",child,clip,ordinary);
                    renderer.RenderView(Surface("child"),camera,"",output,options:ordinary);
                    var uncorrected=Centroid(read,handle,output,w,h);
                    renderer.RenderView(remote,virtualCamera,"",child,clip,matched);
                    renderer.RenderView(Surface("child"),camera,"",middle,options:matched);
                    renderer.RenderView(Surface("middle"),camera,"",output,options:ordinary);
                    var corrected=Centroid(read,handle,output,w,h);
                    double before=Distance(expected,uncorrected,w,h), after=Distance(expected,corrected,w,h);
                    Console.WriteLine($"{w}x{h} transformed={transformed}: default={before:F2}px, matched two-level={after:F2}px");
                    if (after>5 || (w!=1280 && before<12)) throw new Exception("Projection alignment failed.");
                }
                renderer.DestroyTarget(output); renderer.DestroyTarget(middle);
                renderer.DestroyTarget(child); renderer.DestroyTarget(reference);
            }
            Console.WriteLine("Viewport projection GPU checks passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
