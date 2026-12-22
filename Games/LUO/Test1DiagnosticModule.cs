using System.Numerics;
using System.Text.Json;
using Luo.Engine;

namespace LUO.Game;

// Standalone diagnostic for the enabled Unity Test1 scene.
public sealed class Test1DiagnosticModule : IGameModule
{
    private const string VideoName = "test1-video";
    private sealed class Manifest
    {
        public CameraInfo Camera { get; set; } = new();
        public VideoInfo Video { get; set; } = new();
        public PlaneInfo[] Planes { get; set; } = [];
        public TextInfo Text { get; set; } = new();
    }
    private sealed class CameraInfo
    {
        public int SourceId { get; set; }
        public Vector3 Position { get; set; }
        public Quaternion Rotation { get; set; } = Quaternion.Identity;
        public float OrthographicSize { get; set; }
        public float Near { get; set; }
        public float Far { get; set; }
    }
    private sealed class VideoInfo
    {
        public AssetInfo Asset { get; set; } = new();
        public bool Loop { get; set; }
        public bool PlayOnAwake { get; set; }
        public int RenderMode { get; set; }
        public int TargetCamera { get; set; }
        public int AspectRatioMode { get; set; }
        public int TimeUpdateMode { get; set; }
        public int AudioOutputMode { get; set; }
        public float TargetCameraAlpha { get; set; }
        public float PlaybackSpeed { get; set; }
    }
    private sealed class AssetInfo { public string Path { get; set; } = ""; }
    private sealed class PlaneInfo
    {
        public uint SourceId { get; set; }
        public string? SurfaceEffect { get; set; }
        public MaterialInfo Material { get; set; } = new();
    }
    private sealed class MaterialInfo { public Dictionary<string, TextureInfo> Textures { get; set; } = new(); }
    private sealed class TextureInfo
    {
        public Vector2 Scale { get; set; } = Vector2.One;
        public Vector2 Offset { get; set; }
    }
    private sealed class TextInfo
    {
        public Vector3 Position { get; set; }
        public Quaternion Rotation { get; set; } = Quaternion.Identity;
    }

    private readonly Manifest manifest = ReadManifest();
    private readonly Func<double> unscaledSeconds;
    private double scaledTime, videoTime, videoEpoch;
    private double audioAnchorClock, audioAnchorSeconds;
    private bool audioClock, audioClockLost;
    private AudioVoicePosition lastPosition;

    private static bool ValidPosition(AudioVoicePosition p, bool loop) =>
        p.SampleRate > 0 && p.FrameCount > 0 && p.Loop == loop;

    private static double PositionSeconds(AudioVoicePosition p) {
        ulong frames = p.Loop ? p.FramesPlayed % (ulong)p.FrameCount :
            Math.Min(p.FramesPlayed, (ulong)p.FrameCount);
        return (double)frames / p.SampleRate;
    }

    public Test1DiagnosticModule() : this(() =>
        (double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency) { }

    public Test1DiagnosticModule(Func<double> unscaledSeconds) =>
        this.unscaledSeconds = unscaledSeconds ?? throw new ArgumentNullException(nameof(unscaledSeconds));
    private uint sound, voice;
    private bool playing;

    private static Manifest ReadManifest()
    {
        using var stream = typeof(Test1DiagnosticModule).Assembly.GetManifestResourceStream("LUO.Game.Test1.scene.json")
            ?? throw new InvalidDataException("Missing Test1 scene manifest");
        return JsonSerializer.Deserialize<Manifest>(stream, LuoJson.Options)
            ?? throw new InvalidDataException("Invalid Test1 scene manifest");
    }

    public void Initialize(GameContext context)
    {
        if (context.Level.Id != "diagnostic.test1")
            throw new InvalidDataException("Test1 diagnostic level mismatch");
        scaledTime = videoTime = 0;
        var camera = manifest.Camera;
        context.Camera.Position = camera.Position;
        context.Camera.Rotation = camera.Rotation;
        context.Camera.OrthographicSize = camera.OrthographicSize;
        context.Camera.Near = camera.Near;
        context.Camera.Far = camera.Far;
        context.Rendering.Clear();
        LUO.Game.Gameplay.SceneLighting.Apply(context.Level, context.Rendering);
        context.Rendering.ImageBasedLighting = new(LUO.Game.Gameplay.UnityTestEnvironment.SkyTexture, PreserveSceneAmbient: false);
        context.Rendering.Main.AmbientProbe = LUO.Game.Gameplay.UnityTestEnvironment.CreateProbe();
        foreach (var plane in manifest.Planes)
        {
            if (!context.Level.Objects.Any(o => o.Id == plane.SourceId))
                throw new InvalidDataException("Test1 plane missing: " + plane.SourceId);
            if (plane.SurfaceEffect == null) continue;
            if (!Enum.TryParse<SceneSurfaceEffectKind>(plane.SurfaceEffect, out var kind))
                throw new InvalidDataException("Unknown Test1 surface: " + plane.SurfaceEffect);
            var texture = plane.Material.Textures["_MainTex"];
            var uv = new Vector4(texture.Scale, texture.Offset.X, texture.Offset.Y);
            context.Rendering.Main.SurfaceEffects[plane.SourceId] = new(kind, 0, uv);
        }
        if (manifest.Video.PlayOnAwake)
        {
            string path = "Diagnostics/Test1/" + manifest.Video.Asset.Path;
            if (manifest.Video.RenderMode != 0 || manifest.Video.TargetCamera != camera.SourceId ||
                manifest.Video.AspectRatioMode != 2 || manifest.Video.TimeUpdateMode != 2 ||
                manifest.Video.AudioOutputMode != 2 || manifest.Video.PlaybackSpeed != 1)
                throw new NotSupportedException("Unsupported Test1 video settings.");
            context.Rendering.Main.CameraBackground = new(VideoName, manifest.Video.TargetCameraAlpha, Fit: SceneCameraBackgroundFit.FitHorizontally);
            playing = true;
            try
            {
                sound = context.Audio.Load(path);
                if (sound != 0) voice = context.Audio.Play(sound, loop: manifest.Video.Loop, bus: AudioBus.Music);
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or ArgumentException or NotSupportedException)
            {
                context.Log("Test1 video audio could not be loaded: " + e.Message);
            }
        }
        // The saved text plane is edge-on to the orthographic camera.
        // A visible text plane needs the original TMP font and layout.
        var textNormal = Vector3.Transform(Vector3.UnitZ, manifest.Text.Rotation);
        var viewDirection = Vector3.Transform(Vector3.UnitZ, camera.Rotation);
        if (MathF.Abs(Vector3.Dot(textNormal, viewDirection)) > 1e-4f)
            context.Log("Test1 text is visible and requires a TMP layout mapping.");
        // Start after media loading so the clock does not include decode startup.
        videoEpoch = unscaledSeconds();
        if (!double.IsFinite(videoEpoch))
        {
            Shutdown(context);
            throw new InvalidOperationException("Invalid unscaled clock.");
        }
        audioClock = audioClockLost = false;
        if (playing)
        {
            audioClock = voice != 0 && context.Audio.TryGetVoicePosition(voice, out lastPosition) &&
                ValidPosition(lastPosition, manifest.Video.Loop);
            audioAnchorClock = videoEpoch;
            audioAnchorSeconds = audioClock ? PositionSeconds(lastPosition) : 0;
            videoTime = audioAnchorSeconds;
            string path = "Diagnostics/Test1/" + manifest.Video.Asset.Path;
            // With a voice clock, the video must hold its final frame until the audio loops.
            context.Rendering.Videos.Add(new(VideoName, path, audioClock ? false : manifest.Video.Loop) { NonBlocking = true });
        }
    }

    public void FixedUpdate(GameContext context, InputState input, float dt)
    {
        if (!context.Paused && input.Pressed.Contains("Escape")) Command(context, "pause");
    }

    public void Update(GameContext context, float dt)
    {
        if (!float.IsFinite(dt) || dt < 0) return;
        if (playing)
        {
            double now = unscaledSeconds();
            if (audioClock && !audioClockLost)
            {
                if (context.Audio.TryGetVoicePosition(voice, out var position) &&
                    ValidPosition(position, manifest.Video.Loop) &&
                    position.SampleRate == lastPosition.SampleRate && position.FrameCount == lastPosition.FrameCount &&
                    position.FramesPlayed >= lastPosition.FramesPlayed)
                {
                    lastPosition = position;
                    videoTime = PositionSeconds(position);
                    if (double.IsFinite(now) && now >= audioAnchorClock)
                    {
                        audioAnchorClock = now;
                        audioAnchorSeconds = videoTime;
                    }
                }
                else
                {
                    audioClockLost = true;
                    context.Log("Test1 audio position unavailable; continuing with the unscaled clock.");
                }
            }
            if (audioClock && audioClockLost && double.IsFinite(now) && now >= audioAnchorClock)
            {
                double seconds = audioAnchorSeconds + (now - audioAnchorClock);
                double duration = (double)lastPosition.FrameCount / lastPosition.SampleRate;
                videoTime = manifest.Video.Loop ? seconds % duration : Math.Min(seconds, duration);
            }
            else if (!audioClock)
            {
                double elapsed = now - videoEpoch;
                if (double.IsFinite(elapsed) && elapsed >= 0) videoTime = Math.Max(videoTime, elapsed);
            }
        }
        if (!context.Paused) scaledTime += dt;
        context.Rendering.VideoTimeSeconds = videoTime;
        foreach (uint id in context.Rendering.Main.SurfaceEffects.Keys.ToArray())
        {
            var effect = context.Rendering.Main.SurfaceEffects[id];
            context.Rendering.Main.SurfaceEffects[id] = effect with { TimeSeconds = (float)scaledTime };
        }
    }

    public void Command(GameContext context, string command)
    {
        switch (command.Trim().ToLowerInvariant())
        {
            case "pause": context.Paused = !context.Paused; break;
            case "quit": context.RequestExit(); break;
        }
    }

    public void Shutdown(GameContext context)
    {
        if (voice != 0) context.Audio.Stop(voice);
        if (sound != 0) context.Audio.Unload(sound);
        voice = sound = 0;
        playing = false;
        context.Rendering.Clear();
    }
}
