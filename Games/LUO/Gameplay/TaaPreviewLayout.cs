using System.Numerics;

namespace LUO.Game.Gameplay;

// Coordinates and split limits follow LuoPreviewComparison and CreateComparison.
public static class TaaPreviewLayout
{
    public static readonly Vector4 Bounds = new(859, 237, 746, 431);
    public const float InitialSplit = 361f / 746f;
    public const float MinSplit = .05f, MaxSplit = .95f, KeyboardStep = .02f;

    public static float FromX(float designX) =>
        Math.Clamp((designX - Bounds.X) / Bounds.Z, MinSplit, MaxSplit);

    public static float DividerX(float split) =>
        Bounds.X + Bounds.Z * Math.Clamp(split, MinSplit, MaxSplit);

    public static bool Contains(Vector4 point) => point.X >= Bounds.X && point.Y >= Bounds.Y &&
        point.X < Bounds.X + Bounds.Z && point.Y < Bounds.Y + Bounds.W;
}
