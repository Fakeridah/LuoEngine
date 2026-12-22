using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;

internal static class Program
{
    const int W=800, H=600;
    sealed class MemorySaves : ISaveStore
    {
        readonly Dictionary<string,object?> values=new();
        public T? Read<T>(string key) => values.TryGetValue(key,out var value) && value is T t ? t : default;
        public void Write<T>(string key,T value) => values[key]=value;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Arm(nint renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Read(nint renderer,uint target,nint data,nuint size);
    static void Check(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
    static T Field<T>(object obj,string name) => (T)(obj.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(obj)
        ?? throw new MissingFieldException(obj.GetType().FullName,name));
    static void Save(string path,byte[] rgba)
    {
        byte[] bgra=(byte[])rgba.Clone();
        for(int i=0;i<bgra.Length;i+=4) (bgra[i],bgra[i+2])=(bgra[i+2],bgra[i]);
        using var bitmap=new Bitmap(W,H,PixelFormat.Format32bppArgb);
        var data=bitmap.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        try { Marshal.Copy(bgra,0,data.Scan0,bgra.Length); } finally { bitmap.UnlockBits(data); }
        bitmap.Save(path,ImageFormat.Png);
    }
    static int Difference(byte[] a,byte[] b,int tolerance) =>
        Enumerable.Range(0,W*H).Count(p=>Different(a,b,p*4,tolerance));
    static bool Different(byte[] a,byte[] b,int i,int tolerance) =>
        Math.Abs(a[i]-b[i])>tolerance || Math.Abs(a[i+1]-b[i+1])>tolerance || Math.Abs(a[i+2]-b[i+2])>tolerance;
    static int[][] Bounds(IEnumerable<SceneScreenText> texts) => texts.Select(t=>new[] {
        Math.Clamp((int)MathF.Floor(t.Rect.X*W)-4,0,W),Math.Clamp((int)MathF.Floor(t.Rect.Y*H)-4,0,H),
        Math.Clamp((int)MathF.Ceiling((t.Rect.X+t.Rect.Z)*W)+4,0,W),
        Math.Clamp((int)MathF.Ceiling((t.Rect.Y+t.Rect.W)*H)+4,0,H) }).ToArray();
    static object Compare(byte[] a,byte[] b,int[][] boxes,string name)
    {
        int changed=0,outside=0;
        for(int y=0;y<H;y++) for(int x=0;x<W;x++)
        {
            if(!Different(a,b,(y*W+x)*4,8)) continue;
            changed++;
            if(!boxes.Any(r=>x>=r[0] && y>=r[1] && x<r[2] && y<r[3])) outside++;
        }
        Check(changed>50 && outside==0,$"{name}: changed={changed}, outside={outside}");
        Console.WriteLine($"{name}: changed={changed}, outside={outside}");
        return new { name,changedPixels=changed,outsidePixels=outside,boxes };
    }
    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            if(args.Length!=4) throw new ArgumentException("project capture-dll shaders output");
            var project=ProjectFile.Open(args[0]);
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            var arm=Marshal.GetDelegateForFunctionPointer<Arm>(NativeLibrary.GetExport(lib,"LuoCaptureArmMainReadback"));
            var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib,"LuoCaptureReadback"));
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[2]),"Lit.hlsl"));
            string output=Path.GetFullPath(args[3]);
            if(Directory.Exists(output)) throw new IOException("Output must be new.");
            Directory.CreateDirectory(output);
            window=CreateWindowExW(0,"STATIC","Luo HUD runtime probe",0x00cf0000,0,0,W,H,0,0,0,0);
            Check(window!=0,"Hidden window");
            using var bridge=new RendererBridge(window,W,H);
            var renderer=Field<Renderer>(bridge,"renderer");
            nint handle=Field<nint>(renderer,"handle");
            using var game=new GameSession(project,"luo.first-level",new MemorySaves(),Console.WriteLine);
            var ctx=game.Context;
            ctx.Presentation=new ScreenPresentation {
                Width=W,Height=H,
                MeasureText=(s,size,file,bold)=>bridge.MeasureText(s,size,file,bold,project.Root),
                MeasureTextSize=(s,size,file,family,bold)=>bridge.MeasureTextSize(s,size,file,family,bold,project.Root)
            };
            var plan=ctx.Rendering;
            plan.PostProcess=null; plan.RenderScalePercent=100; plan.Upscaling=SceneUpscalingMode.Linear;
            plan.ShadowResolution=1024; plan.Samples=1;
            byte[] Render()
            {
                Check(arm(handle)==1,"Arm capture");
                bridge.Render(ctx,project.Root);
                byte[] bytes=new byte[W*H*4];
                nint memory=Marshal.AllocHGlobal(bytes.Length);
                try { Check(read(handle,0,memory,(nuint)bytes.Length)==1,"Read capture"); Marshal.Copy(memory,bytes,0,bytes.Length); }
                finally { Marshal.FreeHGlobal(memory); }
                return bytes;
            }
            (string Time,float Speed) Values(List<SceneScreenText> texts)
            {
                string time=texts.Single(t=>t.Text.StartsWith("Time: ",StringComparison.Ordinal)).Text;
                int index=texts.FindIndex(t=>t.Text=="Speed: ");
                Check(index>=0 && index+1<texts.Count,"Speed label missing");
                Check(float.TryParse(texts[index+1].Text,System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture,out float speed),"Speed value missing");
                return (time,speed);
            }
            byte[] WithoutText(List<SceneScreenText> texts)
            {
                var list=plan.Main.ScreenTexts;
                list.Clear();
                try { return Render(); } finally { list.AddRange(texts); }
            }
            game.Update(0);
            var first=plan.Main.ScreenTexts.ToList();
            var initial=Values(first);
            byte[] firstFrame=Render(),repeat=Render();
            Check(Difference(firstFrame,repeat,1)==0,"Repeated frame changed");
            byte[] firstOff=WithoutText(first);
            var firstDiff=Compare(firstFrame,firstOff,Bounds(first),"initial HUD");
            for(int tick=0;tick<32;tick++)
                game.FixedUpdate(new InputState { Move=new Vector2(0,1) },1f/128);
            game.Update(0);
            var second=plan.Main.ScreenTexts.ToList();
            var moved=Values(second);
            Check(moved.Time!=initial.Time && moved.Speed>initial.Speed,"Time or speed did not advance");
            byte[] secondFrame=Render(),secondOff=WithoutText(second);
            var secondDiff=Compare(secondFrame,secondOff,Bounds(second),"moving HUD");
            plan.Main.ScreenTexts.Clear(); plan.Main.ScreenTexts.AddRange(first);
            byte[] oldTextOnNewScene;
            try { oldTextOnNewScene=Render(); }
            finally { plan.Main.ScreenTexts.Clear(); plan.Main.ScreenTexts.AddRange(second); }
            var transition=Compare(secondFrame,oldTextOnNewScene,Bounds(first.Concat(second)),"HUD transition");
            foreach(var (name,bytes) in new[] { ("initial",firstFrame),("initial-no-text",firstOff),
                ("moving",secondFrame),("moving-no-text",secondOff),("previous-text",oldTextOnNewScene) })
                Save(Path.Combine(output,name+".png"),bytes);
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                width=W,height=H,ticks=32,tickSeconds=1f/128,initial=new { initial.Time,initial.Speed },
                moved=new { moved.Time,moved.Speed },firstDiff,secondDiff,transition,repeatPixelsOver1=0
            },new JsonSerializerOptions { WriteIndented=true }));
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
