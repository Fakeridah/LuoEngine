using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;

internal static class Program
{
    const int Width = 320, Height = 240;
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h,
        nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);

    static string Sha(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    record Difference(double Mean, int Peak, int PixelsOver8);
    static Difference Compare(FrameImage a, FrameImage b)
    {
        var x = a.Rgba.Span; var y = b.Rgba.Span;
        long sum = 0; int peak = 0, over = 0;
        for (int i=0; i<x.Length; i+=4)
        {
            int r=Math.Abs(x[i]-y[i]), g=Math.Abs(x[i+1]-y[i+1]), bl=Math.Abs(x[i+2]-y[i+2]);
            int d=Math.Max(r,Math.Max(g,bl)); sum+=r+g+bl; peak=Math.Max(peak,d);
            if (d>8) over++;
        }
        return new(sum/(Width*Height*3.0),peak,over);
    }
    record Case(string Mode, int Samples, Difference Translation, Difference SwitchReset, bool Passed);
    static int Main(string[] args)
    {
        nint window=0;
        try
        {
            if (args.Length!=3) throw new ArgumentException("Expected native DLL, shader and new output directory.");
            string native=Path.GetFullPath(args[0]), shader=Path.GetFullPath(args[1]), root=Path.GetFullPath(args[2]);
            if (Directory.Exists(root)) throw new IOException("Output exists.");
            Directory.CreateDirectory(root);
            var inputs=new { native=Sha(native), temporal=Sha(Path.Combine(Path.GetDirectoryName(shader)!,"Temporal.hlsl")),
                rendering=Sha(typeof(Renderer).Assembly.Location), engine=Sha(typeof(LevelData).Assembly.Location) };
            nint lib=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,_,_)=>name=="LuoNative"?lib:0);
            var pixels=new byte[256*128*4];
            for (int y=0;y<128;y++) for (int x=0;x<256;x++)
            {
                double wave=Math.Sin(2*Math.PI*11*x/256)*Math.Cos(2*Math.PI*5*y/128);
                int i=(y*256+x)*4;
                pixels[i]=(byte)(128+90*wave); pixels[i+1]=(byte)(128-70*wave);
                pixels[i+2]=(byte)(110+60*wave); pixels[i+3]=255;
            }
            using (var file=File.Create(Path.Combine(root,"sky.png")))
                new FrameImage(256,128,pixels).WritePng(file);
            window=CreateWindowExW(0,"STATIC","Temporal multisample audit",0,0,0,Width,Height,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Hidden window creation failed.");
            using var renderer=new Renderer(window,Width,Height,shader) { VSync=false };
            renderer.SetSkybox("sky.png",contentRoot:root);
            var level=new LevelData { ClearColor=new(0,0,0,1), Objects=[] };
            var camera=new CameraState { VerticalFov=60, Near=.1f, Far=8, Rotation=Quaternion.Identity };
            FrameImage Frame() { renderer.RenderView(level,camera,root); return renderer.ReadMainFrame(); }
            FrameImage Sequence(bool translated)
            {
                renderer.ResetTemporalHistory();
                for (int i=0;i<8;i++)
                {
                    camera.Position=new(translated?i*.3f:0,0,0);
                    camera.Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,i*.035f);
                    renderer.RenderView(level,camera,root);
                }
                return renderer.ReadMainFrame();
            }
            var supported=renderer.GetSupportedSamples();
            var cases=new List<Case>();
            foreach (bool upscale in new[] {false,true})
            {
                renderer.SetAntialiasingMode(upscale?0:3);
                renderer.SetUpscalingMode(upscale?2:0);
                renderer.SetRenderScale(upscale?50:100);
                foreach (int samples in supported)
                {
                    renderer.SetSamples(samples);
                    var reference=Sequence(false); var moved=Sequence(true);
                    var translation=Compare(reference,moved);
                    int previous=samples==1 ? supported.FirstOrDefault(x=>x>1) : 1;
                    if (previous==0) previous=1;
                    renderer.SetSamples(previous);
                    Sequence(false);
                    renderer.SetSamples(samples);
                    camera.Position=Vector3.Zero;
                    camera.Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,7*.035f);
                    var switched=Frame();
                    renderer.ResetTemporalHistory();
                    var fresh=Frame();
                    var switchReset=Compare(switched,fresh);
                    bool passed=translation.Mean<.05 && translation.Peak<=2
                        && switchReset.Mean<.01 && switchReset.Peak<=1;
                    cases.Add(new(upscale?"temporal-upscale":"taa",samples,translation,switchReset,passed));
                }
            }
            renderer.ResetTemporalHistory(); camera.Rotation=Quaternion.Identity;
            var unrotated=Frame();
            renderer.ResetTemporalHistory(); camera.Rotation=Quaternion.CreateFromAxisAngle(Vector3.UnitY,.4f);
            var rotated=Frame();
            var positive=Compare(unrotated,rotated);
            bool passedAll=cases.All(x=>x.Passed) && positive.PixelsOver8>100;
            File.WriteAllText(Path.Combine(root,"result.json"),JsonSerializer.Serialize(
                new { passed=passedAll, syntheticOnly=true, inputs, supported, cases, positive },
                new JsonSerializerOptions { WriteIndented=true }));
            Console.WriteLine("Temporal multisample audit: "+passedAll);
            return passedAll?0:1;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 2; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}