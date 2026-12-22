using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class NativeReference
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,
        int x,int y,int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Readback(nint renderer,uint target,nint data,nuint capacity);

    private static byte[] Read(Readback read,nint handle,uint target,int width,int height)
    {
        int length=checked(width*height*4);
        nint buffer=Marshal.AllocHGlobal(length);
        try
        {
            if (read(handle,target,buffer,(nuint)length)!=1) throw new Exception("GPU readback failed.");
            byte[] pixels=new byte[length]; Marshal.Copy(buffer,pixels,0,length); return pixels;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    private static Vector4 ReadVector(JsonElement e)
    {
        float[] v=e.EnumerateArray().Select(n=>n.GetSingle()).ToArray();
        return new(v[0],v[1],v[2],v[3]);
    }
    private static int Main(string[] args)
    {
        if (args.Length!=5)
        {
            Console.Error.WriteLine("Usage: UnityCanvasNative <shaders> <capture DLL> <background> <metadata> <output>");
            return 2;
        }
        nint window=0;
        try
        {
            Directory.CreateDirectory(args[4]);
            using var metadata=JsonDocument.Parse(File.ReadAllText(args[3]));
            var data=metadata.RootElement.GetProperty("sprite");
            Vector4 outer=ReadVector(data.GetProperty("outerUv")), inner=ReadVector(data.GetProperty("innerUv"));
            float uw=outer.Z-outer.X, vh=outer.W-outer.Y;
            var sprite=new ScreenSprite(new(.1f,.2f,.5f,.4f),new(0,0,0,.392f),Path.GetFullPath(args[2]),
                new(outer.X,1-outer.W,uw,vh),new(800,600),
                Slice:new SceneSpriteSlice(new((inner.X-outer.X)/uw,(outer.W-inner.W)/vh,
                    (outer.Z-inner.Z)/uw,(inner.Y-outer.Y)/vh),new(5)),Mipmapped:true);
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,assembly,path)=>name=="LuoNative"?module:0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Canvas reference",0x00cf0000,0,0,800,600,0,0,0,0);
            if (window==0) throw new Exception("Hidden window creation failed.");
            using var renderer=new Renderer(window,800,600,Path.Combine(args[0],"Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            var level=new LevelData { ClearColor=Vector4.One };
            foreach (var (w,h) in new[] { (800,600),(960,540),(900,900) })
            {
                uint target=renderer.CreateTarget(w,h);
                foreach (var (layout,rect) in new[] {
                    ("sample",new Vector4(.1f,.2f,.5f,.4f)),
                    ("dialogue",new Vector4(54.9f/800,489.1f/600,688.6f/800,100f/600)) })
                foreach (var (name,slice) in new[] { ("sliced",sprite.Slice),("unsliced",(SceneSpriteSlice?)null) })
                {
                    var s=sprite with { Rect=rect,Slice=slice };
                    renderer.RenderView(level,new CameraState(),"",target,options:new RenderOptions { ScreenSprites=[s] });
                    using var output=File.Create(Path.Combine(args[4],$"{layout}-{name}-{w}x{h}.png"));
                    new FrameImage(w,h,Read(read,handle,target,w,h)).WritePng(output);
                }
                renderer.DestroyTarget(target);
            }
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
