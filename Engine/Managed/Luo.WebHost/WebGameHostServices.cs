using Luo.Engine;
using Luo.Physics;

namespace Luo.WebHost;

public sealed class WebGameHostServices : IGameHostServices
{
    public static WebGameHostServices Instance { get; } = new();

    public IPhysicsWorld CreatePhysicsWorld() => new InMemoryPhysicsWorld();

    public IAudioSystem CreateAudio(string contentRoot) => SilentAudioSystem.Instance;
}