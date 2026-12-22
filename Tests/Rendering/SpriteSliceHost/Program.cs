using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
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

    private static void Require(bool ok,string message)
    {
        if (!ok) throw new Exception(message);
    }
    private static void Near(float a,float b,string name)
        => Require(Math.Abs(a-b)<.00001f,$"{name}: {a} != {b}");
    private static void Invalid(Action action)
    {
        try { action(); } catch (ArgumentException) { return; }
        throw new Exception("Expected invalid slice to be rejected.");
    }
    private static void Geometry()
    {
        var sprite=new ScreenSprite(new(.1f,.2f,.5f,.4f),Vector4.One,
            Uv:new(.8f,.1f,-.6f,.7f),DesignSize:new(800,600),
            CornerOpacity:new(0,1,1,0),ClipRect:new(.2f,.2f,.3f,.3f),
            Slice:new SceneSpriteSlice(new(1f/3,1f/3,1f/3,1f/3),new(12,10,16,14)));
        var cells=ScreenSpriteLayout.Slice(sprite,960,540);
        Require(cells.Count==9,"Expected nine cells.");
        Near(cells[0].Rect.Z,12f/800,"left border");
        Near(cells[0].Rect.W,10f/600,"top border");
        Near(cells[8].Rect.Z,16f/800,"right border");
        Near(cells[8].Rect.W,14f/600,"bottom border");
        Near(cells[0].Uv!.Value.X,.8f,"flipped UV start");
        Near(cells[0].Uv!.Value.Z,-.2f,"flipped UV width");
        Require(cells.All(c=>c.Slice is null && c.DesignSize==sprite.DesignSize && c.ClipRect==sprite.ClipRect),
            "Cell settings were not preserved.");
        Near(cells[0].CornerOpacity!.Value.X,0,"gradient start");
        Near(cells[8].CornerOpacity!.Value.W,0,"gradient end");
        var small=ScreenSpriteLayout.Slice(sprite with { Rect=new(0,0,.02f,.02f) },800,600);
        Require(small.Count==4,"Small rectangles should collapse the center.");
        Near(small[0].Rect.Z+small[1].Rect.Z,.02f,"small width");
        Near(small[0].Rect.W+small[2].Rect.W,.02f,"small height");
        var target=ScreenSpriteLayout.Slice(sprite with { DesignSize=null },1000,500);
        Near(target[0].Rect.Z,12f/1000,"target pixel border");
        Invalid(()=>ScreenSpriteLayout.Slice(sprite with { Slice=new(new(.8f,0,.3f,0),Vector4.One) },800,600));
        Invalid(()=>ScreenSpriteLayout.Slice(sprite with { Slice=new(Vector4.Zero,new(float.NaN,0,0,0)) },800,600));
        Invalid(()=>ScreenSpriteLayout.Slice(sprite with { FadeOutsideDesign=true },800,600));
        var bleed=new ScreenSprite(new(0,0,1,1),Vector4.One,DesignSize:new(800,600),
            FadeOutsideDesign:true,Mipmapped:true);
        Require(ScreenSpriteLayout.FitWithBleed(bleed,960,540).All(c=>c.Mipmapped),"Bleed lost mip sampling.");
        Console.WriteLine("Geometry, flipped UVs, gradients, clipping and invalid inputs passed.");
    }
    private static byte[] Read(Readback read,nint handle,uint target,int w,int h)
    {
        int length=checked(w*h*4);
        nint buffer=Marshal.AllocHGlobal(length);
        try
        {
            Require(read(handle,target,buffer,(nuint)length)==1,"GPU readback failed.");
            byte[] result=new byte[length]; Marshal.Copy(buffer,result,0,length); return result;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }
    private static void Fixture(string path)
    {
        byte[][] colors=[
            [255,0,0],[0,255,0],[0,0,255],[255,255,0],[0,255,255],
            [255,0,255],[255,255,255],[128,64,192],[64,192,128]];
        byte[] data=new byte[24*24*4];
        for(int y=0;y<24;y++) for(int x=0;x<24;x++)
        {
            byte[] c=colors[(y/8)*3+x/8]; int i=(y*24+x)*4;
            data[i]=c[0]; data[i+1]=c[1]; data[i+2]=c[2]; data[i+3]=255;
        }
        using var f=File.Create(path); new FrameImage(24,24,data).WritePng(f);
    }
    private static int Main(string[] args)
    {
        if(args.Length!=5) { Console.Error.WriteLine("Usage: SpriteSliceHost <shaders> <capture DLL> <output> <background PNG> <metadata JSON>"); return 2; }
        nint window=0;
        try
        {
            Geometry();
            string output=Path.GetFullPath(args[2]); Directory.CreateDirectory(output);
            string texture=Path.Combine(output,"slice-fixture.png"); Fixture(texture);
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,assembly,path)=>name=="LuoNative"?module:0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Sprite slice test",0x00cf0000,0,0,800,600,0,0,0,0);
            Require(window!=0,"Hidden window creation failed.");
            using var renderer=new Renderer(window,800,600,Path.Combine(args[0],"Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            var level=new LevelData { ClearColor=new(0,0,0,1) };
            var camera=new CameraState();
            var sprite=new ScreenSprite(new(.1f,.2f,.5f,.4f),Vector4.One,texture,
                DesignSize:new(800,600),Slice:new SceneSpriteSlice(new(1f/3,1f/3,1f/3,1f/3),new(12,10,16,14)));
            using var metadata=JsonDocument.Parse(File.ReadAllText(args[4]));
            var data=metadata.RootElement.GetProperty("sprite");
            static Vector4 ReadVector(JsonElement e)
            {
                float[] v=e.EnumerateArray().Select(n=>n.GetSingle()).ToArray();
                return new(v[0],v[1],v[2],v[3]);
            }
            Vector4 outer=ReadVector(data.GetProperty("outerUv")), inner=ReadVector(data.GetProperty("innerUv"));
            float uw=outer.Z-outer.X, vh=outer.W-outer.Y;
            var background=new ScreenSprite(new(.1f,.2f,.5f,.4f),new(0,0,0,.392f),Path.GetFullPath(args[3]),
                new(outer.X,1-outer.W,uw,vh),new(800,600),
                Slice:new SceneSpriteSlice(new((inner.X-outer.X)/uw,(outer.W-inner.W)/vh,
                    (outer.Z-inner.Z)/uw,(inner.Y-outer.Y)/vh),new(5)));
            var white=new LevelData { ClearColor=Vector4.One };
            foreach(var (w,h) in new[] { (800,600),(960,540),(900,900) })
            {
                uint target=renderer.CreateTarget(w,h);
                byte[] Render(ScreenSprite s)
                {
                    renderer.RenderView(level,camera,"",target,options:new RenderOptions { ScreenSprites=[s] });
                    return Read(read,handle,target,w,h);
                }
                var reference=Render(new ScreenSprite(new(0,0,1,1),Vector4.One,texture));
                var image=Render(sprite);
                var clipped=Render(sprite with { ClipRect=new(.2f,.25f,.3f,.2f) });
                var mipSprite=sprite with { Mipmapped=true,CornerOpacity=new(0,1,1,0) };
                var mipOriginal=Render(mipSprite);
                var mipClipped=Render(mipSprite with { ClipRect=new(.2f,.25f,.3f,.2f) });
                double scale=Math.Min(w/800.0,h/600.0);
                double ox=(w-800*scale)/2, oy=(h-600*scale)/2;
                double[] cx={86,278,472}, cy={125,238,353};
                for(int y=0;y<3;y++) for(int x=0;x<3;x++)
                {
                    int dx=(int)(ox+cx[x]*scale), dy=(int)(oy+cy[y]*scale);
                    int rx=(int)((x*8+4.0)*w/24), ry=(int)((y*8+4.0)*h/24);
                    for(int c=0;c<3;c++)
                        Require(Math.Abs(image[(dy*w+dx)*4+c]-reference[(ry*w+rx)*4+c])<=2,
                            $"Cell {x},{y} differs at {w}x{h}, channel {c}.");
                }
                int left=(int)Math.Ceiling(ox+.2*800*scale-.5);
                int top=(int)Math.Ceiling(oy+.25*600*scale-.5);
                int right=(int)Math.Ceiling(ox+.5*800*scale-.5);
                int bottom=(int)Math.Ceiling(oy+.45*600*scale-.5);
                int kept=0,removed=0;
                for(int y=0;y<h;y++) for(int x=0;x<w;x++)
                {
                    bool inside=x>=left && x<right && y>=top && y<bottom;
                    int i=(y*w+x)*4;
                    if(image[i]!=0 || image[i+1]!=0 || image[i+2]!=0)
                        { if(inside) kept++; else removed++; }
                    for(int c=0;c<3;c++)
                    {
                        Require(clipped[i+c]==(inside?image[i+c]:0),$"Clip mismatch at {x},{y}.");
                        Require(mipClipped[i+c]==(inside?mipOriginal[i+c]:0),$"Mip clip mismatch at {x},{y}.");
                    }
                }
                Require(kept>0 && removed>0,"Clip did not exercise both regions.");
                using(var f=File.Create(Path.Combine(output,$"slice-{w}x{h}.png")))
                    new FrameImage(w,h,image).WritePng(f);
                // A translucent flat color exposes gaps and double blending at cell boundaries.
                foreach (Vector4 rect in new[] { new Vector4(.10317f,.20113f,.50138f,.40317f),
                                                new Vector4(.31f,.41f,.016f,.02f) })
                {
                    var plain=new ScreenSprite(rect,new(.9f,.3f,.1f,.392f),DesignSize:new(800,600));
                    var sliced=plain with { Slice=new SceneSpriteSlice(new(.3125f),new(5)) };
                    byte[] a=Render(plain), b=Render(sliced);
                    int max=0;
                    for(int i=0;i<a.Length;i++)
                        max=Math.Max(max,Math.Abs(a[i]-b[i]));
                    Require(max<=1,$"Translucent slice seams at {w}x{h}: maximum channel error {max}.");
                }
                byte[] White(ScreenSprite? s)
                {
                    renderer.RenderView(white,camera,"",target,options:new RenderOptions
                        { ScreenSprites=s is null ? [] : [s] });
                    return Read(read,handle,target,w,h);
                }
                var blank=White(null); var actual=White(background);
                int At(double x,double y) => ((int)(oy+y*scale)*w+(int)(ox+x*scale))*4;
                int outside=At(70,240), corner=At(80.1,120.1), center=At(280,240), edge=At(86,240);
                for(int c=0;c<3;c++)
                {
                    Require(Math.Abs(actual[outside+c]-blank[outside+c])<=1,"Outside background changed.");
                    Require(Math.Abs(actual[corner+c]-blank[corner+c])<=2,"Rounded corner lost.");
                    Require(blank[center+c]-actual[center+c]>20,"Background center missing.");
                    Require(Math.Abs(actual[edge+c]-actual[center+c])<=2,"Background border has an unexpected gap.");
                }
                using(var f=File.Create(Path.Combine(output,$"background-{w}x{h}.png")))
                    new FrameImage(w,h,actual).WritePng(f);
                renderer.DestroyTarget(target);
                Console.WriteLine($"{w}x{h}: nine texture cells and clip passed, kept={kept}, removed={removed}.");
                Console.WriteLine($"{w}x{h}: Unity background corners, center and border passed.");
                Console.WriteLine($"{w}x{h}: translucent slice seams passed.");
            }
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
