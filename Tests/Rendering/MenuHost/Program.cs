using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LUO.Game.Gameplay;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    private static readonly Vector2 Design=new(MenuArtwork.DesignWidth,MenuArtwork.DesignHeight);
    private sealed record Case(string Name,int Width,int Height,int Focus,bool English,string[] Labels,
        Vector4[] LabelRects,float[] FontSizes,Vector4 TrailRect);
    private sealed record Manifest(string PrefabPath,string PrefabSha256,Case[] Cases,Vector4[] TrailPixels);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,
        int w,int h,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Readback(nint renderer,uint target,nint data,nuint capacity);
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
    // PNG helpers
    private static uint Crc(ReadOnlySpan<byte> bytes,uint crc=0xffffffff)
    {
        foreach (byte b in bytes)
        {
            crc^=b;
            for (int i=0;i<8;i++) crc=(crc>>1)^((crc&1)!=0 ? 0xedb88320u : 0u);
        }
        return crc;
    }
    private static void Chunk(Stream file,string name,byte[] data)
    {
        byte[] type=Encoding.ASCII.GetBytes(name), length=new byte[4], crc=new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length,data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(crc,Crc(data,Crc(type))^0xffffffff);
        file.Write(length); file.Write(type); file.Write(data); file.Write(crc);
    }
    private static void Png(string path,byte[] rgba,int w,int h)
    {
        using var file=File.Create(path);
        file.Write(new byte[] {137,80,78,71,13,10,26,10});
        byte[] header=new byte[13]; BinaryPrimitives.WriteInt32BigEndian(header,w);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),h); header[8]=8; header[9]=6;
        Chunk(file,"IHDR",header); Chunk(file,"sRGB",new byte[]{0});
        using var compressed=new MemoryStream();
        using (var zip=new ZLibStream(compressed,CompressionLevel.Fastest,true))
            for (int y=0;y<h;y++) { zip.WriteByte(0); zip.Write(rgba,y*w*4,w*4); }
        Chunk(file,"IDAT",compressed.ToArray()); Chunk(file,"IEND",[]);
    }
    private static Vector4 Rect(Vector4 r) => new(r.X/Design.X,r.Y/Design.Y,r.Z/Design.X,r.W/Design.Y);
    private static Vector4 Tint(float r,float g,float b) => ScreenColor.FromSrgb(new(r,g,b,1),true);
    private static void AddRect(List<ScreenSprite> list,Vector4 r,Vector4 tint) =>
        list.Add(new ScreenSprite(Rect(r),tint,DesignSize:Design));
    private static void Outline(List<ScreenSprite> list,float x,float y,float w,float h,Vector4 tint)
    {
        const float t=1.5f;
        AddRect(list,new(x,y,w,t),tint); AddRect(list,new(x,y+h-t,w,t),tint);
        AddRect(list,new(x,y,t,h),tint); AddRect(list,new(x+w-t,y,t,h),tint);
    }
    private static RenderOptions Options(Renderer renderer,string root,Manifest manifest,Case item,int variant,
        HashSet<string> assets,Dictionary<string,object> measurements)
    {
        bool aligned=variant!=0;
        string game=Path.Combine(root,"Games","LUO");
        string Font(MenuTextSpec t)
        {
            string path=Path.GetFullPath(Path.Combine(game,t.FontFile)); assets.Add(path); return path;
        }
        float Measure(MenuTextSpec t) => renderer.MeasureTextWidth(t.Text,t.FontSize,Font(t),bold:t.Bold);
        void Sprite(List<ScreenSprite> list,MenuSpriteSpec s)
        {
            string file=Path.GetFullPath(Path.Combine(game,s.Texture)); assets.Add(file);
            list.Add(new ScreenSprite(s.Rect,s.Tint ?? Vector4.One,file,DesignSize:Design,FadeOutsideDesign:s.FadeOutsideDesign));
        }
        var sprites=new List<ScreenSprite> { new(new(0,0,1,1),Tint(.012f,.012f,.012f)) };
        foreach (var s in MenuArtwork.HomeSprites()) Sprite(sprites,s);
        var menu=new HomeMenuPresentation(); menu.Open(true,reducedMotion:true); menu.Tick(0,true);
        var specs=menu.Texts(item.English,Measure);
        if (!specs.Take(item.Labels.Length).Select(s=>s.Text).SequenceEqual(item.Labels))
            throw new InvalidDataException("Game labels differ from the reference input.");
        if (variant==0)
        {
            foreach (var s in menu.TrailSprites(item.English,Measure)) Sprite(sprites,s);
            var selected=specs[item.Focus];
            float width=Measure(selected);
            measurements[item.Name]=new { selected.FontSize,measuredWidth=width,
                trailX=73+MathF.Min(345,width+8),referenceFontSize=item.FontSizes[item.Focus],
                referenceTrailX=item.TrailRect.X };
        }
        var texts=new List<ScreenText>();
        for (int i=0;i<specs.Count;i++)
        {
            var t=specs[i]; bool home=i<item.Labels.Length;
            Vector4 rect=aligned && home ? Rect(item.LabelRects[i]) : t.Rect;
            float size=aligned && home ? item.FontSizes[i] : t.FontSize;
            ScreenTextLayout layout=t.Layout switch {
                MenuTextLayout.Default => ScreenTextLayout.Default,
                MenuTextLayout.Typographic => ScreenTextLayout.Typographic,
                MenuTextLayout.Midline => ScreenTextLayout.Midline,
                _ => throw new InvalidDataException("Unknown game text layout.") };
            if (aligned && home) layout=ScreenTextLayout.Midline;
            else if (variant is 2 or 3 or 5 or 6 or 7) layout=ScreenTextLayout.Typographic;
            else if (variant==4) layout=ScreenTextLayout.Midline;
            float offset=aligned && home ? 0 : variant switch {
                2 or 4 => 0, 5 => -.04f, 6 => -.08f, 7 => .04f, _ => t.BaselineOffsetEm };
            texts.Add(new ScreenText(t.Text,rect,t.Color,size,Font(t),Bold:t.Bold,
                Horizontal:t.Center ? ScreenTextAlign.Center : ScreenTextAlign.Near,
                Vertical:ScreenTextAlign.Center,DesignSize:Design,BaselineOffsetEm:offset,Layout:layout));
        }
        if (aligned)
        {
            Vector4 homeOrange=Tint(1,.42f,0);
            foreach (var p in manifest.TrailPixels)
                AddRect(sprites,new(item.TrailRect.X+p.X,item.TrailRect.Y+p.Y,p.Z,p.W),homeOrange);
        }
        return new RenderOptions { ScreenSprites=sprites,ScreenTexts=texts };
    }
    [STAThread] private static int Main(string[] args)
    {
        if (args.Length!=4)
        { Console.Error.WriteLine("Usage: MenuHost <LuoEngine root> <capture native DLL> <reference.json> <new output directory>"); return 2; }
        nint window=0;
        try
        {
            string root=Path.GetFullPath(args[0]), nativePath=Path.GetFullPath(args[1]);
            string reference=Path.GetFullPath(args[2]), output=Path.GetFullPath(args[3]);
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Output directory must be new or empty.");
            var manifest=JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(reference),
                new JsonSerializerOptions { PropertyNameCaseInsensitive=true,IncludeFields=true })
                ?? throw new InvalidDataException("Missing reference manifest.");
            if (manifest.Cases.Length!=6 || manifest.TrailPixels.Length!=12 ||
                manifest.Cases.Any(c=>c.Labels.Length!=7 || c.LabelRects.Length!=7 || c.FontSizes.Length!=7 || c.Focus!=1 ||
                    Path.GetFileName(c.Name)!=c.Name))
                throw new InvalidDataException("Unexpected reference layout.");
            nint module=NativeLibrary.Load(nativePath);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,assembly,path)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo menu capture",0x00cf0000,0,0,1200,600,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Hidden window creation failed.");
            string shaders=Path.Combine(root,"Engine","Shaders");
            using var renderer=new Renderer(window,1200,600,Path.Combine(shaders,"Lit.hlsl")) { VSync=false };
            var field=typeof(Renderer).GetField("handle",BindingFlags.Instance|BindingFlags.NonPublic)
                ?? throw new MissingFieldException("Renderer handle");
            nint handle=(nint)(field.GetValue(renderer) ?? throw new InvalidOperationException("Missing handle."));
            string[] variants={"Current","SourceAligned","CaptionTypographic","CaptionTypographic056","CaptionMidline",
                "CaptionTypographicMinus04","CaptionTypographicMinus08","CaptionTypographicPlus04"};
            foreach (string variant in variants) Directory.CreateDirectory(Path.Combine(output,variant));
            var assets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var imageHashes=new Dictionary<string,string>();
            var measurements=new Dictionary<string,object>();
            foreach (var item in manifest.Cases)
            {
                uint target=renderer.CreateTarget(item.Width,item.Height);
                try
                {
                    for (int variant=0;variant<variants.Length;variant++)
                    {
                        var options=Options(renderer,root,manifest,item,variant,assets,measurements);
                        renderer.RenderView(new LevelData { ClearColor=new(0,0,0,1) },new CameraState(),
                            root,target,options:options);
                        string relative=variants[variant]+"/"+item.Name+".png";
                        string path=Path.Combine(output,relative);
                        Png(path,Read(read,handle,target,item.Width,item.Height),item.Width,item.Height);
                        imageHashes.Add(relative,Sha(path));
                    }
                }
                finally { renderer.DestroyTarget(target); }
            }
            string[] sources={"Games/LUO/Gameplay/MenuArtwork.cs","Games/LUO/Gameplay/HomeMenuPresentation.cs",
                "Engine/Managed/Luo.Rendering/Renderer.cs",
                "Engine/Managed/Luo.Rendering/TextRasterizer.cs","Engine/Managed/Luo.Rendering/ScreenColor.cs",
                "Engine/Managed/Luo.Rendering/ScreenSpriteLayout.cs","Engine/Managed/Luo.Rendering/Native.cs",
                "Engine/Native/src/renderer.cpp","Engine/Native/src/renderer_sprites.h",
                "Engine/Shaders/Sprite.hlsl","Engine/Shaders/Post.hlsl",
                "Tests/Rendering/MenuHost/Program.cs"};
            var sourceHashes=sources.ToDictionary(s=>s,s=>Sha(Path.Combine(root,s)));
            var assetHashes=assets.ToDictionary(p=>Path.GetRelativePath(root,p).Replace('\\','/'),Sha);
            var result=new { referenceSha256=Sha(reference),nativeSha256=Sha(nativePath),sourceHashes,assetHashes,
                imageHashes,measurements,method="Current uses game menu presentation with native text measurement. SourceAligned uses measured Unity label and trail geometry." };
            File.WriteAllText(Path.Combine(output,"host.json"),JsonSerializer.Serialize(result,
                new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine("Menu host captures written."); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
