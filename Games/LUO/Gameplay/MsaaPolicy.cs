namespace LUO.Game.Gameplay;

// Source LuoSettingsService.NormalizeMsaaSamples uses zero for disabled MSAA.
public static class MsaaPolicy
{
    public static int Normalize(int samples) => samples <= 0 ? 0 : samples >= 6 ? 8 : samples >= 3 ? 4 : 2;

    public static int RenderSamples(GameSettings settings, CatalogEntry? level)
    {
        int requested = level?.ForceAntiAliasing == true ? level.ForcedAntiAliasing : settings.MsaaSamples;
        int normalized = Normalize(requested);
        return normalized == 0 ? 1 : normalized;
    }

    // Until the host exposes device capabilities, keep the selectable choices
    // to 2x and disabled. The forced value remains separate.
    public static int NextSelectable(int samples) => Normalize(samples) == 0 ? 2 : 0;
}
