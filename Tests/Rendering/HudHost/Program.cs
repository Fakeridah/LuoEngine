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
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,
        int x,int y,int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Readback(nint renderer,uint target,nint data,nuint capacity);
    private static string Sha(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static byte[] Read(Readback read,nint handle,uint target,int w,int h)
    {
        int size=checked(w*h*4); nint p=Marshal.AllocHGlobal(size);
        try
        {
            if (read(handle,target,p,(nuint)size)!=1) throw new Exception("GPU readback failed.");
            byte[] pixels=new byte[size]; Marshal.Copy(p,pixels,0,size); return pixels;
        }
        finally { Marshal.FreeHGlobal(p); }
    }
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
        using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);
        file.Write(new byte[] {137,80,78,71,13,10,26,10});
        byte[] header=new byte[13]; BinaryPrimitives.WriteInt32BigEndian(header,w);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4),h); header[8]=8; header[9]=6;
        Chunk(file,"IHDR",header); Chunk(file,"sRGB",new byte[] {0});
        using var compressed=new MemoryStream();
        using (var zip=new ZLibStream(compressed,CompressionLevel.Fastest,true))
            for (int y=0;y<h;y++) { zip.WriteByte(0); zip.Write(rgba,y*w*4,w*4); }
        Chunk(file,"IDAT",compressed.ToArray()); Chunk(file,"IEND",[]);
    }
    private static Vector4 Normalize(Vector4 p,int w,int h) => new(p.X/w,p.Y/h,p.Z/w,p.W/h);
    // Preserve the measured position while keeping the glyph texture at pixel size.
    private static Vector4 TextPixels(Vector4 p) => new(p.X,p.Y,MathF.Ceiling(p.Z)+2,MathF.Ceiling(p.W)+2);
    private static int Ink(byte[] pixels)
    {
        int count=0;
        for (int i=0;i<pixels.Length;i+=4)
            if (pixels[i]>100 || pixels[i+1]>100 || pixels[i+2]>100) count++;
        return count;
    }
    private static List<object> CheckTightText(Renderer renderer,Readback read,nint handle)
    {
        const int w=640,h=180;
        uint target=renderer.CreateTarget(w,h);
        var level=new LevelData { ClearColor=new(0,0,0,1) };
        var camera=new CameraState();
        byte[] Render(ScreenText t)
        {
            renderer.RenderView(level,camera,"",target,options:new RenderOptions { ScreenTexts=[t] });
            return Read(read,handle,target,w,h);
        }
        var results=new List<object>();
        foreach (string s in new[] { "Speed: 276 u/s", "jAWY 123", "Speed: ", "汉字", "测试" })
        {
            var size=renderer.MeasureText(s,26,fontFamily:"Arial");
            var wide=new ScreenText(s,Normalize(new(30,30,500,100),w,h),Vector4.One,26,
                FontFamily:"Arial",Horizontal:ScreenTextAlign.Near,Vertical:ScreenTextAlign.Near,
                Layout:ScreenTextLayout.Typographic);
            var tight=wide with { Rect=Normalize(new(30,30,MathF.Ceiling(size.X)+2,MathF.Ceiling(size.Y)+2),w,h) };
            var exact=wide with { Rect=Normalize(new(30,30,size.X,size.Y),w,h) };
            var a=Render(wide); var b=Render(tight); var exactPixels=Render(exact);
            int different=0, exactDifferent=0;
            for (int i=0;i<a.Length;i+=4)
                if (Math.Abs(a[i]-b[i])>8 || Math.Abs(a[i+1]-b[i+1])>8 || Math.Abs(a[i+2]-b[i+2])>8) different++;
            for (int i=0;i<a.Length;i+=4)
                if (Math.Abs(a[i]-exactPixels[i])>8 || Math.Abs(a[i+1]-exactPixels[i+1])>8 ||
                    Math.Abs(a[i+2]-exactPixels[i+2])>8) exactDifferent++;
            Console.WriteLine($"Text {s.Length} chars: advance={size.X:F2} x {size.Y:F2}, padded differences={different}, exact differences={exactDifferent}");
            results.Add(new { text=s,width=size.X,lineAdvance=size.Y,paddedDifferences=different,
                exactDifferences=exactDifferent });
            if (Ink(a)<10 || Ink(b)<10 || different>24)
                throw new Exception("Measured text rectangle differs materially from the roomy layout.");
        }
        renderer.DestroyTarget(target);
        return results;
    }
    private sealed record UnityMeasure(string Text,int Size,float Width,float Height,float LineAdvance);
    private sealed record UnityManifest(string UnityVersion,string FontName,string RequestedFont,
        string SourceSha256,string PrefabSha256,UnityMeasure[] Records);
    private static object CompareUnity(Renderer renderer,string path,string root)
    {
        var reference=JsonSerializer.Deserialize<UnityManifest>(File.ReadAllBytes(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive=true }) ?? throw new InvalidDataException("Missing reference.");
        if (reference.Records.Length!=70) throw new InvalidDataException("Unexpected HUD reference matrix.");
        string noto=Path.Combine(root,"Games","LUO","Content","UI","NotoSansCJKsc-Regular.otf");
        var rows=new List<object>(); double widthError=0,lineError=0,maxWidth=0,maxLine=0,notoCjkError=0;
        int cjkCount=0;
        foreach (var sample in reference.Records)
        {
            var actual=renderer.MeasureText(sample.Text,sample.Size,fontFamily:"Arial");
            var notoSize=renderer.MeasureText(sample.Text,sample.Size,fontFile:noto);
            bool cjk=sample.Text.Any(c=>c>127);
            double notoError=Math.Abs(notoSize.X-sample.Width);
            if (cjk) { cjkCount++; notoCjkError+=notoError; }
            double dw=Math.Abs(actual.X-sample.Width), dh=Math.Abs(actual.Y-sample.LineAdvance);
            if (!double.IsFinite(dw) || !double.IsFinite(dh)) throw new InvalidDataException("Invalid HUD measurement.");
            widthError+=dw; lineError+=dh; maxWidth=Math.Max(maxWidth,dw); maxLine=Math.Max(maxLine,dh);
            rows.Add(new { sample.Text,sample.Size,unityWidth=sample.Width,unityLineAdvance=sample.LineAdvance,
                nativeWidth=actual.X,nativeLineAdvance=actual.Y,widthError=dw,lineError=dh,
                notoWidth=notoSize.X,notoLineAdvance=notoSize.Y,notoWidthError=notoError });
        }
        Console.WriteLine($"Unity {reference.FontName}: mean width error={widthError/rows.Count:F3}px, max={maxWidth:F3}px, "+
            $"mean line error={lineError/rows.Count:F3}px, max={maxLine:F3}px");
        return new { referenceSha256=Sha(path),reference.UnityVersion,reference.FontName,reference.RequestedFont,
            reference.SourceSha256,reference.PrefabSha256,meanWidthError=widthError/rows.Count,
            maxWidthError=maxWidth,meanLineError=lineError/rows.Count,maxLineError=maxLine,
            notoFontSha256=Sha(noto),notoCjkMeanWidthError=notoCjkError/Math.Max(1,cjkCount),rows };
    }
    private static List<object> CheckTransitions(Renderer renderer, Readback read, nint handle, string output)
    {
        static bool Different(byte[] a, byte[] b, int i) =>
            Math.Abs(a[i]-b[i])>8 || Math.Abs(a[i+1]-b[i+1])>8 || Math.Abs(a[i+2]-b[i+2])>8;
        var results=new List<object>();
        var initial=new GokzHudData(true,true,true,false,RunState.Running,1f,276,250,true,false,false,
            SpeedIndicator.Normal,new(false,false,false,false,false,false),.5f,null,null);
        foreach (var (w,h) in new[] { (800,600),(960,540),(900,900) })
        {
            uint target=renderer.CreateTarget(w,h);
            try
            {
                var level=new LevelData { ClearColor=new(.06f,.09f,.12f,1) };
                var camera=new CameraState();
                (byte[] Pixels,HudScreenView Hud) Frame(GokzHudData data)
                {
                    var hud=HudScreenPresentation.Build(data,w,h,
                        (s,size)=>renderer.MeasureText(s,size,fontFamily:"Arial"));
                    var sprites=hud.Backgrounds.Select(b=>new ScreenSprite(Normalize(b.Pixels,w,h),b.Color)).ToArray();
                    var texts=hud.Texts.Where(t=>t.Pixels.Z>0 && t.Pixels.W>0).Select(t=>
                        new ScreenText(t.Text,Normalize(TextPixels(t.Pixels),w,h),t.Color,t.FontSize,
                            FontFamily:"Arial",Horizontal:ScreenTextAlign.Near,Vertical:ScreenTextAlign.Near,
                            Layout:ScreenTextLayout.Typographic)).ToArray();
                    renderer.RenderView(level,camera,"",target,options:new RenderOptions { ScreenSprites=sprites, ScreenTexts=texts });
                    return (Read(read,handle,target,w,h),hud);
                }
                var baseline=Frame(initial);
                if (!baseline.Hud.Texts.Any(t=>t.Text=="Time: 00:01.00") ||
                    !baseline.Hud.Texts.Any(t=>t.Text=="276")) throw new Exception("Unexpected initial HUD values.");
                var stable=Frame(initial with { Seconds=1.001f });
                int stableChanged=0;
                for (int i=0;i<baseline.Pixels.Length;i+=4)
                    if (Different(baseline.Pixels,stable.Pixels,i)) stableChanged++;
                if (stableChanged!=0) throw new Exception("HUD changed before the displayed time changed.");
                string baseFile=$"transition-base-{w}x{h}.png";
                Png(Path.Combine(output,baseFile),baseline.Pixels,w,h);
                var cases=new[] {
                    ("timer",initial with { Seconds=1.25f }),
                    ("speed",initial with { SpeedHu=301 }),
                    ("paused",initial with { State=RunState.Paused }),
                    ("hidden",initial with { Timer=false,Speed=false })
                };
                foreach (var (name,data) in cases)
                {
                    var frame=Frame(data);
                    string expected=name switch { "timer"=>"Time: 00:01.25", "speed"=>"301",
                        "paused"=>"Time: 00:01.00 (PAUSED)", _=>"" };
                    if (name=="hidden" ? frame.Hud.Texts.Count!=0 : !frame.Hud.Texts.Any(t=>t.Text==expected))
                        throw new Exception("Unexpected HUD value for "+name);
                    bool Selected(HudScreenText t) => name switch {
                        "timer" or "paused"=>t.Text.StartsWith("Time:",StringComparison.Ordinal),
                        "speed"=>t.Text.StartsWith("Speed:",StringComparison.Ordinal) || t.Text=="276" ||
                            t.Text=="301" || t.Text==" u/s",
                        _=>true
                    };
                    int[][] boxes=baseline.Hud.Texts.Concat(frame.Hud.Texts).Where(Selected)
                        .Select(t=>new[] {
                            Math.Clamp((int)MathF.Floor(t.Pixels.X)-4,0,w),
                            Math.Clamp((int)MathF.Floor(t.Pixels.Y)-4,0,h),
                            Math.Clamp((int)MathF.Ceiling(t.Pixels.X+t.Pixels.Z)+4,0,w),
                            Math.Clamp((int)MathF.Ceiling(t.Pixels.Y+t.Pixels.W)+4,0,h) }).ToArray();
                    int changed=0,outside=0;
                    for (int y=0;y<h;y++)
                        for (int x=0;x<w;x++)
                        {
                            int i=(y*w+x)*4;
                            if (!Different(baseline.Pixels,frame.Pixels,i)) continue;
                            changed++;
                            if (!boxes.Any(b=>x>=b[0] && y>=b[1] && x<b[2] && y<b[3])) outside++;
                        }
                    if (changed<10 || outside!=0)
                        throw new Exception($"HUD {name} {w}x{h}: changed={changed}, outside={outside}.");
                    string file=$"transition-{name}-{w}x{h}.png";
                    Png(Path.Combine(output,file),frame.Pixels,w,h);
                    results.Add(new { name,width=w,height=h,baseFile,baseSha256=Sha(Path.Combine(output,baseFile)),
                        file,sha256=Sha(Path.Combine(output,file)),boxes,changedPixels=changed,
                        outsidePixels=outside,stableChangedPixels=stableChanged });
                    Console.WriteLine($"HUD transition {name} {w}x{h}: changed={changed}, outside={outside}");
                }
            }
            finally { renderer.DestroyTarget(target); }
        }
        return results;
    }

    private static int Main(string[] args)
    {
        if (args.Length is not (3 or 4))
        { Console.Error.WriteLine("Usage: HudHost <root> <capture native DLL> <new output directory> [Unity reference.json]"); return 2; }
        nint window=0;
        try
        {
            string root=Path.GetFullPath(args[0]), native=Path.GetFullPath(args[1]), output=Path.GetFullPath(args[2]);
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Output must be new or empty.");
            nint module=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,assembly,path)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo HUD capture",0x00cf0000,0,0,800,600,0,0,0,0);
            if (window==0) throw new Exception("Hidden window creation failed.");
            Directory.CreateDirectory(output);
            using var renderer=new Renderer(window,800,600,Path.Combine(root,"Engine","Shaders","Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            var textMetrics=CheckTightText(renderer,read,handle);
            var transitions=CheckTransitions(renderer,read,handle,output);
            object? unityComparison=args.Length==4 ? CompareUnity(renderer,Path.GetFullPath(args[3]),root) : null;
            string noto=Path.Combine(root,"Games","LUO","Content","UI","NotoSansCJKsc-Regular.otf");
            static bool Cjk(string s) => s.Any(c=>c>127);
            var level=new LevelData { ClearColor=new(.06f,.09f,.12f,1) };
            var camera=new CameraState();
            var basic=new GokzHudData(true,true,true,true,RunState.Running,83.45f,276,250,true,false,false,
                SpeedIndicator.Normal,new(true,true,false,true,false,true),.5f,null,null);
            var airborne=basic with { Grounded=false,LastPerfect=true,LastDuck=true,
                Indicator=SpeedIndicator.Perfect,Feedback="准备完成" };
            var bottom=airborne with { CenterPanel=false,Feedback=null };
            var panel=new CheckpointMenuView("01:23.45",true,true,[
                new(1,"CP #3",true),new(2,"TP #1",true),new(3,"PC",false),
                new(4,"NC",true),new(5,"Pause",true),new(6,"Restart",true)]);
            var jump=new JumpResult(1,JumpKind.LongJump,JumpTier.Perfect,250,276,270,.72f,245,
                4,88,[new(-1,10,8,1.2f,.1f,80),new(1,10,9,1.3f,.1f,90),
                    new(-1,10,8,1.1f,.1f,80),new(1,10,9,1.4f,.1f,90)],true,false,false);
            var full=basic with { Checkpoint=panel,Jump=jump,ShowStrafes=true };
            var cases=new[] { ("center",basic),("airborne",airborne),("airborne-cjk",airborne),
                ("bottom",bottom),("panels",full) };
            var records=new List<object>();
            foreach (var (w,h) in new[] { (800,600),(960,540),(900,900) })
            {
                uint target=renderer.CreateTarget(w,h);
                foreach (var (name,data) in cases)
                {
                    bool fallback=name=="airborne-cjk";
                    Vector2 Measure(string s,float size)
                    {
                        var metric=renderer.MeasureText(s,size,fontFamily:"Arial");
                        if (fallback && Cjk(s)) metric.X=renderer.MeasureTextWidth(s,size,fontFile:noto);
                        return metric;
                    }
                    var hud=HudScreenPresentation.Build(data,w,h,Measure);
                    var sprites=hud.Backgrounds.Select(b=>new ScreenSprite(Normalize(b.Pixels,w,h),b.Color)).ToArray();
                    ScreenText Map(HudScreenText t)
                    {
                        bool useNoto=fallback && Cjk(t.Text); Vector4 bounds=t.Pixels;
                        if (useNoto)
                        {
                            float line=renderer.MeasureText("",t.FontSize,fontFile:noto).Y;
                            bounds.Y-=(line-bounds.W)*.5f; bounds.W=line;
                        }
                        return new ScreenText(t.Text,Normalize(TextPixels(bounds),w,h),t.Color,t.FontSize,
                            FontFile:useNoto ? noto : null,FontFamily:"Arial",Horizontal:ScreenTextAlign.Near,
                            Vertical:ScreenTextAlign.Near,Layout:ScreenTextLayout.Typographic);
                    }
                    var texts=hud.Texts.Where(t=>t.Pixels.Z>0 && t.Pixels.W>0).Select(Map).ToArray();
                    if (texts.Length==0) throw new Exception("HUD has no text.");
                    renderer.RenderView(level,camera,"",target,options:new RenderOptions { ScreenSprites=sprites,ScreenTexts=texts });
                    byte[] pixels=Read(read,handle,target,w,h);
                    int ink=Ink(pixels); if (ink<100) throw new Exception("HUD is missing.");
                    string file=$"{name}-{w}x{h}.png"; Png(Path.Combine(output,file),pixels,w,h);
                    records.Add(new { name,width=w,height=h,textCount=texts.Length,backgroundCount=sprites.Length,
                        brightPixels=ink,file,sha256=Sha(Path.Combine(output,file)) });
                    Console.WriteLine($"{file}: text={texts.Length}, backgrounds={sprites.Length}, bright={ink}");
                }
                renderer.DestroyTarget(target);
            }
            string[] sourceNames={"Engine/Managed/Luo.Rendering/Renderer.cs","Engine/Managed/Luo.Rendering/TextRasterizer.cs",
                "Engine/Managed/Luo.Rendering/ScreenSpriteLayout.cs","Engine/Native/src/renderer.cpp",
                "Games/LUO/Gameplay/HudScreenPresentation.cs","Games/LUO/LuoGameModule.HudScreen.cs",
                "Games/LUO/Gameplay/PlayerHud.cs","Games/LUO/Gameplay/CheckpointMenu.cs",
                "Games/LUO/Gameplay/JumpHudReport.cs","Games/LUO/Gameplay/JumpStatistics.cs",
                "Tests/Rendering/HudHost/Program.cs","Tests/Rendering/HudHost/VerifyHudHost.py","Tests/Rendering/HudHost/Luo.Rendering.HudHost.csproj"};
            var sourceHashes=sourceNames.ToDictionary(n=>n,n=>Sha(Path.Combine(root,n)));
            foreach (string path in Directory.GetFiles(Path.Combine(root,"Engine","Shaders"),"*.hlsl"))
                sourceHashes[Path.GetRelativePath(root,path).Replace('\\','/')]=Sha(path);
            string fontPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),"arial.ttf");
            var manifest=new { method="Game HUD presentation with direct renderer mapping and hidden GPU readback",
                font="Arial",fontSha256=Sha(fontPath),nativeSha256=Sha(native),
                gameAssemblySha256=Sha(typeof(HudScreenPresentation).Assembly.Location),sourceHashes,textMetrics,
                unityComparison,records,transitions };
            File.WriteAllText(Path.Combine(output,"manifest.json"),JsonSerializer.Serialize(manifest,
                new JsonSerializerOptions { WriteIndented=true })+"\n");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
