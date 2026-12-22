using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    const int N=256;
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll", ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint hwnd);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int Readback(nint renderer,uint target,nint data,nuint capacity);
    static void Require(bool ok,string message) { if (!ok) throw new InvalidOperationException(message); }
    static uint Crc(ReadOnlySpan<byte> bytes)
    {
        uint c=0xffffffff;
        foreach(byte b in bytes) { c^=b; for(int i=0;i<8;i++) c=(c>>1)^((c&1)!=0 ? 0xedb88320u : 0); }
        return ~c;
    }
    static void Chunk(Stream s,string type,byte[] data)
    {
        Span<byte> len=stackalloc byte[4]; BinaryPrimitives.WriteInt32BigEndian(len,data.Length); s.Write(len);
        byte[] body=new byte[4+data.Length]; Encoding.ASCII.GetBytes(type).CopyTo(body,0); data.CopyTo(body,4);
        s.Write(body); BinaryPrimitives.WriteUInt32BigEndian(len,Crc(body)); s.Write(len);
    }
    static void Png(string path,byte alpha)
    {
        using var file=File.Create(path);
        file.Write(new byte[]{137,80,78,71,13,10,26,10});
        byte[] header=new byte[13]; BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0,4),N);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4,4),N); header[8]=8; header[9]=6;
        Chunk(file,"IHDR",header);
        using var encoded=new MemoryStream();
        using (var z=new ZLibStream(encoded,CompressionLevel.Fastest,true))
        {
            for(int y=0;y<N;y++)
            {
                z.WriteByte(0);
                for(int x=0;x<N;x++)
                {
                    z.WriteByte((byte)x); z.WriteByte((byte)y);
                    z.WriteByte((byte)(((x/32+y/32)&1)==0 ? 48 : 208)); z.WriteByte(alpha);
                }
            }
        }
        Chunk(file,"IDAT",encoded.ToArray()); Chunk(file,"IEND",Array.Empty<byte>());
    }
    static float Frac(float v)=>v-MathF.Floor(v);
    static float Smooth(float a,float b,float v)
    {
        float t=Math.Clamp((v-a)/(b-a),0,1); return t*t*(3-2*t);
    }
    static Vector3 Mod289(Vector3 x)=>new(
        x.X-MathF.Floor(x.X/289)*289,x.Y-MathF.Floor(x.Y/289)*289,x.Z-MathF.Floor(x.Z/289)*289);
    static Vector3 Permute(Vector3 x)=>Mod289(x*x*34+x);
    static float Noise(Vector2 v)
    {
        float iX=MathF.Floor((v.X+v.Y)*.36602540378443f+v.X);
        float iY=MathF.Floor((v.X+v.Y)*.36602540378443f+v.Y);
        Vector2 x0=new((iX+iY)*.211324865405187f+v.X-iX,(iX+iY)*.211324865405187f+v.Y-iY);
        float step=x0.Y>=x0.X ? 1:0;
        Vector2 j=new(1-step,step), x1=x0-j+new Vector2(.211324865405187f), x3=x0-new Vector2(.577350269189626f);
        iX-=MathF.Floor(iX/289)*289; iY-=MathF.Floor(iY/289)*289;
        Vector3 p=Permute(Permute(new Vector3(iY,iY+j.Y,iY+1))+new Vector3(iX,iX+j.X,iX+1));
        float Sum(float p,float m,float x,float y)
        {
            float a=Frac(p*.024390243902439f)*2-1, h=MathF.Abs(a)-.5f;
            float a0=a-MathF.Floor(a+.5f);
            return MathF.Pow(MathF.Max(.5f-m,0),4)*(-.85373472095314f*(a0*a0+h*h)+1.79284291400159f)*(a0*x+h*y);
        }
        return .5f+65*(Sum(p.X,Vector2.Dot(x0,x0),x0.X,x0.Y)+
            Sum(p.Y,Vector2.Dot(x1,x1),x1.X,x1.Y)+Sum(p.Z,Vector2.Dot(x3,x3),x3.X,x3.Y));
    }
    static float Linear(float srgb)
    {
        float x=srgb/255; return x<=.04045f ? x/12.92f : MathF.Pow((x+.055f)/1.055f,2.4f);
    }
    // Bilinear sampling of the fixture's encoded R and G ramps.
    static Vector2 Sample(Vector2 unityUv)
    {
        float px=Frac(unityUv.X)*N-.5f, py=Frac(1-unityUv.Y)*N-.5f;
        int x=(int)MathF.Floor(px), y=(int)MathF.Floor(py);
        float fx=Frac(px), fy=Frac(py);
        float Channel(int i,float t)
        {
            int a=(i%N+N)%N, b=(a+1)%N;
            return Linear(a)*(1-t)+Linear(b)*t;
        }
        return new(Channel(x,fx),Channel(y,fy));
    }
    static Vector2 Distort(Vector2 uv,float time)
    {
        uv=uv/1.1f+new Vector2(.05f);
        float t=time*.8f, s=Smooth(.5f,1,uv.X);
        uv.Y+=s*MathF.Sin(t+uv.X*5)*.05f;
        uv.X+=s*Noise(uv*(4.3f*(s/3.7f+1.2f))-new Vector2(t*1.2f,0));
        return uv;
    }
    static (double Mean,int Changed) Diff(byte[] a,byte[] b)
    {
        long sum=0; int changed=0;
        for(int i=0;i<a.Length;i+=4)
        {
            bool different=false;
            for(int c=0;c<3;c++) { int d=Math.Abs(a[i+c]-b[i+c]); sum+=d; different|=d!=0; }
            if(different) changed++;
        }
        return (sum/(N*N*3.0),changed);
    }
    static int Main(string[] args)
    {
        if(args.Length!=3) { Console.Error.WriteLine("Usage: SurfaceEffects <shaders> <capture-dll> <fixture-directory>"); return 2; }
        nint window=0;
        try
        {
            string root=Path.GetFullPath(args[2]); Directory.CreateDirectory(root);
            Png(Path.Combine(root,"opaque.png"),255); Png(Path.Combine(root,"half.png"),128);
            File.WriteAllText(Path.Combine(root,"quad.obj"),"v -0.8 -0.8 3\nv 0.8 -0.8 3\nv 0.8 0.8 3\nv -0.8 0.8 3\n"+
                "vt 0 0\nvt 1 0\nvt 1 1\nvt 0 1\nvn 0 0 -1\nf 1/1/1 2/2/1 3/3/1 4/4/1\n");
            nint module=NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,assembly,path)=>name=="LuoNative" ? module : 0);
            var read=Marshal.GetDelegateForFunctionPointer<Readback>(NativeLibrary.GetExport(module,"LuoCaptureReadback"));
            window=CreateWindowExW(0,"STATIC","Surface effect test",0x00cf0000,0,0,N,N,0,0,0,0);
            Require(window!=0,"Hidden window creation failed.");
            using var renderer=new Renderer(window,N,N,Path.Combine(args[0],"Lit.hlsl"));
            nint handle=(nint)typeof(Renderer).GetField("handle",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(renderer)!;
            uint target=renderer.CreateTarget(N,N);
            var camera=new CameraState { Near=.1f,Far=20 };
            var level=new LevelData { ClearColor=new(0,0,0,1) };
            var obj=new SceneObject { Id=1,Mesh="quad.obj",Rotation=Quaternion.Identity,Scale=Vector3.One,
                Material=new LitMaterial { BaseColor=Vector4.One,BaseTexture="opaque.png",DoubleSided=true } };
            level.Objects.Add(obj);
            byte[] Render(SurfaceEffect? effect=null)
            {
                var options=new RenderOptions { OrthographicSize=1,UnlitObjects=new HashSet<uint>{1},
                    SurfaceEffects=effect is { } e ? new Dictionary<uint,SurfaceEffect>{{1,e}} : null };
                renderer.RenderView(level,camera,root,target,options:options);
                byte[] pixels=new byte[N*N*4];
                unsafe { fixed(byte* p=pixels) Require(read(handle,target,(nint)p,(nuint)pixels.Length)==1,"Readback failed."); }
                return pixels;
            }
            byte[] plain=Render(), glitchZero=Render(new(SurfaceEffectKind.Glitch,0));
            static string Center(byte[] p) { int i=(N/2*N+N/2)*4; return string.Join(",",p.AsSpan(i,4).ToArray()); }
            Console.WriteLine($"Center plain={Center(plain)} glitch={Center(glitchZero)}");
            var zeroDiff=Diff(plain,glitchZero);
            Console.WriteLine($"Glitch at zero: mean byte delta {zeroDiff.Mean:F5}, changed {zeroDiff.Changed}");
            Require(zeroDiff.Mean<.15,"Glitch at time zero differs from the unmodified texture.");
            byte[] g1=Render(new(SurfaceEffectKind.Glitch,1.001f)), g2=Render(new(SurfaceEffectKind.Glitch,1.049f));
            byte[] g3=Render(new(SurfaceEffectKind.Glitch,1.051f));
            var bucket=Diff(g1,g2); var next=Diff(g2,g3);
            Console.WriteLine($"Glitch time bucket: {bucket.Mean:F5}, next bucket: {next.Mean:F5}, changed {next.Changed}");
            Require(bucket.Changed==0 && next.Changed>50,"Glitch time quantization failed.");
            var transform=new Vector4(.75f,1,.04f,-.03f);
            byte[] d1=Render(new(SurfaceEffectKind.Distort,1.25f,transform));
            byte[] d2=Render(new(SurfaceEffectKind.Distort,2.25f,transform));
            var timeDiff=Diff(d1,d2);
            Console.WriteLine($"Distort animation: mean byte delta {timeDiff.Mean:F5}, changed {timeDiff.Changed}");
            Require(timeDiff.Changed>500,"Distort animation was not visible.");
            double err=0,max=0; int samples=0;
            for(int y=38;y<218;y+=5) for(int x=38;x<218;x+=5)
            {
                float u=(((x+.5f)/N)*2-1+.8f)/1.6f;
                float v=1-(((y+.5f)/N)*2-1+.8f)/1.6f;
                Vector2 uv=Distort(new Vector2(u*transform.X+transform.Z,v*transform.Y+transform.W),1.25f);
                if(Frac(uv.X)<.05f || Frac(uv.X)>.95f || Frac(1-uv.Y)<.05f || Frac(1-uv.Y)>.95f) continue;
                Vector2 expected=Sample(uv); int i=(y*N+x)*4;
                double e=Math.Max(Math.Abs(Linear(d1[i])-expected.X),Math.Abs(Linear(d1[i+1])-expected.Y));
                err+=e; max=Math.Max(max,e); samples++;
            }
            double mean=err/samples;
            Console.WriteLine($"Distort source CPU reference: {samples} samples, mean {mean:F6}, maximum {max:F6} linear");
            Require(samples>900 && mean<.012 && max<.07,"Distort differs from the source reference.");
            obj.Material.BaseTexture="half.png";
            byte[] half=Render(new(SurfaceEffectKind.Distort,1.25f,transform));
            double alphaError=0; int alphaCount=0;
            for(int y=50;y<205;y++) for(int x=50;x<205;x++) for(int c=0;c<3;c++)
            {
                int i=(y*N+x)*4+c; alphaError+=Math.Abs(Linear(half[i])-Linear(d1[i])*(128.0/255)); alphaCount++;
            }
            alphaError=alphaError/alphaCount*255;
            Console.WriteLine($"Distort alpha blend mean byte error {alphaError:F5}");
            Require(alphaError<2,"Distort alpha blending failed.");
            byte[] gh=Render(new(SurfaceEffectKind.Glitch,1.001f));
            var opaqueGlitch=Diff(g1,gh);
            Require(opaqueGlitch.Mean<.15,"Glitch should output opaque alpha.");
            foreach(var invalid in new[]{new SurfaceEffect((SurfaceEffectKind)0,0),new SurfaceEffect(SurfaceEffectKind.Distort,-1),
                new SurfaceEffect(SurfaceEffectKind.Glitch,float.NaN),new SurfaceEffect(SurfaceEffectKind.Distort,0,new(float.NaN,1,0,0))})
            {
                bool rejected=false;
                try { Render(invalid); } catch(ArgumentException) { rejected=true; }
                Require(rejected,"Invalid surface effect was accepted.");
            }
            Console.WriteLine("Surface effects passed."); return 0;
        }
        catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
