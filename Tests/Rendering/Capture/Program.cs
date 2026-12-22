using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    private const int Width=960, Height=540;
    private const float SourceVerticalFov=73.73979f;
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y,
        int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Readback(nint renderer, uint target, nint destination, nuint capacity);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int AdapterName(nint renderer, nint destination, nuint capacity);
    private static unsafe string Adapter(AdapterName read, nint renderer)
    {
        char* buffer=stackalloc char[256];
        if (read(renderer,(nint)buffer,256)!=1) throw new InvalidOperationException("Cannot read GPU adapter.");
        return new string(buffer);
    }
    private static string Sha(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static uint Crc(ReadOnlySpan<byte> data, uint crc=0xffffffff)
    {
        foreach (byte b in data)
        {
            crc ^= b;
            for (int bit=0;bit<8;++bit) crc=(crc>>1)^((crc&1)!=0 ? 0xedb88320u : 0u);
        }
        return crc;
    }
    private static void Chunk(Stream file, string tag, byte[] data)
    {
        Span<byte> word=stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(word,(uint)data.Length); file.Write(word);
        byte[] type=Encoding.ASCII.GetBytes(tag); file.Write(type); file.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word,~Crc(data,Crc(type))); file.Write(word);
    }
    private static void Png(string path, byte[] rgba, int width, int height)
    {
        using var file=File.Create(path);
        file.Write(new byte[] { 137,80,78,71,13,10,26,10 });
        byte[] header=new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0),(uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4),(uint)height);
        header[8]=8; header[9]=6;
        Chunk(file,"IHDR",header); Chunk(file,"sRGB",new byte[] { 0 });
        using var compressed=new MemoryStream();
        using (var z=new ZLibStream(compressed,CompressionLevel.Optimal,true))
        {
            for (int y=0;y<height;++y)
            {
                z.WriteByte(0); z.Write(rgba,y*width*4,width*4);
            }
        }
        Chunk(file,"IDAT",compressed.ToArray()); Chunk(file,"IEND",Array.Empty<byte>());
    }

    private static unsafe void Capture(Renderer renderer, Readback read, nint native, uint target,
        LevelData level, CameraState camera, string root, string path, RenderOptions? options=null,
        int width=Width, int height=Height, bool requireDetail=true)
    {
        renderer.RenderView(level,camera,root,target,options:options);
        byte[] pixels=new byte[checked(width*height*4)];
        fixed (byte* p=pixels)
        {
            if (read(native,target,(nint)p,0)!=0) throw new InvalidOperationException("Invalid capture buffer accepted.");
            if (read(native,target,(nint)p,(nuint)pixels.Length)!=1) throw new InvalidOperationException("GPU capture failed.");
        }
        int first=0, different=0;
        for (int i=4;i<pixels.Length;i+=4)
            if (pixels[i]!=pixels[first] || pixels[i+1]!=pixels[first+1] || pixels[i+2]!=pixels[first+2]) ++different;
        if (requireDetail && different<100) throw new InvalidOperationException("Captured scene is uniform.");
        Png(path,pixels,width,height);
    }

    private static int CaptureSpriteFixture(string[] args)
    {
        if (args.Length is <6 or >7 || (args[5]!="direct" && args[5]!="srgb" && args[5]!="srgb8" && args[5]!="srgb-floor8"))
        {
            Console.Error.WriteLine("Usage: Capture --sprite-fixture <Shaders> <capture DLL> <manifest.json> <output directory> <direct|srgb|srgb8|srgb-floor8> [texture root]");
            return 2;
        }
        nint window=0;
        try
        {
            string manifestPath=Path.GetFullPath(args[3]), output=Path.GetFullPath(args[4]);
            string textureRoot=args.Length==7 ? Path.GetFullPath(args[6]) : Path.GetDirectoryName(manifestPath)!;
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Sprite output directory must be empty.");
            Directory.CreateDirectory(output);
            using var json=JsonDocument.Parse(File.ReadAllBytes(manifestPath));
            var root=json.RootElement;
            int width=root.GetProperty("width").GetInt32(), height=root.GetProperty("height").GetInt32();
            if (width<=0 || height<=0 || width>4096 || height>4096) throw new InvalidDataException("Invalid dimensions.");
            nint module=NativeLibrary.Load(Path.GetFullPath(args[2]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,searchPath)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo sprite fixture",0x00cf0000,0,0,width,height,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Cannot create hidden window.");
            using var renderer=new Renderer(window,width,height,Path.Combine(args[1],"Lit.hlsl")) { VSync=false };
            var field=typeof(Renderer).GetField("handle",BindingFlags.Instance|BindingFlags.NonPublic)
                ?? throw new MissingFieldException("Renderer handle");
            nint native=(nint)(field.GetValue(renderer) ?? throw new InvalidOperationException("Renderer handle missing."));
            uint target=renderer.CreateTarget(width,height);
            float FloorByte(float x) => MathF.Floor(x*255)/255;
            foreach (var item in root.GetProperty("cases").EnumerateArray())
            {
                string name=item.GetProperty("name").GetString() ?? throw new InvalidDataException("Missing case name.");
                if (Path.GetFileName(name)!=name || string.IsNullOrWhiteSpace(name))
                    throw new InvalidDataException("Invalid case name.");
                var sprites=new List<ScreenSprite>();
                foreach (var layer in item.GetProperty("layers").EnumerateArray())
                {
                    var color=layer.GetProperty("color");
                    float r=color.GetProperty("r").GetSingle(), g=color.GetProperty("g").GetSingle(),
                        b=color.GetProperty("b").GetSingle(), a=color.GetProperty("a").GetSingle();
                    var tint=new Vector4(r,g,b,a);
                    if (args[5]=="srgb-floor8") tint=new Vector4(FloorByte(r),FloorByte(g),FloorByte(b),FloorByte(a));
                    if (args[5]!="direct") tint=ScreenColor.FromSrgb(tint,args[5]=="srgb8");
                    string? texture=layer.GetProperty("texture").GetString();
                    if (!string.IsNullOrEmpty(texture)) texture=Path.GetFullPath(Path.Combine(textureRoot,texture));
                    else texture=null;
                    sprites.Add(new ScreenSprite(new Vector4(0,0,1,1),tint,texture));
                }
                Capture(renderer,read,native,target,new LevelData { ClearColor=new Vector4(0,0,0,1) },
                    new CameraState(),Path.GetDirectoryName(manifestPath)!,Path.Combine(output,name+".png"),
                    new RenderOptions { ScreenSprites=sprites },width,height,false);
            }
            renderer.DestroyTarget(target);
            Console.WriteLine("Sprite fixture captured.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }

    private static int CaptureTextFixture(string[] args)
    {
        if (args.Length is <8 or >9 || (args.Length==9 && args[8] is not ("0" or "1" or "2")) ||
            !float.TryParse(args[7],System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,out float offset) || !float.IsFinite(offset))
        {
            Console.Error.WriteLine("Usage: Capture --text-fixture <Shaders> <capture DLL> <reference.json> <output directory> <regular font> <bold font> <offset em> [layout 0=default, 1=typographic, 2=midline]");
            return 2;
        }
        nint window=0;
        try
        {
            string output=Path.GetFullPath(args[4]);
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Text output directory must be empty.");
            Directory.CreateDirectory(output);
            using var json=JsonDocument.Parse(File.ReadAllBytes(args[3]));
            var records=json.RootElement.GetProperty("records");
            nint module=NativeLibrary.Load(Path.GetFullPath(args[2]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,searchPath) => name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo text fixture",0x00cf0000,0,0,480,150,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Cannot create hidden window.");
            using var renderer=new Renderer(window,480,150,Path.Combine(args[1],"Lit.hlsl")) { VSync=false };
            var field=typeof(Renderer).GetField("handle",BindingFlags.Instance|BindingFlags.NonPublic)
                ?? throw new MissingFieldException("Renderer handle");
            nint native=(nint)(field.GetValue(renderer) ?? throw new InvalidOperationException("Renderer handle missing."));
            foreach (var record in records.EnumerateArray())
            {
                string name=record.GetProperty("name").GetString() ?? throw new InvalidDataException("Missing name.");
                if (Path.GetFileName(name)!=name) throw new InvalidDataException("Invalid name.");
                string[] parts=name.Split('-');
                if (parts.Length!=4 || parts[0] is not ("regular" or "bold"))
                    throw new InvalidDataException("Invalid text fixture name.");
                var (horizontal,vertical)=parts[1] switch {
                    "midleft" => (ScreenTextAlign.Near,ScreenTextAlign.Center),
                    "midright" => (ScreenTextAlign.Far,ScreenTextAlign.Center),
                    "topleft" => (ScreenTextAlign.Near,ScreenTextAlign.Near),
                    _ => throw new InvalidDataException("Invalid alignment.") };
                int width=record.GetProperty("width").GetInt32(), height=record.GetProperty("height").GetInt32();
                if (width<=0 || height<=0 || width>4096 || height>4096) throw new InvalidDataException("Invalid dimensions.");
                float size=record.GetProperty("fontSize").GetSingle();
                string sample=record.GetProperty("text").GetString() ?? throw new InvalidDataException("Missing text.");
                string font=Path.GetFullPath(parts[0]=="bold" ? args[6] : args[5]);
                var text=new ScreenText(sample,new Vector4(0,0,1,1),Vector4.One,size,font,
                    Horizontal:horizontal,Vertical:vertical,BaselineOffsetEm:offset,
                    Layout:args.Length==9 ? (args[8]=="2" && parts[1]=="topleft" ? ScreenTextLayout.Typographic :
                        (ScreenTextLayout)int.Parse(args[8])) : ScreenTextLayout.Default);
                uint target=renderer.CreateTarget(width,height);
                try
                {
                    Capture(renderer,read,native,target,new LevelData { ClearColor=new Vector4(0,0,0,1) },
                        new CameraState(),Environment.CurrentDirectory,Path.Combine(output,name+".png"),
                        new RenderOptions { ScreenTexts=new[] { text } },width,height,false);
                }
                finally { renderer.DestroyTarget(target); }
            }
            Console.WriteLine("Text fixture captured."); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }

    private static int MeasureTextFixture(string[] args)
    {
        if (args.Length!=4)
        {
            Console.Error.WriteLine("Usage: Capture --measure-text <Shaders> <capture DLL> <font>");
            return 2;
        }
        nint window=0;
        try
        {
            nint module=NativeLibrary.Load(Path.GetFullPath(args[2]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,searchPath)=>name=="LuoNative" ? module : 0);
            window=CreateWindowExW(0,"STATIC","Luo text measurement",0x00cf0000,0,0,32,32,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Cannot create hidden window.");
            using var renderer=new Renderer(window,32,32,Path.Combine(args[1],"Lit.hlsl")) { VSync=false };
            string font=Path.GetFullPath(args[3]);
            var rows=new List<object>();
            foreach (string text in new[] { "", "A", "AV", "A V", "设置 LUO 123", "A?B", "A\U0010FFFFB", "AV\nA", "AV\r\nA" })
            {
                var size=renderer.MeasureText(text,30,font);
                rows.Add(new { text, width=renderer.MeasureTextWidth(text,30,font), height=size.Y,
                    doubleWidth=renderer.MeasureTextWidth(text,60,font) });
            }
            Console.WriteLine(JsonSerializer.Serialize(rows));
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }

    private static int CaptureText(string[] args)
    {
        float baselineOffset=0;
        if (args.Length is <8 or >11 || !int.TryParse(args[4],out int width) ||
            !int.TryParse(args[5],out int height) ||
            !float.TryParse(args[6],System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,out float size) ||
            width<=0 || height<=0 || width>4096 || height>4096 ||
            (args.Length>=10 && !bool.TryParse(args[9],out _)) ||
            (args.Length==11 && (!float.TryParse(args[10],System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,out baselineOffset) || !float.IsFinite(baselineOffset))))
        {
            Console.Error.WriteLine("Usage: Capture --text <Shaders> <capture DLL> <output.png> <width> <height> <font size> <text> [font file] [bold] [baseline offset em]");
            return 2;
        }
        nint window=0;
        try
        {
            nint module=NativeLibrary.Load(Path.GetFullPath(args[2]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,searchPath) => name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo text capture",0x00cf0000,0,0,width,height,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Cannot create hidden window.");
            using var renderer=new Renderer(window,width,height,Path.Combine(args[1],"Lit.hlsl")) { VSync=false };
            var field=typeof(Renderer).GetField("handle",BindingFlags.Instance|BindingFlags.NonPublic)
                ?? throw new MissingFieldException("Renderer handle");
            nint native=(nint)(field.GetValue(renderer) ?? throw new InvalidOperationException("Renderer handle missing."));
            uint target=renderer.CreateTarget(width,height);
            string? font=args.Length>=9 && !string.IsNullOrEmpty(args[8]) ? Path.GetFullPath(args[8]) : null;
            bool bold=args.Length>=10 && bool.Parse(args[9]);
            var text=new ScreenText(args[7],new Vector4(0,0,1,1),Vector4.One,size,font,Bold:bold,
                Horizontal:ScreenTextAlign.Center,Vertical:ScreenTextAlign.Center,BaselineOffsetEm:baselineOffset);
            Capture(renderer,read,native,target,new LevelData { ClearColor=new Vector4(0,0,0,1) },
                new CameraState(),Environment.CurrentDirectory,args[3],new RenderOptions { ScreenTexts=new[] { text } },
                width,height,false);
            renderer.DestroyTarget(target);
            Console.WriteLine("Text captured."); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }

    private static int CaptureSprite(string[] args)
    {
        if (args.Length!=9 || !int.TryParse(args[5],out int designWidth) || !int.TryParse(args[6],out int designHeight) ||
            !int.TryParse(args[7],out int width) || !int.TryParse(args[8],out int height) ||
            designWidth<=0 || designHeight<=0 || width<=0 || height<=0 || width>4096 || height>4096)
        {
            Console.Error.WriteLine("Usage: Capture --sprite|--sprite-bleed <Shaders> <capture DLL> <image> <output.png> <design width> <design height> <width> <height>");
            return 2;
        }
        nint window=0;
        try
        {
            nint module=NativeLibrary.Load(Path.GetFullPath(args[2]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,searchPath) => name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo sprite capture",0x00cf0000,0,0,width,height,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Cannot create hidden window.");
            using var renderer=new Renderer(window,width,height,Path.Combine(args[1],"Lit.hlsl")) { VSync=false };
            var field=typeof(Renderer).GetField("handle",BindingFlags.Instance|BindingFlags.NonPublic)
                ?? throw new MissingFieldException("Renderer handle");
            nint native=(nint)(field.GetValue(renderer) ?? throw new InvalidOperationException("Renderer handle missing."));
            uint target=renderer.CreateTarget(width,height);
            string image=Path.GetFullPath(args[3]);
            var options=new RenderOptions { ScreenSprites=new[] {
                new ScreenSprite(new Vector4(0,0,1,1),Vector4.One,image,
                    DesignSize:new Vector2(designWidth,designHeight),FadeOutsideDesign:args[0]=="--sprite-bleed")
            } };
            Capture(renderer,read,native,target,new LevelData { ClearColor=new Vector4(0,0,0,1) },
                new CameraState(),Path.GetDirectoryName(image) ?? "",args[4],options,width,height,false);
            renderer.DestroyTarget(target);
            Console.WriteLine("Sprite captured.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length>0 && args[0]=="--sprite-fixture") return CaptureSpriteFixture(args);
        if (args.Length>0 && args[0]=="--text") return CaptureText(args);
        if (args.Length>0 && args[0]=="--measure-text") return MeasureTextFixture(args);
        if (args.Length>0 && args[0]=="--text-fixture") return CaptureTextFixture(args);
        if (args.Length>0 && (args[0]=="--sprite" || args[0]=="--sprite-bleed")) return CaptureSprite(args);
        var flags=args.Where(a=>a.StartsWith("--",StringComparison.Ordinal)).ToArray();
        args=args.Where(a=>!a.StartsWith("--",StringComparison.Ordinal)).ToArray();
        if (args.Length is <4 or >6 || flags.Distinct().Count()!=flags.Length ||
            flags.Any(f=>f is not ("--srgb-materials" or "--srgb-light" or "--fxaa" or "--dither")))
        {
            Console.Error.WriteLine("Usage: Capture <Shaders> <native DLL> <Levels> <output> [sky.hdr [ambient-probe.json]] [--srgb-materials] [--srgb-light] [--fxaa] [--dither]");
            return 2;
        }
        bool convertMaterials=flags.Contains("--srgb-materials");
        bool convertLight=flags.Contains("--srgb-light");
        bool fxaa=flags.Contains("--fxaa");
        bool dither=flags.Contains("--dither");
        nint window=0;
        try
        {
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,searchPath) => name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo fixed camera capture",0x00cf0000,0,0,Width,Height,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Cannot create hidden window.");
            Directory.CreateDirectory(args[3]);
            using var renderer=new Renderer(window,Width,Height,Path.Combine(args[0],"Lit.hlsl")) { VSync=false };
            var field=typeof(Renderer).GetField("handle",BindingFlags.Instance|BindingFlags.NonPublic)
                ?? throw new MissingFieldException("Renderer handle");
            nint native=(nint)(field.GetValue(renderer) ?? throw new InvalidOperationException("Renderer handle missing."));
            var adapter=Marshal.GetDelegateForFunctionPointer<AdapterName>(NativeLibrary.GetExport(module,"LuoCaptureAdapterName"));
            string adapterName=Adapter(adapter,native);
            var shaderHashes=Directory.GetFiles(args[0],"*.hlsl").OrderBy(Path.GetFileName)
                .ToDictionary(p=>Path.GetFileName(p),Sha);
            string geometryRoot=Path.GetFullPath(Path.Combine(args[0],"..","Managed","Luo.Rendering"));
            var managedGeometryHashes=new Dictionary<string,string>();
            foreach (string name in new[] { "MeshGeometry.cs", "UnityPrimitiveGeometry.cs" })
            {
                string path=Path.Combine(geometryRoot,name);
                if (File.Exists(path)) managedGeometryHashes.Add(name,Sha(path));
            }
            string nativeSource=Path.GetFullPath(Path.Combine(args[0],"..","Native","src","renderer.cpp"));
            string? nativeHash=File.Exists(nativeSource) ? Sha(nativeSource) : null;
            bool hasSky=args.Length>=5, hasProbe=args.Length>=6;
            string? skyHash=hasSky ? Sha(args[4]) : null;
            string? probeHash=hasProbe ? Sha(args[5]) : null;
            Vector3[]? probe=null;
            if (hasProbe)
            {
                using var json=JsonDocument.Parse(File.ReadAllText(args[5]));
                probe=json.RootElement.GetProperty("coefficients").EnumerateArray()
                    .Select(v=>new Vector3(v.GetProperty("x").GetSingle(),v.GetProperty("y").GetSingle(),v.GetProperty("z").GetSingle())).ToArray();
                if (probe.Length!=9) throw new InvalidDataException("An ambient probe requires nine coefficients.");
            }
            static float Linear(float value)
            {
                if (!float.IsFinite(value) || value<0 || value>1) throw new InvalidDataException("sRGB color must be in 0..1.");
                return value<=.04045f ? value/12.92f : MathF.Pow((value+.055f)/1.055f,2.4f);
            }
            if (fxaa || dither) renderer.SetPostProcess(new PostSettings(FastApproximateAntialiasing:fxaa,Dithering:dither));
            uint target=renderer.CreateTarget(Width,Height);
            var records=new List<object>();
            foreach (string name in new[] { "Test_A", "Test_B", "Test_C" })
            {
                string file=Path.Combine(args[2],name+".json");
                var level=LuoJson.Read<LevelData>(file);
                if (convertMaterials)
                    foreach (var obj in level.Objects)
                    {
                        Vector4 c=obj.Material.BaseColor;
                        obj.Material.BaseColor=new Vector4(Linear(c.X),Linear(c.Y),Linear(c.Z),c.W);
                    }
                if (convertLight)
                {
                    Vector3 c=level.LightColor;
                    level.LightColor=new Vector3(Linear(c.X),Linear(c.Y),Linear(c.Z));
                }
                var rotation=Quaternion.Normalize(level.SpawnRotation);
                var camera=new CameraState {
                    Position=level.SpawnPosition+Vector3.Transform(Vector3.UnitY*(64f/52.4934383202f),rotation),
                    Rotation=rotation, VerticalFov=SourceVerticalFov, Near=.01f, Far=1000
                };
                renderer.SetSkybox(hasSky ? Path.GetFullPath(args[4]) : null);
                renderer.SetImageBasedLighting(hasProbe ? Path.GetFullPath(args[4]) : null);
                var lit=new RenderOptions { AmbientProbe=probe };
                var noShadows=new RenderOptions {
                    NonShadowCasters=level.Objects.Select(o=>o.Id).ToHashSet(), AmbientProbe=probe
                };
                Capture(renderer,read,native,target,level,camera,args[2],Path.Combine(args[3],name+"-spawn.png"),lit);
                Capture(renderer,read,native,target,level,camera,args[2],Path.Combine(args[3],name+"-spawn-no-shadows.png"),noShadows);
                Vector3 detailPosition=level.SpawnPosition+new Vector3(2.5f,3f,3f);
                Vector3 direction=Vector3.Normalize(level.SpawnPosition+new Vector3(0,.8f,7)-detailPosition);
                var detailCamera=new CameraState {
                    Position=detailPosition,
                    Rotation=Quaternion.CreateFromYawPitchRoll(MathF.Atan2(direction.X,direction.Z),
                        -MathF.Asin(direction.Y),0),
                    VerticalFov=SourceVerticalFov, Near=.01f, Far=1000
                };
                Capture(renderer,read,native,target,level,detailCamera,args[2],Path.Combine(args[3],name+"-detail.png"),lit);
                Capture(renderer,read,native,target,level,detailCamera,args[2],Path.Combine(args[3],name+"-detail-no-shadows.png"),noShadows);
                records.Add(new { scene=name, sourceSha256=Sha(file),
                    camera, detailCamera, level.LightDirection, level.LightColor, level.LightIntensity, level.Ambient,
                    skyVariant=hasSky,
                    shadowOverride="All object IDs in NonShadowCasters" });
            }
            var manifest=new { width=Width, height=Height, adapterName, shaderHashes, managedGeometryHashes, nativeHash, skyHash, probeHash,
                fastApproximateAntialiasing=fxaa, dithering=dither, imageBasedLighting=hasProbe,
                lightColorConversion=convertLight ? "sRGB to linear, directional RGB only" : "none",
                materialColorConversion=convertMaterials ? "sRGB to linear, base RGB only" : "none",
                cameraBasis="spawn plus 64 HU along local up",
                note="Independent renderer captures. Optional rendering overrides are recorded above.", scenes=records };
            File.WriteAllText(Path.Combine(args[3],"capture.json"),JsonSerializer.Serialize(manifest,LuoJson.Options));
            renderer.DestroyTarget(target);
            Console.WriteLine("Captured Test_A, Test_B and Test_C.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
