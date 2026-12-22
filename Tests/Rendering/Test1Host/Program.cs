using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    const int W=960,H=540;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int Readback(nint renderer,uint target,nint data,nuint capacity);
    static float F(JsonElement e,string key)=>e.GetProperty(key).GetSingle();
    static Vector2 V2(JsonElement e)=>new(F(e,"x"),F(e,"y"));
    static Vector3 V3(JsonElement e)=>new(F(e,"x"),F(e,"y"),F(e,"z"));
    static Vector4 Color(JsonElement e)=>new(F(e,"r"),F(e,"g"),F(e,"b"),F(e,"a"));
    static Quaternion Q(JsonElement e)=>Quaternion.Normalize(new(F(e,"x"),F(e,"y"),F(e,"z"),F(e,"w")));
    static uint Crc(ReadOnlySpan<byte> bytes,uint crc=0xffffffff)
    {
        foreach(byte b in bytes) { crc^=b; for(int i=0;i<8;i++) crc=(crc>>1)^((crc&1)!=0?0xedb88320u:0u); }
        return crc;
    }
    static void Chunk(Stream f,string name,byte[] bytes)
    {
        Span<byte> value=stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(value,bytes.Length); f.Write(value);
        byte[] tag=Encoding.ASCII.GetBytes(name); f.Write(tag); f.Write(bytes);
        BinaryPrimitives.WriteUInt32BigEndian(value,~Crc(bytes,Crc(tag))); f.Write(value);
    }
    static void Png(string path,byte[] pixels)
    {
        using var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
        f.Write(new byte[]{137,80,78,71,13,10,26,10});
        byte[] header=new byte[13]; BinaryPrimitives.WriteInt32BigEndian(header,W);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),H); header[8]=8; header[9]=6; Chunk(f,"IHDR",header);
        using var buffer=new MemoryStream();
        using(var z=new ZLibStream(buffer,CompressionLevel.Fastest,true))
            for(int y=0;y<H;y++) { z.WriteByte(0); z.Write(pixels,y*W*4,W*4); }
        Chunk(f,"IDAT",buffer.ToArray()); Chunk(f,"IEND",Array.Empty<byte>());
    }
    static int Main(string[] args)
    {
        if(args.Length!=4) { Console.Error.WriteLine("Usage: Test1Host <scene.json> <shaders> <capture-dll> <new-output>"); return 2; }
        nint window=0;
        try
        {
            string scenePath=Path.GetFullPath(args[0]),root=Path.GetDirectoryName(scenePath)!;
            string output=Path.GetFullPath(args[3]);
            if(Directory.Exists(output) || File.Exists(output)) throw new IOException("Output must be new.");
            using var doc=JsonDocument.Parse(File.ReadAllText(scenePath));
            var scene=doc.RootElement; var cam=scene.GetProperty("camera"); var light=scene.GetProperty("light");
            var camera=new CameraState { Position=V3(cam.GetProperty("position")),Rotation=Q(cam.GetProperty("rotation")),
                Near=F(cam,"near"),Far=F(cam,"far") };
            float size=F(cam,"orthographicSize");
            var lc=light.GetProperty("colorLinear");
            var level=new LevelData { ClearColor=Color(cam.GetProperty("clearColor")),Ambient=Vector3.Zero,
                LightDirection=V3(light.GetProperty("direction")),LightColor=new(F(lc,"r"),F(lc,"g"),F(lc,"b")),
                LightIntensity=F(light,"intensity") };
            var kinds=new List<(uint Id,SurfaceEffectKind Kind,Vector4 Uv)>();
            foreach(var plane in scene.GetProperty("planes").EnumerateArray())
            {
                uint id=plane.GetProperty("sourceId").GetUInt32(); var material=plane.GetProperty("material");
                var textures=material.GetProperty("textures");
                var effect=plane.GetProperty("surfaceEffect");
                string? kind=effect.ValueKind==JsonValueKind.Null ? null : effect.GetString();
                string textureKey=kind is null ? "_BaseMap" : "_MainTex";
                var texture=textures.GetProperty(textureKey);
                var uv=V2(texture.GetProperty("scale")); var offset=V2(texture.GetProperty("offset"));
                string asset=texture.GetProperty("asset").GetProperty("path").GetString()!;
                var emission=material.GetProperty("emissionLinear");
                level.Objects.Add(new SceneObject { Id=id,Name=plane.GetProperty("name").GetString()!,
                    Mesh=plane.GetProperty("mesh").GetString()!,Position=V3(plane.GetProperty("position")),
                    Rotation=Q(plane.GetProperty("rotation")),Scale=V3(plane.GetProperty("scale")),
                    Properties=material.TryGetProperty("transparentBlend",out var blend)
                        ? new() { ["transparentBlend"]=blend.GetString()! } : new(),
                    Material=new LitMaterial { BaseColor=Color(material.GetProperty("baseColorLinear")),
                        Emission=new(F(emission,"r"),F(emission,"g"),F(emission,"b")),
                        Metallic=F(material,"metallic"),Smoothness=F(material,"smoothness"),BaseTexture=asset,
                        Transparent=material.GetProperty("transparent").GetBoolean(),
                        AlphaClip=material.GetProperty("alphaClip").GetBoolean(),
                        AlphaCutoff=F(material,"alphaCutoff"),DoubleSided=material.GetProperty("doubleSided").GetBoolean() } });
                if(kind is not null) kinds.Add((id,Enum.Parse<SurfaceEffectKind>(kind),new(uv.X,uv.Y,offset.X,offset.Y)));
                else if(uv!=Vector2.One || offset!=Vector2.Zero) throw new InvalidDataException("Lit UV transform needs support.");
            }
            if(level.Objects.Count!=3 || kinds.Count!=2) throw new InvalidDataException("Unexpected Test1 scene.");
            nint module=NativeLibrary.Load(Path.GetFullPath(args[2]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Test1 render diagnostic",0x00cf0000,0,0,W,H,0,0,0,0);
            if(window==0) throw new InvalidOperationException("Hidden window creation failed.");
            Directory.CreateDirectory(output);
            using var renderer=new Renderer(window,W,H,Path.Combine(args[1],"Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            uint target=renderer.CreateTarget(W,H);
            var videoAsset=scene.GetProperty("video").GetProperty("asset").GetProperty("path").GetString()!;
            using var video=renderer.OpenVideo("test1-video",Path.Combine(root,videoAsset));
            foreach(var (name,time,withVideo) in new[]{("time-0",0f,false),("time-1",1.25f,false),
                ("time-2",3.33f,false),("video",1.25f,true)})
            {
                if(withVideo) video.Update(.5);
                var options=new RenderOptions { OrthographicSize=size,
                    SurfaceEffects=kinds.ToDictionary(k=>k.Id,k=>new SurfaceEffect(k.Kind,time,k.Uv)),
                    CameraBackground=withVideo ? new("test1-video",Uv:new(1,0,-1,1),Fit:CameraBackgroundFit.FitHorizontally) : null };
                renderer.RenderView(level,camera,root,target,options:options);
                byte[] pixels=new byte[W*H*4];
                unsafe { fixed(byte* p=pixels) if(read(handle,target,(nint)p,(nuint)pixels.Length)!=1)
                    throw new InvalidOperationException("GPU readback failed."); }
                Png(Path.Combine(output,name+".png"),pixels);
                Console.WriteLine(name+" saved");
            }
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
