using System.Drawing;
using System.Drawing.Imaging;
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
    private const int Width=960, Height=540;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,
        int width,int height,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Arm(nint renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Read(nint renderer,uint target,nint destination,nuint size);
    private sealed class EmptySaves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key,T value) { }
    }
    private static T Field<T>(object obj,string name) =>
        (T)(obj.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)?.GetValue(obj)
            ?? throw new MissingFieldException(name));
    private static void Save(string path,byte[] rgba)
    {
        byte[] bgra=(byte[])rgba.Clone();
        for(int i=0;i<bgra.Length;i+=4) (bgra[i],bgra[i+2])=(bgra[i+2],bgra[i]);
        using var bitmap=new Bitmap(Width,Height,PixelFormat.Format32bppArgb);
        var bits=bitmap.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        try
        {
            if(bits.Stride!=Width*4) throw new InvalidOperationException("Unexpected bitmap stride.");
            Marshal.Copy(bgra,0,bits.Scan0,bgra.Length);
        }
        finally { bitmap.UnlockBits(bits); }
        bitmap.Save(path,ImageFormat.Png);
    }
    private static unsafe byte[] Capture(RendererBridge bridge,GameSession game,Arm arm,Read read,nint handle)
    {
        if(arm(handle)!=1) throw new InvalidOperationException("Could not arm GPU readback.");
        bridge.Render(game.Context,game.Project.Root);
        byte[] pixels=new byte[Width*Height*4];
        fixed(byte* p=pixels)
            if(read(handle,0,(nint)p,(nuint)pixels.Length)!=1) throw new InvalidOperationException("GPU readback failed.");
        return pixels;
    }
    private static int BrightPixels(byte[] rgba)
    {
        int count=0;
        for(int i=0;i<rgba.Length;i+=4)
            if(Math.Max(rgba[i],Math.Max(rgba[i+1],rgba[i+2]))>32) count++;
        return count;
    }
    private static int ChangedPixels(byte[] a,byte[] b)
    {
        int count=0;
        for(int i=0;i<a.Length;i+=4)
            if(Math.Max(Math.Abs(a[i]-b[i]),Math.Max(Math.Abs(a[i+1]-b[i+1]),Math.Abs(a[i+2]-b[i+2])))>12) count++;
        return count;
    }
    private static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    private static int Main(string[] args)
    {
        if(args.Length!=3)
        {
            Console.Error.WriteLine("Usage: ProductionMenuProbe <project.luoproject> <capture-native.dll> <new-output-directory>");
            return 2;
        }
        nint window=0;
        try
        {
            string project=Path.GetFullPath(args[0]), capture=Path.GetFullPath(args[1]), output=Path.GetFullPath(args[2]);
            if(Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Output directory must be new or empty.");
            Directory.CreateDirectory(output);
            nint library=NativeLibrary.Load(capture);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,assembly,path)=>name=="LuoNative" ? library : 0);
            var arm=Marshal.GetDelegateForFunctionPointer<Arm>(NativeLibrary.GetExport(library,"LuoCaptureArmMainReadback"));
            var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(library,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","LuoEngine production UI capture",0x00cf0000,0,0,Width,Height,0,0,0,0);
            if(window==0) throw new InvalidOperationException("Hidden window creation failed.");
            using var game=new GameSession(ProjectFile.Open(project),saves:new EmptySaves(),log:_=>{});
            using var bridge=new RendererBridge(window,Width,Height);
            var presentation=new ScreenPresentation { Width=Width,Height=Height,
                MeasureText=(text,size,file,bold)=>bridge.MeasureText(text,size,file,bold,game.Project.Root) };
            nint handle=Field<nint>(Field<Renderer>(bridge,"renderer"),"handle");
            var results=new List<object>();
            var failures=new List<string>();
            byte[] Inspect(string name,bool requireArtwork=false)
            {
                presentation.Reset();
                game.Context.Presentation=presentation;
                game.Update(1f);
                var context=game.Context;
                var features=context.Rendering.Main;
                byte[] pixels=Capture(bridge,game,arm,read,handle);
                int bright=BrightPixels(pixels);
                Save(Path.Combine(output,name+".png"),pixels);
                var texts=features.ScreenTexts.ToArray();
                var sprites=features.ScreenSprites.ToArray();
                int textPixels=0,spritePixels=0;
                try
                {
                    features.ScreenTexts.Clear();
                    textPixels=ChangedPixels(pixels,Capture(bridge,game,arm,read,handle));
                    features.ScreenTexts.AddRange(texts);
                    if(sprites.Length>0)
                    {
                        features.ScreenSprites.Clear();
                        spritePixels=ChangedPixels(pixels,Capture(bridge,game,arm,read,handle));
                    }
                }
                finally
                {
                    features.ScreenTexts.Clear(); features.ScreenTexts.AddRange(texts);
                    features.ScreenSprites.Clear(); features.ScreenSprites.AddRange(sprites);
                }
                results.Add(new { name,level=context.Level.Id,objects=context.Level.Objects.Count,
                    overlay=context.Overlay.Visible,overlayButtons=context.Overlay.Buttons.Count,
                    sprites=sprites.Length,texts=texts.Select(t=>t.Text).ToArray(),
                    brightPixels=bright,textChangedPixels=textPixels,spriteChangedPixels=spritePixels,pixelSha256=Hash(pixels) });
                if(texts.Length==0) failures.Add(name+": no production screen text.");
                if(textPixels<100) failures.Add(name+": screen text did not contribute at least 100 GPU pixels.");
                if(requireArtwork && sprites.Length==0) failures.Add(name+": no production screen sprites.");
                if(requireArtwork && spritePixels<Width*Height/100) failures.Add(name+": artwork did not contribute at least 1% of GPU pixels.");
                if(spritePixels<100) failures.Add(name+": screen sprites did not contribute at least 100 GPU pixels.");
                if(!presentation.Enabled) failures.Add(name+": production presentation is disabled.");
                string? expected=name switch {
                    "home" or "home-return" => "章节选择", "chapters" => "关卡选择", "settings" => "游戏设置",
                    _ => null };
                if(expected!=null && !texts.Any(t=>t.Text==expected)) failures.Add(name+": expected page title missing.");
                if(bright<Width*Height/100) failures.Add(name+": fewer than 1% visible pixels.");
                return pixels;
            }
            byte[] home=Inspect("home",true);
            void Key(string key)
            {
                if(presentation.KeyDown?.Invoke(key)!=true)
                    throw new InvalidOperationException("Production presentation key was not handled: "+key);
            }
            if(presentation.PointerClick==null) throw new InvalidOperationException("Home pointer input missing.");
            presentation.PointerClick(new(200f/1672,280f/941));
            byte[] chapters=Inspect("chapters");
            if(Hash(home)==Hash(chapters)) failures.Add("Chapters and home have identical GPU output.");
            game.Command("pause");
            Inspect("home-return");
            Key("Down"); Key("Down"); Key("Down"); Key("Enter");
            byte[] settings=Inspect("settings");
            if(Hash(home)==Hash(settings)) failures.Add("Settings and home have identical GPU output.");
            game.Context.RequestLevel("test.coordinate.start");
            if(!game.ApplyPendingLevel()) throw new InvalidOperationException("Gameplay level failed to load.");
            Inspect("gameplay-hud");
            var report=new { method="GameSession -> RendererBridge -> native GPU main-target readback",
                width=Width,height=Height,results,failures };
            File.WriteAllText(Path.Combine(output,"report.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine(JsonSerializer.Serialize(report,new JsonSerializerOptions { WriteIndented=true }));
            return failures.Count==0 ? 0 : 3;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
