using Luo.Engine;

namespace LUO.Game.Gameplay;

public static class AudioLevels
{
    public static float Normalize(float volume) => float.IsFinite(volume) ? Math.Clamp(volume, 0, 1) : 0;

    public static float Volume(GameSettings settings, AudioBus bus)
    {
        float channel = bus switch
        {
            AudioBus.Ui => settings.UiVolume,
            AudioBus.Music => settings.MusicVolume,
            AudioBus.Effects => settings.EffectsVolume,
            _ => throw new ArgumentOutOfRangeException(nameof(bus))
        };
        return Normalize(settings.MasterVolume) * Normalize(channel);
    }

    public static void Apply(IAudioSystem audio, GameSettings settings)
    {
        foreach (AudioBus bus in Enum.GetValues<AudioBus>())
            audio.SetBusVolume(bus, Volume(settings, bus));
    }

    public static float Adjust(float volume, float delta) =>
        Normalize(MathF.Round((Normalize(volume) + delta) * 20) / 20);
}
