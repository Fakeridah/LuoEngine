using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    const int W=240,H=160;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint hwnd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int Readback(nint renderer,uint target,nint data,nuint capacity);
    static void Require(bool ok,string msg) { if(!ok) throw new InvalidOperationException(msg); }
    static (int R,int G,int B) Pixel(byte[] p,int x,int y)
    {
        int i=(y*W+x)*4; return (p[i],p[i+1],p[i+2]);
    }
    static string Show((int R,int G,int B) p)=>$"{p.R},{p.G},{p.B}";
    static void Color(byte[] p,int x,int y,int color,string label)
    {
        var c=Pixel(p,x,y);
        int[] values={c.R,c.G,c.B};
        bool ok=color==3 ? values.All(v=>v>175) :
            values[color]>150 && values[(color+1)%3]<100 && values[(color+2)%3]<100;
        Require(ok,$"{label}: {Show(c)}");
    }
    static int Difference(byte[] a,byte[] b)
    {
        int count=0;
        for(int i=0;i<a.Length;i+=4)
            if(a[i]!=b[i] || a[i+1]!=b[i+1] || a[i+2]!=b[i+2]) count++;
        return count;
    }
    static float Linear(int c) { float x=c/255f; return x<=.04045f ? x/12.92f : MathF.Pow((x+.055f)/1.055f,2.4f); }
    static int Main(string[] args)
    {
        if(args.Length is <3 or >4)
        { Console.Error.WriteLine("Usage: VideoTexture <shaders> <capture-dll> <fixture.mp4> [additional-video.mp4]"); return 2; }
        nint window=0;
        try
        {
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,assembly,path)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Video texture test",0x00cf0000,0,0,W,H,0,0,0,0);
            Require(window!=0,"Hidden window creation failed.");
            using var renderer=new Renderer(window,W,H,Path.Combine(args[0],"Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            uint target=renderer.CreateTarget(W,H);
            var level=new LevelData { ClearColor=new(0,0,0,1) };
            var camera=new CameraState { Near=.1f,Far=20 };
            byte[] Render(RenderOptions options)
            {
                renderer.RenderView(level,camera,"",target,options:options);
                byte[] p=new byte[W*H*4];
                unsafe { fixed(byte* data=p) Require(read(handle,target,(nint)data,(nuint)p.Length)==1,"Readback failed."); }
                return p;
            }
            RenderOptions Bg(float opacity=1,Vector4? rect=null) => new() { CameraBackground=new("video",opacity,rect) };
            using var video=renderer.OpenVideo("video",args[2]);
            Require(video.Width==96 && video.Height==64 && Math.Abs(video.DurationSeconds-.8)<.02,
                $"Unexpected video size or duration {video.Width}x{video.Height} {video.DurationSeconds}");
            byte[] first=Render(Bg());
            Console.WriteLine($"Frame 0: {Show(Pixel(first,60,40))} / {Show(Pixel(first,180,40))} / {Show(Pixel(first,60,120))} / {Show(Pixel(first,180,120))}");
            Color(first,60,40,0,"top-left red"); Color(first,180,40,1,"top-right green");
            Color(first,60,120,2,"bottom-left blue"); Color(first,180,120,3,"bottom-right white");
            video.Update(.15); byte[] second=Render(Bg()); Color(second,60,40,1,"second frame top-left green");
            Require(Difference(first,second)>W*H/2,"Video frame did not update.");
            video.Update(.75); byte[] last=Render(Bg()); Color(last,60,40,3,"last frame top-left white");
            video.Update(.95); byte[] loop=Render(Bg());
            Console.WriteLine($"Loop difference from .15: {Difference(second,loop)} pixels");
            Require(Difference(second,loop)==0,"Loop seek did not reproduce the frame.");
            video.Update(0); Require(Difference(first,Render(Bg()))==0,"Backward seek failed.");
            for(int i=0;i<8;i++)
            {
                video.Update(.75); video.Update(.15);
                Require(Difference(second,Render(Bg()))==0,"Repeated seek failed.");
            }
            video.Update(0);
            byte[] half=Render(Bg(.5f));
            double alphaError=0; int count=0;
            foreach(var (x,y) in new[]{(60,40),(180,40),(60,120),(180,120)})
            {
                var a=Pixel(first,x,y); var b=Pixel(half,x,y);
                alphaError+=Math.Abs(Linear(b.R)-Linear(a.R)*.5)+Math.Abs(Linear(b.G)-Linear(a.G)*.5)+Math.Abs(Linear(b.B)-Linear(a.B)*.5); count+=3;
            }
            alphaError/=count;
            Console.WriteLine($"Background alpha mean linear error: {alphaError:F6}");
            Require(alphaError<.012,"Background alpha composition failed.");
            byte[] inset=Render(Bg(1,new(.25f,.25f,.5f,.5f)));
            Require(Pixel(inset,10,10)==(0,0,0) && Pixel(inset,70,50)!=(0,0,0),"Background rectangle failed.");
            byte[] flipped=Render(new() { CameraBackground=new("video",Uv:new(1,0,-1,1)) });
            Color(flipped,60,40,1,"horizontal flip");
            var area=new Vector4(.25f,0,.5f,1);
            byte[] fit=Render(new() { CameraBackground=new("video",Rect:area,Fit:CameraBackgroundFit.FitHorizontally) });
            Require(Pixel(fit,90,20)==(0,0,0),"Fit horizontally should leave transparent bars.");
            Color(fit,90,55,0,"fit horizontal content");
            byte[] fill=Render(new() { CameraBackground=new("video",Rect:area,Fit:CameraBackgroundFit.FitOutside) });
            Require(Pixel(fill,50,50)==(0,0,0),"Fit outside escaped its target area.");
            Color(fill,75,45,0,"fit outside cropped content");
            byte[] nativeSize=Render(new() { CameraBackground=new("video",Rect:area,Fit:CameraBackgroundFit.NoScaling) });
            Require(Pixel(nativeSize,70,60)==(0,0,0),"Unscaled image exceeded its native width.");
            Color(nativeSize,85,60,0,"unscaled content");
            bool invalidLayout=false;
            try { Render(new() { CameraBackground=new("video",Fit:(CameraBackgroundFit)99) }); }
            catch(ArgumentException) { invalidLayout=true; }
            Require(invalidLayout,"Invalid camera fit accepted.");
            level.Objects.Add(new SceneObject { Id=1,Mesh="cube",Position=new(0,0,4),Rotation=Quaternion.Identity,
                Scale=Vector3.One,Material=new LitMaterial { BaseColor=new(1,0,1,1) } });
            byte[] foreground=Render(new() { CameraBackground=new("video"),OrthographicSize=1,UnlitObjects=new HashSet<uint>{1} });
            var center=Pixel(foreground,W/2,H/2);
            Require(center.R>230 && center.G<10 && center.B>230,"Scene geometry did not cover the background.");
            Color(foreground,30,30,0,"background remains behind geometry");
            level.Objects.Clear();
            byte[] sprite=Render(new() { ScreenSprites=new[]{new ScreenSprite(new(0,0,1,1),Vector4.One,"video")} });
            Require(Difference(first,sprite)==0,"Video texture cannot be sampled by screen sprites.");
            renderer.BindTarget("current-target",target);
            bool selfRejected=false;
            try { Render(new() { CameraBackground=new("current-target") }); }
            catch(InvalidOperationException) { selfRejected=true; }
            Require(selfRejected,"Sampling the active target was accepted.");
            Require(Difference(first,Render(Bg()))==0,"Rendering did not recover after rejected target.");
            foreach(double invalid in new[]{-1.0,double.NaN,double.PositiveInfinity})
            {
                bool rejected=false; try { video.Update(invalid); } catch(ArgumentOutOfRangeException) { rejected=true; }
                Require(rejected,"Invalid video time accepted.");
            }
            bool duplicate=false; try { renderer.OpenVideo("video",args[2]); } catch(ArgumentException) { duplicate=true; }
            Require(duplicate,"Duplicate texture name accepted.");
            bool missing=false;
            try { renderer.OpenVideo("missing",Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[2]))!,Guid.NewGuid()+".mp4")); }
            catch(InvalidOperationException) { missing=true; }
            Require(missing,"Missing video was accepted.");
            using(var once=renderer.OpenVideo("once",args[2],false))
            {
                once.Update(20);
                byte[] held=Render(new() { CameraBackground=new("once") });
                Require(Difference(last,held)==0,"Non-looping playback did not hold the last frame.");
            }
            if(args.Length==4)
            {
                using var source=renderer.OpenVideo("source",args[3]);
                byte[] a=Render(new() { CameraBackground=new("source") });
                source.Update(Math.Min(.5,source.DurationSeconds*.5));
                byte[] b=Render(new() { CameraBackground=new("source") });
                Console.WriteLine($"Source video {source.Width}x{source.Height}, duration {source.DurationSeconds:F3}s, changed pixels {Difference(a,b)}");
                Require(source.DurationSeconds>0 && Difference(a,b)>0,"Source video did not advance.");
                var timings=new double[60];
                long playbackStart=System.Diagnostics.Stopwatch.GetTimestamp();
                for(int frame=0;frame<60;frame++)
                {
                    double due=(frame+1)/60.0;
                    while(System.Diagnostics.Stopwatch.GetElapsedTime(playbackStart).TotalSeconds<due)
                        Thread.Sleep(1);
                    long start=System.Diagnostics.Stopwatch.GetTimestamp();
                    source.Update(.5+due);
                    timings[frame]=System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                }
                Array.Sort(timings);
                Console.WriteLine($"Source update, 60 calls: median {timings[30]:F2}ms, p95 {timings[56]:F2}ms, max {timings[^1]:F2}ms");
            }
            video.Dispose(); video.Dispose();
            bool disposed=false; try { video.Update(0); } catch(ObjectDisposedException) { disposed=true; }
            Require(disposed,"Disposed video accepted an update.");
            var owned=renderer.OpenVideo("owned",args[2]); renderer.Dispose(); owned.Dispose();
            bool ownerDisposed=false; try { owned.Update(0); } catch(ObjectDisposedException) { ownerDisposed=true; }
            Require(ownerDisposed,"Renderer did not release its video.");
            Console.WriteLine("Video texture and background tests passed."); return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
