using System.Numerics;
using Luo.Engine;

namespace Luo.Gameplay.Tests;

internal sealed class PauseTestAudio : IAudioSystem
{
    internal readonly Dictionary<uint, bool> Voices = [];
    internal readonly Dictionary<uint, AudioBus> Buses = [];
    internal readonly List<(uint Voice, bool Paused)> PauseCalls = [];
    internal readonly List<uint> Stops = [];
    internal uint LastVoice { get; private set; }
    internal bool FailNextPause { get; set; }
    internal bool FailNextResume { get; set; }

    public uint Load(string asset) => 1;
    public void Unload(uint sound) { Voices.Clear(); Buses.Clear(); }
    public uint Play(uint sound, float volume = 1, bool loop = false, Vector3? position = null,
        float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1)
    {
        uint voice = ++LastVoice;
        Voices[voice] = false; Buses[voice] = bus;
        return voice;
    }
    public bool TryGetVoicePosition(uint voice, out AudioVoicePosition position)
    {
        position = new(0, 48000, 48000, false);
        return Voices.ContainsKey(voice);
    }
    public bool SetVoicePaused(uint voice, bool paused)
    {
        PauseCalls.Add((voice, paused));
        if (paused && FailNextPause) { FailNextPause = false; return false; }
        if (!paused && FailNextResume) { FailNextResume = false; return false; }
        if (!Voices.ContainsKey(voice)) return false;
        Voices[voice] = paused;
        return true;
    }
    public void Stop(uint voice) { Stops.Add(voice); Voices.Remove(voice); Buses.Remove(voice); }
    internal void Finish(uint voice) { Voices.Remove(voice); Buses.Remove(voice); }
    public void SetVoicePosition(uint voice, Vector3 position) { }
    public void SetVoiceVolume(uint voice, float volume) { }
    public void SetListener(Vector3 position, Vector3 right) { }
    public void SetBusVolume(AudioBus bus, float volume) { }
    public void Update() { }
    public void Dispose() { }
}

internal sealed class ObservedAudio : IAudioSystem
{
    private readonly Luo.Audio.AudioSystem audio;
    internal uint LastVoice { get; private set; }
    internal ObservedAudio(string root) => audio = new(root);
    public uint Load(string asset) => audio.Load(asset);
    public void Unload(uint sound) => audio.Unload(sound);
    public uint Play(uint sound, float volume = 1, bool loop = false, Vector3? position = null,
        float maxDistance = 20, AudioBus bus = AudioBus.Effects, float pitch = 1) =>
        LastVoice = audio.Play(sound, volume, loop, position, maxDistance, bus, pitch);
    public bool TryGetVoicePosition(uint voice, out AudioVoicePosition position) => audio.TryGetVoicePosition(voice, out position);
    public void Stop(uint voice) => audio.Stop(voice);
    public bool SetVoicePaused(uint voice, bool paused) => audio.SetVoicePaused(voice, paused);
    public void SetVoicePosition(uint voice, Vector3 position) => audio.SetVoicePosition(voice, position);
    public void SetVoiceVolume(uint voice, float volume) => audio.SetVoiceVolume(voice, volume);
    public void SetListener(Vector3 position, Vector3 right) => audio.SetListener(position, right);
    public void SetBusVolume(AudioBus bus, float volume) => audio.SetBusVolume(bus, volume);
    public void Update() => audio.Update();
    public void Dispose() => audio.Dispose();
}
