using Luo.Engine;

namespace Luo.Runtime;

public static class ModuleLoader
{
    private static readonly Dictionary<string, Func<IGameModule>> factories =
        new(StringComparer.OrdinalIgnoreCase);

    public static void Register(string qualifiedType, Func<IGameModule> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(qualifiedType);
        ArgumentNullException.ThrowIfNull(factory);
        factories[qualifiedType] = factory;
    }

    public static Func<IGameModule> Resolve(string qualifiedType) =>
        factories.TryGetValue(qualifiedType, out var factory)
            ? factory
            : throw new InvalidDataException(
                "Game module is not compiled into this build: " + qualifiedType);
}