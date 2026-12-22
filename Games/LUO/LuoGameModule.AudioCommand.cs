using LUO.Game.Gameplay;
using Luo.Engine;
using System.Globalization;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private bool HandleAudioCommand(GameContext context, string verb, string value)
    {
        if (verb != "audio") return false;
        string[] parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        GameSettings target = settingsDraft ?? settings;
        if (parts.Length == 0)
        {
            Notify(context, $"Audio: master {target.MasterVolume:P0}, music {target.MusicVolume:P0}, ui {target.UiVolume:P0}, effects {target.EffectsVolume:P0}");
            return true;
        }
        string channel = parts[0].ToLowerInvariant();
        float? current = channel switch
        {
            "master" => target.MasterVolume, "music" => target.MusicVolume,
            "ui" => target.UiVolume, "effects" => target.EffectsVolume, _ => null
        };
        if (current == null || parts.Length > 2)
        {
            Notify(context, "audio <master|music|ui|effects> [0-100]");
            return true;
        }
        if (parts.Length == 1)
        {
            Notify(context, $"{channel}: {current.Value:P0}");
            return true;
        }
        if (!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int percent) || percent > 100)
        {
            Notify(context, "audio <master|music|ui|effects> [0-100]");
            return true;
        }
        GameSettings next = target.Copy();
        float volume = percent / 100f;
        switch (channel)
        {
            case "master": next.MasterVolume = volume; break;
            case "music": next.MusicVolume = volume; break;
            case "ui": next.UiVolume = volume; break;
            case "effects": next.EffectsVolume = volume; break;
        }
        if (settingsDraft != null)
        {
            settingsDraft = next;
            if (screen == Screen.Settings) RenderSettings(context);
        }
        else
        {
            GameSettings previous = settings;
            settings = next;
            if (!SaveSettings(context))
            {
                settings = previous;
                if (!SaveSettings(context)) context.Log("Audio settings restoration failed.");
                Notify(context, "Audio settings could not be saved.");
                return true;
            }
            AudioLevels.Apply(context.Audio, settings);
        }
        Notify(context, $"{channel}: {percent}%");
        return true;
    }
}
