using Luo.Engine;

namespace Fixture.Module;

public sealed class GameModule : IGameModule
{
    public string ReadDependency() => Dependency.Marker.Read();
    public void Initialize(GameContext context) { }
    public void FixedUpdate(GameContext context, InputState input, float dt) { }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}

public sealed class NoDefaultConstructor(int value) : IGameModule
{
    public int Value => value;
    public void Initialize(GameContext context) { }
    public void FixedUpdate(GameContext context, InputState input, float dt) { }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}
