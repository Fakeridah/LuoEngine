using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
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
        int size=checked(width*height*4);
        nint buffer=Marshal.AllocHGlobal(size);
        try
        {
            if (read(handle,target,buffer,(nuint)size)!=1) throw new Exception("GPU readback failed.");
            byte[] pixels=new byte[size]; Marshal.Copy(buffer,pixels,0,size); return pixels;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    // Compare against the unclipped image at the same pixel positions.
    private static void Compare(string name,byte[] original,byte[] clipped,Vector4 bounds,int width,int height)
    {
        static int Edge(double x,int n) => (int)Math.Ceiling(Math.Clamp(x,0,1)*n-.5);
        int left=Edge(bounds.X,width), top=Edge(bounds.Y,height);
        int right=Edge((double)bounds.X+bounds.Z,width), bottom=Edge((double)bounds.Y+bounds.W,height);
        int visible=0,removed=0;
        for (int y=0;y<height;y++) for (int x=0;x<width;x++)
        {
            int i=(y*width+x)*4;
            bool inside=x>=left && x<right && y>=top && y<bottom;
            bool lit=original[i]!=0 || original[i+1]!=0 || original[i+2]!=0;
            if (lit) { if (inside) visible++; else removed++; }
            for (int c=0;c<4;c++)
            {
                byte expected=inside || c==3 ? original[i+c] : (byte)0;
                if (clipped[i+c]!=expected)
                    throw new Exception($"{name} mismatch at {x},{y}, channel {c}: {clipped[i+c]} != {expected}");
            }
        }
        if (visible==0 || removed==0) throw new Exception($"{name} did not exercise both sides of the clip.");
        Console.WriteLine($"{width}x{height} {name}: retained={visible}, removed={removed}");
    }

    private static int Main(string[] args)
    {
        if (args.Length!=2) { Console.Error.WriteLine("Usage: ScreenClip <shaders> <capture native DLL>"); return 2; }
        nint window=0;
        try
        {
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,path)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo clip test",0x00cf0000,0,0,800,600,0,0,0,0);
            if (window==0) throw new Exception("Hidden window creation failed.");
            using var renderer=new Renderer(window,800,600,Path.Combine(args[0],"Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            var level=new LevelData { ClearColor=new(0,0,0,1) };
            var camera=new CameraState();
            var design=new Vector2(1600,900);
            var clip=new Vector4(.25f,.25f,.5f,.5f);
            var gradient=new ScreenSprite(new(0,0,1,1),Vector4.One,
                DesignSize:design,CornerOpacity:new(0,1,1,0));
            var bleed=new ScreenSprite(new(0,0,1,1),new(.8f,.4f,.1f,1),
                DesignSize:design,FadeOutsideDesign:true);
            var text=new ScreenText("CLIP 0123456789",new(.05f,.15f,.9f,.5f),Vector4.One,54,
                DesignSize:design,Layout:ScreenTextLayout.Typographic);
            foreach (var (w,h) in new[] { (800,600),(960,540),(900,900) })
            {
                uint target=renderer.CreateTarget(w,h);
                byte[] Render(RenderOptions options)
                {
                    renderer.RenderView(level,camera,"",target,options:options);
                    return Read(read,handle,target,w,h);
                }
                Vector4 fitted=ScreenSpriteLayout.FitRect(clip,design,w,h);
                foreach (var (name,sprite) in new[] { ("gradient",gradient),("bleed",bleed) })
                {
                    var original=Render(new RenderOptions { ScreenSprites=[sprite] });
                    var clipped=Render(new RenderOptions { ScreenSprites=[sprite with { ClipRect=clip }] });
                    Compare(name,original,clipped,fitted,w,h);
                }
                var textOriginal=Render(new RenderOptions { ScreenTexts=[text] });
                // This clip crosses the text and leaves visible glyphs on both sides.
                var textClip=new Vector4(.15f,.2f,.15f,.4f);
                var textClipped=Render(new RenderOptions { ScreenTexts=[text with { ClipRect=textClip }] });
                Compare("text",textOriginal,textClipped,ScreenSpriteLayout.FitRect(textClip,design,w,h),w,h);
                bool rejected=false;
                try { Render(new RenderOptions { ScreenSprites=[gradient with { ClipRect=new(float.NaN,0,1,1) }] }); }
                catch (ArgumentOutOfRangeException) { rejected=true; }
                if (!rejected) throw new Exception("Non-finite sprite clip accepted.");
                rejected=false;
                try { Render(new RenderOptions { ScreenTexts=[text with { ClipRect=new(0,0,0,1) }] }); }
                catch (ArgumentOutOfRangeException) { rejected=true; }
                if (!rejected) throw new Exception("Empty text clip accepted.");
                renderer.DestroyTarget(target);
            }
            Console.WriteLine("Screen clip GPU checks passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
