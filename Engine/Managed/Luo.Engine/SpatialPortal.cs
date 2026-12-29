using System.Numerics;

namespace Luo.Engine;

// A rigid portal frame. Local +Z is the outward portal normal (Unity GetPortalPlaneNormal).
public readonly record struct PortalFrame
{
    public Vector3 Position { get; }
    public Quaternion Rotation { get; }
    public Vector2 HalfSize { get; }
    public PortalFrame(Vector3 position, Quaternion rotation, Vector2 halfSize)
    {
        if (!Finite(position) || !float.IsFinite(rotation.X) || !float.IsFinite(rotation.Y) ||
            !float.IsFinite(rotation.Z) || !float.IsFinite(rotation.W) || rotation.LengthSquared() < 1e-10f ||
            !float.IsFinite(halfSize.X) || !float.IsFinite(halfSize.Y) || halfSize.X <= 0 || halfSize.Y <= 0)
            throw new ArgumentOutOfRangeException(nameof(rotation), "Portal frame must be finite with positive dimensions.");
        Position = position; Rotation = Quaternion.Normalize(rotation); HalfSize = halfSize;
    }
    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    public Vector3 Normal => Vector3.Transform(Vector3.UnitZ, Rotation);
    // Unity PortalPlacement: LookRotation(-hit.normal) so transform.forward points into the wall.
    // RecursivePortalCamera.GetTransformedCameraPose uses transform.rotation, not outward +Z.
    public Quaternion UnityMappingRotation =>
        Quaternion.Normalize(Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI));
    public Vector3 ToLocal(Vector3 point) => Vector3.Transform(point - Position, Quaternion.Conjugate(Rotation));
    public Vector3 ToWorld(Vector3 point) => Position + Vector3.Transform(point, Rotation);
    public float SignedDistance(Vector3 point) => Vector3.Dot(point - Position, Normal);
}
public readonly record struct PortalCrossing(float Fraction, Vector3 EntryPoint, Vector3 ExitPoint, Vector3 RemainingMotion);

// Maps positions, orientations and motion between two rigid frames.
public sealed class PortalLink
{
    private static readonly Quaternion Turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
    public PortalFrame Entry { get; }
    public PortalFrame Exit { get; }
    private readonly Quaternion rotation;
    public PortalLink(PortalFrame entry, PortalFrame exit)
    {
        if (entry.HalfSize.X <= 0 || entry.HalfSize.Y <= 0 || exit.HalfSize.X <= 0 || exit.HalfSize.Y <= 0)
            throw new ArgumentException("Portal frames must be initialized.");
        Entry = entry; Exit = exit;
        rotation = Quaternion.Normalize(
            exit.UnityMappingRotation * Turn * Quaternion.Conjugate(entry.UnityMappingRotation));
    }
    public Vector3 MapPoint(Vector3 point) => Exit.Position + Vector3.Transform(point - Entry.Position, rotation);
    public Vector3 MapDirection(Vector3 direction) => Vector3.Transform(direction, rotation);
    public Quaternion MapRotation(Quaternion orientation) => Quaternion.Normalize(rotation * orientation);
    public PortalLink Reverse() => new(Exit, Entry);
    // Tests a front-to-back segment. Margin shrinks the usable rectangle on each edge.
    public bool TryCross(Vector3 start, Vector3 end, out PortalCrossing crossing, float margin = 0, float epsilon = 1e-4f)
    {
        crossing = default;
        if (!float.IsFinite(margin) || margin < 0 || !float.IsFinite(epsilon) || epsilon < 0)
            throw new ArgumentOutOfRangeException(nameof(margin));
        Vector3 a = Entry.ToLocal(start), b = Entry.ToLocal(end);
        if (!(a.Z > epsilon && b.Z <= 0)) return false;
        float t = a.Z / (a.Z - b.Z);
        Vector3 local = Vector3.Lerp(a, b, t);
        if (MathF.Abs(local.X) > Entry.HalfSize.X - margin || MathF.Abs(local.Y) > Entry.HalfSize.Y - margin) return false;
        Vector3 point = Vector3.Lerp(start, end, t);
        crossing = new(t, point, MapPoint(point), MapDirection(end - point));
        return true;
    }
}
