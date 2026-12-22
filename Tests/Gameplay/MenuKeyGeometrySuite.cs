using System.Numerics;
using System.Reflection;

namespace Luo.Gameplay.Tests;

internal static class MenuKeyGeometrySuite
{
    public static void Run()
    {
        var assembly = Assembly.Load("LUO.Game");
        var type = assembly.GetType("LUO.Game.Gameplay.MenuKeyGeometry", throwOnError: true)!;
        var instance = Activator.CreateInstance(type, nonPublic: true)!;
        var get = type.GetMethod("Get")!;
        Vector4[] Get(Vector4 bounds, int width, int height, bool isReturn) =>
            (Vector4[])get.Invoke(instance, [bounds, width, height, isReturn])!;

        foreach (var (width, height) in new[] { (640, 480), (1280, 720), (1920, 1080), (3440, 1440) })
        {
            foreach (var (bounds, isReturn) in new (Vector4, bool)[]
            {
                (new(64, 863, 60, 30), false),
                (new(179, 863, 36, 30), false),
                (new(1554, 863, 58, 30), false),
                (new(1569, 867, 26, 22), true),
                (new(-10, -10, 60, 30), false)
            })
            {
                var spans = Get(bounds, width, height, isReturn);
                if (spans.Length == 0 || !ReferenceEquals(spans, Get(bounds, width, height, isReturn)))
                    throw new InvalidOperationException($"Empty or uncached mark at {width}x{height}: {bounds}");
                var pixels = new HashSet<(int, int)>();
                int Pixel(float value, int scale)
                {
                    float p = value * scale;
                    int rounded = (int)MathF.Round(p);
                    if (MathF.Abs(p - rounded) > .02f)
                        throw new InvalidOperationException($"Mark edge is off the pixel grid: {p}");
                    return rounded;
                }
                foreach (var span in spans)
                {
                    int x = Pixel(span.X, width), y = Pixel(span.Y, height);
                    int w = Pixel(span.Z, width), h = Pixel(span.W, height);
                    if (x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > width || y + h > height)
                        throw new InvalidOperationException($"Mark exceeds viewport at {width}x{height}");
                    for (int py = y; py < y + h; py++)
                        for (int px = x; px < x + w; px++)
                            if (!pixels.Add((px, py)))
                                throw new InvalidOperationException($"Overlapping mark spans at {px},{py}");
                }
            }
            var frame = Get(new(1554, 863, 58, 30), width, height, false);
            var arrow = Get(new(1554, 863, 58, 30), width, height, true);
            if (frame.SequenceEqual(arrow))
                throw new InvalidOperationException($"Return and frame marks match at {width}x{height}");
        }
    }
}
