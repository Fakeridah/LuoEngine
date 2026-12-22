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
    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            Check(args.Length==2,"Expected package and new output directory.");
            string package=Path.GetFullPath(args[0]),root=Path.GetFullPath(args[1]);
            Check(!Directory.Exists(root),"Output exists."); Directory.CreateDirectory(root);
            var pixels=new byte[64*64*4];
            for(int y=0;y<64;y++) for(int x=0;x<64;x++)
            {
                int i=(y*64+x)*4; byte c=((x/4+y/8)&1)==0?(byte)255:(byte)0;
                pixels[i]=pixels[i+1]=pixels[i+2]=c; pixels[i+3]=255;
            }
            using(var stream=File.Create(Path.Combine(root,"valid.png"))) new FrameImage(64,64,pixels).WritePng(stream);
            nint lib=NativeLibrary.Load(Path.Combine(package,"LuoNative.dll"));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,_,_)=>n=="LuoNative"?lib:0);
            window=CreateWindowExW(0,"STATIC","Synthetic recovery control",0,0,0,256,256,0,0,0,0);
            Check(window!=0,"Hidden window creation failed.");
            bool shaderRejected=false;
            try { using var invalid=new Renderer(window,256,256,Path.Combine(root,"missing.hlsl")); }
            catch(InvalidOperationException) { shaderRejected=true; }
            Check(shaderRejected,"Missing shader was accepted.");
            using var renderer=new Renderer(window,256,256,Path.Combine(package,"Shaders","Lit.hlsl")) {VSync=false};
            var camera=new CameraState {Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100};
            var level=new LevelData {ClearColor=new(0,0,0,1),Objects=[new SceneObject {
                Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial {BaseColor=Vector4.One,BaseTexture="valid.png",DoubleSided=true}}]};
            byte[] Render()
            {
                renderer.RenderView(level,camera,root,options:new RenderOptions {UnlitObjects=new HashSet<uint>{1}});
                return renderer.ReadMainFrame().Rgba.ToArray();
            }
            byte[] baseline=Render();
            int settingsRejected=0;
            void Reject(Action action)
            {
                bool rejected=false;
                try { action(); } catch(InvalidOperationException) { rejected=true; }
                Check(rejected,"Invalid setting was accepted.");
                settingsRejected++;
                Check(Render().SequenceEqual(baseline),"Rejected setting changed the frame.");
            }
            Reject(()=>renderer.SetSamples(3));
            Reject(()=>renderer.SetRenderScale(0));
            Reject(()=>renderer.SetUpscalingMode(99));
            Reject(()=>renderer.SetAntialiasingMode(99));
            Reject(()=>renderer.SetPostProcess(new PostSettings(Exposure:float.NaN)));
            bool filterRejected=false;
            try { renderer.SetTextureFilter("valid.png",(TextureFilterMode)99,root); }
            catch(ArgumentOutOfRangeException) { filterRejected=true; }
            Check(filterRejected && Render().SequenceEqual(baseline),"Invalid texture filter changed output.");

            level.Objects[0].Material.BaseTexture="retry.png";
            bool missingRejected=false;
            try { Render(); } catch(InvalidDataException) { missingRejected=true; }
            Check(missingRejected,"Missing image was accepted.");
            File.WriteAllText(Path.Combine(root,"retry.png"),"invalid image");
            bool corruptRejected=false;
            try { Render(); } catch(InvalidDataException) { corruptRejected=true; }
            Check(corruptRejected,"Corrupt image was accepted.");
            File.Copy(Path.Combine(root,"valid.png"),Path.Combine(root,"retry.png"),true);
            Check(Render().SequenceEqual(baseline),"Repaired image did not restore the frame.");
            level.Objects[0].Material.BaseTexture="valid.png";
            Check(Render().SequenceEqual(baseline),"Original image did not restore.");
            var result=new {passed=true,syntheticOnly=true,shaderRejected,settingsRejected,filterRejected,
                missingRejected,corruptRejected,repairedFrameExact=true,baselineSha256=Hash(baseline)};
            File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Published renderer recovery checks passed."); return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
