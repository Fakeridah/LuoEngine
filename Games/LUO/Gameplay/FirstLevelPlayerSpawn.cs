using System.Numerics;
using System.Text.Json;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// The scene's Player root contains the movement Transform at a local offset.
public sealed record FirstLevelPlayerSpawn
{
    public required int Version { get; init; }
    public required int MovementLayer { get; init; }
    public required Vector3 SceneRootPosition { get; init; }
    public required Quaternion SceneRootRotation { get; init; }
    public required Vector3 SceneRootScale { get; init; }
    public required Vector3 MovementLocalPosition { get; init; }
    public required Quaternion MovementLocalRotation { get; init; }
    public required Vector3 MovementPosition { get; init; }
    public required Quaternion MovementRotation { get; init; }

    public static FirstLevelPlayerSpawn Default { get; } = Load();

    private static FirstLevelPlayerSpawn Load()
    {
        using var stream = typeof(FirstLevelPlayerSpawn).Assembly.GetManifestResourceStream("LUO.Game.first-level-player-spawn.json")
            ?? throw new InvalidDataException("Missing first-level player spawn.");
        var spawn = JsonSerializer.Deserialize<FirstLevelPlayerSpawn>(stream, LuoJson.Options)
            ?? throw new InvalidDataException("Empty first-level player spawn.");
        static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
        static bool Rotation(Quaternion q) => float.IsFinite(q.LengthSquared()) && MathF.Abs(q.LengthSquared() - 1) < .0001f;
        if (spawn.Version != 1 || (uint)spawn.MovementLayer >= LayerTagSettings.LayerCount || !Finite(spawn.SceneRootPosition) || !Finite(spawn.MovementPosition) ||
            !Finite(spawn.MovementLocalPosition) || spawn.SceneRootScale != Vector3.One ||
            !Rotation(spawn.SceneRootRotation) || !Rotation(spawn.MovementRotation) || !Rotation(spawn.MovementLocalRotation))
            throw new InvalidDataException("Invalid first-level player spawn.");
        return spawn;
    }
}
