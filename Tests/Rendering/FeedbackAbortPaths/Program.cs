using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    static void Check(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            Check(args.Length==3,"Expected package, new output directory and candidate DLL.");
            string package=Path.GetFullPath(args[0]), root=Path.GetFullPath(args[1]);
            Check(!Directory.Exists(root),"Output exists."); Directory.CreateDirectory(root);
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[2]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,_,_)=>n=="LuoNative"?lib:0);
            window=CreateWindowExW(0,"STATIC","Synthetic feedback paths",0,0,0,256,256,0,0,0,0);
            Check(window!=0,"Hidden window creation failed.");
            using var renderer=new Renderer(window,256,256,Path.Combine(package,"Shaders","Lit.hlsl")) {VSync=false};
            var camera=new CameraState {Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100};
            var source=new LevelData {ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial {BaseColor=new(0,1,0,1),DoubleSided=true}}]};
            var display=new LevelData {ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=2,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial {BaseColor=Vector4.One,BaseTexture="display",DoubleSided=true}}]};
            var unlit=new HashSet<uint>{1,2};
            uint target=renderer.CreateTarget(128,128); renderer.BindTarget("display",target);
            renderer.RenderView(source,camera,root,target,options:new RenderOptions {UnlitObjects=unlit});
            byte[] Read()
            {
                renderer.RenderView(display,camera,root,options:new RenderOptions {UnlitObjects=unlit});
                return renderer.ReadMainFrame().Rgba.ToArray();
            }
            byte[] baseline=Read();
            void CheckPath(string name,RenderOptions options)
            {
                bool rejected=false;
                try { renderer.RenderView(source,camera,root,target,options:options); }
                catch(InvalidOperationException) { rejected=true; }
                Check(rejected,name+" feedback was accepted.");
                Check(Read().SequenceEqual(baseline),name+" feedback changed the target.");
            }
            CheckPath("decal",new RenderOptions {UnlitObjects=unlit,Decals=[new ProjectedDecal(Matrix4x4.Identity,Vector4.One,"display")]});
            CheckPath("particle",new RenderOptions {UnlitObjects=unlit,ParticleBatches=[new ParticleBatch(
                [new BillboardParticle(new(0,0,3),Vector2.One,Vector4.One)],"display")]});
            CheckPath("sprite",new RenderOptions {UnlitObjects=unlit,ScreenSprites=[new ScreenSprite(new(0,0,1,1),Vector4.One,"display")]});
            renderer.RenderView(source,camera,root,target,options:new RenderOptions {UnlitObjects=unlit});
            Check(Read().SequenceEqual(baseline),"Subsequent frame failed to recover.");
            renderer.DestroyTarget(target);
            File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(new {
                passed=true,syntheticOnly=true,decal=true,particle=true,sprite=true,subsequentFrameExact=true
            },new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Feedback path checks passed."); return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
