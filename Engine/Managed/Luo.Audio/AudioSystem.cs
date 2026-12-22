using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Engine;

namespace Luo.Audio;

internal static class AudioNative
{
    private const string Lib = "LuoNative";
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr LuoAudioCreate();
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void LuoAudioDestroy(IntPtr audio);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern int LuoAudioInspectFile(string path, out int frames, out int channels, out int rate);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode, ExactSpelling = true)]
    internal static extern uint LuoAudioAddFile(IntPtr audio, string path);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void LuoAudioRemove(IntPtr audio, uint sound);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern uint LuoAudioPlay(IntPtr audio, uint sound, float volume, float pitch, int loop, int spatial, float pan);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoAudioGetVoicePosition(
        IntPtr audio, uint voice, out ulong framesPlayed, out int sampleRate, out int frameCount, out int loop);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void LuoAudioStop(IntPtr audio, uint voice);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoAudioSetVoicePaused(IntPtr audio, uint voice, int paused);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoAudioSetVoice(IntPtr audio, uint voice, float volume, float pitch, int spatial, float pan);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] internal static extern void LuoAudioUpdate(IntPtr audio);
    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr LuoLastError();
    internal static Exception Error() => new InvalidOperationException(Marshal.PtrToStringUTF8(LuoLastError()) ?? "Audio error");
}

// Use from the simulation thread. Files are decoded on load and cached for the level.
public sealed class AudioSystem : IAudioSystem
{
    private sealed class Voice
    {
        internal uint Sound;
        internal float Volume, Pitch, Range;
        internal AudioBus Bus;
        internal Vector3? Position;
    }
    private readonly string root;
    private IntPtr audio;
    private bool disposed;
    private Vector3 listener, right = Vector3.UnitX;
    private readonly Dictionary<string, uint> sounds = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, Voice> voices = new();
    private readonly Dictionary<AudioBus, float> volumes = new();
    private readonly List<uint> finished = new();
    public AudioSystem(string contentRoot) => root = Path.GetFullPath(contentRoot);
    public static AudioFileInfo InspectFile(string path)
    {
        if (AudioNative.LuoAudioInspectFile(Path.GetFullPath(path), out int frames, out int channels, out int rate) == 0)
            throw AudioNative.Error();
        return new AudioFileInfo(frames, channels, rate);
    }
    private IntPtr Ensure()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (audio == IntPtr.Zero)
        {
            audio = AudioNative.LuoAudioCreate();
            if (audio == IntPtr.Zero) throw AudioNative.Error();
        }
        return audio;
    }
    private static float Volume(float v) => float.IsFinite(v) ? Math.Clamp(v, 0, 4) : throw new ArgumentOutOfRangeException(nameof(v));
    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    public uint Load(string asset)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        string path = Path.GetFullPath(Path.Combine(root, asset));
        string prefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Audio path leaves project", nameof(asset));
        if (!File.Exists(path)) throw new FileNotFoundException("Audio asset not found", path);
        if (sounds.TryGetValue(path, out uint found)) return found;
        uint sound = AudioNative.LuoAudioAddFile(Ensure(), path);
        if (sound == 0) throw AudioNative.Error();
        sounds.Add(path, sound);
        return sound;
    }
    public void Unload(uint sound)
    {
        if (audio == IntPtr.Zero) return;
        foreach (string path in sounds.Where(p => p.Value == sound).Select(p => p.Key).ToArray()) sounds.Remove(path);
        foreach (uint voice in voices.Where(p => p.Value.Sound == sound).Select(p => p.Key).ToArray()) voices.Remove(voice);
        AudioNative.LuoAudioRemove(audio, sound);
    }
    private (float volume, float pan) Mix(Voice v)
    {
        float volume = v.Volume * volumes.GetValueOrDefault(v.Bus, 1);
        if (v.Position is not { } position) return (volume, 0);
        Vector3 delta = position - listener;
        float distance = delta.Length();
        float attenuation = Math.Clamp(1 - distance / v.Range, 0, 1);
        float pan = distance > 1e-5f ? Math.Clamp(Vector3.Dot(delta / distance, right), -1, 1) : 0;
        return (volume * attenuation, pan);
    }
    public uint Play(uint sound, float volume = 1, bool loop = false, Vector3? position = null,
        float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1)
    {
        if (!sounds.ContainsValue(sound)) throw new ArgumentException("Unknown sound", nameof(sound));
        if (position is { } p && !Finite(p)) throw new ArgumentOutOfRangeException(nameof(position));
        if (!float.IsFinite(maxDistance) || maxDistance <= 0 || !float.IsFinite(pitch) || pitch < .5f || pitch > 2)
            throw new ArgumentOutOfRangeException(nameof(maxDistance));
        var v = new Voice { Sound = sound, Volume = Volume(volume), Pitch = pitch, Position = position, Range = maxDistance, Bus = bus };
        var mix = Mix(v);
        uint id = AudioNative.LuoAudioPlay(Ensure(), sound, mix.volume, pitch, loop ? 1 : 0, position.HasValue ? 1 : 0, mix.pan);
        if (id == 0) throw AudioNative.Error();
        voices.Add(id, v); return id;
    }
    public bool TryGetVoicePosition(uint voice, out AudioVoicePosition position) {
        position = default;
        if (audio == IntPtr.Zero || !voices.ContainsKey(voice)) return false;
        if (AudioNative.LuoAudioGetVoicePosition(audio, voice, out ulong frames, out int rate, out int length, out int loop) == 0)
            return false;
        position = new(frames, rate, length, loop != 0);
        return true;
    }
    public void Stop(uint voice)
    {
        if (audio != IntPtr.Zero) AudioNative.LuoAudioStop(audio, voice);
        voices.Remove(voice);
    }
    public bool SetVoicePaused(uint voice, bool paused) =>
        audio != IntPtr.Zero && voices.ContainsKey(voice) && AudioNative.LuoAudioSetVoicePaused(audio, voice, paused ? 1 : 0) != 0;
    public void SetVoicePosition(uint voice, Vector3 position)
    {
        if (!Finite(position)) throw new ArgumentOutOfRangeException(nameof(position));
        if (voices.TryGetValue(voice, out var v)) v.Position = position;
    }
    public void SetVoiceVolume(uint voice, float volume)
    {
        if (voices.TryGetValue(voice, out var v)) v.Volume = Volume(volume);
    }
    public void SetListener(Vector3 position, Vector3 directionRight)
    {
        if (!Finite(position) || !Finite(directionRight) || directionRight.LengthSquared() < 1e-8f)
            throw new ArgumentOutOfRangeException(nameof(directionRight));
        listener = position; right = Vector3.Normalize(directionRight);
    }
    public void SetBusVolume(AudioBus bus, float volume) => volumes[bus] = Volume(volume);
    public void Update()
    {
        if (audio == IntPtr.Zero) return;
        AudioNative.LuoAudioUpdate(audio);
        finished.Clear();
        foreach (var (id, voice) in voices)
        {
            var mix = Mix(voice);
            if (AudioNative.LuoAudioSetVoice(audio, id, mix.volume, voice.Pitch, voice.Position.HasValue ? 1 : 0, mix.pan) == 0)
                finished.Add(id);
        }
        foreach (uint id in finished) voices.Remove(id);
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (audio != IntPtr.Zero) { AudioNative.LuoAudioDestroy(audio); audio = IntPtr.Zero; }
        sounds.Clear(); voices.Clear();
    }
}
