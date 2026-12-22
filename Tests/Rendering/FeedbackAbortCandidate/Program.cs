using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    static void Check(bool ok,string message) { if(!ok) throw new InvalidOperationException(message); }
    static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    static void Reject<T>(Action action,string message) where T:Exception
    {
        try { action(); } catch(T) { return; }
        throw new InvalidOperationException(message);
    }
    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            Check(args.Length==3,"Expected package, new output directory and native candidate.");
            string package=Path.GetFullPath(args[0]), root=Path.GetFullPath(args[1]);
            Check(!Directory.Exists(root),"Output exists."); Directory.CreateDirectory(root);
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[2]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,_,_)=>n=="LuoNative"?lib:0);
            window=CreateWindowExW(0,"STATIC","Synthetic target lifecycle",0,0,0,256,256,0,0,0,0);
            Check(window!=0,"Hidden window creation failed.");
            using var renderer=new Renderer(window,256,256,Path.Combine(package,"Shaders","Lit.hlsl")) { VSync=false };
            var camera=new CameraState {Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100};
            var source=new LevelData {ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial {BaseColor=new(1,0,0,1),DoubleSided=true}}]};
            var display=new LevelData {ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=2,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial {BaseColor=Vector4.One,BaseTexture="display",DoubleSided=true}}]};
            var sourceOptions=new RenderOptions {UnlitObjects=new HashSet<uint>{1}};
            var displayOptions=new RenderOptions {UnlitObjects=new HashSet<uint>{2}};
            byte[] MainFrame()
            {
                renderer.RenderView(display,camera,root,options:displayOptions);
                return renderer.ReadMainFrame().Rgba.ToArray();
            }
            uint a=renderer.CreateTarget(128,128), b=renderer.CreateTarget(128,128);
            Check(a!=b,"Target handles must differ.");
            renderer.BindTarget("display",a); renderer.BindTarget("old-alias",a);
            renderer.RenderView(source,camera,root,a,options:sourceOptions);
            source.Objects[0].Material.BaseColor=new(0,1,0,1);
            renderer.RenderView(source,camera,root,b,options:sourceOptions);
            byte[] red=MainFrame();
            renderer.BindTarget("display",b);
            byte[] green=MainFrame();
            int changed=0;
            for(int i=0;i<red.Length;i+=4)
                if(Math.Max(Math.Abs(red[i]-green[i]),Math.Max(Math.Abs(red[i+1]-green[i+1]),Math.Abs(red[i+2]-green[i+2])))>8) changed++;
            Check(changed>100,"Rebinding did not change the displayed target.");
            renderer.BindTarget("display",a);
            Check(MainFrame().SequenceEqual(red),"Rebinding did not restore the first target.");
            renderer.BindTarget("display",b);
            var invalid=new LevelData {ClearColor=new(0,0,0,1),Objects=[source.Objects[0],display.Objects[0]]};
            var invalidOptions=new RenderOptions {UnlitObjects=new HashSet<uint>{1,2}};
            Reject<InvalidOperationException>(()=>renderer.RenderView(invalid,camera,root,b,options:invalidOptions),"Feedback was accepted.");
            // Ending a rejected frame may clear its destination. Restore it explicitly.
            bool feedbackChangedTarget=!MainFrame().SequenceEqual(green);
            Check(!feedbackChangedTarget,"Rejected feedback changed the target.");
            renderer.RenderView(source,camera,root,b,options:sourceOptions);
            Check(MainFrame().SequenceEqual(green),"Redrawing after rejected feedback did not restore the target.");
            Reject<InvalidOperationException>(()=>renderer.CreateTarget(0,128),"Invalid target size was accepted.");
            renderer.DestroyTarget(a);
            Reject<ArgumentException>(()=>renderer.BindTarget("stale",a),"Stale target binding was accepted.");
            Reject<ArgumentException>(()=>renderer.DestroyTarget(a),"Double destruction was accepted.");
            Reject<ArgumentException>(()=>renderer.RenderView(source,camera,root,a,options:sourceOptions),"Stale target rendering was accepted.");
            display.Objects[0].Material.BaseTexture="old-alias";
            Reject<InvalidDataException>(()=>MainFrame(),"Destroyed target alias remained bound.");
            display.Objects[0].Material.BaseTexture="display";
            Check(MainFrame().SequenceEqual(green),"Destroying another target changed the remaining target.");
            renderer.Resize(192,128);
            Check(MainFrame().Length==192*128*4,"Main view resize failed.");
            renderer.RenderView(source,camera,root,b,options:sourceOptions);
            renderer.Resize(256,256);
            Check(MainFrame().SequenceEqual(green),"Resize changed the remaining target.");
            renderer.DestroyTarget(b);
            var result=new {passed=true,syntheticOnly=true,changedPixels=changed,feedbackRejected=true,feedbackChangedTarget,
                staleHandlesRejected=true,aliasesRemoved=true,resizePreservedTarget=true,
                redSha256=Hash(red),greenSha256=Hash(green)};
            File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Published render target lifecycle checks passed."); return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
