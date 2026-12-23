namespace LUO.Game.Weapons.Ring;

/// <summary>Shared segment angles: clockwise degrees from screen-up (Unity <c>Vector3.up</c> / SignedAngle).</summary>
internal static class RingGeometry
{
    public static float Step(int segmentCount) => 360f / segmentCount;

    /// <summary>Wedge arc start (clockwise from up), matching Unity cake <c>rotZ = -step/2 + gap/2 - i*step</c>.</summary>
    public static float SegmentArcStartDegrees(int segmentIndex, int segmentCount, float gapWidthDegree) =>
        segmentIndex * Step(segmentCount) + gapWidthDegree / 2f;

    public static float SegmentArcSpanDegrees(int segmentCount, float gapWidthDegree) =>
        Step(segmentCount) - gapWidthDegree;

    /// <summary>Icon anchor: Unity <c>AngleAxis(-i * step, forward) * up</c> → <c>i * step</c> clockwise from up.</summary>
    public static float IconClockwiseDegrees(int segmentIndex, int segmentCount) =>
        segmentIndex * Step(segmentCount);
}