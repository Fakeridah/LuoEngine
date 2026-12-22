using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;

internal static class Program
{
    const int Width=960, Height=540;
    sealed class Reference
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public List<Scene> Scenes { get; set; }=[];
    }
    sealed class Scene
    {
        public string SceneName { get; set; }="";
        public string SourceSha256 { get; set; }="";
        public CameraState Camera { get; set; }=new();
        public CameraState DetailCamera { get; set; }=new();
    }
    sealed class Saves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key,T value) { }
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,
        int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)] static extern bool DestroyWindow(nint window);
    static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    static void SetCamera(CameraState target,CameraState source)
    {
        target.Position=source.Position; target.Rotation=source.Rotation;
        target.VerticalFov=source.VerticalFov; target.Near=source.Near; target.Far=source.Far;
        target.OrthographicSize=source.OrthographicSize;
    }
    static object Capture(RendererBridge bridge,GameContext context,string root,CameraState pose,string path)
    {
        SetCamera(context.Camera,pose);
        FrameImage? image=null; Exception? failure=null;
        context.FrameCaptures.Request(frame=>image=frame,error=>failure=error);
        bridge.Render(context,root);
        if (failure is not null) throw new InvalidOperationException("Main frame read failed",failure);
        if (image is null || image.Width!=Width || image.Height!=Height)
            throw new InvalidOperationException("Main frame missing or dimensions changed");
        using (var png=File.Create(path)) image.WritePng(png);
        return new {file=Path.GetFileName(path),sha256=Sha(path),width=image.Width,height=image.Height};
    }
    static int Main(string[] args)
    {
        if (args.Length!=5) { Console.Error.WriteLine("project reference native shaders new-output"); return 2; }
        nint window=0;
        try
        {
            var project=ProjectFile.Open(args[0]);
            string referencePath=Path.GetFullPath(args[1]), nativePath=Path.GetFullPath(args[2]);
            string shaders=Path.GetFullPath(args[3]), output=Path.GetFullPath(args[4]);
            using var referenceFile=File.OpenRead(referencePath);
            using var document=JsonDocument.Parse(referenceFile);
            var reference=LuoJson.Read<Reference>(referencePath);
            var rawScenes=document.RootElement.GetProperty("scenes").EnumerateArray().ToArray();
            if (reference.Width!=Width || reference.Height!=Height || rawScenes.Length!=3)
                throw new InvalidDataException("Unexpected reference dimensions or scene count");
            nint module=NativeLibrary.Load(nativePath);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,searchPath)=>name=="LuoNative" ? module : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shaders,"Lit.hlsl"));
            window=CreateWindowExW(0,"STATIC","Luo main view audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Hidden window creation failed");
            Directory.CreateDirectory(output);
            using var bridge=new RendererBridge(window,Width,Height);
            var captures=new List<object>();
            for (int i=0;i<rawScenes.Length;i++)
            {
                var scene=reference.Scenes[i];
                string name=rawScenes[i].GetProperty("scene").GetString() ?? throw new InvalidDataException();
                if (name!=new[]{"Test_A","Test_B","Test_C"}[i]) throw new InvalidDataException("Unexpected scene");
                var entry=project.Data.Levels.Single(kv=>Path.GetFileNameWithoutExtension(kv.Value)==name);
                string levelPath=Path.GetFullPath(Path.Combine(project.Root,entry.Value));
                string expected=rawScenes[i].GetProperty("sourceSha256").GetString() ?? "";
                if (Sha(levelPath)!=expected) throw new InvalidDataException("Scene hash changed: "+name);
                using var game=new GameSession(project,entry.Key,new Saves(),_=>{});
                game.Update(0);
                captures.Add(Capture(bridge,game.Context,project.Root,scene.Camera,Path.Combine(output,name+"-spawn.png")));
                captures.Add(Capture(bridge,game.Context,project.Root,scene.DetailCamera,Path.Combine(output,name+"-detail.png")));
            }
            File.WriteAllText(Path.Combine(output,"capture.json"),JsonSerializer.Serialize(new {
                method="Published native library, production main view and frame capture queue",nativeSha256=Sha(nativePath),
                referenceSha256=Sha(referencePath),captures},new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Captured six production main views");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
