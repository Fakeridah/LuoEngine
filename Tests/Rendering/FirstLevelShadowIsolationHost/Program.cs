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
    sealed class MapSurface
    {
        public string Name {get;set;}="";
        public string Family {get;set;}="";
        public string BaseMap {get;set;}="";
        public string NormalMap {get;set;}="";
        public string MetalMap {get;set;}="";
        public string OcclusionMap {get;set;}="";
        public float Metallic {get;set;}
        public float Roughness {get;set;}
        public float NormalScale {get;set;}
    }
    sealed class Maps { public MapSurface[] Surfaces {get;set;}=Array.Empty<MapSurface>(); }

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
    static int Difference(byte[] a,byte[] b)
    {
        int count=0;
        for(int i=0;i<a.Length;i+=4)
            if(Math.Max(Math.Abs(a[i]-b[i]),Math.Max(Math.Abs(a[i+1]-b[i+1]),Math.Abs(a[i+2]-b[i+2])))>8) count++;
        return count;
    }
    static unsafe int Main(string[] args)
    {
        nint window=0;
        try
        {
            if(args.Length!=5) throw new ArgumentException("project, capture library, shaders, output");
            string output=Path.GetFullPath(args[3]);
            var project=ProjectFile.Open(args[0]);
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            var arm=Marshal.GetDelegateForFunctionPointer<Arm>(NativeLibrary.GetExport(lib,"LuoCaptureArmMainReadback"));
            var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib,"LuoCaptureReadback"));
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[2]),"Lit.hlsl"));
            window=CreateWindowExW(0,"STATIC","Shadow isolation diagnostic",0x00cf0000,0,0,W,H,0,0,0,0);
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
            string mapsDir=Path.GetFullPath(args[4]);
            var maps=JsonSerializer.Deserialize<Maps>(File.ReadAllText(Path.Combine(mapsDir,"maps.json")),
                new JsonSerializerOptions {PropertyNameCaseInsensitive=true}) ?? throw new InvalidDataException("Missing maps");
            var names=new HashSet<string>(StringComparer.Ordinal) {"Plane","Plane (1)","Cube","Cube (1)","Cube (2)","Cube (3)","Cube (4)","Cube (5)","Cube (6)"};
            var objects=ctx.Level.Objects.Where(o=>names.Contains(o.Name)).ToArray();
            Check(objects.Length==9 && maps.Surfaces.Length==9 && maps.Surfaces.Select(m=>m.Name).Distinct().Count()==9,"Expected static scene objects");
            string Map(string name)=>string.IsNullOrEmpty(name)?"":Path.Combine(mapsDir,Path.GetFileName(name));
            byte[] baseline=Capture();
            var materials=objects.Select(o=>o.Material).ToArray();
            void Apply()
            {
                for(int i=0;i<objects.Length;i++)
                {
                    var o=objects[i]; var s=maps.Surfaces.Single(m=>m.Name==o.Name); var old=materials[i];
                    o.Material=new LitMaterial { BaseColor=old.BaseColor, Metallic=s.Metallic,
                        Smoothness=string.IsNullOrEmpty(s.MetalMap)?1-s.Roughness:1,
                        Emission=old.Emission,AlphaCutoff=old.AlphaCutoff,NormalStrength=1,OcclusionStrength=1,
                        BaseTexture=Map(s.BaseMap),NormalTexture=Map(s.NormalMap),MetalSmoothTexture=Map(s.MetalMap),
                        OcclusionTexture=Map(s.OcclusionMap),Transparent=old.Transparent,AlphaClip=old.AlphaClip,DoubleSided=old.DoubleSided };
                }
            }
            Apply(); byte[] uniform=Capture(),repeat=Capture();
            foreach(var o in objects) plan.Main.NonShadowCasters.Add(o.Id);
            byte[] noShadow=Capture();
            foreach(var o in objects) plan.Main.NonShadowCasters.Remove(o.Id);
            byte[] restored=Capture();
            for(int i=0;i<objects.Length;i++) objects[i].Material=materials[i];
            Save(Path.Combine(output,"native-shadow.png"),uniform);
            Save(Path.Combine(output,"native-no-shadow.png"),noShadow);
            Check(Difference(uniform,restored)==0,"Shadow restoration changed the image");
            var p=camera.Position; var q=camera.Rotation;
            File.WriteAllText(Path.Combine(output,"pose.json"),JsonSerializer.Serialize(new {
                position=new {x=p.X,y=p.Y,z=p.Z},rotation=new {x=q.X,y=q.Y,z=q.Z,w=q.W},
                verticalFov=camera.VerticalFov,near=camera.Near,far=camera.Far,width=W,height=H,
                repeatPixelsOver8=Difference(uniform,repeat),restoredPixelsOver8=Difference(uniform,restored),objectCount=objects.Length
            },new JsonSerializerOptions {WriteIndented=true}));
            Check(Difference(uniform,repeat)==0 && Difference(uniform,restored)==0,"Unstable capture");
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}

