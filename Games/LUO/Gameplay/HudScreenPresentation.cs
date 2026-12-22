using System.Globalization;
using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Unity's GokzHud uses pixel-sized, anchored RectTransforms. Coordinates here
// have a top-left origin and are physical viewport pixels.
public sealed record HudScreenText(string Text, Vector4 Pixels, Vector4 Color, float FontSize, string? FontFile = null);
public sealed record HudScreenBackground(Vector4 Pixels, Vector4 Color, string? Texture = null,
    Vector4? Uv = null, SceneSpriteSlice? Slice = null);
public sealed record HudScreenView(IReadOnlyList<HudScreenBackground> Backgrounds, IReadOnlyList<HudScreenText> Texts)
{
    public IReadOnlyList<string> SupplementalLines { get; init; } = [];
    public static HudScreenView Empty { get; } = new([], []);
}

public sealed record GokzHudData(
    bool CenterPanel, bool Timer, bool Speed, bool Keys, RunState State, float Seconds,
    float SpeedHu, float TakeoffHu, bool Grounded, bool LastPerfect, bool LastDuck,
    SpeedIndicator Indicator, HudKeys InputKeys, float SpeedFontSize, string? Feedback,
    CheckpointMenuView? Checkpoint, JumpResult? Jump = null, bool ShowStrafes = false,
    bool PreciseTimer = false, bool ShowStoppedTimer = true);

public static class SpeedFontPolicy
{
    public const float Default = .5f;
    public static float Normalize(float value) => float.IsFinite(value) ? Math.Clamp(value, .1f, 1f) : Default;
    public static float Adjust(float value, float delta) =>
        Normalize(MathF.Round((Normalize(value) + delta) * 100) / 100);
}

public static class HudScreenPresentation
{
    private readonly record struct Part(string Text, Vector4 Color);
    private sealed record Line(float Size, Part[] Parts);
    private static readonly Vector4 White = Srgb(255, 255, 255);
    private static readonly Vector4 Perfect = Srgb(64, 255, 64);
    private static readonly Vector4 Dead = Srgb(255, 32, 32);
    private static readonly Vector4 KeyOverlap = Srgb(255, 0, 0);
    private static readonly Vector4 Duck = Srgb(113, 238, 184);
    private static readonly Vector4 TimeColor = Srgb(213, 213, 213);
    private static readonly Vector4 KeyColor = Srgb(228, 188, 84);
    private static readonly Vector4 LabelColor = Srgb(241, 241, 241);
    private static readonly Vector4 Disabled = Srgb(119, 119, 119);

    // Match the byte RGB colors used in the source's rich text. Rendering tints
    // are linear RGB with straight alpha.
    private static Vector4 Srgb(byte r, byte g, byte b)
    {
        static float Linear(byte v)
        {
            float c = v / 255f;
            return c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);
        }
        return new(Linear(r), Linear(g), Linear(b), 1);
    }

    // The host supplies font metrics in pixels. Widths must include trailing
    // spaces and heights must be line advances for the same font and size.
    public static HudScreenView Build(GokzHudData data, int width, int height,
        Func<string, float, Vector2> measure)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(measure);
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        List<HudScreenBackground> backgrounds = [];
        List<HudScreenText> texts = [];

        Vector2 Measure(string value, float size)
        {
            Vector2 v = measure(value, size);
            if (!float.IsFinite(v.X) || !float.IsFinite(v.Y) || v.X < 0 || v.Y <= 0)
                throw new InvalidDataException("Invalid HUD font metrics.");
            return v;
        }
        (float Width, float Height) Size(Line line)
        {
            float w = 0, h = 0;
            foreach (var p in line.Parts)
            {
                var m = Measure(p.Text.Length == 0 ? " " : p.Text, line.Size);
                w += m.X; h = MathF.Max(h, m.Y);
            }
            return (w, h);
        }
        void DrawLines(IReadOnlyList<Line> lines, float x, float y, float boxWidth, bool centered)
        {
            foreach (var line in lines)
            {
                var size = Size(line);
                float cursor = centered ? x + (boxWidth - size.Width) * .5f : x;
                foreach (var p in line.Parts)
                {
                    var m = Measure(p.Text.Length == 0 ? " " : p.Text, line.Size);
                    if (p.Text.Length > 0)
                        texts.Add(new(p.Text, new(cursor, y + (size.Height - m.Y) * .5f, m.X, m.Y), p.Color, line.Size));
                    cursor += m.X;
                }
                y += size.Height;
            }
        }
        void CenterBlock(IReadOnlyList<Line> lines, Vector4 rect)
        {
            float total = 0;
            foreach (var line in lines) total += Size(line).Height;
            DrawLines(lines, rect.X, rect.Y + (rect.W - total) * .5f, rect.Z, true);
        }
        static string Number(float value) => value.ToString("0", CultureInfo.InvariantCulture);
        static Line Single(float size, string text, Vector4 color) => new(size, [new(text, color)]);
        static Line KeysLine(HudKeys keys)
        {
            bool overlap = keys.Left && keys.Right;
            return new(26, [new("Keys: ", White), new(keys.Left ? "A" : "_", overlap ? KeyOverlap : White),
                new(" ", White), new(keys.Forward ? "W" : "_", White), new(" ", White),
                new(keys.Back ? "S" : "_", White), new(" ", White), new(keys.Right ? "D" : "_", overlap ? KeyOverlap : White),
                new(" ", White), new(keys.Crouch ? "C" : "_", White), new(" ", White), new(keys.Jump ? "J" : "_", White)]);
        }

        float cx = width * .5f, cy = height * .5f;
        Vector4 speedColor = data.Indicator == SpeedIndicator.DeadStrafe ? Dead :
            data.Indicator == SpeedIndicator.Perfect ? Perfect : White;
        float speedScale = SpeedFontPolicy.Normalize(data.SpeedFontSize) / .5f;
        if (data.CenterPanel)
        {
            List<Line> lines = [];
            if (data.Timer)
            {
                string time = PlayerHud.FormatHudTimer(data.State, data.Seconds, data.PreciseTimer, data.ShowStoppedTimer);
                lines.Add(Single(26, time, White));
            }
            float size = MathF.Max(1, MathF.Round(26 * speedScale));
            if (data.Speed)
            {
                lines.Add(new(size, [new("Speed: ", White), new(Number(data.SpeedHu), speedColor), new(" u/s", White)]));
                if (!data.Grounded)
                {
                    List<Part> takeoff = [new("(", White), new(Number(data.TakeoffHu), data.LastPerfect ? Perfect : White), new(")", White)];
                    if (data.LastDuck) takeoff.Add(new(" C", Duck));
                    lines.Add(new(size, takeoff.ToArray()));
                }
            }
            else if (!data.Grounded && data.LastDuck) lines.Add(Single(26, "C", Duck));
            if (data.Keys) lines.Add(KeysLine(data.InputKeys));
            if (!string.IsNullOrEmpty(data.Feedback)) lines.Add(Single(26, data.Feedback, White));
            CenterBlock(lines, new(cx - 400, cy - 15, 800, 220));
        }
        else if (data.Speed)
        {
            float size = MathF.Max(1, MathF.Round(45 * speedScale));
            List<Line> lines = [Single(size, Number(data.SpeedHu), speedColor)];
            if (!data.Grounded) lines.Add(Single(size, "(" + Number(data.TakeoffHu) + ")", speedColor));
            CenterBlock(lines, new(cx - 325, height - 195, 650, 140));
        }

        if (data.Checkpoint is { } panel)
        {
            List<Line> lines = [Single(20, (panel.ShowTimeType ? (panel.NoTeleports ? "PRO " : "NUB ") : "") + panel.Time, TimeColor)];
            foreach (var item in panel.Items)
                lines.Add(new(20, [new(item.Number.ToString(CultureInfo.InvariantCulture) + ".", item.Enabled ? KeyColor : Disabled),
                    new(" ", item.Enabled ? LabelColor : Disabled), new(item.Label, item.Enabled ? LabelColor : Disabled)]));
            float w = 0, h = 0;
            foreach (var line in lines) { var size = Size(line); w = MathF.Max(w, size.Width); h += size.Height; }
            w = Math.Clamp(w, 1, 360);
            backgrounds.Add(new(new(8, cy - (h + 24) * .5f, w + 28, h + 24), new(0, 0, 0, .58f)));
            DrawLines(lines, 22, cy - h * .5f, w, false);
        }
        if (data.Jump is { } jump)
        {
            var report = JumpHudReport.Lines(jump, data.ShowStrafes);
            var lines = report.Select(line => Single(18, line, White)).ToArray();
            float h = Math.Clamp(32 + lines.Length * 25, 65, Math.Max(350, height - 80));
            CenterBlock(lines, new(cx - 600, cy + 250 - h * .5f, 1200, h));
        }
        return new(backgrounds, texts);
    }
}
