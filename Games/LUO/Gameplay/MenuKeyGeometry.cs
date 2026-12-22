using System.Numerics;

namespace LUO.Game.Gameplay;

// Pixel-center coverage of the line quads in Unity's LuoMenuMark.
internal sealed class MenuKeyGeometry
{
    private static readonly (float X0, float Y0, float X1, float Y1)[] Frame =
    [
        (4,1,36,1), (4,31,36,31), (1,4,1,28), (39,4,39,28),
        (1,4,4,1), (36,1,39,4), (1,28,4,31), (36,31,39,28)
    ];
    private static readonly (float X0, float Y0, float X1, float Y1)[] Return =
    [
        (32,27,32,13), (32,13,7,13), (7,13,14,20), (7,13,14,6)
    ];
    private readonly Dictionary<(Vector4 Rect, int Width, int Height, bool Return), Vector4[]> cache = [];

    public Vector4[] Get(Vector4 rect, int width, int height, bool isReturn)
    {
        var key = (rect, width, height, isReturn);
        if (cache.TryGetValue(key, out var existing)) return existing;
        var stage = MenuArtwork.FitStage(width, height);
        var normalized = MenuArtwork.StageRect(stage, rect);
        float left = normalized.X * width, top = normalized.Y * height;
        float w = normalized.Z * width, h = normalized.W * height;
        float radius = (isReturn ? 2.4f : 1.6f) * h / 32 * .5f;
        var segments = (isReturn ? Return : Frame).Select(line =>
        {
            var a = new Vector2(left + line.X0 * w / 40, top + (32 - line.Y0) * h / 32);
            var b = new Vector2(left + line.X1 * w / 40, top + (32 - line.Y1) * h / 32);
            var d = b - a;
            return (A: a, D: d, LengthSquared: d.LengthSquared());
        }).ToArray();
        bool Covered(int x, int y)
        {
            var p = new Vector2(x + .5f, y + .5f);
            foreach (var (a, d, lengthSquared) in segments)
            {
                if (lengthSquared <= 0) continue;
                var v = p - a;
                float dot = Vector2.Dot(v, d);
                float cross = v.X * d.Y - v.Y * d.X;
                if (dot >= 0 && dot <= lengthSquared && cross * cross <= radius * radius * lengthSquared)
                    return true;
            }
            return false;
        }
        int x0 = Math.Max(0, (int)MathF.Floor(left - radius));
        int x1 = Math.Min(width, (int)MathF.Ceiling(left + w + radius));
        int y0 = Math.Max(0, (int)MathF.Floor(top - radius));
        int y1 = Math.Min(height, (int)MathF.Ceiling(top + h + radius));
        List<Vector4> spans = [];
        Dictionary<(int Start, int End), int> previous = [];
        for (int y = y0; y < y1; y++)
        {
            Dictionary<(int Start, int End), int> current = [];
            for (int x = x0; x < x1;)
            {
                if (!Covered(x, y)) { x++; continue; }
                int start = x++;
                while (x < x1 && Covered(x, y)) x++;
                var range = (start, x);
                if (previous.TryGetValue(range, out int index))
                {
                    var span = spans[index];
                    span.W++;
                    spans[index] = span;
                }
                else
                {
                    index = spans.Count;
                    spans.Add(new(start, y, x - start, 1));
                }
                current.Add(range, index);
            }
            previous = current;
        }
        var result = spans.Select(r => new Vector4(r.X / width, r.Y / height, r.Z / width, r.W / height)).ToArray();
        if (cache.Count >= 128) cache.Clear();
        cache.Add(key, result);
        return result;
    }
}
