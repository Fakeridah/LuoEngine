using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;

internal static class Program
{
    const int Width=640, Height=360;
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    sealed class Saves : ISaveStore
    {
        public readonly Dictionary<string,string> Values=new(StringComparer.Ordinal);
        public T? Read<T>(string key) => Values.TryGetValue(key,out var value)
            ? JsonSerializer.Deserialize<T>(value,LuoJson.Options) : default;
        public void Write<T>(string key,T value) => Values[key]=JsonSerializer.Serialize(value,LuoJson.Options);
    }
    sealed record Setting(string Name,int Shadow,int Scale,int Upscale,SceneAntialiasingMode Aa);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,
        int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)] static extern bool DestroyWindow(nint window);
    static T Field<T>(object obj,string name) => (T)(obj.GetType().GetField(name,Private)?.GetValue(obj)
        ?? throw new MissingFieldException(obj.GetType().FullName,name));
    static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    static void Set(object obj,string name,object value) =>
        (obj.GetType().GetProperty(name) ?? throw new MissingMemberException(name)).SetValue(obj,value);
    static void Apply(object module,GameContext context,Setting setting)
    {
        var type=module.GetType();
        var settings=type.GetProperty("Settings")?.GetValue(module) ?? throw new MissingMemberException("Settings");
        var copy=settings.GetType().GetMethod("Copy",Private)?.Invoke(settings,null) ?? throw new MissingMethodException("Copy");
        Set(copy,"ShadowQuality",setting.Shadow); Set(copy,"RenderScalePercent",setting.Scale);
        Set(copy,"UpscalingMode",setting.Upscale); Set(copy,"AntialiasingMode",setting.Aa);
        type.GetField("settingsDraft",Private)?.SetValue(module,copy);
        var commit=type.GetMethod("CommitSettingsDraft",Private) ?? throw new MissingMethodException("CommitSettingsDraft");
        if (commit.Invoke(module,[context]) is not true) throw new InvalidOperationException("Settings commit failed");
    }
    static void CheckPlan(SceneRenderPlan plan,Setting setting)
    {
        var expectedUpscale=(SceneUpscalingMode)setting.Upscale;
        if (plan.ShadowResolution!=(1024<<setting.Shadow) || plan.RenderScalePercent!=setting.Scale ||
            plan.Upscaling!=expectedUpscale || plan.PostProcess?.Antialiasing!=setting.Aa)
            throw new InvalidOperationException("Unexpected rendering plan for "+setting.Name);
    }
    static FrameImage Capture(RendererBridge bridge,GameContext context,string root,string path,int frames)
    {
        context.Overlay.Clear(); context.HudLines.Clear();
        context.Rendering.Main.ScreenSprites.Clear(); context.Rendering.Main.ScreenTexts.Clear();
        FrameImage? image=null; Exception? failure=null;
        for (int i=0;i<frames;i++)
        {
            if (i==frames-1) context.FrameCaptures.Request(f=>image=f,e=>failure=e);
            bridge.Render(context,root);
        }
        if (failure is not null) throw new InvalidOperationException("Capture failed",failure);
        if (image is null || image.Width!=Width || image.Height!=Height) throw new InvalidOperationException("Missing frame");
        using var file=File.Create(path); image.WritePng(file);
        return image;
    }
    static double MeanDifference(FrameImage a,FrameImage b)
    {
        var x=a.Rgba.Span; var y=b.Rgba.Span; long sum=0;
        for(int i=0;i<x.Length;i++) if(i%4!=3) sum+=Math.Abs(x[i]-y[i]);
        return sum/(Width*Height*3.0*255);
    }
    static int Main(string[] args)
    {
        if(args.Length!=4) {Console.Error.WriteLine("project native shaders output"); return 2;}
        nint window=0;
        try
        {
            var project=ProjectFile.Open(args[0]); string native=Path.GetFullPath(args[1]);
            string shaders=Path.GetFullPath(args[2]), output=Path.GetFullPath(args[3]);
            Directory.CreateDirectory(output);
            nint lib=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(shaders,"Lit.hlsl"));
            window=CreateWindowExW(0,"STATIC","Luo graphics settings audit",0x00cf0000,0,0,Width,Height,0,0,0,0);
            if(window==0) throw new InvalidOperationException("Hidden window creation failed");
            using var bridge=new RendererBridge(window,Width,Height);
            var saves=new Saves();
            using var game=new GameSession(project,"luo.first-level",saves,_=>{});
            game.Update(0);
            var module=Field<object>(game,"module"); var context=game.Context;
            Setting[] settings=[new("off",2,100,0,SceneAntialiasingMode.Off),
                new("fxaa",1,75,1,SceneAntialiasingMode.Fxaa),new("smaa",0,50,0,SceneAntialiasingMode.Smaa),
                new("temporal",0,50,2,SceneAntialiasingMode.Taa),new("temporal-full",1,100,2,SceneAntialiasingMode.Taa),
                new("restored",2,100,0,SceneAntialiasingMode.Off)];
            var frames=new List<FrameImage>(); var results=new List<object>();
            foreach(var s in settings)
            {
                Apply(module,context,s); CheckPlan(context.Rendering,s);
                using var saved=JsonDocument.Parse(saves.Values["luo.settings.v1"]);
                var json=saved.RootElement;
                if(json.GetProperty("shadowQuality").GetInt32()!=s.Shadow || json.GetProperty("renderScalePercent").GetInt32()!=s.Scale ||
                    json.GetProperty("upscalingMode").GetInt32()!=s.Upscale || json.GetProperty("antialiasingMode").GetString()!=s.Aa.ToString())
                    throw new InvalidOperationException("Saved settings mismatch: "+s.Name);
                string file=Path.Combine(output,s.Name+".png");
                var frame=Capture(bridge,context,project.Root,file,8); frames.Add(frame);
                results.Add(new {s.Name,s.Shadow,s.Scale,s.Upscale,aa=s.Aa.ToString(),sha256=Sha(file),
                    meanDifferenceFromFirst=MeanDifference(frames[0],frame)});
            }
            using var reloaded=new GameSession(project,"luo.first-level",saves,_=>{});
            CheckPlan(reloaded.Context.Rendering,settings[^1]);
            if(MeanDifference(frames[0],frames[2])<=0) throw new InvalidOperationException("Expected scaled view to differ");
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new {
                scope="Actual settings commit, in-memory persistence, production bridge and published native library",
                nativeSha256=Sha(native),framesPerSetting=8,results,reloaded=true},new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Six settings commits, GPU captures and reload passed"); return 0;
        }
        catch(Exception error) {Console.Error.WriteLine(error); return 1;}
        finally {if(window!=0) DestroyWindow(window);}
    }
}
