using System.Numerics;
using Luo.Audio;

static void Expect(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
static void WriteWave(string file, int channels, int frames = 4410)
{
    const int rate = 44100;
    using var writer = new BinaryWriter(File.Create(file));
    int bytes = frames * channels * 2;
    writer.Write("RIFF"u8); writer.Write(36 + bytes); writer.Write("WAVE"u8);
    writer.Write("fmt "u8); writer.Write(16); writer.Write((ushort)1); writer.Write((ushort)channels);
    writer.Write(rate); writer.Write(rate * channels * 2); writer.Write((ushort)(channels * 2)); writer.Write((ushort)16);
    writer.Write("data"u8); writer.Write(bytes);
    for (int i = 0; i < frames * channels; i++) writer.Write((short)0);
}
string root = Path.Combine(AppContext.BaseDirectory, "audio-fixture-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
foreach (int channels in new[] { 1, 2 })
{
    string path = Path.Combine(root, "silence" + channels + ".wav");
    WriteWave(path, channels);
    var info = AudioSystem.InspectFile(path);
    Expect(info.Frames > 0 && info.Channels == channels && info.SampleRate == 44100, "decode PCM " + channels + " channel(s)");
}
if (args.Length == 2 && args[0] == "--clock-media")
{
    string path = Path.GetFullPath(args[1]);
    var info = AudioSystem.InspectFile(path);
    Expect(info.Frames > 0 && info.SampleRate > 0 && info.Channels > 0, "media clock metadata");
    double duration = (double)info.Frames / info.SampleRate;
    if (duration > 60) throw new ArgumentException("Clock test media must be at most 60 seconds.");
    using var media = new AudioSystem(Path.GetDirectoryName(path)!);
    uint sound = media.Load(Path.GetFileName(path));
    var watch = System.Diagnostics.Stopwatch.StartNew();
    uint voice = media.Play(sound, volume: 0, loop: true);
    ulong target = (ulong)info.Frames + (ulong)Math.Max(1, info.SampleRate / 10);
    ulong previous = 0;
    var latest = default(Luo.Engine.AudioVoicePosition);
    while (watch.Elapsed.TotalSeconds < duration + 5)
    {
        if (!media.TryGetVoicePosition(voice, out latest)) throw new Exception("Media voice disappeared");
        if (!latest.Loop || latest.SampleRate != info.SampleRate || latest.FrameCount != info.Frames ||
            latest.FramesPlayed < previous) throw new Exception("Media position changed unexpectedly");
        previous = latest.FramesPlayed;
        if (previous >= target) break;
        Thread.Sleep(2);
    }
    Expect(latest.FramesPlayed >= target, "media clock crosses loop boundary");
    double elapsed = watch.Elapsed.TotalSeconds;
    double sourceSeconds = (double)latest.FramesPlayed / info.SampleRate;
    Expect(Math.Abs(sourceSeconds - elapsed) < 1, "media source frames track elapsed time");
    Console.WriteLine($"MEDIA CLOCK channels={info.Channels} rate={info.SampleRate} lengthFrames={info.Frames} " +
        $"playedFrames={latest.FramesPlayed} phaseFrames={latest.FramesPlayed % (ulong)info.Frames} " +
        $"elapsedSeconds={elapsed:F6} sourceSeconds={sourceSeconds:F6}");
    media.Stop(voice);
    media.Unload(sound);
}
else foreach (string path in args) Console.WriteLine(path + " " + AudioSystem.InspectFile(path));
using (var audio = new AudioSystem(root))
{
    try
    {
        uint sound = audio.Load("silence1.wav");
        Expect(sound == audio.Load("silence1.wav"), "sound cache");
        uint voice = audio.Play(sound, volume: 0, loop: true, position: new Vector3(1, 0, 0));
        audio.SetListener(Vector3.Zero, Vector3.UnitX);
        audio.SetVoicePosition(voice, new(2, 0, 0));
        audio.SetBusVolume(Luo.Engine.AudioBus.Effects, .5f);
        Expect(!audio.TryGetVoicePosition(0, out _), "unknown voice has no position");
        Expect(audio.TryGetVoicePosition(voice, out var start) && start.Loop &&
            start.SampleRate == 44100 && start.FrameCount == 4410, "looping voice position metadata");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var latest = start;
        while (latest.FramesPlayed < 8820 && watch.Elapsed < TimeSpan.FromSeconds(3))
        {
            Thread.Sleep(10);
            if (!audio.TryGetVoicePosition(voice, out var current)) throw new Exception("Looping voice disappeared");
            if (current.FramesPlayed < latest.FramesPlayed) throw new Exception("Voice position moved backwards");
            latest = current;
        }
        Expect(latest.FramesPlayed >= 8820, "voice position advances across two loops");
        uint other = audio.Play(sound, volume: 0, loop: true);
        Expect(!audio.SetVoicePaused(0, true), "unknown voice cannot be paused");
        Expect(audio.SetVoicePaused(voice, true) && audio.SetVoicePaused(voice, true), "pause is idempotent");
        Thread.Sleep(120);
        Expect(audio.TryGetVoicePosition(voice, out var paused), "paused voice retains its queue");
        Expect(audio.TryGetVoicePosition(other, out var otherStart), "independent voice is active");
        audio.Update();
        Thread.Sleep(220);
        Expect(audio.TryGetVoicePosition(voice, out var stillPaused) && stillPaused.FramesPlayed == paused.FramesPlayed,
            "paused voice does not advance");
        Expect(audio.TryGetVoicePosition(other, out var otherEnd) && otherEnd.FramesPlayed > otherStart.FramesPlayed,
            "other voice advances during pause");
        Expect(audio.SetVoicePaused(voice, false) && audio.SetVoicePaused(voice, false), "resume is idempotent");
        watch.Restart();
        var resumed = stillPaused;
        while (resumed.FramesPlayed <= paused.FramesPlayed && watch.Elapsed < TimeSpan.FromSeconds(3))
        {
            Thread.Sleep(10);
            if (!audio.TryGetVoicePosition(voice, out var current)) throw new Exception("Resumed voice disappeared");
            if (current.FramesPlayed < resumed.FramesPlayed)
                throw new Exception($"Resumed position moved backwards: {resumed.FramesPlayed} to {current.FramesPlayed}");
            resumed = current;
        }
        Expect(resumed.FramesPlayed > paused.FramesPlayed, "resumed voice advances from its previous position");
        audio.Stop(other);
        audio.Update(); audio.Stop(voice);
        Expect(!audio.TryGetVoicePosition(voice, out _), "stopped voice has no position");
        Expect(!audio.SetVoicePaused(voice, false), "stopped voice cannot be resumed");
        string oneShotPath = Path.Combine(root, "one-shot.wav");
        WriteWave(oneShotPath, 1, 44100);
        uint oneShotSound = audio.Load("one-shot.wav");
        uint oneShot = audio.Play(oneShotSound, volume: 0);
        watch.Restart();
        var oneShotPosition = default(Luo.Engine.AudioVoicePosition);
        while (watch.Elapsed < TimeSpan.FromSeconds(3))
        {
            if (!audio.TryGetVoicePosition(oneShot, out oneShotPosition)) throw new Exception("One-shot ended too early");
            if (oneShotPosition.FramesPlayed >= 4096) break;
            Thread.Sleep(10);
        }
        Expect(oneShotPosition.FramesPlayed >= 4096 && audio.SetVoicePaused(oneShot, true), "one-shot pauses during playback");
        Thread.Sleep(120);
        Expect(audio.TryGetVoicePosition(oneShot, out var oneShotPaused), "paused one-shot retains its queue");
        Thread.Sleep(200);
        Expect(audio.TryGetVoicePosition(oneShot, out var oneShotStill) && oneShotStill.FramesPlayed == oneShotPaused.FramesPlayed,
            "paused one-shot remains stationary");
        Expect(audio.SetVoicePaused(oneShot, false), "one-shot resumes");
        watch.Restart();
        while (audio.TryGetVoicePosition(oneShot, out _) && watch.Elapsed < TimeSpan.FromSeconds(4)) Thread.Sleep(10);
        audio.Update();
        Expect(!audio.TryGetVoicePosition(oneShot, out _) && !audio.SetVoicePaused(oneShot, false), "one-shot completes after resuming");
        audio.Unload(oneShotSound);
        audio.Unload(sound);
        Console.WriteLine("PASS muted audio voice lifecycle");
    }
    catch (InvalidOperationException ex) when (ex.Message.Contains("CreateMasteringVoice") || ex.Message.Contains("XAudio2Create"))
    {
        Console.WriteLine("SKIP audio output device unavailable: " + ex.Message);
    }
}
Console.WriteLine("Audio tests completed.");
