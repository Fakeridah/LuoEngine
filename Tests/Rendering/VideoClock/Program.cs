using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Rendering;

internal static class Program
{
    [DllImport("user32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
        nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll", ExactSpelling=true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [DllImport("LuoNative", CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern int LuoAudioInspectFile(string path,out int frames,out int channels,out int rate);

    static string Sha(string path)
    {
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
    static void Require(bool condition,string message)
    {
        if(!condition) throw new InvalidDataException(message);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeVideoInfo { public int Width,Height; public long Duration100ns; }
    [DllImport("LuoNative", CallingConvention=CallingConvention.Cdecl, CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern nint LuoVideoOpen(string path,out NativeVideoInfo info);
    [DllImport("LuoNative", CallingConvention=CallingConvention.Cdecl, ExactSpelling=true)]
    static extern int LuoVideoRead(nint video,[Out] byte[] pixels,nuint capacity,out long timestamp);
    [DllImport("LuoNative", CallingConvention=CallingConvention.Cdecl, ExactSpelling=true)]
    static extern void LuoVideoClose(nint video);

    // Decode from the beginning without seeking to obtain independent pixel references.
    static Dictionary<long,string> ReferenceFrames(string media,long[] targets)
    {
        nint reader=LuoVideoOpen(media,out var info);
        Require(reader!=0,"Reference video could not be opened.");
        try
        {
            int bytes=checked(info.Width*info.Height*4);
            byte[] next=new byte[bytes], previous=new byte[bytes];
            long[] times=targets.Distinct().Order().ToArray();
            var result=new Dictionary<long,string>();
            int index=0;
            bool haveFrame=false;
            long lastTime=-1;
            while(index<times.Length)
            {
                int status=LuoVideoRead(reader,next,(nuint)bytes,out long time);
                Require(status>=0,"Reference video decode failed.");
                if(status==0)
                {
                    Require(haveFrame,"Reference video is empty.");
                    string hash=Convert.ToHexString(SHA256.HashData(previous));
                    while(index<times.Length) result.Add(times[index++],hash);
                    break;
                }
                Require(time>=lastTime,"Reference timestamps are out of order.");
                lastTime=time;
                if(index<times.Length && times[index]<time)
                {
                    Require(haveFrame,"Reference starts after the requested time.");
                    string hash=Convert.ToHexString(SHA256.HashData(previous));
                    while(index<times.Length && times[index]<time) result.Add(times[index++],hash);
                }
                (previous,next)=(next,previous);
                haveFrame=true;
            }
            return result;
        }
        finally { LuoVideoClose(reader); }
    }

    static int Main(string[] args)
    {
        if(args.Length!=4)
        {
            Console.Error.WriteLine("Usage: VideoClock <shader-dir> <native-dll> <test1.mp4> <new-report.json>");
            return 2;
        }
        nint window=0;
        try
        {
            string native=Path.GetFullPath(args[1]), media=Path.GetFullPath(args[2]);
            Require(!File.Exists(args[3]) && !Directory.Exists(args[3]),"The report path must be new.");
            nint module=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,a,p)=>name=="LuoNative" ? module : 0);
            NativeLibrary.SetDllImportResolver(typeof(Program).Assembly,(name,a,p)=>name=="LuoNative" ? module : 0);
            Require(LuoAudioInspectFile(media,out int frames,out int channels,out int rate)==1,"Audio inspection failed.");
            Require(frames>0 && channels>0 && rate>0,"Invalid audio format.");
            double audioSeconds=(double)frames/rate;
            window=CreateWindowExW(0,"STATIC","Video clock diagnostic",0x00cf0000,0,0,32,32,0,0,0,0);
            Require(window!=0,"Hidden window creation failed.");
            using var renderer=new Renderer(window,32,32,Path.Combine(args[0],"Lit.hlsl"));
            var open=Stopwatch.StartNew();
            using var video=renderer.OpenVideo("test1-clock",media);
            open.Stop();
            Require(video.DurationSeconds>0,"Invalid video duration.");
            Require(Math.Abs(video.DurationSeconds-audioSeconds)<.2,"Video and audio durations differ by more than 200 ms.");
            var currentField=typeof(VideoTexture).GetField("current",BindingFlags.Instance|BindingFlags.NonPublic)
                ?? throw new MissingFieldException("VideoTexture.current");
            var samples=new List<object>();
            double maxAge=0, duration=video.DurationSeconds;
            double[] requests={0,.04,.1,.5,1.25,3.33,5,9.9,3.33,duration-.01,5,duration-.01,duration,
                duration+.05,2*duration+.5,.1,0};
            long durationTicks=(long)Math.Round(duration*10_000_000.0);
            long Normalize(double t)=>(long)(t*10_000_000.0)%durationTicks;
            long[] audioPositions={0,frames-1L,frames,frames,frames+4800L,100L*frames+rate/2};
            double AudioPhase(long samplesPlayed)=>(samplesPlayed%frames)/(double)rate;
            long ReferenceTick(long samplesPlayed)=>Math.Min((long)(AudioPhase(samplesPlayed)*10_000_000.0),durationTicks-1);
            var references=ReferenceFrames(media,requests.Select(Normalize)
                .Concat(audioPositions.Select(ReferenceTick)).ToArray());
            foreach(double requested in requests)
            {
                var watch=Stopwatch.StartNew();
                video.Update(requested);
                watch.Stop();
                object frame=currentField.GetValue(video) ?? throw new InvalidDataException("No current frame.");
                long timestamp=(long)(frame.GetType().GetProperty("Time")!.GetValue(frame)
                    ?? throw new InvalidDataException("No frame timestamp."));
                var pixels=(byte[])frame.GetType().GetProperty("Pixels")!.GetValue(frame)!;
                string frameHash=Convert.ToHexString(SHA256.HashData(pixels));
                Require(frameHash==references[Normalize(requested)],$"Frame pixels differ at {requested:F6}s.");
                double normalized=Normalize(requested)/10_000_000.0;
                double presented=timestamp/10_000_000.0;
                double age=normalized-presented;
                Require(age>=-.001 && age<.25,$"Frame age {age:F6}s at {requested:F6}s.");
                maxAge=Math.Max(maxAge,age);
                samples.Add(new {requestedSeconds=requested,normalizedSeconds=normalized,
                    presentedSeconds=presented,frameAgeSeconds=age,frameSha256=frameHash.ToLowerInvariant(),updateMilliseconds=watch.Elapsed.TotalMilliseconds});
                Console.WriteLine($"requested={requested:F3}s normalized={normalized:F3}s frame={presented:F3}s age={age:F3}s update={watch.Elapsed.TotalMilliseconds:F1}ms");
            }
            var audioDrivenSamples=new List<object>();
            using(var audioDriven=renderer.OpenVideo("audio-driven",media,loop:false))
            {
                var field=typeof(VideoTexture).GetField("current",BindingFlags.Instance|BindingFlags.NonPublic)!;
                foreach(long position in audioPositions)
                {
                    double phase=AudioPhase(position);
                    audioDriven.Update(phase);
                    object frame=field.GetValue(audioDriven)!;
                    byte[] pixels=(byte[])frame.GetType().GetProperty("Pixels")!.GetValue(frame)!;
                    string hash=Convert.ToHexString(SHA256.HashData(pixels));
                    Require(hash==references[ReferenceTick(position)],$"Audio-driven frame differs at sample {position}.");
                    audioDrivenSamples.Add(new { simulatedAudioSamples=position,phaseSeconds=phase,
                        frameSha256=hash.ToLowerInvariant() });
                }
            }
            var availableSamples=new List<object>();
            double firstAvailableCall=0, idleCatchup=0;
            using(var progressive=renderer.OpenVideo("progressive",media))
            {
                object CurrentFrame()=>currentField.GetValue(progressive)
                    ?? throw new InvalidDataException("No progressive frame.");
                string CurrentHash()
                {
                    object f=CurrentFrame();
                    return Convert.ToHexString(SHA256.HashData((byte[])f.GetType().GetProperty("Pixels")!.GetValue(f)!));
                }
                double FrameSeconds()=>((long)CurrentFrame().GetType().GetProperty("Time")!.GetValue(CurrentFrame())!)/10_000_000.0;
                void WaitAvailable(double requested)
                {
                    double normalized=Normalize(requested)/10_000_000.0;
                    var elapsed=Stopwatch.StartNew();
                    double maxCall=0;
                    while(true)
                    {
                        var call=Stopwatch.StartNew();
                        progressive.UpdateAvailable(requested);
                        call.Stop(); maxCall=Math.Max(maxCall,call.Elapsed.TotalMilliseconds);
                        double presented=FrameSeconds();
                        if(presented>=normalized-.05 && presented<=normalized+.001 &&
                            CurrentHash()==references[Normalize(requested)])
                        {
                            availableSamples.Add(new {requestedSeconds=requested,presentedSeconds=presented,
                                waitMilliseconds=elapsed.Elapsed.TotalMilliseconds,maxCallMilliseconds=maxCall});
                            return;
                        }
                        if(elapsed.Elapsed.TotalSeconds>30) throw new TimeoutException("Progressive frame did not catch up.");
                        Thread.Sleep(1);
                    }
                }
                var first=Stopwatch.StartNew();
                progressive.UpdateAvailable(duration-.01);
                first.Stop();
                Require(first.Elapsed.TotalMilliseconds<1000,"Progressive update blocked on decoding.");
                // The decoder should discard obsolete frames even if the render loop does not poll.
                var gateField=typeof(VideoTexture).GetField("gate",BindingFlags.Instance|BindingFlags.NonPublic)!;
                var queueField=typeof(VideoTexture).GetField("ready",BindingFlags.Instance|BindingFlags.NonPublic)!;
                object gate=gateField.GetValue(progressive)!;
                bool BufferedTail()
                {
                    lock(gate)
                        foreach(object f in (System.Collections.IEnumerable)queueField.GetValue(progressive)!)
                            if((long)f.GetType().GetProperty("Time")!.GetValue(f)! >= durationTicks-500_000) return true;
                    return false;
                }
                var idle=Stopwatch.StartNew();
                while(!BufferedTail())
                {
                    if(idle.Elapsed.TotalSeconds>30) throw new TimeoutException("Idle decoder did not catch up.");
                    Thread.Sleep(10);
                }
                idle.Stop();
                firstAvailableCall=first.Elapsed.TotalMilliseconds;
                idleCatchup=idle.Elapsed.TotalMilliseconds;
                WaitAvailable(duration-.01);
                // Switching to the synchronous API while a seek is pending must still select the correct frame.
                progressive.UpdateAvailable(.5);
                progressive.Update(.5);
                Require(CurrentHash()==references[Normalize(.5)],"Synchronous handoff after an asynchronous seek failed.");
                WaitAvailable(duration+.05);
                progressive.UpdateAvailable(3.33);
                progressive.UpdateAvailable(.5);
                progressive.UpdateAvailable(.1);
                progressive.Update(.1);
                Require(CurrentHash()==references[Normalize(.1)],"Rapid seek handoff failed.");
                bool invalid=false;
                try { progressive.UpdateAvailable(double.NaN); } catch(ArgumentOutOfRangeException) { invalid=true; }
                Require(invalid,"Invalid progressive time was accepted.");
            }
            var report=new { scope="Video decode timestamps and audio file duration. Audio-driven positions are simulated. No audio device or runtime synchronization was tested.",
                mediaSha256=Sha(media),nativeSha256=Sha(native),video.Width,video.Height,video.DurationSeconds,
                audioFrames=frames,audioChannels=channels,audioSampleRate=rate,audioSeconds,
                reference="Sequential native decode, exact RGBA SHA256 at each requested time.",
                openMilliseconds=open.Elapsed.TotalMilliseconds,maxFrameAgeSeconds=maxAge,samples,audioDrivenSamples,availableSamples,
                firstAvailableCallMilliseconds=firstAvailableCall, idleCatchupMilliseconds=idleCatchup };
            using var output=new FileStream(args[3],FileMode.CreateNew,FileAccess.Write);
            JsonSerializer.Serialize(output,report,new JsonSerializerOptions { WriteIndented=true });
            Console.WriteLine($"Audio {audioSeconds:F6}s; video {duration:F6}s; open {open.Elapsed.TotalMilliseconds:F1}ms.");
            return 0;
        }
        catch(Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { if(window!=0) DestroyWindow(window); }
    }
}
