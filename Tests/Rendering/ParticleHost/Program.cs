using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    private const int W=256,H=256;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int Read(nint renderer,uint target,nint data,nuint size);
    private readonly record struct Pixel(int R,int G,int B,int A);
    private readonly record struct Bounds(int Left,int Top,int Right,int Bottom)
    {
        public int Width => Right-Left+1;
        public int Height => Bottom-Top+1;
    }
    private static Pixel At(byte[] p,int x,int y)
    {
        int i=(y*W+x)*4; return new(p[i],p[i+1],p[i+2],p[i+3]);
    }
    private static Bounds RedBounds(byte[] p)
    {
        int l=W,t=H,r=-1,b=-1;
        for(int y=0;y<H;y++) for(int x=0;x<W;x++)
        {
            var c=At(p,x,y);
            if(c.R>150 && c.G<35 && c.B<35) { l=Math.Min(l,x);t=Math.Min(t,y);r=Math.Max(r,x);b=Math.Max(b,y); }
        }
        if(r<0) throw new Exception("No red pixels.");
        return new(l,t,r,b);
    }
    private static void Check(bool value,string message)
    {
        if(!value) throw new InvalidOperationException(message);
    }
    private static void Save(string path,byte[] rgba)
    {
        byte[] bgra=(byte[])rgba.Clone();
        for(int i=0;i<bgra.Length;i+=4) (bgra[i],bgra[i+2])=(bgra[i+2],bgra[i]);
        using var bmp=new Bitmap(W,H,PixelFormat.Format32bppArgb);
        var data=bmp.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        try { Check(data.Stride==W*4,"Unexpected bitmap stride."); Marshal.Copy(bgra,0,data.Scan0,bgra.Length); }
        finally { bmp.UnlockBits(data); }
        bmp.Save(path,ImageFormat.Png);
    }
    private static void TextureFixture(string path)
    {
        using var image=new Bitmap(2,2,PixelFormat.Format32bppArgb);
        image.SetPixel(0,0,Color.Red); image.SetPixel(1,0,Color.Lime);
        image.SetPixel(0,1,Color.Blue); image.SetPixel(1,1,Color.White);
        image.Save(path,ImageFormat.Png);
    }
    private static int Main(string[] args)
    {
        if(args.Length!=3) { Console.Error.WriteLine("Usage: ParticleHost <shaders> <capture-native.dll> <new-output-directory>"); return 2; }
        nint window=0;
        try
        {
            string shaders=Path.GetFullPath(args[0]), library=Path.GetFullPath(args[1]), output=Path.GetFullPath(args[2]);
            if(Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Output must be new or empty.");
            Directory.CreateDirectory(output);
            nint lib=NativeLibrary.Load(library);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(n,a,p)=>n=="LuoNative" ? lib : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(lib,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Luo particle capture",0x00cf0000,0,0,W,H,0,0,0,0);
            Check(window!=0,"Hidden window creation failed.");
            using var renderer=new Renderer(window,W,H,Path.Combine(shaders,"Lit.hlsl")) { VSync=false };
            nint handle=(nint)(typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)?.GetValue(renderer)
                ?? throw new MissingFieldException("Renderer handle."));
            uint target=renderer.CreateTarget(W,H);
            var camera=new CameraState { Position=Vector3.Zero,Rotation=Quaternion.Identity,VerticalFov=60,Near=.1f,Far=100 };
            var empty=new LevelData { ClearColor=new(0,0,0,1) };
            var results=new List<object>(); int failures=0;
            unsafe byte[] Render(IReadOnlyList<ParticleBatch> batches,CameraState? view=null,LevelData? level=null,
                Vector4 clip=default,IReadOnlySet<uint>? unlit=null)
            {
                renderer.RenderView(level ?? empty,view ?? camera,output,target,clip,
                    new RenderOptions { ParticleBatches=batches,UnlitObjects=unlit });
                byte[] bytes=new byte[W*H*4];
                fixed(byte* p=bytes) Check(read(handle,target,(nint)p,(nuint)bytes.Length)==1,"GPU readback failed.");
                return bytes;
            }
            void Test(string name,Action body)
            {
                try { body(); results.Add(new { name,passed=true }); Console.WriteLine("PASS "+name); }
                catch(Exception ex) { failures++; results.Add(new { name,passed=false,error=ex.Message }); Console.Error.WriteLine("FAIL "+name+": "+ex); }
            }
            static BillboardParticle P(float z,Vector4 color,float rotation=0) =>
                new(new(0,0,z),new(2,1),color,rotation);
            static ParticleBatch B(params BillboardParticle[] p) => new(p);
            byte[]? axisImage=null;
            Test("camera-facing size and rotation",()=>{
                axisImage=Render([B(P(4,new(1,0,0,1)))]);
                var a=RedBounds(axisImage);
                var rotated=Render([B(P(4,new(1,0,0,1),MathF.PI/2))]);
                var b=RedBounds(rotated);
                Check(a.Width>100 && a.Height>45 && Math.Abs(a.Width-b.Height)<=2 && Math.Abs(a.Height-b.Width)<=2,
                    "Unexpected billboard bounds "+a+" "+b);
                Save(Path.Combine(output,"billboard.png"),axisImage);
                Save(Path.Combine(output,"rotated.png"),rotated);
            });
            Test("rotated camera basis",()=>{
                var view=new CameraState { Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI/2),
                    VerticalFov=60,Near=.1f,Far=100 };
                var p=new BillboardParticle(new(4,0,0),new(2,1),new(1,0,0,1));
                var image=Render([B(p)],view);
                var bounds=RedBounds(image);
                Check(bounds.Width>100 && bounds.Height>45 && At(image,W/2,H/2).R>200,"Camera-facing axes incorrect.");
                Save(Path.Combine(output,"camera-rotated.png"),image);
            });
            Test("alpha order",()=>{
                var near=P(3,new(1,0,0,.5f)); var far=P(5,new(0,0,1,.5f));
                var a=Render([B(near,far)]); var b=Render([B(far),B(near)]);
                Pixel c=At(a,W/2,H/2),d=At(b,W/2,H/2);
                Check(c==d && Math.Abs(c.R-188)<=5 && Math.Abs(c.B-137)<=5 && c.G<4,"Incorrect alpha composition "+c+" "+d);
                Save(Path.Combine(output,"alpha-sorted.png"),a);
            });
            Test("additive blending",()=>{
                var batch=new ParticleBatch([P(3,new(1,0,0,.5f)),P(5,new(0,0,1,.5f))],Blend:ParticleBlend.Additive);
                var image=Render([batch]); var c=At(image,W/2,H/2);
                Check(Math.Abs(c.R-188)<=5 && Math.Abs(c.B-188)<=5 && c.G<4,"Incorrect additive composition "+c);
                Save(Path.Combine(output,"additive.png"),image);
            });
            Test("opaque depth and clip plane",()=>{
                var cube=new SceneObject { Id=7,Mesh="cube",Position=new(0,0,2.5f),Scale=Vector3.One,
                    Material=new LitMaterial { BaseColor=new(0,1,0,1) } };
                var level=new LevelData { ClearColor=new(0,0,0,1),Objects=[cube] };
                var unlit=new HashSet<uint>{7};
                var baseImage=Render([],level:level,unlit:unlit);
                var behind=Render([B(P(4,new(1,0,0,1)))],level:level,unlit:unlit);
                var front=Render([B(P(1,new(1,0,0,1)))],level:level,unlit:unlit);
                Check(At(baseImage,128,128)==At(behind,128,128),"Opaque depth did not occlude particle.");
                Check(At(front,128,128).R>200 && At(front,128,128).G<30,"Front particle was occluded.");
                var clipped=Render([B(P(4,new(1,0,0,1)))],clip:new(1,0,0,0));
                Check(At(clipped,105,128).R<20 && At(clipped,150,128).R>200,"World clip plane failed.");
                Save(Path.Combine(output,"clip.png"),clipped);
            });
            Test("transparent mesh interleaving",()=>{
                var plane=new SceneObject { Id=9,Mesh="plane",Position=new(0,0,4),Scale=new(.25f),
                    Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitX,MathF.PI/2),
                    Material=new LitMaterial { BaseColor=new(0,1,0,.5f),Transparent=true,DoubleSided=true } };
                var level=new LevelData { ClearColor=new(0,0,0,1),Objects=[plane] };
                var image=Render([B(P(3,new(1,0,0,.5f)),P(5,new(0,0,1,.5f)))],level:level,unlit:new HashSet<uint>{9});
                var c=At(image,128,128);
                Check(Math.Abs(c.R-188)<=6 && Math.Abs(c.G-137)<=6 && Math.Abs(c.B-99)<=6,
                    "Transparent mesh was not interleaved "+c);
                Save(Path.Combine(output,"transparent-mesh.png"),image);
            });
            Test("scene lighting state after particle draw",()=>{
                var plane=new SceneObject { Id=11,Mesh="plane",Position=new(0,0,4),Scale=new(.25f),
                    Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitX,MathF.PI/2),
                    Material=new LitMaterial { BaseColor=new(.2f,.8f,.4f,.7f),Transparent=true,DoubleSided=true } };
                var level=new LevelData { ClearColor=new(0,0,0,1),Objects=[plane],
                    Ambient=new(.25f),LightDirection=new(0,0,1),LightColor=Vector3.One,LightIntensity=1 };
                var reference=Render([],level:level);
                var offscreen=new BillboardParticle(new(100,0,6),new(1,1),new(1,0,0,1));
                var withParticle=Render([B(offscreen)],level:level);
                Check(reference.SequenceEqual(withParticle),"Particle draw changed subsequent lit mesh state.");
            });
            Test("atlas UV and flip",()=>{
                string path=Path.Combine(output,"atlas.png"); TextureFixture(path);
                var p=P(4,Vector4.One);
                var a=Render([new ParticleBatch([p],path)]);
                var b=Render([new ParticleBatch([p with { Uv=new(1,0,-1,1) }],path)]);
                var red=At(a,100,114); var green=At(a,156,114); var flipped=At(b,100,114);
                Check(red.R>180 && red.G<50 && green.G>180 && green.R<50 &&
                    Math.Abs(flipped.G-green.G)<10 && flipped.R<50,"Atlas UV orientation incorrect "+red+" "+green+" "+flipped);
                Save(Path.Combine(output,"atlas-normal.png"),a); Save(Path.Combine(output,"atlas-flipped.png"),b);
            });
            Test("invalid input",()=>{
                foreach(var batch in new[] {
                    B(P(4,new(1,0,0,2))),
                    B(new BillboardParticle(new(0,0,4),new(0,1),Vector4.One)),
                    B(new BillboardParticle(new(float.NaN,0,4),Vector2.One,Vector4.One)),
                    new ParticleBatch([P(4,Vector4.One)],Blend:(ParticleBlend)77) })
                {
                    bool rejected=false;
                    try { Render([batch]); } catch(ArgumentException) { rejected=true; }
                    Check(rejected,"Invalid particle accepted.");
                }
            });
            Test("instanced batch",()=>{
                var particles=new BillboardParticle[8192];
                for(int i=0;i<particles.Length;i++)
                    particles[i]=new(new((i%128-64)*.04f,(i/128-32)*.04f,8),new(.05f,.05f),new(.2f,.8f,1,.5f));
                var image=Render([new ParticleBatch(particles)]);
                Check(At(image,128,128).G>30,"Large instanced batch did not render.");
                Save(Path.Combine(output,"instances.png"),image);
            });
            renderer.DestroyTarget(target);
            File.WriteAllText(Path.Combine(output,"report.json"),JsonSerializer.Serialize(
                new { width=W,height=H,tests=results,failures },new JsonSerializerOptions { WriteIndented=true }));
            return failures==0 ? 0 : 1;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
