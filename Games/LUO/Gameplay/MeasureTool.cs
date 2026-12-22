using System.Numerics;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

// Measures the distance between two player origins in Hammer units.
public sealed class MeasureTool
{
    public bool HasFirstPoint { get; private set; }
    public Vector3 FirstPoint { get; private set; }
    public Vector3 SecondPoint { get; private set; }
    public float DistanceHu => Vector3.Distance(FirstPoint, SecondPoint) * SourcePlayer.HuPerUnit;
    public void SetFirst(Vector3 point)
    {
        Validate(point);
        HasFirstPoint = true; FirstPoint = SecondPoint = point;
    }
    public void SetSecond(Vector3 point)
    {
        Validate(point);
        if (!HasFirstPoint) SetFirst(point);
        SecondPoint = point;
    }
    public void Clear() { HasFirstPoint = false; FirstPoint = SecondPoint = Vector3.Zero; }
    private static void Validate(Vector3 point)
    {
        if (!float.IsFinite(point.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(point));
    }
}
