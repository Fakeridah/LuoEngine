using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h,
        nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDllDirectoryW(string path);
    private static void Require(bool condition, string message)
    { if (!condition) throw new Exception(message); }

    private static void WriteBitmap(string path)
    {
        using var b = new BinaryWriter(File.Create(path));
        b.Write((ushort)0x4d42); b.Write(70); b.Write(0); b.Write(54);
        b.Write(40); b.Write(2); b.Write(2); b.Write((ushort)1); b.Write((ushort)24);
        b.Write(0); b.Write(16); b.Write(0); b.Write(0); b.Write(0); b.Write(0);
        b.Write(new byte[] { 0,0,255, 0,255,0, 0,0, 255,0,0, 255,255,255, 0,0 });
    }
    private static void WriteHdr(string path)
    {
        using var file = File.Create(path);
        file.Write(System.Text.Encoding.ASCII.GetBytes("#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 2 +X 8\n"));
        for (int y=0;y<2;++y)
        {
            file.Write(new byte[] { 2,2,0,8 });
            foreach (byte value in new byte[] { 128,64,32,130 }) file.Write(new byte[] { 136,value });
        }
    }

    private static void WriteExr(string path, int compression, bool half)
    {
        const int width=32, height=19, minX=-2, minY=-3;
        static void CString(BinaryWriter b, string s)
        { b.Write(System.Text.Encoding.UTF8.GetBytes(s)); b.Write((byte)0); }
        static void Attribute(BinaryWriter b, string name, string type, byte[] value)
        { CString(b,name); CString(b,type); b.Write(value.Length); b.Write(value); }
        static byte[] Data(Action<BinaryWriter> write)
        {
            using var m=new MemoryStream();
            using (var b=new BinaryWriter(m,System.Text.Encoding.UTF8,true)) write(b);
            return m.ToArray();
        }
        using var file=File.Create(path);
        using var output=new BinaryWriter(file);
        output.Write(20000630u); output.Write(2u);
        Attribute(output,"channels","chlist",Data(b => {
            foreach (string c in new[] { "A","B","G","R" })
            { CString(b,c); b.Write(half?1:2); b.Write(0); b.Write(1); b.Write(1); }
            b.Write((byte)0);
        }));
        Attribute(output,"compression","compression",new byte[] { (byte)compression });
        byte[] box=Data(b => { b.Write(minX); b.Write(minY); b.Write(minX+width-1); b.Write(minY+height-1); });
        Attribute(output,"dataWindow","box2i",box); Attribute(output,"displayWindow","box2i",box);
        Attribute(output,"lineOrder","lineOrder",new byte[] { 0 });
        Attribute(output,"pixelAspectRatio","float",Data(b => b.Write(1f)));
        Attribute(output,"screenWindowCenter","v2f",Data(b => { b.Write(0f); b.Write(0f); }));
        Attribute(output,"screenWindowWidth","float",Data(b => b.Write(1f)));
        output.Write((byte)0);
        int lines=compression==3?16:1, blocks=(height+lines-1)/lines;
        var chunks=new List<byte[]>();
        for (int block=0;block<blocks;++block)
        {
            int first=block*lines, rows=Math.Min(lines,height-first);
            byte[] raw=Data(b => {
                for (int y=first;y<first+rows;++y)
                for (int c=0;c<4;++c)
                for (int x=0;x<width;++x)
                {
                    float value=c switch { 0=>.75f, 1=>.5f, 2=>(y%4+1)*.125f, _=>(x%4+1)*.25f };
                    if (half) b.Write(BitConverter.HalfToUInt16Bits((Half)value)); else b.Write(value);
                }
            });
            byte[] packed=raw;
            if (compression==2 || compression==3)
            {
                byte[] predicted=new byte[raw.Length]; int mid=(raw.Length+1)/2;
                for (int i=0;i<raw.Length;++i) predicted[(i&1)==0?i/2:mid+i/2]=raw[i];
                byte previous=predicted[0];
                for (int i=1;i<predicted.Length;++i)
                {
                    byte current=predicted[i]; predicted[i]=unchecked((byte)(current-previous+128)); previous=current;
                }
                using var compressed=new MemoryStream();
                using (var zip=new System.IO.Compression.ZLibStream(compressed,System.IO.Compression.CompressionLevel.SmallestSize,true))
                    zip.Write(predicted);
                if (compressed.Length<raw.Length) packed=compressed.ToArray();
            }
            chunks.Add(Data(b => { b.Write(minY+first); b.Write(packed.Length); b.Write(packed); }));
        }
        long offset=file.Position+blocks*8L;
        foreach (var chunk in chunks) { output.Write((ulong)offset); offset+=chunk.Length; }
        foreach (var chunk in chunks) output.Write(chunk);
    }

    private static void CheckUnityPrimitives()
    {
        var type=typeof(Renderer).Assembly.GetType("Luo.Rendering.MeshGeometry", true)!;
        var builtIn=type.GetMethod("BuiltIn",System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        foreach (var (name,vertexCount,indexCount,extent) in new[] {
            ("cube",24,36,new Vector3(.5f)), ("cylinder",88,240,new Vector3(.5f,1,.5f)) })
        {
            object geometry=builtIn.Invoke(null,new object[] { name })!;
            var vertices=(Array)geometry.GetType().GetProperty("Vertices")!.GetValue(geometry)!;
            var indices=(uint[])geometry.GetType().GetProperty("Indices")!.GetValue(geometry)!;
            Require(vertices.Length==vertexCount && indices.Length==indexCount,name+" topology");
            var positions=new Vector3[vertexCount];
            var normals=new Vector3[vertexCount];
            for (int i=0;i<vertexCount;++i)
            {
                object vertex=vertices.GetValue(i)!;
                var t=vertex.GetType();
                positions[i]=(Vector3)t.GetField("Position")!.GetValue(vertex)!;
                normals[i]=(Vector3)t.GetField("Normal")!.GetValue(vertex)!;
                float u=(float)t.GetField("U")!.GetValue(vertex)!, v=(float)t.GetField("V")!.GetValue(vertex)!;
                Require(float.IsFinite(u) && float.IsFinite(v) && Math.Abs(normals[i].LengthSquared()-1)<.001f,
                    name+" vertex attributes");
                Require(positions[i].X>=-extent.X-.001f && positions[i].X<=extent.X+.001f &&
                    positions[i].Y>=-extent.Y-.001f && positions[i].Y<=extent.Y+.001f &&
                    positions[i].Z>=-extent.Z-.001f && positions[i].Z<=extent.Z+.001f,name+" bounds");
            }
            for (int i=0;i<indices.Length;i+=3)
            {
                Require(indices[i]<vertexCount && indices[i+1]<vertexCount && indices[i+2]<vertexCount,name+" indices");
                int a=(int)indices[i], b=(int)indices[i+1], c=(int)indices[i+2];
                var cross=Vector3.Cross(positions[b]-positions[a],positions[c]-positions[a]);
                Require(Vector3.Dot(cross,normals[a]+normals[b]+normals[c])>0,name+" triangle winding");
            }
            if (name=="cube")
            {
                object vertex=vertices.GetValue(0)!;
                Require(positions[0]==new Vector3(.5f,-.5f,.5f) &&
                    (float)vertex.GetType().GetField("U")!.GetValue(vertex)! ==0 &&
                    (float)vertex.GetType().GetField("V")!.GetValue(vertex)! ==1,name+" UV orientation");
            }
        }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 2) { Console.Error.WriteLine("Usage: ManagedTests <Shaders directory> <native DLL directory>"); return 2; }
        string temp = Path.Combine(Path.GetTempPath(), "LuoRenderTest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        string bmp = Path.Combine(temp, "test.bmp"), obj = Path.Combine(temp, "test.obj");
        string hdr = Path.Combine(temp, "test.hdr"), badHdr = Path.Combine(temp, "bad.hdr");
        string legacyHdr = Path.Combine(temp, "legacy.hdr");
        string exr = Path.Combine(temp, "lightmap.exr");
        var exrFiles = new List<string>();
        nint window = 0;
        try
        {
            CheckUnityPrimitives();
            Require(SetDllDirectoryW(Path.GetFullPath(args[1])), "Set DLL directory");
            window = CreateWindowExW(0, "STATIC", "Luo managed rendering test", 0x00CF0000, 0,0,640,480,0,0,0,0);
            Require(window != 0, "Create test window");
            WriteBitmap(bmp); WriteHdr(hdr);
            var decoded = RadianceHdr.Decode(hdr);
            Require(decoded.Width == 8 && decoded.Height == 2 && decoded.Rgba[0] == 2 &&
                decoded.Rgba[1] == 1 && decoded.Rgba[2] == .5f && decoded.Rgba[3] == 1,"RGBE RLE decoding");
            using (var file = File.Create(legacyHdr))
            {
                file.Write(System.Text.Encoding.ASCII.GetBytes("#?RGBE\nFORMAT=32-bit_rle_rgbe\n\n+Y 1 -X 4\n"));
                file.Write(new byte[] { 128,0,0,129, 0,128,0,129, 1,1,1,2 });
            }
            var legacy = RadianceHdr.Decode(legacyHdr);
            Require(legacy.Rgba[1] == 1 && legacy.Rgba[5] == 1 && legacy.Rgba[9] == 1 &&
                legacy.Rgba[12] == 1 && legacy.Rgba[13] == 0,"Legacy RGBE runs and orientation");
            File.WriteAllText(badHdr, "#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y 1 +X 8\n");
            File.WriteAllText(obj, "v -1 -1 0\nv -1 1 0\nv 1 1 0\nv 1 -1 0\nvt 0 0\nvt 0 1\nvt 1 1\nvt 1 0\nvn 0 0 -1\nf 1/1/1 2/2/1 3/3/1 4/4/1\n");
            using var renderer = new Renderer(window,640,480,Path.Combine(args[0],"Lit.hlsl")) { VSync = false };
            foreach (int compression in new[] { 0,2,3 })
            foreach (bool half in new[] { false,true })
            {
                string path=Path.Combine(temp,$"image-{compression}-{half}.exr"); exrFiles.Add(path);
                WriteExr(path,compression,half);
                renderer.SetSkybox(path);
            }
            File.WriteAllBytes(exr,new byte[] { 1,2,3 });
            bool badExr=false;
            try { renderer.SetSkybox(exr); } catch (InvalidOperationException) { badExr=true; }
            Require(badExr,"Invalid EXR must be rejected");
            WriteExr(exr,3,false);
            renderer.SetSkybox(null);
            var camera = new CameraState();
            var level = new LevelData();
            string[] meshes = { "cube", "cylinder", "sphere", "plane", "test.obj" };
            for (int i=0;i<meshes.Length;++i)
                level.Objects.Add(new SceneObject { Id=(uint)i+1, Mesh=meshes[i], Position=new Vector3(i-2,0,5),
                    Material=new LitMaterial { BaseTexture="test.bmp", Metallic=.2f, Smoothness=.6f } });
            var skeleton = new SkinSkeleton(new[] { -1, 0 },
                new[] { Matrix4x4.Identity, Matrix4x4.CreateTranslation(0,-1,0) },
                new[] { Matrix4x4.Identity, Matrix4x4.CreateTranslation(0,1,0) });
            var palette = new Matrix4x4[2];
            var clip = new SkinAnimationClip(2,1,new[] { new SkinTrack(1,new[] {
                new SkinKeyframe(0,new(0,1,0),Quaternion.Identity,Vector3.One),
                new SkinKeyframe(1,new(2,1,0),Quaternion.Identity,Vector3.One) }) });
            clip.Sample(skeleton,.5f,false,palette);
            Require(Vector3.Distance(Vector3.Transform(Vector3.Zero,palette[1]),new(1,0,0))<.001f,"Skin animation interpolation");
            clip.Sample(skeleton,1,true,palette);
            Require(Vector3.Distance(Vector3.Transform(Vector3.Zero,palette[1]),Vector3.Zero)<.001f,"Skin animation looping");
            var skinVertices = new[] {
                new SkinVertex { Position=new(-.8f,-.8f,0), Normal=-Vector3.UnitZ, UV=new(0,1), Weights=new(1,0,0,0) },
                new SkinVertex { Position=new(-.8f,.8f,0), Normal=-Vector3.UnitZ, UV=new(0,0), Weights=new(1,0,0,0) },
                new SkinVertex { Position=new(.8f,.8f,0), Normal=-Vector3.UnitZ, UV=new(1,0), Weights=new(1,0,0,0) },
                new SkinVertex { Position=new(.8f,-.8f,0), Normal=-Vector3.UnitZ, UV=new(1,1), Weights=new(1,0,0,0) } };
            renderer.RegisterSkinnedMesh("actor",skinVertices,new uint[] { 0,1,2,0,2,3 },2);
            renderer.SetSkinPose("actor",palette);
            bool invalidPose=false;
            try { renderer.SetSkinPose("actor",new[] { Matrix4x4.Identity }); }
            catch (InvalidOperationException) { invalidPose=true; }
            Require(invalidPose,"Invalid skin pose must be rejected");
            level.Objects.Add(new SceneObject { Id=20, Mesh="actor", Position=new(0,0,4) });
            var lightVertices=new[] {
                new LightmapVertex { Position=new(-1,-1,0), Normal=-Vector3.UnitZ, UV=new(0,1), LightmapUV=new(0,0) },
                new LightmapVertex { Position=new(-1,1,0), Normal=-Vector3.UnitZ, UV=new(0,0), LightmapUV=new(0,1) },
                new LightmapVertex { Position=new(1,1,0), Normal=-Vector3.UnitZ, UV=new(1,0), LightmapUV=new(1,1) }
            };
            renderer.RegisterLightmappedMesh("baked",lightVertices,new uint[] { 0,1,2 });
            level.Objects.Add(new SceneObject { Id=21, Mesh="baked", Position=new(0,0,4) });
            var lightmaps=new Dictionary<uint,BakedLightmap> {
                [21]=new BakedLightmap("lightmap.exr","test.bmp",new Vector4(1,1,0,0))
            };
            uint target=renderer.CreateTarget(320,240);
            renderer.BindTarget("view",target);
            var screenLevel=new LevelData();
            var screenObject=new SceneObject { Id=30, Mesh="cube", Position=new(0,0,4) };
            screenObject.Properties["baseTextureProjection"]="screen";
            screenLevel.Objects.Add(screenObject);
            bool missingScreenTexture=false;
            try { renderer.RenderView(screenLevel,camera,temp); }
            catch (InvalidOperationException) { missingScreenTexture=true; }
            Require(missingScreenTexture,"Screen projection requires a texture");
            screenObject.Material.BaseTexture="view";
            renderer.RenderView(screenLevel,camera,temp);
            bool screenFeedback=false;
            try { renderer.RenderView(screenLevel,camera,temp,target); }
            catch (InvalidOperationException) { screenFeedback=true; }
            Require(screenFeedback,"Screen projection rejects target feedback");

            try { renderer.SetSamples(4); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("unsupported", StringComparison.OrdinalIgnoreCase))
            { Console.WriteLine("4x MSAA unsupported; continuing with single-sample rendering."); }
            renderer.SetAmbientOcclusion(new AmbientOcclusionSettings(.7f,1.5f,.01f,16));
            // Load the generated resource through the same RGBE path used in production.
            string defaultSky=Path.GetFullPath(Path.Combine(args[0],"..","Assets","Skies","DefaultProcedural.hdr"));
            Require(File.Exists(defaultSky),"Generated procedural sky resource");
            renderer.SetSkybox(defaultSky);
            renderer.SetImageBasedLighting(defaultSky);
            var probe=new Vector3[9];
            probe[3]=new Vector3(.2f,.3f,.4f);
            renderer.RenderView(level,camera,temp,target,options:new RenderOptions { AmbientProbe=probe });
            bool badProbe=false;
            try { renderer.RenderView(level,camera,temp,target,options:new RenderOptions { AmbientProbe=new Vector3[8] }); }
            catch (ArgumentException) { badProbe=true; }
            Require(badProbe,"Reject an incomplete ambient probe");
            probe[0]=new Vector3(float.NaN,0,0); badProbe=false;
            try { renderer.RenderView(level,camera,temp,target,options:new RenderOptions { AmbientProbe=probe }); }
            catch (InvalidOperationException) { badProbe=true; }
            Require(badProbe,"Reject a non-finite ambient probe");
            renderer.RenderView(level,camera,temp,target);
            renderer.SetImageBasedLighting(null);
            renderer.SetSkybox(null);
            renderer.SetSkybox("test.bmp", 45, 1, Vector3.One, temp);
            bool badSky=false;
            try { renderer.SetSkybox("test.bmp", 0, 21, Vector3.One, temp); }
            catch (InvalidOperationException) { badSky=true; }
            Require(badSky,"Invalid sky exposure must be rejected");
            renderer.SetSkybox("test.hdr", 15, -1, Vector3.One, temp);
            renderer.SetImageBasedLighting("test.hdr", 15, .5f, Vector3.One, temp);
            bool badHdrRejected=false;
            try { renderer.SetSkybox("bad.hdr", contentRoot:temp); }
            catch (IOException) { badHdrRejected=true; }
            Require(badHdrRejected,"Truncated HDR must be rejected");
            bool badEnvironment=false;
            try { renderer.SetImageBasedLighting("test.hdr", intensity:-1, contentRoot:temp); }
            catch (InvalidOperationException) { badEnvironment=true; }
            Require(badEnvironment,"Invalid environment must be rejected");
            renderer.SetLocalLights(new[] { new LocalLight(new(0,1,0), 5, Vector3.One, 2,
                new(0,-1,0), .7f, .9f, LocalLightKind.Spot) });
            bool badLight=false;
            try { renderer.SetLocalLights(new[] { new LocalLight(Vector3.Zero, -1, Vector3.One, 1,
                Vector3.UnitZ, .7f, .9f, LocalLightKind.Point) }); }
            catch (InvalidOperationException) { badLight=true; }
            Require(badLight,"Invalid local light must be rejected");
            renderer.SetLocalLights(ReadOnlySpan<LocalLight>.Empty);
            bool badBloomFilter=false;
            try { renderer.SetPostProcess(new PostSettings(Filter:(BloomFilter)99)); }
            catch (ArgumentOutOfRangeException) { badBloomFilter=true; }
            Require(badBloomFilter,"Invalid bloom filter");
            renderer.SetPostProcess(new PostSettings(.5f,.4f,.9f,.1f,true,BloomFilter.UrpGaussian,true,true));
            renderer.RenderView(level,camera,temp,target,new Vector4(0,1,0,10),new RenderOptions {
                UnlitObjects=new HashSet<uint>{ 1 }, Decals=new[] { new ProjectedDecal(Matrix4x4.Identity,Vector4.One,"test.bmp") },
                Overlays=new[] { new OverlayObject(level.Objects[0],camera) }, Lightmaps=lightmaps
            });
            var main = new LevelData();
            main.Objects.Add(new SceneObject { Id=10, Mesh="cube", Position=new(0,0,4), Material=new LitMaterial { BaseTexture="view" } });
            renderer.RenderView(main,camera,temp,options:new RenderOptions { UnlitObjects=new HashSet<uint>{10} });
            renderer.Present();
            renderer.SetSkybox(null); renderer.SetImageBasedLighting(null);
            renderer.SetPostProcess(null); renderer.SetAmbientOcclusion(null); renderer.SetSamples(1);
            static void Near(float actual, float expected, string message) =>
                Require(Math.Abs(actual-expected)<.00001f,message);
            Vector4 fit=ScreenSpriteLayout.FitRect(new Vector4(0,0,1,1),new Vector2(1600,900),800,600);
            Near(fit.X,0,"4:3 stage x"); Near(fit.Y,.125f,"4:3 stage y");
            Near(fit.Z,1,"4:3 stage width"); Near(fit.W,.75f,"4:3 stage height");
            fit=ScreenSpriteLayout.FitRect(new Vector4(.25f,.25f,.5f,.5f),new Vector2(1600,900),1920,800);
            Near(fit.X,7f/54+5f/27,"wide stage x"); Near(fit.Y,.25f,"wide stage y");
            Near(fit.Z,10f/27,"wide stage width"); Near(fit.W,.5f,"wide stage height");
            fit=ScreenSpriteLayout.FitRect(new Vector4(0,0,1,1),new Vector2(1672,941),1672,941);
            Require(fit==new Vector4(0,0,1,1),"Reference stage");
            bool badDesign=false;
            try { ScreenSpriteLayout.FitRect(new Vector4(0,0,1,1),new Vector2(float.NaN,1),800,600); }
            catch (ArgumentOutOfRangeException) { badDesign=true; }
            Require(badDesign,"Invalid design size");
            var canvasSprite=new ScreenSprite(new Vector4(0,0,1,1),Vector4.One,"test.bmp",
                DesignSize:new Vector2(1600,900),FadeOutsideDesign:true);
            var cells=ScreenSpriteLayout.FitWithBleed(canvasSprite,800,600);
            Require(cells.Count==3,"Fitted vertical bleed cells");
            Require(cells[0].CornerOpacity==new Vector4(0,0,1,1) &&
                cells[1].CornerOpacity==Vector4.One && cells[2].CornerOpacity==new Vector4(1,1,0,0),
                "Vertical bleed opacity");
            Near(cells[0].Rect.W,.125f,"Top bleed height");
            Near(cells[0].Uv!.Value.W,0,"Top edge UV");
            Near(cells[2].Uv!.Value.Y,1,"Bottom edge UV");
            cells=ScreenSpriteLayout.FitWithBleed(canvasSprite,1920,800);
            Require(cells.Count==3 && cells[0].CornerOpacity==new Vector4(0,1,0,1) &&
                cells[2].CornerOpacity==new Vector4(1,0,1,0),"Horizontal bleed opacity");
            cells=ScreenSpriteLayout.FitWithBleed(canvasSprite,1600,900);
            Require(cells.Count==1 && cells[0].CornerOpacity==Vector4.One,"No bleed at design aspect");
            bool badBleed=false;
            try { ScreenSpriteLayout.FitWithBleed(canvasSprite with { Rect=new Vector4(0,0,.5f,1) },800,600); }
            catch (ArgumentException) { badBleed=true; }
            Require(badBleed,"Reject partial bleed canvas");
            var blank = new LevelData { ClearColor = new Vector4(0,0,0,1) };
            int[] samples=renderer.GetSupportedSamples();
            Require(samples.Contains(1) && samples.All(n => n is 1 or 2 or 4 or 8),"Device sample counts");
            Require(SampleCounts.SelectSupported(8,new[] { 1,2 })==2 &&
                SampleCounts.SelectSupported(4,new[] { 1,4,8 })==4 &&
                SampleCounts.SelectSupported(2,new[] { 1 })==1,"Sample fallback");
            bool badSample=false;
            try { SampleCounts.SelectSupported(3,samples); } catch (ArgumentOutOfRangeException) { badSample=true; }
            Require(badSample,"Reject invalid sample request");
            var label = new ScreenText("LUO 123",new Vector4(0,0,1,1),Vector4.One,24,
                Horizontal:ScreenTextAlign.Center,Vertical:ScreenTextAlign.Center,DesignSize:new Vector2(320,240));
            renderer.RenderView(blank,camera,temp,target,options:new RenderOptions { ScreenTexts=new[] { label } });
            bool badText=false;
            try { renderer.RenderView(blank,camera,temp,target,options:new RenderOptions {
                ScreenTexts=new[] { label with { FontSize=-1 } } }); }
            catch (ArgumentOutOfRangeException) { badText=true; }
            Require(badText,"Reject invalid text size");
            bool missingFont=false;
            try { renderer.RenderView(blank,camera,temp,target,options:new RenderOptions {
                ScreenTexts=new[] { label with { FontFile="missing-font.ttf" } } }); }
            catch (FileNotFoundException) { missingFont=true; }
            Require(missingFont,"Reject missing text font");
            bool badOffset=false;
            try { renderer.RenderView(blank,camera,temp,target,options:new RenderOptions {
                ScreenTexts=new[] { label with { BaselineOffsetEm=float.NaN } } }); }
            catch (ArgumentOutOfRangeException) { badOffset=true; }
            Require(badOffset,"Reject non-finite text baseline");
            var linearTint=ScreenColor.FromSrgb(new Vector4(1,.42f,0,.5f));
            var byteTint=ScreenColor.FromSrgb(new Vector4(1,.42f,0,.5f),true);
            Require(linearTint.X==1 && MathF.Abs(linearTint.Y-.147319f)<.00001f &&
                linearTint.Z==0 && linearTint.W==.5f &&
                MathF.Abs(byteTint.W-128/255f)<.00001f,"sRGB tint conversion and alpha");
            bool badTint=false;
            try { ScreenColor.FromSrgb(new Vector4(0,float.NaN,0,1)); }
            catch (ArgumentOutOfRangeException) { badTint=true; }
            Require(badTint,"Reject non-finite sRGB tint");
            var offsetLabel=label with { Text="Baseline offset test" };
            renderer.RenderView(blank,camera,temp,target,options:new RenderOptions {
                ScreenTexts=new[] { offsetLabel, offsetLabel with { BaselineOffsetEm=.056f } } });
            var offsetCache=typeof(Renderer).GetField("textTextures",System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance)!.GetValue(renderer) as System.Collections.IDictionary;
            Require(offsetCache!=null && offsetCache.Keys.Cast<object>().Count(k =>
                (string?)k.GetType().GetProperty("Text")!.GetValue(k)=="Baseline offset test")==2,
                "Text baseline participates in texture cache key");
            float measure=renderer.MeasureTextWidth("LUO 123",24);
            var line=renderer.MeasureText("Speed: ",26,fontFamily:"Arial");
            var lineEmpty=renderer.MeasureText("",26,fontFamily:"Arial");
            var doubleLine=renderer.MeasureText("Speed: \r\nSpeed",26,fontFamily:"Arial");
            Require(line.X>renderer.MeasureTextWidth("Speed:",26,fontFamily:"Arial") &&
                line.Y>0 && lineEmpty.X==0 && Math.Abs(lineEmpty.Y-line.Y)<.001f &&
                Math.Abs(doubleLine.Y-line.Y*2)<.001f &&
                Math.Abs(renderer.MeasureText("Speed: ",52,fontFamily:"Arial").Y-line.Y*2)<.001f,
                "Text advance, trailing spaces and line spacing");
            Require(measure>0 && renderer.MeasureTextWidth("LUO 123",48)>measure &&
                renderer.MeasureTextWidth("LUO 123",24)==measure &&
                renderer.MeasureTextWidth("",24)==0 &&
                renderer.MeasureTextWidth("LUO 123 ",24)>measure,"Typographic text measurement");
            bool badMeasure=false;
            try { renderer.MeasureTextWidth("text",float.NaN); }
            catch (ArgumentOutOfRangeException) { badMeasure=true; }
            Require(badMeasure,"Reject non-finite measure size");
            bool missingMeasureFont=false;
            try { renderer.MeasureTextWidth("text",24,"missing-font.ttf"); }
            catch (FileNotFoundException) { missingMeasureFont=true; }
            Require(missingMeasureFont,"Reject missing measurement font");
            var midline=label with { Text="Midline layout test", Layout=ScreenTextLayout.Midline };
            renderer.RenderView(blank,camera,temp,target,options:new RenderOptions {
                ScreenTexts=new[] { midline, midline with { Layout=ScreenTextLayout.Typographic },
                    midline with { Layout=ScreenTextLayout.Default }, midline with { Text="" } } });
            bool badLayout=false;
            try { renderer.RenderView(blank,camera,temp,target,options:new RenderOptions {
                ScreenTexts=new[] { midline with { Layout=(ScreenTextLayout)99 } } }); }
            catch (ArgumentOutOfRangeException) { badLayout=true; }
            Require(badLayout,"Reject unknown text layout");
            bool badMidline=false;
            try { renderer.RenderView(blank,camera,temp,target,options:new RenderOptions {
                ScreenTexts=new[] { midline with { Vertical=ScreenTextAlign.Near } } }); }
            catch (ArgumentOutOfRangeException) { badMidline=true; }
            Require(badMidline,"Midline requires vertical center");
            Require(offsetCache!=null && offsetCache.Keys.Cast<object>().Count(k =>
                (string?)k.GetType().GetProperty("Text")!.GetValue(k)=="Midline layout test")==3,
                "Text layout participates in texture cache key");
            var labels=Enumerable.Range(0,132).Select(i => new ScreenText(i.ToString(),
                new Vector4(0,0,.1f,.1f),Vector4.One,8)).ToArray();
            renderer.RenderView(blank,camera,temp,target,options:new RenderOptions { ScreenTexts=labels });
            var cache=typeof(Renderer).GetField("textTextures",System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance)!.GetValue(renderer) as System.Collections.IDictionary;
            Require(cache!=null && cache.Count<=128,"Bound text texture cache");
            renderer.RenderView(blank,camera,temp,target,options:new RenderOptions {
                ScreenSprites=new[] {
                    new ScreenSprite(new Vector4(0,0,1,1),Vector4.One,"test.bmp",new Vector4(1,0,-1,1),new Vector2(1672,941)),
                    new ScreenSprite(new Vector4(.1f,.2f,.3f,.4f),new Vector4(1,0,0,.5f)),
                    canvasSprite
                }
            });
            bool badSprite=false;
            try {
                renderer.RenderView(blank,camera,temp,target,options:new RenderOptions {
                    ScreenSprites=new[] { new ScreenSprite(new Vector4(0,0,0,1),Vector4.One) }
                });
            } catch (InvalidOperationException) { badSprite=true; }
            Require(badSprite,"Invalid screen sprite must be rejected");
            renderer.RenderView(blank,camera,temp,target);
            bool badSamples=false, badAo=false;
            try { renderer.SetSamples(3); } catch (InvalidOperationException) { badSamples=true; }
            try { renderer.SetAmbientOcclusion(new AmbientOcclusionSettings(-1,1,0,16)); } catch (InvalidOperationException) { badAo=true; }
            Require(badSamples && badAo,"Invalid quality settings must be rejected");
            renderer.Resize(800,600); renderer.Render(main,camera,temp);
            bool rejected=false;
            try { renderer.RenderView(main,camera,temp,target); }
            catch (InvalidOperationException) { rejected=true; }
            Require(rejected,"Target feedback must be rejected");
            renderer.UnregisterLightmappedMesh("baked");
            renderer.UnregisterSkinnedMesh("actor");
            renderer.DestroyTarget(target);
            Console.WriteLine("Managed rendering checks passed."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally
        {
            if (window != 0) DestroyWindow(window);
            if (File.Exists(bmp)) File.Delete(bmp);
            if (File.Exists(obj)) File.Delete(obj);
            if (File.Exists(hdr)) File.Delete(hdr);
            if (File.Exists(badHdr)) File.Delete(badHdr);
            if (File.Exists(legacyHdr)) File.Delete(legacyHdr);
            if (File.Exists(exr)) File.Delete(exr);
            foreach (string path in exrFiles) if (File.Exists(path)) File.Delete(path);
            Directory.Delete(temp);
        }
    }
}
