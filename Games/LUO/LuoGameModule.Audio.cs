using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    public SubtitleTimeline Subtitles { get; } = new();
    private readonly Dictionary<uint, bool> audioVoices = [];
    private readonly HashSet<uint> pausedAudioVoices = [];
    private readonly HashSet<uint> pendingAudioPauses = [];
    private readonly HashSet<uint> audioPauseWarnings = [];

    private static bool AudioPositionAvailable(GameContext context, uint voice)
    {
        try { return context.Audio.TryGetVoicePosition(voice, out _); }
        catch (Exception e) when (e is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
        { return false; }
    }

    private void PruneAudioVoices(GameContext context)
    {
        foreach (var (voice, canQuery) in audioVoices.ToArray())
        {
            if (pausedAudioVoices.Contains(voice)) continue;
            bool available = AudioPositionAvailable(context, voice);
            if (canQuery && !available) UntrackAudioVoice(voice);
            else if (available) audioVoices[voice] = true;
        }
    }

    private void TrackAudioVoice(GameContext context, uint voice, AudioBus bus)
    {
        if (voice == 0 || bus == AudioBus.Ui) return;
        PruneAudioVoices(context);
        audioVoices[voice] = AudioPositionAvailable(context, voice);
    }

    private void UntrackAudioVoice(uint voice)
    {
        audioVoices.Remove(voice);
        pausedAudioVoices.Remove(voice);
        pendingAudioPauses.Remove(voice);
        audioPauseWarnings.Remove(voice);
    }

    private bool TryPauseAudioVoice(GameContext context, uint voice, bool paused)
    {
        try { return context.Audio.SetVoicePaused(voice, paused); }
        catch (Exception e) when (e is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
        {
            if (audioPauseWarnings.Add(voice)) context.Log("Audio pause unavailable: " + e.Message);
            return false;
        }
    }

    private void ResumeAudioVoices(GameContext context)
    {
        foreach (uint voice in pausedAudioVoices.ToArray())
        {
            if (TryPauseAudioVoice(context, voice, false)) pausedAudioVoices.Remove(voice);
            else if (audioVoices.GetValueOrDefault(voice) && !AudioPositionAvailable(context, voice))
                UntrackAudioVoice(voice);
            else if (audioPauseWarnings.Add(voice)) context.Log("Audio voice resume failed: " + voice);
        }
    }

    private void PauseAudioVoices(GameContext context)
    {
        foreach (uint voice in pendingAudioPauses.ToArray())
        {
            if (TryPauseAudioVoice(context, voice, true))
            {
                pendingAudioPauses.Remove(voice);
                pausedAudioVoices.Add(voice);
            }
            else if (!audioVoices.GetValueOrDefault(voice) || !AudioPositionAvailable(context, voice))
                UntrackAudioVoice(voice);
            else if (audioPauseWarnings.Add(voice)) context.Log("Audio voice pause failed: " + voice);
        }
    }

    private void SetPaused(GameContext context, bool paused)
    {
        if (context.Paused == paused) return;
        context.Paused = paused;
        if (!paused) { pendingAudioPauses.Clear(); ResumeAudioVoices(context); return; }
        PruneAudioVoices(context);
        foreach (uint voice in audioVoices.Keys)
            if (!pausedAudioVoices.Contains(voice)) pendingAudioPauses.Add(voice);
        PauseAudioVoices(context);
    }

    // A new cue replaces the previous subtitle sequence. Text remains available when audio is muted.
    public void PlaySubtitledCue(GameContext context, string path, IEnumerable<SubtitleCue> subtitles,
        AudioBus bus = AudioBus.Effects)
    {
        if (settings.ShowSubtitles) Subtitles.Start(subtitles);
        else Subtitles.Stop();
        PlayCue(context, path, bus);
    }
}
