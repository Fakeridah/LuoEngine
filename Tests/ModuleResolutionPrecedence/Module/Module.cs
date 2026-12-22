using Luo.Engine;

namespace Fixture.Shadow;

public sealed class Module : IGameModule
{
#if HOST_FIXTURE
    public static string Identity => "host";
#else
    public static string Identity => "project";
#endif
    public void Initialize(GameContext context) { }
    public void FixedUpdate(GameContext context, InputState input, float dt) { }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}
