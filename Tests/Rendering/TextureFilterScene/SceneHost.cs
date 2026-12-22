using System.Drawing;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using LuoPlayer;
using LUO.Game.Gameplay;

internal static class BridgeHost
{
    const int Size=256;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Sampler(nint r,uint t,out uint aniso);
    static void Check(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
    static object Field(object instance,string name) => instance.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)
        ?.GetValue(instance) ?? throw new MissingFieldException(name);

    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            Check(args.Length==3,"Expected shaders, native library and new output.");
            string root=Path.GetFullPath(args[2]);
            Check(!Directory.Exists(root),"Output already exists.");
            Directory.CreateDirectory(root);
            using(var bitmap=new Bitmap(64,64))
            {
                for(int y=0;y<64;y++) for(int x=0;x<64;x++)
                    bitmap.SetPixel(x,y,((x/4+y/4)&1)==0 ? Color.White : Color.Black);
                bitmap.Save(Path.Combine(root,"first.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            File.Copy(Path.Combine(root,"first.png"),Path.Combine(root,"second.png"));
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",Path.Combine(args[0],"Lit.hlsl"));
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,_,_) => n=="LuoNative" ? lib : 0);
            var sampler=Marshal.GetDelegateForFunctionPointer<Sampler>(NativeLibrary.GetExport(lib,"LuoTestGetMaterialSampler"));
            window=CreateWindowExW(0,"STATIC","Luo filter bridge test",0,0,0,Size,Size,0,0,0,0);
            Check(window!=0,"Window creation failed.");
            using var bridge=new RendererBridge(window,Size,Size);
            var renderer=(Renderer)Field(bridge,"renderer");
            nint handle=(nint)Field(renderer,"handle");
            var textures=(Dictionary<(string,bool),uint>)Field(renderer,"textures");
            var quality=typeof(RendererBridge).GetMethod("Quality",BindingFlags.NonPublic|BindingFlags.Instance)
                ?? throw new MissingMethodException("Quality");
            var plan=new SceneRenderPlan();
            var authored=JsonSerializer.Deserialize<LevelData>(
                """{"id":"synthetic","textureFilters":{"first.png":"Bilinear"}}""",LuoJson.Options)
                ?? throw new InvalidDataException("Synthetic level");
            var camera=new CameraState { Position=new(0,1.2f,-6),Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100 };
            var level=new LevelData { Objects=[new SceneObject { Id=1,Mesh="plane",Position=new(0,0,3),Scale=Vector3.One,
                Material=new LitMaterial { BaseColor=Vector4.One,BaseTexture="first.png",NormalTexture="first.png",DoubleSided=true } }] };
            uint target=renderer.CreateTarget(Size,Size);
            void Apply() => quality.Invoke(bridge,[plan,root]);
            void Load() => renderer.RenderView(level,camera,root,target,options:new RenderOptions { UnlitObjects=new HashSet<uint>{1} });
            void Expect(string name,int filter,uint? aniso=null)
            {
                string path=Path.GetFullPath(Path.Combine(root,name));
                foreach(bool srgb in new[] {false,true})
                {
                    Check(textures.TryGetValue((path,srgb),out uint id),"Missing view.");
                    int actual=sampler(handle,id,out uint a);
                    Check(actual==filter && (aniso==null || a==aniso),"Bridge selected the wrong sampler.");
                }
            }
            plan.AnisotropicFiltering=false;
            SceneLighting.Apply(authored,plan);
            Apply(); Load(); Expect("first.png",0x14);
            authored.TextureFilters["first.png"]=SceneTextureFilter.Point;
            SceneLighting.Apply(authored,plan);
            authored.TextureAnisotropy["first.png"]=8;
            SceneLighting.Apply(authored,plan);
            Apply(); Expect("first.png",0);
            authored.TextureFilters["first.png"]=SceneTextureFilter.Trilinear;
            SceneLighting.Apply(authored,plan);
            plan.AnisotropicFiltering=true;
            Apply(); Expect("first.png",0x55,8);
            authored.TextureFilters["second.png"]=SceneTextureFilter.Bilinear;
            SceneLighting.Apply(authored,plan);
            Apply();
            level.Objects[0].Material.BaseTexture="second.png";
            level.Objects[0].Material.NormalTexture="second.png";
            Load(); Expect("second.png",0x14);
            plan.Clear();
            authored.TextureFilters.Clear();
            authored.TextureAnisotropy.Clear();
            SceneLighting.Apply(authored,plan);
            Apply();
            Expect("first.png",0x15); Expect("second.png",0x15);
            File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(new {
                passed=true,preloadMapping=true,modeChanges=true,anisotropyMapping=true,clearRestored=true
            },new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine("Texture filter bridge checks passed.");
            return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
