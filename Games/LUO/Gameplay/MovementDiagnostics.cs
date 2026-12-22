using System.Numerics;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

public readonly record struct MovementViolation(float MovedHu, float ThresholdHu);

// Observes displacement after movement. It never changes player velocity.
public sealed class MovementDiagnostics
{
    private Vector3 previous;
    private bool initialized;
    public int Violations { get; private set; }

    public void Reset(Vector3 position, bool clearCount = true)
    {
        if (!float.IsFinite(position.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(position));
        previous = position; initialized = true;
        if (clearCount) Violations = 0;
    }

    public static float Threshold(MovementMode mode, float toleranceHu = 8)
    {
        if (!float.IsFinite(toleranceHu) || toleranceHu < 0) throw new ArgumentOutOfRangeException(nameof(toleranceHu));
        float maxVelocityHu = mode == MovementMode.Vanilla || mode == MovementMode.SimpleKz ? 3500 : 2000;
        return maxVelocityHu * SourcePlayer.TickInterval + toleranceHu;
    }

    public MovementViolation? Sample(Vector3 position, MovementMode mode, bool enabled, float toleranceHu = 8)
    {
        if (!float.IsFinite(position.LengthSquared())) throw new ArgumentOutOfRangeException(nameof(position));
        float threshold = Threshold(mode, toleranceHu);
        float moved = initialized ? Vector3.Distance(previous, position) * SourcePlayer.HuPerUnit : 0;
        previous = position; initialized = true;
        if (!enabled || moved <= threshold) return null;
        Violations++;
        return new(moved, threshold);
    }
}
