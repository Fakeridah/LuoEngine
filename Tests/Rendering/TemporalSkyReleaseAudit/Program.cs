using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    const int Width=320, Height=240;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    static string FileHash(string path)
    {
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    static void Save(FrameImage f,string path) { using var stream=File.Create(path); f.WritePng(stream); }
    static object Compare(FrameImage a,FrameImage b)
    {
        var x=a.Rgba.Span; var y=b.Rgba.Span;
        long sum=0; int peak=0,over8=0;
        for(int i=0;i<x.Length;i+=4)
        {
            int r=Math.Abs(x[i]-y[i]),g=Math.Abs(x[i+1]-y[i+1]),bl=Math.Abs(x[i+2]-y[i+2]);
            int d=Math.Max(r,Math.Max(g,bl)); sum+=r+g+bl; peak=Math.Max(peak,d); if(d>8) over8++;
        }
        double mean=sum/(Width*Height*3.0);
        return new {meanByteDifference=mean,maxChannelDifference=peak,pixelsOver8=over8,
            passed=mean<.05 && peak<=2,referenceSha256=Hash(a.Rgba.ToArray()),translatedSha256=Hash(b.Rgba.ToArray())};
    }
    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            if(args.Length!=3) throw new ArgumentException("Expected native DLL, shader path and new output directory.");
            string native=Path.GetFullPath(args[0]),shader=Path.GetFullPath(args[1]),root=Path.GetFullPath(args[2]);
            if(Directory.Exists(root)) throw new IOException("Output already exists.");
            Directory.CreateDirectory(root);
            var inputs=new {nativeSha256=FileHash(native),shaderSha256=FileHash(Path.Combine(Path.GetDirectoryName(shader)!,"Temporal.hlsl")),
                renderingSha256=FileHash(typeof(Renderer).Assembly.Location),engineSha256=FileHash(typeof(LevelData).Assembly.Location)};
            nint lib=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,_,_)=>name=="LuoNative"?lib:0);
            var pixels=new byte[256*128*4];
            for(int y=0;y<128;y++) for(int x=0;x<256;x++)
            {
                double wave=Math.Sin(2*Math.PI*11*x/256)*Math.Cos(2*Math.PI*5*y/128);
                int i=(y*256+x)*4;
                pixels[i]=(byte)(128+90*wave);pixels[i+1]=(byte)(128-70*wave);
                pixels[i+2]=(byte)(110+60*wave);pixels[i+3]=255;
            }
            using(var stream=File.Create(Path.Combine(root,"sky.png"))) new FrameImage(256,128,pixels).WritePng(stream);
            window=CreateWindowExW(0,"STATIC","Synthetic sky reprojection",0,0,0,Width,Height,0,0,0,0);
            if(window==0) throw new InvalidOperationException("Hidden window creation failed.");
            using var renderer=new Renderer(window,Width,Height,shader) {VSync=false};
            renderer.SetSkybox("sky.png",contentRoot:root);
            var level=new LevelData {ClearColor=new(0,0,0,1),Objects=[]};
            var camera=new CameraState {VerticalFov=60,Near=.1f,Far=8,Rotation=Quaternion.Identity};
            FrameImage Sequence(bool translated)
            {
                renderer.ResetTemporalHistory();
                for(int i=0;i<8;i++)
                {
                    camera.Position=new(translated?i*.3f:0,0,0);
                    camera.Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,i*.035f);
                    renderer.RenderView(level,camera,root);
                }
                return renderer.ReadMainFrame();
            }
            renderer.SetAntialiasingMode(3);
            var taaRef=Sequence(false);var taaMove=Sequence(true);
            renderer.SetAntialiasingMode(0);renderer.SetUpscalingMode(2);renderer.SetRenderScale(50);
            var upRef=Sequence(false);var upMove=Sequence(true);
            Save(taaRef,Path.Combine(root,"taa-reference.png"));Save(taaMove,Path.Combine(root,"taa-translated.png"));
            Save(upRef,Path.Combine(root,"upscale-reference.png"));Save(upMove,Path.Combine(root,"upscale-translated.png"));
            var taa=Compare(taaRef,taaMove);var upscale=Compare(upRef,upMove);
            bool passed=(bool)taa.GetType().GetProperty("passed")!.GetValue(taa)!
                && (bool)upscale.GetType().GetProperty("passed")!.GetValue(upscale)!;
            File.WriteAllText(Path.Combine(root,"result.json"),JsonSerializer.Serialize(new {passed,syntheticOnly=true,inputs,taa,upscale},
                new JsonSerializerOptions {WriteIndented=true}));
            Console.WriteLine("Sky reprojection: "+passed);return passed?0:1;
        }
        catch(Exception e) {Console.Error.WriteLine(e);return 2;}
        finally {if(window!=0) DestroyWindow(window);}
    }
}
