using System.Buffers.Binary;
using System.Collections;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;

internal static class Program
{
    private const int Width=960, Height=540;
    private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    private sealed class Reference
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public List<ReferenceScene> Scenes { get; set; } = [];
    }
    private sealed class ReferenceScene
    {
        public string Scene { get; set; } = "";
        public string SourceSha256 { get; set; } = "";
        public CameraState Camera { get; set; } = new();
        public CameraState DetailCamera { get; set; } = new();
    }
    private sealed class MemorySaves : ISaveStore
    {
        private readonly Dictionary<string,string> values = new(StringComparer.Ordinal);
        public T? Read<T>(string key) => values.TryGetValue(key,out var value)
            ? JsonSerializer.Deserialize<T>(value,LuoJson.Options) : default;
        public void Write<T>(string key,T value) => values[key]=JsonSerializer.Serialize(value,LuoJson.Options);
    }
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,
        int x,int y,int w,int h,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll", ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hwnd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Readback(nint renderer,uint target,nint data,nuint capacity);
    private static string Sha(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    private static string SourceTreeSha(string directory)
    {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string path in Directory.EnumerateFiles(directory,"*.cs",SearchOption.AllDirectories)
            .Where(p=>!Path.GetRelativePath(directory,p).Split(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)
                .Any(part=>part is "bin" or "obj"))
            .OrderBy(p=>Path.GetRelativePath(directory,p),StringComparer.Ordinal))
        {
            string relative=Path.GetRelativePath(directory,path).Replace('\\','/');
            hash.AppendData(Encoding.UTF8.GetBytes(relative+"\0"));
            hash.AppendData(SHA256.HashData(File.ReadAllBytes(path)));
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
    private static T Field<T>(object obj,string name) =>
        (T)(obj.GetType().GetField(name,Private)?.GetValue(obj)
            ?? throw new MissingFieldException(obj.GetType().FullName,name));
    private static void SetCamera(CameraState target,CameraState source)
    {
        target.Position=source.Position; target.Rotation=source.Rotation;
        target.VerticalFov=source.VerticalFov; target.Near=source.Near; target.Far=source.Far;
        var orthographic=typeof(CameraState).GetProperty("OrthographicSize");
        if (orthographic?.SetMethod?.IsPublic==true) orthographic.SetValue(target,orthographic.GetValue(source));
    }
    // Copy every published main-view feature. Fail if a new feature cannot be copied.
    private static void CopyFeatures(SceneRenderFeatures source,SceneRenderFeatures target)
    {
        foreach (var p in typeof(SceneRenderFeatures).GetProperties(BindingFlags.Instance|BindingFlags.Public))
        {
            object? value=p.GetValue(source);
            if (p.SetMethod?.IsPublic==true) { p.SetValue(target,value); continue; }
            object? destination=p.GetValue(target);
            if (value is ISet<uint> set && destination is ISet<uint> dstSet) { dstSet.UnionWith(set); continue; }
            if (value is IDictionary map && destination is IDictionary dstMap)
            {
                foreach (DictionaryEntry item in map) dstMap.Add(item.Key,item.Value);
                continue;
            }
            if (value is IList list && destination is IList dstList)
            {
                foreach (object? item in list) dstList.Add(item);
                continue;
            }
            throw new InvalidOperationException("Cannot mirror render feature "+p.Name);
        }
    }
    private static object? Property(object? obj,string name) => obj?.GetType().GetProperty(name)?.GetValue(obj);
    private static void DrawView(RendererBridge bridge,GameContext context,string root,CameraState pose,
        Readback read,string path)
    {
        SetCamera(context.Camera,pose);
        var plan=context.Rendering;
        const string name="__host_capture_mirror";
        if (plan.Targets.Any(t=>t.Name==name) || plan.Views.Any(v=>v.Target==name))
            throw new InvalidOperationException("Capture target name is already in use.");
        var view=new SceneRenderView { Target=name, Camera=context.Camera,
            ClipPlane=plan.MainClipPlane, PostProcess=plan.PostProcess };
        CopyFeatures(plan.Main,view.Features);
        plan.Targets.Add(new SceneRenderTarget(name,Width,Height)); plan.Views.Add(view);
        try
        {
            bridge.Render(context,root);
            var renderer=Field<Renderer>(bridge,"renderer");
            var native=Field<nint>(renderer,"handle");
            var targets=Field<Dictionary<string,(int Width,int Height,uint Id)>>(bridge,"targets");
            byte[] pixels=new byte[Width*Height*4];
            unsafe
            {
                fixed (byte* p=pixels)
                    if (read(native,targets[name].Id,(nint)p,(nuint)pixels.Length)!=1)
                        throw new InvalidOperationException("Host target readback failed.");
            }
            WritePng(path,pixels,Width,Height);
        }
        finally { plan.Views.Remove(view); plan.Targets.RemoveAt(plan.Targets.Count-1); }
    }
    private static uint Crc(ReadOnlySpan<byte> bytes,uint crc=0xffffffff)
    {
        foreach (byte b in bytes)
        {
            crc^=b;
            for (int bit=0;bit<8;++bit) crc=(crc>>1)^((crc&1)!=0 ? 0xedb88320u : 0u);
        }
        return crc;
    }
    private static void Chunk(Stream file,string name,byte[] data)
    {
        Span<byte> word=stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(word,(uint)data.Length); file.Write(word);
        byte[] tag=Encoding.ASCII.GetBytes(name); file.Write(tag); file.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word,~Crc(data,Crc(tag))); file.Write(word);
    }
    private static void WritePng(string path,byte[] rgba,int width,int height)
    {
        using var file=File.Create(path);
        file.Write(new byte[] {137,80,78,71,13,10,26,10});
        byte[] hdr=new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(hdr.AsSpan(0,4),width);
        BinaryPrimitives.WriteInt32BigEndian(hdr.AsSpan(4,4),height);
        hdr[8]=8; hdr[9]=6; Chunk(file,"IHDR",hdr);
        using var compressed=new MemoryStream();
        using (var z=new ZLibStream(compressed,CompressionLevel.Fastest,true))
            for (int y=0;y<height;++y) { z.WriteByte(0); z.Write(rgba,y*width*4,width*4); }
        Chunk(file,"IDAT",compressed.ToArray()); Chunk(file,"IEND",[]);
    }
    private static int Main(string[] args)
    {
        bool strict=args.Length==6 && args[5]=="--strict";
        if (args.Length!=5 && !strict)
        {
            Console.Error.WriteLine("Usage: HostCapture <project> <reference.json> <capture native DLL> <shaders> <new output directory> [--strict]");
            return 2;
        }
        nint window=0;
        try
        {
            string projectPath=Path.GetFullPath(args[0]), referencePath=Path.GetFullPath(args[1]);
            string nativePath=Path.GetFullPath(args[2]), shaders=Path.GetFullPath(args[3]), output=Path.GetFullPath(args[4]);
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Output directory must be new or empty.");
            var reference=LuoJson.Read<Reference>(referencePath);
            if (reference.Width!=Width || reference.Height!=Height ||
                !reference.Scenes.Select(s=>s.Scene).SequenceEqual(new[] {"Test_A","Test_B","Test_C"}))
                throw new InvalidDataException("Expected the three 960x540 Unity references.");
            var project=ProjectFile.Open(projectPath);
            string root=Path.GetFullPath(Path.Combine(shaders,"..",".."));
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shaders,"Lit.hlsl"));
            nint module=NativeLibrary.Load(nativePath);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,searchPath)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo host capture",0x00cf0000,0,0,Width,Height,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Cannot create hidden capture window.");
            Directory.CreateDirectory(output);
            using var bridge=new RendererBridge(window,Width,Height);
            var scenes=new List<object>(); var diagnostics=new List<object>();
            bool allConfigured=true;
            foreach (var scene in reference.Scenes)
            {
                var entry=project.Data.Levels.Single(kv=>Path.GetFileNameWithoutExtension(kv.Value)==scene.Scene);
                string levelPath=Path.GetFullPath(Path.Combine(project.Root,entry.Value));
                string hash=Sha(levelPath);
                if (hash!=scene.SourceSha256) throw new InvalidDataException(scene.Scene+": reference level hash changed.");
                using var game=new GameSession(project,entry.Key,new MemorySaves(),_=>{});
                game.Update(0);
                var ctx=game.Context; var plan=ctx.Rendering;
                object? probe=Property(plan.Main,"AmbientProbe");
                object? post=plan.PostProcess;
                int probeCount=probe is ICollection c ? c.Count : 0;
                object? fxaa=Property(post,"FastApproximateAntialiasing"),dither=Property(post,"Dithering");
                bool configured=probeCount==9 && fxaa is true && dither is true &&
                    plan.Skybox is not null && plan.ImageBasedLighting is { PreserveSceneAmbient:false };
                allConfigured &= configured;
                diagnostics.Add(new {scene=scene.Scene,plan.Samples,plan.Skybox,plan.ImageBasedLighting,
                    plan.PostProcess,ambientProbeCount=probeCount,fxaa,dithering=dither,configured,
                    mainHidden=plan.Main.HiddenObjects.Count,mainUnlit=plan.Main.UnlitObjects.Count,
                    mainNonShadowCasters=plan.Main.NonShadowCasters.Count });
                DrawView(bridge,ctx,project.Root,scene.Camera,read,Path.Combine(output,scene.Scene+"-spawn.png"));
                DrawView(bridge,ctx,project.Root,scene.DetailCamera,read,Path.Combine(output,scene.Scene+"-detail.png"));
                if (Sha(levelPath)!=hash) throw new InvalidDataException(scene.Scene+": level changed during capture.");
                scenes.Add(new {scene=scene.Scene,sourceSha256=hash,camera=scene.Camera,detailCamera=scene.DetailCamera});
            }
            File.WriteAllText(Path.Combine(output,"capture.json"),JsonSerializer.Serialize(
                new {width=Width,height=Height,renderer="LuoEngine host",scenes},LuoJson.Options));
            string bridgeSource=Path.Combine(root,"Apps","Player","RendererBridge.cs");
            string contractSource=Path.Combine(root,"Engine","Managed","Luo.Engine","RenderContracts.cs");
            File.WriteAllText(Path.Combine(output,"host-diagnostics.json"),JsonSerializer.Serialize(new {
                method="GameSession and linked production RendererBridge; mirrored main view at fixed reference poses, hidden window.",
                referenceSha256=Sha(referencePath),bridgeSourceSha256=Sha(bridgeSource),contractSourceSha256=Sha(contractSource),
                gameAssemblySha256=Sha(project.LoadModule().Assembly.Location),gameSourceTreeSha256=SourceTreeSha(project.Root),
                physicsNativeSha256=Sha(Path.Combine(AppContext.BaseDirectory,"LuoNative.dll")),
                captureNativeSha256=Sha(nativePath),requirementsSatisfied=allConfigured,
                rendererSourceSha256=Sha(Path.Combine(root,"Engine","Native","src","renderer.cpp")),
                shaders=Directory.GetFiles(shaders,"*.hlsl").OrderBy(Path.GetFileName).ToDictionary(p=>Path.GetFileName(p),Sha),
                images=Directory.GetFiles(output,"*.png").OrderBy(Path.GetFileName).ToDictionary(p=>Path.GetFileName(p),Sha),
                scenes=diagnostics},LuoJson.Options));
            Console.WriteLine("Captured three host scenes at two fixed poses. Configuration checks: "+allConfigured);
            return strict && !allConfigured ? 3 : 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
