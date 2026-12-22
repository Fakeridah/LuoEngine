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
    const int W=640,H=360;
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
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Arm(nint renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Read(nint renderer,uint target,nint data,nuint size);
    static void Check(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
    static T Field<T>(object o,string n)=>(T)(o.GetType().GetField(n,BindingFlags.Instance|BindingFlags.NonPublic)
        ?.GetValue(o) ?? throw new MissingFieldException(n));
    static void Save(string path,byte[] rgba)
    {
        byte[] bgra=(byte[])rgba.Clone();
        for(int i=0;i<bgra.Length;i+=4) (bgra[i],bgra[i+2])=(bgra[i+2],bgra[i]);
        using var image=new Bitmap(W,H,PixelFormat.Format32bppArgb);
        var data=image.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        try { Marshal.Copy(bgra,0,data.Scan0,bgra.Length); } finally { image.UnlockBits(data); }
        image.Save(path,ImageFormat.Png);
    }
    static unsafe int Main(string[] args)
    {
        nint window=0;
        try
        {
            if(args.Length!=5) throw new ArgumentException("project, capture library, shaders, output, ground sample");
            string output=Path.GetFullPath(args[3]);
            var project=ProjectFile.Open(args[0]);
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            var arm=Marshal.GetDelegateForFunctionPointer<Arm>(NativeLibrary.GetExport(lib,"LuoCaptureArmMainReadback"));
            var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib,"LuoCaptureReadback"));
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[2]),"Lit.hlsl"));
            window=CreateWindowExW(0,"STATIC","First level reference",0x00cf0000,0,0,W,H,0,0,0,0);
            Check(window!=0,"Hidden window");
            using var game=new GameSession(project,"luo.first-level",new Saves());
            game.Update(0);
            var ctx=game.Context; var camera=ctx.Camera; var plan=ctx.Rendering;
            Check(ctx.Level.Id=="luo.first-level","Unexpected level");
            plan.Main.ScreenTexts.Clear(); plan.Main.ScreenSprites.Clear();
            plan.RenderScalePercent=100; plan.Upscaling=SceneUpscalingMode.Linear; plan.Samples=1;
            using var bridge=new RendererBridge(window,W,H);
            var renderer=Field<Renderer>(bridge,"renderer"); nint handle=Field<nint>(renderer,"handle");
            byte[] Capture()
            {
                Check(arm(handle)==1,"Arm"); bridge.Render(ctx,project.Root);
                byte[] bytes=new byte[W*H*4];
                fixed(byte* p=bytes) Check(read(handle,0,(nint)p,(nuint)bytes.Length)==1,"Readback");
                return bytes;
            }
            var ground=ctx.Level.Objects[0];
            Check(MathF.Abs(ground.Position.Y)<.01f && ground.Scale.X>90 && ground.Scale.Z>90,"Ground identity");
            var material=ground.Material; Vector4 original=material.BaseColor;
            using var sample=JsonDocument.Parse(File.ReadAllText(args[4]));
            var color=sample.RootElement.GetProperty("surfaces")[0].GetProperty("baseColorLinear");
            var corrected=new Vector4(color.GetProperty("r").GetSingle(),color.GetProperty("g").GetSingle(),
                color.GetProperty("b").GetSingle(),color.GetProperty("a").GetSingle());
            byte[] first=Capture(),after;
            try { material.BaseColor=corrected; after=Capture(); }
            finally { material.BaseColor=original; }
            byte[] restored=Capture(); int difference=0;
            for(int i=0;i<first.Length;i+=4)
                if(Math.Max(Math.Abs(first[i]-restored[i]),Math.Max(Math.Abs(first[i+1]-restored[i+1]),
                    Math.Abs(first[i+2]-restored[i+2])))>8) difference++;
            Check(difference==0,"Ground restore differs");
            Save(Path.Combine(output,"native-before.png"),first);
            Save(Path.Combine(output,"native-corrected.png"),after);
            Save(Path.Combine(output,"native-restored.png"),restored);
            var p0=camera.Position; var q=camera.Rotation;
            File.WriteAllText(Path.Combine(output,"pose.json"),JsonSerializer.Serialize(new {
                position=new {x=p0.X,y=p0.Y,z=p0.Z},rotation=new {x=q.X,y=q.Y,z=q.Z,w=q.W},
                verticalFov=camera.VerticalFov,near=camera.Near,far=camera.Far,
                width=W,height=H,repeatPixelsOver8=difference,objects=ctx.Level.Objects.Count
            },new JsonSerializerOptions {WriteIndented=true}));
            Check(ctx.Level.Objects.Count>=9,"Missing scene geometry");
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}

