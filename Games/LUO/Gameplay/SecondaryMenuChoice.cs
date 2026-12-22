using System.Numerics;

namespace LUO.Game.Gameplay;

public sealed record SecondaryMenuChoiceOption(int Index, string Label, Vector4 Bounds, Vector4 Clip,
    Vector4 LabelBounds, Vector4 CheckBounds, bool Checked, bool Focused, bool Enabled = true);
public sealed record SecondaryMenuChoicePopup(Vector4 Viewport, IReadOnlyList<SecondaryMenuChoiceOption> Options,
    float ScrollOffset, float MaxScroll)
{
    public const float FontSize = 27, RowHeight = 54;

    public static SecondaryMenuChoicePopup Create(IReadOnlyList<string> labels, int selected, int focused,
        float offset, Func<string, float, float> measure, Func<int, bool>? enabled = null)
    {
        ArgumentNullException.ThrowIfNull(measure);
        float[] widths = new float[labels.Count];
        for (int i = 0; i < labels.Count; i++)
        {
            float width = measure(labels[i], FontSize);
            if (!float.IsFinite(width) || width < 0) throw new ArgumentException("Invalid text width", nameof(measure));
            widths[i] = MathF.Ceiling(width);
        }
        float w = Math.Clamp((widths.Length == 0 ? 0 : widths.Max()) + 32, 52, 1200);
        float h = Math.Clamp(labels.Count * RowHeight, RowHeight, 432);
        Vector4 viewport = new((1672 - w) * .5f, (941 - h) * .5f, w, h);
        float max = MathF.Max(0, labels.Count * RowHeight - h);
        offset = float.IsFinite(offset) ? Math.Clamp(offset, 0, max) : 0;
        List<SecondaryMenuChoiceOption> options = [];
        for (int i = 0; i < labels.Count; i++)
        {
            float y = viewport.Y + i * RowHeight - offset;
            float top = MathF.Max(viewport.Y, y), bottom = MathF.Min(viewport.Y + h, y + RowHeight);
            if (bottom <= top) continue;
            options.Add(new(i, labels[i], new(viewport.X, y, w, RowHeight), new(viewport.X, top, w, bottom - top),
                new(viewport.X, y, w - 28, RowHeight), new(viewport.X + widths[i] + 3, y + 14, 24, 26),
                i == selected, i == focused, enabled?.Invoke(i) ?? true));
        }
        return new(viewport, options, offset, max);
    }

    public static float EnsureVisible(int index, int count, float offset)
    {
        float max = MathF.Max(0, count * RowHeight - 432);
        if (index * RowHeight < offset) offset = index * RowHeight;
        if ((index + 1) * RowHeight > offset + 432) offset = (index + 1) * RowHeight - 432;
        return Math.Clamp(offset, 0, max);
    }
}
