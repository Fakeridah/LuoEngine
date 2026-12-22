using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    const int Width=320,Height=240;
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    static string Sha(string path)
    {
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    record Difference(double MeanByteDifference,int MaxChannelDifference,bool Passed);
    record ModeResult(Difference NoOp,Difference Change,bool Passed);
    static Difference Compare(FrameImage a,FrameImage b)
    {
        var x=a.Rgba.Span;var y=b.Rgba.Span;
        long sum=0;int peak=0;
        for(int i=0;i<x.Length;i+=4)
            for(int c=0;c<3;c++) {int d=Math.Abs(x[i+c]-y[i+c]);sum+=d;peak=Math.Max(peak,d);}
        double mean=sum/(Width*Height*3.0);
        return new(mean,peak,mean<.01 && peak<=1);
    }
    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            if(args.Length!=3) throw new ArgumentException("Expected native DLL, shader and new output directory.");
            string native=Path.GetFullPath(args[0]),shader=Path.GetFullPath(args[1]),root=Path.GetFullPath(args[2]);
            if(Directory.Exists(root)) throw new IOException("Output exists.");
            Directory.CreateDirectory(root);
            var inputs=new {native=Sha(native),temporal=Sha(Path.Combine(Path.GetDirectoryName(shader)!,"Temporal.hlsl")),
                rendering=Sha(typeof(Renderer).Assembly.Location),engine=Sha(typeof(LevelData).Assembly.Location)};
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
            using(var f=File.Create(Path.Combine(root,"sky.png"))) new FrameImage(256,128,pixels).WritePng(f);
            window=CreateWindowExW(0,"STATIC","Synthetic sky settings",0,0,0,Width,Height,0,0,0,0);
            if(window==0) throw new InvalidOperationException("Hidden window creation failed.");
            using var renderer=new Renderer(window,Width,Height,shader) {VSync=false};
            var level=new LevelData {ClearColor=new(0,0,0,1),Objects=[]};
            var camera=new CameraState {VerticalFov=60,Near=.1f,Far=8,Rotation=Quaternion.Identity};
            void Sky(float angle=0) => renderer.SetSkybox("sky.png",rotationDegrees:angle,contentRoot:root);
            FrameImage Frame()
            {
                renderer.RenderView(level,camera,root);
                return renderer.ReadMainFrame();
            }
            ModeResult Mode(bool upscale)
            {
                renderer.SetAntialiasingMode(upscale?0:3);
                renderer.SetUpscalingMode(upscale?2:0);
                renderer.SetRenderScale(upscale?50:100);
                Sky();renderer.ResetTemporalHistory();
                for(int i=0;i<8;i++) Frame();
                Sky();FrameImage repeated=Frame();
                renderer.ResetTemporalHistory();
                FrameImage? uninterrupted=null;
                for(int i=0;i<9;i++) uninterrupted=Frame();
                var noOp=Compare(repeated,uninterrupted!);
                renderer.ResetTemporalHistory();
                for(int i=0;i<8;i++) Frame();
                Sky(21.199f);FrameImage changed=Frame();
                renderer.ResetTemporalHistory();FrameImage fresh=Frame();
                var change=Compare(changed,fresh);
                return new(noOp,change,noOp.Passed && change.Passed);
            }
            var taa=Mode(false);var upscale=Mode(true);
            bool passed=taa.Passed && upscale.Passed;
            File.WriteAllText(Path.Combine(root,"result.json"),JsonSerializer.Serialize(new {passed,syntheticOnly=true,inputs,taa,upscale},
                new JsonSerializerOptions {WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase}));
            Console.WriteLine("Sky setting history: "+passed);return passed?0:1;
        }
        catch(Exception e) {Console.Error.WriteLine(e);return 2;}
        finally {if(window!=0) DestroyWindow(window);}
    }
}
