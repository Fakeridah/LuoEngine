using System.Numerics;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

public enum JumpKind { LongJump, Bhop }
public enum JumpTier { None, Meh, Impressive, Perfect, Godlike, Ownage, Wrecker }

public readonly record struct StrafeStatistics(int Direction, int Ticks, int GainTicks,
    float GainHu, float LossHu, float SyncPercent);

public sealed record JumpResult(int Number, JumpKind Kind, JumpTier Tier, float TakeoffSpeedHu,
    float MaxSpeedHu, float LandingSpeedHu, float Airtime, float DistanceHu,
    int Strafes, float SyncPercent, IReadOnlyList<StrafeStatistics> StrafeStats,
    bool Perfect, bool Ducked, bool Deadstrafed);

// Values are sampled immediately before movement and after its final state is written.
public readonly record struct JumpFrame(int Count, Vector3 PositionBefore, Vector3 Position,
    Vector3 VelocityBefore, Vector3 Velocity, Vector3 Up, bool WasGrounded, bool Grounded,
    float TakeoffSpeedHu, bool Perfect, bool Ducked, float YawDeltaDegrees, float Dt, MovementMode Mode);

public readonly record struct JumpObservation(bool Started, JumpResult? Completed);

public sealed class JumpStatistics
{
    private int lastCount, ticks, syncTicks, direction;
    private bool active, perfect, ducked, hasObservedGround, observedGrounded;
    private Vector3 takeoffPosition;
    private float takeoffSpeed, previousSpeed, maxSpeed, airtime;
    private readonly List<StrafeStatistics> strafes = [];
    public JumpResult? Last { get; private set; }

    public void Cancel(int count = 0, bool clearLast = false)
    {
        lastCount = count; active = false; hasObservedGround = false;
        ticks = syncTicks = direction = 0;
        strafes.Clear();
        if (clearLast) Last = null;
    }

    private static Vector3 Horizontal(Vector3 value, Vector3 up) => value - up * Vector3.Dot(value, up);
    private static float Speed(Vector3 value, Vector3 up) => Horizontal(value, up).Length() * SourcePlayer.HuPerUnit;

    public static JumpTier Tier(JumpKind kind, MovementMode mode, float distance)
    {
        ReadOnlySpan<float> limits = kind == JumpKind.LongJump
            ? mode == MovementMode.Vanilla ? [210, 235, 240, 245, 248, 250] : [215, 265, 270, 275, 280, 282]
            : mode == MovementMode.Vanilla ? [150, 230, 233, 235, 238, 240]
            : mode == MovementMode.SimpleKz ? [215, 265, 270, 275, 280, 282] : [215, 340, 345, 350, 355, 357];
        for (int i = limits.Length - 1; i >= 0; i--)
            if (distance >= limits[i]) return (JumpTier)(i + 1);
        return JumpTier.None;
    }

    public JumpObservation Observe(in JumpFrame frame, bool enabled = true)
    {
        if (!float.IsFinite(frame.Dt) || frame.Dt <= 0)
            throw new ArgumentOutOfRangeException(nameof(frame));
        if (enabled && frame.Count < lastCount) Cancel(frame.Count);
        if (!hasObservedGround)
        {
            observedGrounded = frame.WasGrounded;
            hasObservedGround = true;
        }
        // The source skips the entire observation while jumpstats are disabled.
        if (!enabled) return default;

        bool started = frame.Count != lastCount && frame.Count > 0;
        if (started)
        {
            takeoffPosition = frame.PositionBefore;
            takeoffSpeed = frame.TakeoffSpeedHu;
            perfect = frame.Perfect; ducked = frame.Ducked;
            ticks = syncTicks = direction = 0; airtime = 0; strafes.Clear();
            previousSpeed = maxSpeed = Speed(frame.VelocityBefore, frame.Up);
            active = true;
        }
        lastCount = frame.Count;
        float speed = Speed(frame.Velocity, frame.Up);
        if (active && (started || !observedGrounded))
        {
            ticks++; airtime += frame.Dt;
            float delta = speed - previousSpeed;
            maxSpeed = MathF.Max(maxSpeed, speed);
            if (delta > 0) syncTicks++;
            int turn = frame.YawDeltaDegrees < -.001f ? -1 : frame.YawDeltaDegrees > .001f ? 1 : 0;
            if (turn != 0 && turn != direction)
            {
                direction = turn;
                strafes.Add(new(turn, 0, 0, 0, 0, 0));
            }
            if (strafes.Count > 0)
            {
                int i = strafes.Count - 1;
                var strafe = strafes[i];
                int gains = strafe.GainTicks + (delta > .000001f ? 1 : 0);
                int count = strafe.Ticks + 1;
                strafes[i] = strafe with
                {
                    Ticks = count, GainTicks = gains,
                    GainHu = strafe.GainHu + (delta > .000001f ? delta : 0),
                    LossHu = strafe.LossHu + (delta < -.000001f ? -delta : 0),
                    SyncPercent = 100f * gains / count
                };
            }
        }
        JumpResult? result = null;
        if (active && !observedGrounded && frame.Grounded)
        {
            var kind = frame.Count > 1 ? JumpKind.Bhop : JumpKind.LongJump;
            float distance = Horizontal(frame.Position - takeoffPosition, frame.Up).Length() * SourcePlayer.HuPerUnit + 32;
            float vertical = MathF.Abs(Vector3.Dot(frame.Velocity, frame.Up)) * SourcePlayer.HuPerUnit;
            result = new(frame.Count, kind, Tier(kind, frame.Mode, distance), takeoffSpeed,
                maxSpeed, speed, airtime, distance, strafes.Count, ticks > 0 ? 100f * syncTicks / ticks : 0,
                strafes.ToArray(), perfect, ducked, vertical > 0 && vertical < 140);
            Last = result; active = false;
        }
        previousSpeed = speed;
        observedGrounded = frame.Grounded;
        return new(started, result);
    }
}
