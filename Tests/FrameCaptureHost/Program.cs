using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Physics;
using LuoPlayer;

internal static class Program
{
    sealed class Saves : ISaveStore
    {
        public T? Read<T>(string key)=>default;
        public void Write<T>(string key,T value) {}
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    static void Check(bool condition,string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
    static void CheckImage(FrameImage image,int width,int height)
    {
        Check(image.Width==width && image.Height==height,"Frame dimensions");
        var bytes=image.Rgba.Span;
        int top=(height/4*width+width/2)*4, bottom=(height*3/4*width+width/2)*4;
        Check(bytes[top]>240 && bytes[top+1]<15 && bytes[top+2]<15,"Top red pixel");
        Check(bytes[bottom]<15 && bytes[bottom+1]>240 && bytes[bottom+2]<15,"Bottom green pixel");
        Check(bytes[top+3]==255 && bytes[bottom+3]==255,"Opaque main view");
        using var stream=new MemoryStream(); image.WritePng(stream); stream.Position=0;
        using var decoded=new Bitmap(stream);
        Check(decoded.Width==width && decoded.Height==height,"PNG dimensions");
        var a=decoded.GetPixel(width/2,height/4); var b=decoded.GetPixel(width/2,height*3/4);
        Check(a.R==bytes[top] && a.G==bytes[top+1] && a.B==bytes[top+2] && a.A==bytes[top+3] &&
            b.R==bytes[bottom] && b.G==bytes[bottom+1] && b.B==bytes[bottom+2] && b.A==bytes[bottom+3],"PNG pixel order");
    }
    static int Main(string[] args)
    {
        if (args.Length!=1) throw new ArgumentException("Pass the Lit.hlsl path.");
        Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.GetFullPath(args[0]));
        var window=CreateWindowExW(0,"STATIC","Luo frame capture test",0x00cf0000,0,0,160,120,0,0,0,0);
        Check(window!=0,"Hidden window creation");
        try
        {
            using var physics=new NativePhysicsWorld();
            var context=new GameContext { Physics=physics, Level=new LevelData { Id="capture-test" },
                Bodies=new Dictionary<uint,uint>(), Saves=new Saves(), RequestLevel=_=>{}, RequestExit=()=>{} };
            context.Rendering.Main.ScreenSprites.Add(new(new(0,0,1,.5f),new(1,0,0,1)));
            context.Rendering.Main.ScreenSprites.Add(new(new(0,.5f,1,.5f),new(0,1,0,1)));
            using var bridge=new RendererBridge(window,160,120);
            FrameImage? first=null, second=null;
            context.FrameCaptures.Request(frame=>first=frame);
            context.FrameCaptures.Request(frame=>second=frame);
            bridge.Render(context,AppContext.BaseDirectory);
            Check(first!=null && ReferenceEquals(first,second),"Requests share one frame");
            CheckImage(first!,160,120);
            bridge.Resize(200,100);
            FrameImage? resized=null;
            context.FrameCaptures.Request(frame=>resized=frame);
            bridge.Render(context,AppContext.BaseDirectory);
            Check(resized!=null,"Resized frame captured"); CheckImage(resized!,200,100);
            context.Rendering.Main.ScreenSprites.Clear();
            context.Level.ClearColor=new(0,0,0,0);
            FrameImage? clear=null;
            context.FrameCaptures.Request(frame=>clear=frame);
            bridge.Render(context,AppContext.BaseDirectory);
            Check(clear!=null && clear.Rgba.Span[3]==255,"Window capture is opaque");
            var queue=new FrameCaptureQueue(); bool failed=false, continued=false;
            queue.Request(_=>throw new Exception("Unexpected capture"),_=>failed=true);
            queue.Process(()=>throw new InvalidOperationException("test"),_=>{});
            queue.Request(_=>throw new Exception("callback"));
            queue.Request(_=>continued=true);
            queue.Process(()=>first!,_=>{});
            Check(failed && continued,"Capture failure and callback isolation");
            for(int i=0;i<8;i++) queue.Request(_=>{});
            bool bounded=false; try { queue.Request(_=>{}); } catch(InvalidOperationException) { bounded=true; }
            Check(bounded,"Capture queue bound");
            Console.WriteLine("Production frame capture, resize, PNG and queue checks passed.");
            return 0;
        }
        finally { DestroyWindow(window); }
    }
}
