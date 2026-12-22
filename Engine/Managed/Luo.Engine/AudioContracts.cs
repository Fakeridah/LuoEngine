using System.Numerics;

namespace Luo.Engine;

public enum AudioBus { Effects, Music, Ui }
public readonly record struct AudioFileInfo(int Frames, int Channels, int SampleRate);
// Source sample frames processed since playback started, including repetitions.
public readonly record struct AudioVoicePosition(ulong FramesPlayed, int SampleRate, int FrameCount, bool Loop);
public interface IAudioSystem : IDisposable
{
    uint Load(string asset);
    void Unload(uint sound);
    uint Play(uint sound, float volume = 1, bool loop = false, Vector3? position = null,
        float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1);
    // False when the device or voice does not provide a playback position.
    bool TryGetVoicePosition(uint voice, out AudioVoicePosition position) { position = default; return false; }
    void Stop(uint voice);
    // Pausing preserves the queued audio and playback position. False means the voice is unavailable.
    bool SetVoicePaused(uint voice, bool paused) => false;
    void SetVoicePosition(uint voice, Vector3 position);
    void SetVoiceVolume(uint voice, float volume);
    void SetListener(Vector3 position, Vector3 right);
    void SetBusVolume(AudioBus bus, float volume);
    void Update();
}
// Useful for tests and hosts without an audio device.
public sealed class SilentAudioSystem : IAudioSystem
{
    public static readonly SilentAudioSystem Instance = new();
    public uint Load(string asset) => 0;
    public void Unload(uint sound) { }
    public uint Play(uint sound, float volume = 1, bool loop = false, Vector3? position = null,
        float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1) => 0;
    public void Stop(uint voice) { }
    public void SetVoicePosition(uint voice, Vector3 position) { }
    public void SetVoiceVolume(uint voice, float volume) { }
    public void SetListener(Vector3 position, Vector3 right) { }
    public void SetBusVolume(AudioBus bus, float volume) { }
    public void Update() { }
    public void Dispose() { }
}
