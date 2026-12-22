using System.Collections;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Rendering;
using LuoPlayer;

internal static class Program
{
    private const int Width=480, Height=320, TargetSize=240;
    private static readonly Vector2 Design=new(1600,900);
    private static readonly Vector4 SpriteRect=new(.05f,.1f,.85f,.75f);
    private static readonly Vector4 SpriteColor=new(.12f,.65f,.32f,.8f);
    private static readonly Vector4 SpriteClip=new(.2f,.15f,.45f,.5f);
    private static readonly Vector4 Corners=new(.3f,.9f,.7f,.2f);
    private static readonly Vector4 TextRect=new(.08f,.2f,.84f,.55f);
    private static readonly Vector4 TextClip=new(.5f,.2f,.18f,.6f);
    private static readonly Vector3[] Probe=Enumerable.Range(0,9)
        .Select(i=>i==3 ? new Vector3(.6f,.08f,.16f) : Vector3.Zero).ToArray();

    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,
        int x,int y,int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hwnd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Readback(nint renderer,uint target,nint data,nuint capacity);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int ArmMain(nint renderer);

    private sealed class NoPhysics : IPhysicsWorld
    {
        public uint AddBody(ColliderSpec s,Vector3 p,Quaternion r,Vector3 scale,uint entity) => throw new NotSupportedException();
        public void Remove(uint body) => throw new NotSupportedException();
        public void SetPose(uint body,Vector3 p,Quaternion r) => throw new NotSupportedException();
        public BodyPose GetPose(uint body) => throw new NotSupportedException();
        public void SetVelocity(uint body,Vector3 v) => throw new NotSupportedException();
        public Vector3 GetVelocity(uint body) => throw new NotSupportedException();
        public void SetGravity(Vector3 v) => throw new NotSupportedException();
        public void Step(float dt) => throw new NotSupportedException();
        public PhysicsHit? Raycast(Vector3 p,Vector3 d,uint mask=uint.MaxValue,uint ignore=0,bool sensors=false) => throw new NotSupportedException();
        public PhysicsHit? SweepBox(Vector3 p,Vector3 h,Quaternion r,Vector3 d,uint mask=uint.MaxValue,uint ignore=0,bool sensors=false) => throw new NotSupportedException();
        public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 p,Vector3 h,Quaternion r,uint mask=uint.MaxValue,uint ignore=0,bool sensors=false) => throw new NotSupportedException();
        public void Dispose() { }
    }
    private sealed class NoSaves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key,T value) { }
    }
    private static T Field<T>(object value,string name) =>
        (T)(value.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)?.GetValue(value)
            ?? throw new MissingFieldException(value.GetType().FullName,name));

    private static PropertyInfo Property(Type type,string name) =>
        type.GetProperty(name) ?? throw new MissingMemberException(type.FullName,name);
    private static void Set(object target,string name,object? value)
    {
        var property=Property(target.GetType(),name);
        var type=Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (value is int number && type.IsEnum) value=Enum.ToObject(type,number);
        property.SetValue(target,value);
    }
    private static void Add(object owner,string name,Dictionary<string,object?> values)
    {
        var property=Property(owner.GetType(),name);
        var list=(IList)property.GetValue(owner)!;
        var type=property.PropertyType.GetGenericArguments()[0];
        object item=type.IsValueType ? Activator.CreateInstance(type)! : RuntimeHelpers.GetUninitializedObject(type);
        foreach (var (key,value) in values) Set(item,key,value);
        list.Add(item);
    }
    private static List<string> MissingContract()
    {
        var missing=new List<string>();
        void Need(Type type,params string[] names)
        {
            foreach (string name in names)
                if (type.GetProperty(name) is null) missing.Add(type.Name+"."+name);
        }
        Need(typeof(SceneRenderFeatures),"AmbientProbe","ScreenSprites","ScreenTexts");
        Need(typeof(SceneRenderView),"MatchMainViewportAspect");
        Need(typeof(CameraState),"OrthographicSize");
        Need(typeof(ScenePostProcess),"FastApproximateAntialiasing","Dithering","BloomFilter");
        foreach (string name in new[] {"ScreenSprites","ScreenTexts"})
        {
            var property=typeof(SceneRenderFeatures).GetProperty(name);
            if (property is null) continue;
            var type=property.PropertyType.GetGenericArguments().Single();
            if (name=="ScreenSprites")
                Need(type,"Rect","Color","Texture","Uv","DesignSize","CornerOpacity","FadeOutsideDesign","ClipRect");
            else
                Need(type,"Text","Rect","Color","FontSize","FontFile","FontFamily","Bold","Horizontal",
                    "Vertical","DesignSize","BaselineOffsetEm","Layout","ClipRect");
        }
        return missing;
    }
    private static void CheckClear()
    {
        var features=new SceneRenderFeatures();
        Set(features,"AmbientProbe",Probe);
        Add(features,"ScreenSprites",new() { ["Rect"]=Sprite.Rect,["Color"]=Sprite.Color });
        Add(features,"ScreenTexts",new() { ["Text"]=Text.Text });
        features.HiddenObjects.Add(1); features.Clear();
        if (PropertyValue(features,"AmbientProbe") is not null ||
            ((IList)PropertyValue(features,"ScreenSprites")!).Count!=0 ||
            ((IList)PropertyValue(features,"ScreenTexts")!).Count!=0 || features.HiddenObjects.Count!=0)
            throw new InvalidOperationException("Render features were not cleared.");
        Console.WriteLine("Feature clearing passed.");
    }
    private static object? PropertyValue(object value,string name) => Property(value.GetType(),name).GetValue(value);
    private static GameContext Context()
    {
        var level=new LevelData { ClearColor=new(.025f,.04f,.07f,1), Ambient=new(.22f) };
        level.Objects.Add(new SceneObject { Id=1,Mesh="cube",Position=new(0,0,4),
            Rotation=Quaternion.CreateFromYawPitchRoll(.45f,.24f,.12f),Scale=new(1.4f,1.1f,1),
            Material=new LitMaterial { BaseColor=new(.5f,.32f,.16f,1),Emission=new(1.8f,.4f,.1f) } });
        return new GameContext { Physics=new NoPhysics(),Level=level,Bodies=new Dictionary<uint,uint>(),
            Saves=new NoSaves(),RequestLevel=_=>{},RequestExit=()=>{} };
    }
    private static byte[] Read(Readback read,nint handle,uint target,int width=TargetSize,int height=TargetSize)
    {
        byte[] pixels=new byte[width*height*4];
        unsafe
        {
            fixed (byte* p=pixels)
                if (read(handle,target,(nint)p,(nuint)pixels.Length)!=1)
                    throw new InvalidOperationException("GPU readback failed.");
        }
        return pixels;
    }
    private static (int Max,int Changed) Difference(byte[] a,byte[] b)
    {
        int max=0,changed=0;
        for (int i=0;i<a.Length;i+=4)
        {
            bool different=false;
            for (int c=0;c<4;c++)
            {
                int delta=Math.Abs(a[i+c]-b[i+c]);
                max=Math.Max(max,delta); different |= delta!=0;
            }
            if (different) changed++;
        }
        return (max,changed);
    }
    private static readonly ScreenSprite Sprite=new(SpriteRect,SpriteColor,Uv:new(0,0,1,1),
        DesignSize:Design,CornerOpacity:Corners,ClipRect:SpriteClip);
    private static readonly ScreenText Text=new("Bridge 0123",TextRect,Vector4.One,54,
        FontFamily:"Arial",Bold:true,Horizontal:ScreenTextAlign.Center,Vertical:ScreenTextAlign.Center,
        DesignSize:Design,BaselineOffsetEm:.04f,Layout:ScreenTextLayout.Midline,ClipRect:TextClip);

    private static byte[] Check(string name,RendererBridge bridge,Readback read,ArmMain arm,string root,byte[]? baseline,bool main=false)
    {
        bool probe=name is "probe" or "combined";
        bool fxaa=name is "fxaa" or "combined";
        bool dither=name is "dither" or "combined";
        bool bloom=name is "bloom" or "combined";
        bool aspect=name is "viewport" or "combined";
        bool ortho=name is "orthographic" or "combined";
        bool overlay=name=="overlay-orthographic";
        bool bleed=name=="bleed";
        bool sprite=name is "sprite" or "bleed" or "combined";
        ScreenSprite selectedSprite=bleed ? Sprite with { Rect=new(0,0,1,1),CornerOpacity=null,FadeOutsideDesign=true,ClipRect=null } : Sprite;
        bool text=name is "text" or "combined";
        var context=Context();
        var view=new SceneRenderView { Target="parity",Level=context.Level,Camera=context.Camera };
        if (!main)
        {
            context.Rendering.Targets.Add(new("parity",TargetSize,TargetSize));
            context.Rendering.Views.Add(view);
        }
        var features=main ? context.Rendering.Main : view.Features;
        if (probe) Set(features,"AmbientProbe",Probe);
        if (aspect && !main) Set(view,"MatchMainViewportAspect",true);
        if (ortho) Set(context.Camera,"OrthographicSize",3f);
        var overlayCamera=new CameraState { Position=new(.3f,.2f,0) };
        var overlayObject=new SceneObject { Id=2,Mesh="cube",Position=new(1.5f,0,4),Scale=new(.6f),
            Material=new LitMaterial { BaseColor=new(.15f,.7f,.35f,1) } };
        if (overlay)
        {
            Set(overlayCamera,"OrthographicSize",3f);
            features.Overlays.Add(new SceneOverlay(overlayObject,overlayCamera,true));
        }
        if (sprite) Add(features,"ScreenSprites",new() {
            ["Rect"]=selectedSprite.Rect,["Color"]=selectedSprite.Color,["Texture"]=selectedSprite.Texture,["Uv"]=selectedSprite.Uv,
            ["DesignSize"]=selectedSprite.DesignSize,["CornerOpacity"]=selectedSprite.CornerOpacity,
            ["FadeOutsideDesign"]=selectedSprite.FadeOutsideDesign,["ClipRect"]=selectedSprite.ClipRect });
        if (text) Add(features,"ScreenTexts",new() {
            ["Text"]=Text.Text,["Rect"]=Text.Rect,["Color"]=Text.Color,["FontSize"]=Text.FontSize,
            ["FontFile"]=Text.FontFile,["FontFamily"]=Text.FontFamily,["Bold"]=Text.Bold,
            ["Horizontal"]=(int)Text.Horizontal,["Vertical"]=(int)Text.Vertical,["DesignSize"]=Text.DesignSize,
            ["BaselineOffsetEm"]=Text.BaselineOffsetEm,["Layout"]=(int)Text.Layout,["ClipRect"]=Text.ClipRect });
        if (fxaa || dither || bloom)
        {
            object post=new ScenePostProcess(0,bloom ? .6f : 0,.7f,0,false);
            Set(post,"FastApproximateAntialiasing",fxaa); Set(post,"Dithering",dither);
            Set(post,"BloomFilter",bloom ? 1 : 0);
            if (main) context.Rendering.PostProcess=(ScenePostProcess)post;
            else view.PostProcess=(ScenePostProcess)post;
        }
        var renderer=Field<Renderer>(bridge,"renderer");
        nint handle=Field<nint>(renderer,"handle");
        if (main && arm(handle)!=1) throw new InvalidOperationException("Cannot arm main capture.");
        bridge.Render(context,root);
        uint target=main ? 0 : Field<Dictionary<string,(int Width,int Height,uint Id)>>(bridge,"targets")["parity"].Id;
        byte[] ReadFrame() => main ? Read(read,handle,0,Width,Height) : Read(read,handle,target);
        byte[] Direct(RenderOptions? options=null)
        {
            renderer.RenderView(context.Level,context.Camera,root,target,options:options);
            if (main)
            {
                if (arm(handle)!=1) throw new InvalidOperationException("Cannot arm direct capture.");
                renderer.Present();
            }
            return ReadFrame();
        }
        byte[] actual=ReadFrame();
        renderer.SetPostProcess(null);
        if (fxaa || dither || bloom)
            renderer.SetPostProcess(new PostSettings(0,bloom ? .6f : 0,.7f,0,false,
                bloom ? BloomFilter.UrpGaussian : BloomFilter.SourceAlpha,fxaa,dither));
        byte[] expected=Direct(new RenderOptions {
            AmbientProbe=probe ? Probe : null,MatchMainViewportAspect=aspect,OrthographicSize=ortho ? 3f : null,
            ScreenSprites=sprite ? [selectedSprite] : null,ScreenTexts=text ? [Text] : null,
            Overlays=overlay ? [new OverlayObject(overlayObject,overlayCamera,true,3f)] : null });
        if (name=="bloom")
        {
            renderer.SetPostProcess(new PostSettings(0,.6f,.7f,0,false,BloomFilter.SourceAlpha));
            byte[] otherFilter=Direct();
            int filterPixels=Difference(expected,otherFilter).Changed;
            Console.WriteLine($"bloom: filter comparison pixels={filterPixels}");
            if (filterPixels==0) throw new InvalidOperationException("Bloom fixture does not distinguish filters.");
        }
        if (name is "fxaa" or "dither" or "sprite" or "bleed" or "text")
        {
            RenderOptions alternative=new();
            if (name=="fxaa" || name=="dither")
                renderer.SetPostProcess(new PostSettings(0,0,.7f,0,false));
            if (name=="sprite") alternative=new() { ScreenSprites=[Sprite with { ClipRect=null }] };
            if (name=="bleed") alternative=new() { ScreenSprites=[selectedSprite with { FadeOutsideDesign=false }] };
            if (name=="text") alternative=new() { ScreenTexts=[Text with { ClipRect=null }] };
            int fixturePixels=Difference(expected,Direct(alternative)).Changed;
            Console.WriteLine($"{name}: isolated effect pixels={fixturePixels}");
            if (fixturePixels==0) throw new InvalidOperationException(name+" fixture does not exercise the effect.");
        }
        renderer.SetPostProcess(null);
        typeof(RendererBridge).GetField("currentPost",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(bridge,null);
        var diff=Difference(actual,expected);
        int effect=baseline is null ? 0 : Difference(expected,baseline).Changed;
        string label=main ? "main/"+name : name;
        Console.WriteLine($"{label}: bridge/reference max={diff.Max}, changed={diff.Changed}, effect pixels={effect}");
        if (diff.Changed!=0) throw new InvalidOperationException(label+" bridge differs from direct rendering.");
        if (baseline is not null && effect==0) throw new InvalidOperationException(name+" did not exercise the effect.");
        return expected;
    }
    private static int Main(string[] args)
    {
        if (args.Length!=2) { Console.Error.WriteLine("Usage: BridgeParity <shaders> <capture native DLL>"); return 2; }
        nint window=0;
        try
        {
            string shaders=Path.GetFullPath(args[0]);
            string root=Path.GetFullPath(Path.Combine(shaders,"..",".."));
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shaders,"Lit.hlsl"));
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name,assembly,path)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            var arm=Marshal.GetDelegateForFunctionPointer<ArmMain>(NativeLibrary.GetExport(module,"LuoCaptureArmMainReadback"));
            window=CreateWindowExW(0,"STATIC","Luo bridge test",0x00cf0000,0,0,Width,Height,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Hidden window creation failed.");
            using var bridge=new RendererBridge(window,Width,Height);
            byte[] baseline=Check("baseline",bridge,read,arm,root,null);
            byte[] mainBaseline=Check("baseline",bridge,read,arm,root,null,true);
            var missing=MissingContract();
            if (missing.Count!=0)
            {
                Console.Error.WriteLine("Shared rendering contract is incomplete: "+string.Join(", ",missing));
                return 3;
            }
            CheckClear();
            foreach (string name in new[] {"probe","fxaa","dither","bloom","viewport","orthographic","overlay-orthographic","sprite","bleed","text","combined"})
                Check(name,bridge,read,arm,root,baseline);
            foreach (string name in new[] {"probe","fxaa","dither","bloom","orthographic","overlay-orthographic","sprite","bleed","text","combined"})
                Check(name,bridge,read,arm,root,mainBaseline,true);
            Console.WriteLine("Production bridge GPU parity passed.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
