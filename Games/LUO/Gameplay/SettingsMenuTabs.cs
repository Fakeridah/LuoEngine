using System.Numerics;

namespace LUO.Game.Gameplay;

public sealed record SecondaryMenuTab(int Index, string Label, Vector4 Bounds, Vector4? Underline,
    bool Active, bool Focused);
public static class SettingsMenuTabs
{
    private static readonly float[] Starts = [75, 349, 606, 863, 1094, 1349, 1621];
    public static IReadOnlyList<SecondaryMenuTab> Create(bool english, SettingsMenuTab active,
        SecondaryMenuFocus focus, Func<string, float, float> measure)
    {
        string[] labels = english ? ["Display", "Graphics", "Audio", "Controls", "Interface", "Accessibility"] :
            ["显示", "图形", "声音", "操作", "界面", "辅助功能"];
        List<SecondaryMenuTab> tabs = [];
        for (int i = 0; i < labels.Length; i++)
        {
            float width = measure(labels[i], 30);
            if (!float.IsFinite(width) || width < 0) throw new ArgumentException("Invalid text width", nameof(measure));
            var bounds = new Vector4(Starts[i], 124, Starts[i + 1] - Starts[i], 68);
            bool selected = i == (int)active;
            tabs.Add(new(i, labels[i], bounds, selected ?
                new Vector4(bounds.X, 190, MathF.Min(bounds.Z, width + 8), 3) : null,
                selected, focus == new SecondaryMenuFocus(SecondaryMenuRegion.Tabs, i)));
        }
        return tabs;
    }
}
