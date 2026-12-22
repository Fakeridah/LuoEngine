using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

public enum PaintSize { Small, Medium, Big }

// Local surface marks. The renderer projects each decal onto the scene depth.
public sealed class PaintTool
{
    public const string Texture = "Content/GokzPaintDecal.png";
    public const int MaximumMarks = 512;
    public const float SampleInterval = .1f;
    // Unity Physics.DefaultRaycastLayers excludes the Ignore Raycast layer.
    private const uint DefaultRaycastLayers = uint.MaxValue & ~(1u << 2);
    private static readonly (string Name, uint Rgb)[] colors =
    [
        ("red", 0xff0000), ("white", 0xffffff), ("black", 0x000000), ("blue", 0x0000ff),
        ("brown", 0x8b4513), ("green", 0x008000), ("yellow", 0xffff00), ("purple", 0x800080)
    ];
    private PlayerFeatureSettings settings = new();
    public PaintTool() { }
    public PaintTool(PlayerFeatureSettings settings) => Configure(settings);
    internal void Configure(PlayerFeatureSettings value) => settings = value.Validate();
    private readonly List<SceneDecal> marks = [];
    private readonly List<SceneRenderFeatures> bound = [];
    private Vector3 lastPoint;
    private bool hasLast, wasHeld;
    private float untilSample;

    public static IReadOnlyList<string> ColorNames { get; } = colors.Select(c => c.Name).ToArray();
    public static bool ValidColor(string? name) => colors.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static bool TryGetPaletteColor(Vector4 color, out string name)
    {
        foreach (var (label, rgb) in colors)
        {
            var candidate = new Vector4((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
            if (Vector4.DistanceSquared(color, candidate) <= 1e-8f)
            { name = label; return true; }
        }
        name = "";
        return false;
    }
    // Match the source material selection, which uses the closest RGBA palette entry.
    public static string ClosestPaletteColor(Vector4 color)
    {
        if (!float.IsFinite(color.X) || !float.IsFinite(color.Y) ||
            !float.IsFinite(color.Z) || !float.IsFinite(color.W))
            throw new ArgumentException("Invalid paint color.");
        string closest = colors[0].Name;
        float distance = float.PositiveInfinity;
        foreach (var (name, rgb) in colors)
        {
            var candidate = new Vector4((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
            float d = Vector4.DistanceSquared(color, candidate);
            if (d < distance) { distance = d; closest = name; }
        }
        return closest;
    }
    public int Count => marks.Count;
    public IReadOnlyList<SceneDecal> Marks => marks;

    public static float DiameterHu(PaintSize size) => size switch
    {
        PaintSize.Small => 4 * .05f / .13f,
        PaintSize.Big => 4 * .4f / .13f,
        _ => 4
    };

    public static bool ValidDiameter(float value) => float.IsFinite(value) && value >= 1 && value <= 32;

    public static float DiameterHu(PaintSize size, float? custom) =>
        custom is { } diameter && ValidDiameter(diameter) ? diameter : DiameterHu(size);

    public static PaintSize ClosestSize(float diameter)
    {
        PaintSize closest = PaintSize.Small;
        float distance = float.PositiveInfinity;
        foreach (PaintSize size in Enum.GetValues<PaintSize>())
        {
            float d = MathF.Abs(diameter - DiameterHu(size));
            if (d < distance) { distance = d; closest = size; }
        }
        return closest;
    }

    private static float Linear(uint value)
    {
        float c = value / 255f;
        return c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);
    }

    public static SceneDecal Project(Vector3 point, Vector3 normal, Quaternion cameraRotation, string color, PaintSize size) =>
        Project(point, normal, cameraRotation, color, DiameterHu(size));

    public static SceneDecal Project(Vector3 point, Vector3 normal, Quaternion cameraRotation, string color, float diameterHu)
    {
        if (!float.IsFinite(point.LengthSquared()) || !float.IsFinite(normal.LengthSquared()) ||
            normal.LengthSquared() < 1e-8f || !float.IsFinite(cameraRotation.LengthSquared()) ||
            cameraRotation.LengthSquared() < 1e-8f || !ValidColor(color) || !ValidDiameter(diameterHu))
            throw new ArgumentException("Invalid paint projection.");
        normal = Vector3.Normalize(normal);
        Vector3 cameraUp = Vector3.Transform(Vector3.UnitY, Quaternion.Normalize(cameraRotation));
        Vector3 up = cameraUp - normal * Vector3.Dot(cameraUp, normal);
        if (up.LengthSquared() < .000001f)
        {
            Vector3 fallback = MathF.Abs(normal.X) < .9f ? Vector3.UnitX : Vector3.UnitZ;
            up = fallback - normal * Vector3.Dot(fallback, normal);
        }
        up = Vector3.Normalize(up);
        Vector3 forward = -normal, right = Vector3.Normalize(Vector3.Cross(up, forward));
        up = Vector3.Cross(forward, right);
        var orientation = new Matrix4x4(
            right.X, right.Y, right.Z, 0, up.X, up.Y, up.Z, 0,
            forward.X, forward.Y, forward.Z, 0, 0, 0, 0, 1);
        float diameter = diameterHu / SourcePlayer.HuPerUnit;
        var localToWorld = Matrix4x4.CreateScale(diameter, diameter, .02f) * orientation *
            Matrix4x4.CreateTranslation(point + normal * .002f);
        if (!Matrix4x4.Invert(localToWorld, out var inverse)) throw new ArgumentException("Invalid paint transform.");
        uint rgb = colors.First(c => c.Name.Equals(color, StringComparison.OrdinalIgnoreCase)).Rgb;
        return new SceneDecal(inverse, new Vector4(Linear(rgb >> 16), Linear((rgb >> 8) & 255), Linear(rgb & 255), 1), Texture);
    }

    private void Bind(SceneRenderPlan plan)
    {
        var current = new HashSet<SceneRenderFeatures> { plan.Main };
        foreach (var view in plan.Views) current.Add(view.Features);
        foreach (var feature in bound.Where(f => !current.Contains(f)).ToArray())
        {
            RemoveMarks(feature);
            bound.Remove(feature);
        }
        foreach (var feature in current.Where(f => !bound.Contains(f)))
        {
            feature.Decals.AddRange(marks);
            bound.Add(feature);
        }
    }

    private void RemoveMarks(SceneRenderFeatures feature)
    {
        foreach (var mark in marks)
        {
            int index = feature.Decals.LastIndexOf(mark);
            if (index >= 0) feature.Decals.RemoveAt(index);
        }
    }

    public bool Place(GameContext context, string color, PaintSize size) => Place(context, color, DiameterHu(size));

    public bool Place(GameContext context, string color, float diameterHu)
    {
        if (!settings.PaintEnabled) return false;
        var camera = context.Camera;
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, camera.Rotation);
        var straight = forward * Math.Clamp(camera.Far, .01f, 1000);
        // D33: solid world raycast comes from the Source brush world when set.
        var hit = context.WorldQuery is { } world
            ? world.Raycast(camera.Position, straight, DefaultRaycastLayers, 0, false)
            : context.Physics.Raycast(camera.Position, straight, mask: DefaultRaycastLayers, sensors: false);
        if (hit is not { } h || h.Normal.LengthSquared() < 1e-8f) return false;
        if (hasLast && Vector3.DistanceSquared(h.Point, lastPoint) * SourcePlayer.HuPerUnit * SourcePlayer.HuPerUnit < 1) return false;
        var mark = Project(h.Point, h.Normal, camera.Rotation, color, diameterHu);
        Bind(context.Rendering);
        marks.Add(mark);
        foreach (var feature in bound) feature.Decals.Add(mark);
        if (marks.Count > settings.MaximumPaintMarks)
        {
            var oldest = marks[0]; marks.RemoveAt(0);
            foreach (var feature in bound)
            {
                int index = feature.Decals.IndexOf(oldest);
                if (index >= 0) feature.Decals.RemoveAt(index);
            }
        }
        lastPoint = h.Point; hasLast = true;
        return true;
    }

    public bool Tick(GameContext context, float dt, bool pressed, bool held, string color, PaintSize size) =>
        Tick(context, dt, pressed, held, color, DiameterHu(size));

    public bool Tick(GameContext context, float dt, bool pressed, bool held, string color, float diameterHu)
    {
        if (!float.IsFinite(dt) || dt < 0) throw new ArgumentOutOfRangeException(nameof(dt));
        if (!settings.PaintEnabled) { StopHolding(); return false; }
        if (!held) { wasHeld = false; untilSample = 0; }
        else if (wasHeld) untilSample = MathF.Max(0, untilSample - dt);
        bool placed = false;
        if (pressed || (held && (!wasHeld || untilSample <= .000001f)))
        {
            placed = Place(context, color, diameterHu);
            untilSample = settings.PaintInterval;
        }
        wasHeld = held;
        return placed;
    }

    public void StopHolding() { wasHeld = false; untilSample = 0; }

    public void Clear()
    {
        foreach (var feature in bound) RemoveMarks(feature);
        bound.Clear(); marks.Clear(); hasLast = false; StopHolding();
    }
}
