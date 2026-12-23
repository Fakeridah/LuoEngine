using Luo.Audio;
using Luo.Engine;
using Luo.Physics;

namespace Luo.Runtime;

public sealed class DesktopGameHostServices : IGameHostServices
{
    public static DesktopGameHostServices Instance { get; } = new();

    public IPhysicsWorld CreatePhysicsWorld() => new NativePhysicsWorld();

    public IAudioSystem CreateAudio(string contentRoot) => new AudioSystem(contentRoot);
}