using Luo.Engine;

namespace Fixture;

public sealed class HostProbe : IGameModule
{
    public int? RequiredTickRate => 128;
    private int fixedSteps;
    private int updates;

    public void Initialize(GameContext context) => context.Log("HOST_PROBE_INITIALIZED");

    public void FixedUpdate(GameContext context, InputState input, float dt)
    {
        if (Math.Abs(dt - 1f / 128) > 1e-7f)
            throw new InvalidOperationException("Unexpected fixed interval.");
        if (++fixedSteps == 4) context.Log("HOST_PROBE_FOUR_FIXED_STEPS");
    }

    public void Update(GameContext context, float dt)
    {
        if (++updates == 4) context.Log("HOST_PROBE_FOUR_UPDATES");
    }

    public void Command(GameContext context, string command) { }

    public void Shutdown(GameContext context)
    {
        if (fixedSteps != 4 || updates != 4)
            throw new InvalidOperationException("Unexpected step counts.");
        context.Log("HOST_PROBE_SHUTDOWN");
    }
}

