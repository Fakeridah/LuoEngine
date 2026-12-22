using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using Luo.Gameplay.Tests;
using LuoPlayer;

internal static class Program
{
    const int W=256,H=256;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Arm(nint renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Read(nint renderer,uint target,nint data,nuint size);
    sealed class Saves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key,T value) { }
    }
    static T Field<T>(object o,string name) => (T)(o.GetType().GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)
        ?.GetValue(o) ?? throw new MissingFieldException(name));
    static void Check(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    static unsafe int Main(string[] args)
    {
        if(args.Length!=3) throw new ArgumentException("native capture, shaders, fixture directory");
        string output=Path.GetFullPath(args[2]);
        nint lib=NativeLibrary.Load(Path.GetFullPath(args[0]));
        NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
        var arm=Marshal.GetDelegateForFunctionPointer<Arm>(NativeLibrary.GetExport(lib,"LuoCaptureArmMainReadback"));
        var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib,"LuoCaptureReadback"));
        Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(Path.GetFullPath(args[1]),"Lit.hlsl"));
        nint window=CreateWindowExW(0,"STATIC","Luo bridge anisotropy",0x00cf0000,0,0,W,H,0,0,0,0);
        Check(window!=0,"Hidden window");
        try
        {
            using var world=new BoxTestWorld();
            var level=new LevelData { ClearColor=new(0,0,0,1), Objects=[new SceneObject {
                Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial { BaseColor=Vector4.One,BaseTexture="stripes.png",DoubleSided=true } }] };
            var context=new GameContext { Physics=world,Level=level,Bodies=new Dictionary<uint,uint>(),
                Saves=new Saves(),RequestLevel=_=>{},RequestExit=()=>{} };
            context.Camera.Position=new(0,1.2f,-6); context.Camera.Rotation=Quaternion.Identity;
            context.Camera.VerticalFov=60;context.Camera.Near=.1f;context.Camera.Far=100;
            context.Rendering.Main.UnlitObjects.Add(1);
            context.Rendering.TextureAnisotropy["stripes.png"]=16;
            using var bridge=new RendererBridge(window,W,H);
            var renderer=Field<Renderer>(bridge,"renderer"); nint handle=Field<nint>(renderer,"handle");
            byte[] Capture()
            {
                Check(arm(handle)==1,"Arm");
                bridge.Render(context,output);
                byte[] bytes=new byte[W*H*4];
                fixed(byte* p=bytes) Check(read(handle,0,(nint)p,(nuint)bytes.Length)==1,"Readback");
                return bytes;
            }
            context.Rendering.AnisotropicFiltering=false; byte[] disabled=Capture();
            context.Rendering.AnisotropicFiltering=true; byte[] enabled=Capture();
            Check(!disabled.SequenceEqual(enabled),"Filtering switch did not reach GPU");
            context.Rendering.TextureAnisotropy.Clear(); byte[] cleared=Capture();
            Check(disabled.SequenceEqual(cleared),"Removed metadata did not reset to level 1");
            context.Rendering.TextureAnisotropy["stripes.png"]=16;
            Check(enabled.SequenceEqual(Capture()),"Restored metadata differs");
            context.Rendering.Clear();
            Check(context.Rendering.AnisotropicFiltering && context.Rendering.TextureAnisotropy.Count==0,"Plan reset");
            int changed=0;for(int i=0;i<disabled.Length;i+=4)
                if(Math.Max(Math.Abs(disabled[i]-enabled[i]),Math.Max(Math.Abs(disabled[i+1]-enabled[i+1]),Math.Abs(disabled[i+2]-enabled[i+2])))>8) changed++;
            Check(changed>100,"Too few changed pixels");
            Console.WriteLine(JsonSerializer.Serialize(new {pixelsOver8=changed,toggle=true,metadataReset=true,planReset=true}));
            return 0;
        }
        finally { DestroyWindow(window); }
    }
}
