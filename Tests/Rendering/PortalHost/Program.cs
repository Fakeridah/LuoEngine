using System.IO.Compression;
using System.Numerics;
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
    private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    private sealed class MemorySaves : ISaveStore
    {
        private readonly Dictionary<string,string> values=[];
        public T? Read<T>(string key) => values.TryGetValue(key,out var v) ? JsonSerializer.Deserialize<T>(v,LuoJson.Options) : default;
        public void Write<T>(string key,T value) => values[key]=JsonSerializer.Serialize(value,LuoJson.Options);
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,
        int x,int y,int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Readback(nint renderer,uint target,nint data,nuint capacity);
    private static T Field<T>(object obj,string name) =>
        (T)(obj.GetType().GetField(name,Private)?.GetValue(obj) ?? throw new MissingFieldException(obj.GetType().FullName,name));
    private static object? Property(object obj,string name) => obj.GetType().GetProperty(name)?.GetValue(obj);
    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static byte[] Read(Readback read,nint handle,uint target,int w,int h)
    {
        int size=checked(w*h*4);
        nint data=Marshal.AllocHGlobal(size);
        try
        {
            if (read(handle,target,data,(nuint)size)!=1) throw new InvalidOperationException("GPU readback failed.");
            byte[] pixels=new byte[size]; Marshal.Copy(data,pixels,0,size); return pixels;
        }
        finally { Marshal.FreeHGlobal(data); }
    }
    private static readonly double[] Linear=Enumerable.Range(0,256).Select(i=> {
        double x=i/255.0; return x<=.04045 ? x/12.92 : Math.Pow((x+.055)/1.055,2.4); }).ToArray();
    private static byte Encoded(double x)
    {
        x=x<=.0031308 ? 12.92*x : 1.055*Math.Pow(Math.Max(0,x),1/2.4)-.055;
        return (byte)Math.Clamp((int)Math.Round(x*255),0,255);
    }
    // Resample in linear light, matching the sRGB SRV and linear clamp sampler.
    private static byte[] Resize(byte[] src,int sw,int sh,int w,int h)
    {
        if (sw==w && sh==h) return src;
        byte[] dst=new byte[checked(w*h*4)];
        for (int y=0;y<h;y++)
        for (int x=0;x<w;x++)
        {
            double sx=(x+.5)*sw/w-.5, sy=(y+.5)*sh/h-.5;
            int ix=(int)Math.Floor(sx), iy=(int)Math.Floor(sy);
            double fx=sx-ix, fy=sy-iy;
            int x0=Math.Clamp(ix,0,sw-1), x1=Math.Clamp(ix+1,0,sw-1);
            int y0=Math.Clamp(iy,0,sh-1), y1=Math.Clamp(iy+1,0,sh-1);
            for (int c=0;c<3;c++)
            {
                double a=Linear[src[(y0*sw+x0)*4+c]]*(1-fx)+Linear[src[(y0*sw+x1)*4+c]]*fx;
                double b=Linear[src[(y1*sw+x0)*4+c]]*(1-fx)+Linear[src[(y1*sw+x1)*4+c]]*fx;
                dst[(y*w+x)*4+c]=Encoded(a*(1-fy)+b*fy);
            }
            dst[(y*w+x)*4+3]=255;
        }
        return dst;
    }
    private static int MaxDifference(byte[] a,byte[] b)
    {
        int max=0;
        for (int i=0;i<a.Length;i++) max=Math.Max(max,Math.Abs(a[i]-b[i]));
        return max;
    }
    private static double Mae(byte[] a,byte[] b)
    {
        long sum=0;
        for (int i=0;i<a.Length;i+=4)
            for (int c=0;c<3;c++) sum+=Math.Abs(a[i+c]-b[i+c]);
        return sum/(a.Length/4.0*3*255);
    }
    private static LevelData Filter(LevelData level,SceneRenderFeatures features,bool suppressAmbient)
    {
        if (features.HiddenObjects.Count==0 && !suppressAmbient) return level;
        return new LevelData { Id=level.Id,Name=level.Name,SpawnPosition=level.SpawnPosition,
            SpawnRotation=level.SpawnRotation,Ambient=suppressAmbient ? Vector3.Zero : level.Ambient,
            LightDirection=level.LightDirection,LightColor=level.LightColor,LightIntensity=level.LightIntensity,
            ClearColor=level.ClearColor,Objects=level.Objects.Where(o=>!features.HiddenObjects.Contains(o.Id)).ToList() };
    }
    private static RenderOptions Options(SceneRenderFeatures f,bool match) => new()
    {
        MatchMainViewportAspect=match, UnlitObjects=f.UnlitObjects, NonShadowCasters=f.NonShadowCasters,
        AmbientProbe=Property(f,"AmbientProbe") as Vector3[],
        Decals=f.Decals.Select(d=>new ProjectedDecal(d.WorldToLocal,d.Color,d.Texture)).ToArray(),
        Overlays=f.Overlays.Select(o=>new OverlayObject(o.Object,o.Camera,o.Unlit)).ToArray()
    };

    private static uint Crc(ReadOnlySpan<byte> bytes,uint crc=0xffffffff)
    {
        foreach (byte b in bytes)
        {
            crc^=b;
            for (int i=0;i<8;i++) crc=(crc>>1)^((crc&1)!=0 ? 0xedb88320u : 0);
        }
        return crc;
    }
    private static void Chunk(Stream file,string name,byte[] data)
    {
        byte[] type=Encoding.ASCII.GetBytes(name), length=new byte[4], crc=new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length,data.Length);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc,Crc(data,Crc(type))^0xffffffff);
        file.Write(length); file.Write(type); file.Write(data); file.Write(crc);
    }
    private static void Png(string path,byte[] rgba,int w,int h)
    {
        using var file=File.Create(path);
        file.Write(new byte[] {137,80,78,71,13,10,26,10});
        byte[] header=new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header,w);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),h);
        header[8]=8; header[9]=6; Chunk(file,"IHDR",header);
        using var compressed=new MemoryStream();
        using (var zip=new ZLibStream(compressed,CompressionLevel.Fastest,true))
            for (int y=0;y<h;y++) { zip.WriteByte(0); zip.Write(rgba,y*w*4,w*4); }
        Chunk(file,"IDAT",compressed.ToArray()); Chunk(file,"IEND",[]);
    }

    private static int Main(string[] args)
    {
        bool strict=args.Length==5 && args[4]=="--strict";
        if (args.Length!=4 && !strict)
        { Console.Error.WriteLine("Usage: PortalHost <PortalLab.luoproject> <capture native DLL> <shaders> <new output directory> [--strict]"); return 2; }
        nint window=0;
        try
        {
            string projectPath=Path.GetFullPath(args[0]), nativePath=Path.GetFullPath(args[1]);
            string shaders=Path.GetFullPath(args[2]), output=Path.GetFullPath(args[3]);
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Output directory must be new or empty.");
            var project=ProjectFile.Open(projectPath);
            string root=Path.GetFullPath(Path.Combine(shaders,"..",".."));
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shaders,"Lit.hlsl"));
            nint module=NativeLibrary.Load(nativePath);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,assembly,path)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo portal host capture",0x00cf0000,0,0,800,600,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Hidden window creation failed.");
            Directory.CreateDirectory(output);
            var results=new List<object>(); bool allMatched=true;
            foreach (var (w,h) in new[] {(960,540),(800,600),(900,900)})
            {
                using var game=new GameSession(project,"luo.portal-lab",new MemorySaves(),_=>{});
                game.Update(0);
                var ctx=game.Context;
                ctx.Camera.Position=new(0,1,-3); ctx.Camera.Rotation=Quaternion.Identity;
                ctx.Camera.VerticalFov=74; ctx.Camera.Near=.1f; ctx.Camera.Far=100;
                var gameModule=Field<IGameModule>(game,"module");
                object portalViews=Field<object>(gameModule,"portalViews");
                portalViews.GetType().GetMethod("Update")!.Invoke(portalViews,[ctx.Camera]);
                using var bridge=new RendererBridge(window,w,h);
                bridge.Render(ctx,project.Root);
                var renderer=Field<Renderer>(bridge,"renderer");
                nint handle=Field<nint>(renderer,"handle");
                var targets=Field<Dictionary<string,(int Width,int Height,uint Id)>>(bridge,"targets");
                foreach (string target in new[] {"luo.portal.11","luo.portal.12"})
                {
                    var view=ctx.Rendering.Views.Single(v=>v.Target==target);
                    if (view.PostProcess is not null)
                        throw new InvalidOperationException("Portal diagnostic expects an unprocessed 3D view.");
                    var spec=targets[target];
                    var actual=Read(read,handle,spec.Id,spec.Width,spec.Height);
                    bool match=Property(view,"MatchMainViewportAspect") is true;
                    var level=Filter(view.Level ?? ctx.Level,view.Features,ctx.Rendering.ImageBasedLighting is { PreserveSceneAmbient:false });
                    renderer.SetPostProcess(null);
                    uint reference=renderer.CreateTarget(w,h);
                    uint candidate=renderer.CreateTarget(spec.Width,spec.Height);
                    renderer.RenderView(level,view.Camera,project.Root,reference,view.ClipPlane,Options(view.Features,false));
                    byte[] expected=Read(read,handle,reference,w,h);
                    renderer.RenderView(level,view.Camera,project.Root,candidate,view.ClipPlane,Options(view.Features,true));
                    byte[] corrected=Read(read,handle,candidate,spec.Width,spec.Height);
                    double actualDifference=Mae(actual,corrected);
                    int maxDifference=MaxDifference(actual,corrected);
                    var sampled=Resize(actual,spec.Width,spec.Height,w,h);
                    var correctedSampled=Resize(corrected,spec.Width,spec.Height,w,h);
                    double actualMae=Mae(sampled,expected), correctedMae=Mae(correctedSampled,expected);
                    bool matched=match && maxDifference<=1;
                    allMatched &= matched;
                    Console.WriteLine($"{w}x{h} {target}: flag={match}, actual/reference={actualMae:F6}, corrected/reference={correctedMae:F6}, actual/corrected={actualDifference:F6}");
                    results.Add(new {width=w,height=h,target,match,matched,actualMae,correctedMae,actualDifference,maxDifference});
                    if (target=="luo.portal.11" && w!=960)
                    {
                        Png(Path.Combine(output,$"{w}x{h}-actual.png"),sampled,w,h);
                        Png(Path.Combine(output,$"{w}x{h}-corrected.png"),correctedSampled,w,h);
                        Png(Path.Combine(output,$"{w}x{h}-reference.png"),expected,w,h);
                    }
                    renderer.DestroyTarget(candidate); renderer.DestroyTarget(reference);
                }
            }
            string[] sourceFiles=[
                "Apps/Player/RendererBridge.cs", "Engine/Managed/Luo.Engine/RenderContracts.cs",
                "Engine/Managed/Luo.Rendering/Renderer.cs", "Engine/Managed/Luo.Runtime/GameSession.cs",
                "Engine/Native/src/renderer.cpp", "Games/LUO/Gameplay/PortalViews.cs",
                "Games/LUO/Gameplay/PortalNetwork.cs", "Games/LUO/Gameplay/SceneLighting.cs",
                "Games/LUO/LuoGameModule.cs", "Games/LUO/Levels/PortalLab.json",
                "Tests/Rendering/PortalHost/Program.cs", "Tests/Rendering/PortalHost/Luo.Rendering.PortalHost.csproj",
                "Tests/Rendering/CaptureNative.cpp", "Engine/Native/include/luo_api.h",
                "Engine/Native/src/renderer_ambient_probe.h", "Engine/Native/src/renderer_bloom.h",
                "Engine/Native/src/renderer_fxaa.h", "Engine/Native/src/renderer_dithering.h",
                "Engine/Native/src/renderer_blue_noise.h", "Engine/Native/src/renderer_sprites.h",
                "Engine/Native/src/renderer_samples.h", "Engine/Native/src/renderer_extensions.h" ];
            var sources=sourceFiles.Concat(Directory.GetFiles(shaders,"*.hlsl")
                .Select(p=>Path.GetRelativePath(root,p).Replace('\\','/')))
                .Order(StringComparer.Ordinal).ToDictionary(p=>p,p=>Sha(Path.Combine(root,p)));
            var images=Directory.GetFiles(output,"*.png").OrderBy(Path.GetFileName)
                .ToDictionary(p=>Path.GetFileName(p),Sha);
            File.WriteAllText(Path.Combine(output,"diagnostics.json"),JsonSerializer.Serialize(new {
                method="GameSession and production RendererBridge, portal views at a fixed camera. Reference renders the same virtual view directly at the main aspect.",
                bridgeSha256=Sha(Path.Combine(root,"Apps","Player","RendererBridge.cs")),
                contractSha256=Sha(Path.Combine(root,"Engine","Managed","Luo.Engine","RenderContracts.cs")),
                rendererSha256=Sha(Path.Combine(root,"Engine","Managed","Luo.Rendering","Renderer.cs")),
                levelSha256=Sha(Path.Combine(project.Root,project.Data.Levels["luo.portal-lab"])),
                gameAssemblySha256=Sha(project.LoadModule().Assembly.Location),captureNativeSha256=Sha(nativePath),
                sources,images,results,allMatched },LuoJson.Options));
            return strict && !allMatched ? 3 : 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
