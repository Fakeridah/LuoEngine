using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    const int Size=64;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int Read(nint renderer,uint target,nint data,nuint capacity);
    static double Linear(byte x)
    {
        double v=x/255.0;
        return v<=.04045 ? v/12.92 : Math.Pow((v+.055)/1.055,2.4);
    }
    static void Check(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException(message);
    }
    static unsafe int Main(string[] args)
    {
        if(args.Length!=3) { Console.Error.WriteLine("Pass shaders, capture DLL, new JSON output."); return 2; }
        nint window=0;
        try
        {
            nint lib=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Transparent specular test",0x00cf0000,0,0,Size,Size,0,0,0,0);
            Check(window!=0,"Hidden window");
            using var renderer=new Renderer(window,Size,Size,Path.Combine(args[0],"Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            uint target=renderer.CreateTarget(Size,Size);
            var level=new LevelData { ClearColor=new(.03f,.03f,.03f,1), Ambient=Vector3.Zero,
                LightDirection=Vector3.UnitZ,LightColor=Vector3.One,LightIntensity=1 };
            var obj=new SceneObject { Id=1,Name="test plane",Mesh="plane",Scale=new(.2f,1,.2f),
                Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitX,-MathF.PI/2),
                Material=new LitMaterial { BaseColor=new(.25f,0,0,1),Smoothness=.5f,Transparent=true } };
            level.Objects.Add(obj);
            var camera=new CameraState { Position=new(0,0,-3),Rotation=Quaternion.Identity,Near=.01f,Far=100 };
            byte[] Render(float alpha,bool preserve)
            {
                obj.Material.BaseColor=new(.25f,0,0,alpha);
                obj.Properties.Clear();
                if(preserve) obj.Properties["transparentBlend"]="premultipliedSpecular";
                renderer.RenderView(level,camera,"",target,options:new RenderOptions { OrthographicSize=1,
                    NonShadowCasters=new HashSet<uint>{1} });
                byte[] pixels=new byte[Size*Size*4];
                fixed(byte* p=pixels) Check(read(handle,target,(nint)p,(nuint)pixels.Length)==1,"Readback");
                return pixels.AsSpan(((Size/2)*Size+Size/2)*4,4).ToArray();
            }
            var values=new Dictionary<string,byte[]>();
            foreach(float alpha in new[]{0f,.5f,1f})
                foreach(bool preserve in new[]{false,true})
                    values[$"{alpha:R}-{(preserve?"preserve":"straight")}"]=Render(alpha,preserve);
            foreach(var pair in values) Console.WriteLine(pair.Key+" "+string.Join(",",pair.Value));
            byte[] zero=values["0-preserve"],straight=values["0-straight"],opaque=values["1-preserve"];
            Check(Linear(zero[1])>Linear(straight[1])+.05,"Zero-alpha specular was lost");
            Check(Math.Abs((Linear(zero[1])-Linear(straight[1]))-Linear(opaque[1]))<.015,"Specular changed with alpha");
            Check(Math.Abs(Linear(zero[0])-Linear(zero[1]))<.015,"Zero-alpha diffuse leaked");
            Check(values["1-preserve"].Zip(values["1-straight"]).All(p=>Math.Abs(p.First-p.Second)<=1),"Opaque paths differ");
            byte[] half=values["0.5-preserve"];
            for(int c=0;c<3;c++)
            {
                double expected=(Linear(zero[c])+Linear(opaque[c]))*.5;
                Check(Math.Abs(Linear(half[c])-expected)<.015,"Half-alpha blend mismatch, channel "+c);
            }
            level.LightIntensity=0; level.Ambient=new(.1f,.1f,.1f);
            byte[] ambientZero=Render(0,true),ambientStraight=Render(0,false),ambientOpaque=Render(1,true),ambientHalf=Render(.5f,true);
            Check(ambientZero.Zip(ambientStraight).All(p=>Math.Abs(p.First-p.Second)<=1),"Ambient zero-alpha leak");
            for(int c=0;c<3;c++)
                Check(Math.Abs(Linear(ambientHalf[c])-(Linear(ambientZero[c])+Linear(ambientOpaque[c]))*.5)<.015,"Ambient blend mismatch");
            void Reject(Action action,string name)
            {
                try { action(); } catch(Exception e) when (e is InvalidDataException or ArgumentException) { return; }
                throw new InvalidOperationException("Invalid material accepted: "+name);
            }
            obj.Material.Transparent=false;
            Reject(()=>Render(.5f,true),"opaque");
            obj.Material.Transparent=true; obj.Material.AlphaClip=true;
            Reject(()=>Render(.5f,true),"alpha clip");
            obj.Material.AlphaClip=false; obj.Properties["transparentBlend"]="unknown";
            Reject(()=>renderer.RenderView(level,camera,"",target,options:new RenderOptions { OrthographicSize=1 }),"unknown blend");
            obj.Properties["transparentBlend"]="premultipliedSpecular";
            Reject(()=>renderer.RenderView(level,camera,"",target,options:new RenderOptions { OrthographicSize=1,
                SurfaceEffects=new Dictionary<uint,SurfaceEffect> { [1]=new(SurfaceEffectKind.Distort,0) } }),"surface effect");
            using var output=new FileStream(args[2],FileMode.CreateNew,FileAccess.Write);
            JsonSerializer.Serialize(output,values.ToDictionary(x=>x.Key,x=>x.Value.Select(v=>(int)v).ToArray()),
                new JsonSerializerOptions { WriteIndented=true });
            Console.WriteLine("Transparent specular GPU checks passed");
            return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
