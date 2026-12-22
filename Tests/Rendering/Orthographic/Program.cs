using System.Numerics;
using System.Runtime.InteropServices;
using System.Reflection;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    private const int Width=480, Height=320;
    private const float Size=3;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,
        int x,int y,int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hwnd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Readback(nint renderer,uint target,nint data,nuint capacity);

    private static byte[] Read(Readback read,nint handle,uint target,int width,int height)
    {
        byte[] pixels=new byte[checked(width*height*4)];
        unsafe
        {
            fixed (byte* p=pixels)
                if (read(handle,target,(nint)p,(nuint)pixels.Length)!=1)
                    throw new InvalidOperationException("GPU readback failed.");
        }
        return pixels;
    }
    private static (int Left,int Top,int Right,int Bottom) Bounds(byte[] pixels,int width,int height,int channel)
    {
        int left=width,top=height,right=-1,bottom=-1;
        for (int y=0;y<height;y++)
        for (int x=0;x<width;x++)
        {
            int i=(y*width+x)*4;
            if (pixels[i+channel]<100 || pixels[i+(channel+1)%3]>50 || pixels[i+(channel+2)%3]>50) continue;
            left=Math.Min(left,x); right=Math.Max(right,x); top=Math.Min(top,y); bottom=Math.Max(bottom,y);
        }
        return (left,top,right,bottom);
    }
    private static void Require(bool condition,string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    private static void CheckBounds(string name,(int Left,int Top,int Right,int Bottom) box,
        float cx,float cy,float width,float height)
    {
        Require(box.Right>=box.Left && box.Bottom>=box.Top,name+" has no pixels.");
        float actualCx=(box.Left+box.Right+1)*.5f, actualCy=(box.Top+box.Bottom+1)*.5f;
        Require(Math.Abs(actualCx-cx)<=1.5f && Math.Abs(actualCy-cy)<=1.5f &&
            Math.Abs(box.Right-box.Left+1-width)<=2 && Math.Abs(box.Bottom-box.Top+1-height)<=2,
            $"{name}: {box}, expected center {cx:F2},{cy:F2}, size {width:F2},{height:F2}.");
        Console.WriteLine($"{name}: {box}");
    }
    private static (double Mean,int Changed) Difference(byte[] a,byte[] b,int top=0,int bottom=Height,int left=0,int right=Width)
    {
        long sum=0; int changed=0;
        for (int y=top;y<bottom;y++)
        for (int x=left;x<right;x++)
        {
            int i=(y*Width+x)*4;
            bool diff=false;
            for (int c=0;c<3;c++) { int d=Math.Abs(a[i+c]-b[i+c]); sum+=d; diff|=d!=0; }
            if (diff) changed++;
        }
        return (sum/((bottom-top)*(right-left)*3.0),changed);
    }
    private static SceneObject Cube(uint id,Vector3 position,Vector3 scale,Vector4 color,Quaternion rotation) =>
        new() { Id=id,Mesh="cube",Position=position,Scale=scale,Rotation=rotation,
            Material=new LitMaterial { BaseColor=color,Metallic=.65f,Smoothness=.8f } };
    private static int Main(string[] args)
    {
        if (args.Length!=2) { Console.Error.WriteLine("Usage: Orthographic <shaders> <capture native DLL>"); return 2; }
        nint window=0;
        try
        {
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,path)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Orthographic test",0x00cf0000,0,0,Width,Height,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Hidden window creation failed.");
            using var renderer=new Renderer(window,Width,Height,Path.Combine(args[0],"Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            uint target=renderer.CreateTarget(Width,Height);
            uint square=renderer.CreateTarget(320,320);
            byte[] Render(LevelData level,CameraState camera,RenderOptions options,uint id,int w,int h)
            {
                renderer.RenderView(level,camera,"",id,options:options);
                return Read(read,handle,id,w,h);
            }
            var camera=new CameraState { Near=.1f,Far=50 };
            var level=new LevelData { ClearColor=new(0,0,0,1),LightDirection=new(-.2f,-.3f,1) };
            level.Objects.Add(Cube(1,new(-2,0,4),new(1.2f),new(1,0,0,1),Quaternion.Identity));
            level.Objects.Add(Cube(2,new(2,0,10),new(1.2f),new(0,1,0,1),Quaternion.Identity));
            var unlit=new RenderOptions { OrthographicSize=Size,UnlitObjects=new HashSet<uint> {1,2} };
            var pixels=Render(level,camera,unlit,target,Width,Height);
            float scale=Height/(2*Size), cx=Width*.5f;
            CheckBounds("near cube",Bounds(pixels,Width,Height,0),cx-2*scale,Height*.5f,1.2f*scale,1.2f*scale);
            CheckBounds("far cube",Bounds(pixels,Width,Height,1),cx+2*scale,Height*.5f,1.2f*scale,1.2f*scale);

            var clipCamera=new CameraState { Near=.1f,Far=7 };
            pixels=Render(level,clipCamera,unlit,target,Width,Height);
            Require(Bounds(pixels,Width,Height,1).Right<0,"Far plane did not clip the far cube.");
            clipCamera.Near=5; clipCamera.Far=50;
            pixels=Render(level,clipCamera,unlit,target,Width,Height);
            Require(Bounds(pixels,Width,Height,0).Right<0 && Bounds(pixels,Width,Height,1).Right>=0,
                "Near plane did not clip the near cube.");

            pixels=Render(level,camera,unlit,square,320,320);
            CheckBounds("square viewport",Bounds(pixels,320,320,0),160-2*(320/(2*Size)),160,1.2f*320/(2*Size),1.2f*320/(2*Size));
            var matched=new RenderOptions { OrthographicSize=Size,MatchMainViewportAspect=true,UnlitObjects=unlit.UnlitObjects };
            pixels=Render(level,camera,matched,square,320,320);
            float sx=320/(2*Size*(Width/(float)Height)), sy=320/(2*Size);
            CheckBounds("matched viewport",Bounds(pixels,320,320,0),160-2*sx,160,1.2f*sx,1.2f*sy);

            var rotation=Quaternion.CreateFromYawPitchRoll(.42f,-.17f,.1f);
            var origin=new Vector3(3,2,1);
            var rotated=new LevelData { ClearColor=level.ClearColor };
            foreach (var obj in level.Objects)
                rotated.Objects.Add(Cube(obj.Id,origin+Vector3.Transform(obj.Position,rotation),obj.Scale,
                    obj.Material.BaseColor,rotation));
            var rotatedCamera=new CameraState { Position=origin,Rotation=rotation,Near=.1f,Far=50 };
            pixels=Render(rotated,rotatedCamera,unlit,target,Width,Height);
            CheckBounds("rotated camera",Bounds(pixels,Width,Height,0),cx-2*scale,Height*.5f,1.2f*scale,1.2f*scale);

            var lit=new RenderOptions { OrthographicSize=Size };
            camera.Position=new(0,0,-5);
            var first=Render(level,camera,lit,target,Width,Height);
            camera.Position=new(0,0,-15);
            var second=Render(level,camera,lit,target,Width,Height);
            var litDiff=Difference(first,second);
            Console.WriteLine($"parallel lighting: mean byte difference={litDiff.Mean:F6}, changed={litDiff.Changed}");
            Require(litDiff.Mean<.05,"Orthographic shading changed with camera distance.");

            var floor=new LevelData { ClearColor=new(.02f,.02f,.02f,1),LightDirection=new(.3f,-1,.4f) };
            floor.Objects.Add(Cube(1,new(2,-1,5),new(12,.5f,9),Vector4.One,Quaternion.Identity));
            floor.Objects.Add(Cube(2,new(3,-.15f,4),new(1.2f,1.2f,1.2f),new(.5f,.6f,.7f,1),Quaternion.Identity));
            floor.Objects.Add(Cube(3,new(4.4f,-.35f,5),new(1, .8f,1),new(.6f,.5f,.4f,1),Quaternion.Identity));
            var q=Quaternion.CreateFromYawPitchRoll(0,.28f,0);
            var forward=Vector3.Transform(Vector3.UnitZ,q);
            var angled=new CameraState { Position=new(0,.4f,2.5f),Rotation=q,Near=.1f,Far=50 };
            var noAo=Render(floor,angled,lit,target,Width,Height);
            renderer.SetAmbientOcclusion(new(.7f,2,.015f,16));
            first=Render(floor,angled,lit,target,Width,Height);
            var aoEffect=Difference(noAo,first);
            Require(aoEffect.Changed>100,"The AO fixture did not exercise contact shading.");
            angled.Position-=forward*20;
            second=Render(floor,angled,lit,target,Width,Height);
            var aoDiff=Difference(first,second,100,210,280,475);
            Console.WriteLine($"AO: effect pixels={aoEffect.Changed}, translated mean byte difference={aoDiff.Mean:F6}");
            Require(aoDiff.Mean<.005,"Orthographic AO changed with camera distance.");
            renderer.SetAmbientOcclusion(null);
            foreach (float invalid in new[] { 0f,-1f,float.NaN,float.PositiveInfinity })
            {
                bool rejected=false;
                try { renderer.RenderView(level,camera,"",target,options:new RenderOptions { OrthographicSize=invalid }); }
                catch (ArgumentException) { rejected=true; }
                Require(rejected,"Invalid orthographic size was accepted.");
            }
            renderer.DestroyTarget(square); renderer.DestroyTarget(target);
            Console.WriteLine("Orthographic GPU checks passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
