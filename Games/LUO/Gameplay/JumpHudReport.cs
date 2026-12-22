using System.Globalization;

namespace LUO.Game.Gameplay;

// GokzHud.OnJumpCompleted displays the summary for six unscaled seconds.
public static class JumpHudReport
{
    public const float VisibleSeconds = 6;

    public static IReadOnlyList<string> Lines(JumpResult jump, bool showStrafes)
    {
        ArgumentNullException.ThrowIfNull(jump);
        List<string> lines =
        [
            string.Format(CultureInfo.InvariantCulture,
                "{0} | {1:0.0} HU | {2} | {3} strafes | Sync {4:0}% | Pre {5:0} / Max {6:0} HU/s | {7:0.00}s",
                jump.Kind, jump.DistanceHu, jump.Tier, jump.Strafes, jump.SyncPercent,
                jump.TakeoffSpeedHu, jump.MaxSpeedHu, jump.Airtime)
        ];
        if (!showStrafes) return lines;
        for (int i = 0; i < jump.StrafeStats.Count; i += 3)
        {
            List<string> parts = [];
            for (int j = i; j < Math.Min(i + 3, jump.StrafeStats.Count); j++)
            {
                var s = jump.StrafeStats[j];
                parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}{1} +{2:0.00}/-{3:0.00} HU/s {4:0}%",
                    j + 1, s.Direction < 0 ? "L" : "R", s.GainHu, s.LossHu, s.SyncPercent));
            }
            lines.Add(string.Join("   |   ", parts));
        }
        return lines;
    }
}
