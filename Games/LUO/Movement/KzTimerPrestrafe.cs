namespace LUO.Game.Movement;

// KZTimer's stored modifier and the per-command return value can differ.
public sealed class KzTimerPrestrafe
{
    public const float Max = 1.104f;
    public float StoredMultiplier { get; private set; } = 1;
    public int TurnTicks { get; private set; }
    private float lastChange;

    public void Reset(float elapsed = 0)
    {
        StoredMultiplier = 1;
        TurnTicks = 0;
        lastChange = elapsed;
    }

    // Speed is sampled before friction in HU/s. Elapsed is movement time in seconds.
    public float Update(bool grounded, bool turning, bool turningLeft, bool left, bool right,
        float speedHu, bool movingForward, float elapsed)
    {
        if (!grounded) return StoredMultiplier;
        if (!turning)
        {
            if (elapsed - lastChange > .2f)
            {
                StoredMultiplier = 1;
                lastChange = elapsed;
            }
            else if (StoredMultiplier > Max + .007f) return Max - .001f;
        }
        else if ((left || right) && speedHu > 248.9f)
        {
            float increment = StoredMultiplier > 1.04f ? .001f : .0009f;
            bool valid = (right && !turningLeft || turningLeft && !movingForward) ||
                         (left && turningLeft || !turningLeft && !movingForward);
            if (valid)
            {
                TurnTicks++;
                if (TurnTicks < 75)
                {
                    StoredMultiplier += increment;
                    if (StoredMultiplier > Max)
                        StoredMultiplier = StoredMultiplier > Max + .007f
                            ? Max - .001f : StoredMultiplier - .007f;
                    StoredMultiplier += increment;
                }
                else
                {
                    StoredMultiplier -= .0045f;
                    TurnTicks -= 2;
                    if (StoredMultiplier < 1)
                    {
                        StoredMultiplier = 1;
                        TurnTicks = 0;
                    }
                }
            }
            else StoredMultiplier = MathF.Max(1, StoredMultiplier - .04f);
            lastChange = elapsed;
        }
        else
        {
            TurnTicks = 0;
            return 1; // The stored multiplier survives this command.
        }
        return StoredMultiplier;
    }
}
