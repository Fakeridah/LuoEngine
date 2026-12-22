using System.Numerics;

namespace LUO.Game.Gameplay;

// Unscaled, design-space state of LuoApprovedMenuView's home page.
public sealed class HomeMenuPresentation
{
    private readonly Vector4[] rows = new Vector4[MenuArtwork.HomeItemCount];
    private readonly float[] focus = new float[MenuArtwork.HomeItemCount];
    private Vector2? lastPointerPixels;
    private int hovered = -1;

    public int FocusedIndex { get; private set; } = 1;
    public bool CanContinue { get; private set; }
    public bool ReducedMotion { get; private set; }
    public bool HighContrast { get; private set; }

    public HomeMenuPresentation() => Reset(false);

    public void Reset(bool canContinue)
    {
        FocusedIndex = 1;
        CanContinue = canContinue;
        ReducedMotion = HighContrast = false;
        Array.Clear(focus);
        ResetRows();
        ResetPointer();
    }

    // Reopening preserves the selected row and the per-item highlight progress.
    public void Open(bool canContinue, bool reducedMotion = false, bool highContrast = false)
    {
        CanContinue = canContinue;
        ReducedMotion = reducedMotion;
        HighContrast = highContrast;
        if (!canContinue && FocusedIndex == 0) FocusedIndex = 1;
        ResetRows();
        ResetPointer();
    }

    private void ResetRows()
    {
        for (int i = 0; i < rows.Length; i++) rows[i] = new(73, 195 + i * 57.5f, 360, 57.5f);
    }

    public void ResetPointer(Vector2? normalized = null, int width = 0, int height = 0)
    {
        lastPointerPixels = null;
        hovered = -1;
        if (normalized is { } p && IsPointer(p, width, height))
        {
            lastPointerPixels = new(p.X * width, p.Y * height);
            hovered = Hit(p, width, height);
        }
    }

    public bool Select(int index)
    {
        if ((uint)index >= rows.Length) return false;
        FocusedIndex = index;
        return true;
    }

    public void Move(int direction)
    {
        if (direction == 0) return;
        FocusedIndex = (FocusedIndex + (direction > 0 ? 1 : rows.Length - 1)) % rows.Length;
    }

    public bool CanActivate(int index) => (uint)index < rows.Length && (index != 0 || CanContinue);

    // The original changes focus on pointer entry after at least 1.5 pixels of movement.
    public void PointerMove(Vector2? normalized, int width, int height)
    {
        if (normalized is not { } p || !IsPointer(p, width, height))
        {
            hovered = -1;
            lastPointerPixels = null;
            return;
        }
        Vector2 pixels = new(p.X * width, p.Y * height);
        int hit = Hit(p, width, height);
        if (lastPointerPixels is { } previous && hit != hovered && hit >= 0 &&
            Vector2.DistanceSquared(pixels, previous) >= 2.25f)
        {
            lastPointerPixels = pixels;
            Select(hit);
        }
        else if (lastPointerPixels == null) lastPointerPixels = pixels;
        hovered = hit;
    }

    // Clicking a disabled item can focus it, but it cannot activate.
    public int Click(Vector2 pointer, int width, int height)
    {
        int hit = Hit(pointer, width, height);
        if (hit >= 0) Select(hit);
        return CanActivate(hit) ? hit : -1;
    }

    public int Hit(Vector2 pointer, int width, int height)
    {
        if (!IsPointer(pointer, width, height)) return -1;
        Vector4 stage = MenuArtwork.FitStage(width, height);
        // Later siblings are drawn over earlier ones where the animated rectangles overlap.
        for (int i = rows.Length - 1; i >= 0; i--)
        {
            Vector4 r = MenuArtwork.StageRect(stage, rows[i]);
            if (pointer.X >= r.X && pointer.X < r.X + r.Z && pointer.Y >= r.Y && pointer.Y < r.Y + r.W)
                return i;
        }
        return -1;
    }

    private static bool IsPointer(Vector2 p, int width, int height) =>
        width > 0 && height > 0 && float.IsFinite(p.X) && float.IsFinite(p.Y) &&
        p.X >= 0 && p.Y >= 0 && p.X < 1 && p.Y < 1;

    public void Tick(float unscaledDeltaTime, bool? reducedMotion = null)
    {
        if (!float.IsFinite(unscaledDeltaTime) || unscaledDeltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(unscaledDeltaTime));
        bool snap = reducedMotion ?? ReducedMotion;
        float blend = snap ? 1 : 1 - MathF.Exp(-unscaledDeltaTime * 24);
        for (int i = 0; i < rows.Length; i++)
        {
            bool selected = i == FocusedIndex;
            float step = unscaledDeltaTime / (selected ? .18f : .14f);
            focus[i] = snap ? (selected ? 1 : 0) :
                selected ? MathF.Min(1, focus[i] + step) : MathF.Max(0, focus[i] - step);
            Vector4 target = MenuArtwork.HomeTargetRect(i, FocusedIndex);
            float y = target.Y, h = target.W;
            rows[i] = new(73, rows[i].Y + (y - rows[i].Y) * blend, 360,
                rows[i].W + (h - rows[i].W) * blend);
        }
    }

    public Vector4 Row(int index) => rows[index];
    public float Highlight(int index) => 1 - MathF.Pow(1 - focus[index], 3);

    // Measure returns the preferred width in design pixels for the supplied text and font.
    public IReadOnlyList<MenuTextSpec> Texts(bool english = false, Func<MenuTextSpec, float>? measure = null)
    {
        List<MenuTextSpec> result = [];
        for (int i = 0; i < rows.Length; i++)
            result.Add(MenuArtwork.HomeLabel(i, CanContinue, Highlight(i), rows[i], english,
                i == FocusedIndex, measure, HighContrast));
        result.AddRange(MenuArtwork.StageTexts(english));
        return result;
    }

    public IReadOnlyList<MenuSpriteSpec> TrailSprites(bool english, Func<MenuTextSpec, float> measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        var texts = Texts(english, measure);
        List<MenuSpriteSpec> result = [];
        for (int i = 0; i < rows.Length; i++)
        {
            if (focus[i] <= .001f) continue;
            float width = measure(texts[i]);
            if (!float.IsFinite(width) || width < 0) throw new ArgumentException("Invalid text width", nameof(measure));
            float x = 73 + MathF.Min(345, width + 8);
            float y = rows[i].Y + rows[i].W * .5f - 30.5f;
            var pixels = MenuArtwork.HomeTrailPixels;
            for (int n = 0; n < pixels.Length; n++)
            {
                float alpha = Math.Clamp(Highlight(i) * 1.6f - n / (float)(pixels.Length - 1) * .6f, 0, 1);
                if (alpha <= 0) continue;
                Vector4 p = pixels[n];
                Vector4 rect = new(x + p.X - (1 - alpha) * 12, y + p.Y, p.Z, p.W);
                result.Add(new(MenuArtwork.WhitePixelPath, MenuArtwork.StageRect(new(0, 0, 1, 1), rect),
                    false, MenuArtwork.HomeTrailTint(alpha)));
            }
        }
        return result;
    }
}
