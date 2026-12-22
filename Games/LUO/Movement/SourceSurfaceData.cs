using System.Globalization;
using Luo.Engine;

namespace LUO.Game.Movement;

// Movement values corresponding to GokzSourceSurfaceData.
public readonly record struct SourceSurfaceData(float Friction, float MaxSpeedFactor, float JumpFactor, bool Climbable)
{
    public static SourceSurfaceData Default => new(1, 1, 1, false);

    public static SourceSurfaceData Resolve(SceneObject obj)
    {
        var properties = obj.Properties;
        bool Flag(string key, bool fallback)
        {
            if (!properties.TryGetValue(key, out string? text)) return fallback;
            if (bool.TryParse(text, out bool value)) return value;
            throw new InvalidDataException($"Invalid {key} on {obj.Name}");
        }
        float Factor(string key)
        {
            if (!properties.TryGetValue(key, out string? text)) return 1;
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                throw new InvalidDataException($"Invalid {key} on {obj.Name}");
            return MathF.Max(0, value);
        }
        if (Flag("surfaceOverride", false))
            return new(Factor("sourceFriction"), Factor("sourceMaxSpeedFactor"), Factor("sourceJumpFactor"),
                Flag("sourceClimbable", false));

        string preset = properties.GetValueOrDefault("surfacePreset") ??
            (obj.Tag.Equals("Ice", StringComparison.OrdinalIgnoreCase) ? "Ice" :
             obj.Tag.Equals("Ladder", StringComparison.OrdinalIgnoreCase) ? "Ladder" : "Default");
        return preset.ToLowerInvariant() switch
        {
            "default" => Default,
            "ice" => new(.05f, 1, 1, false),
            "ladder" => new(1, 1, 1, true),
            _ => throw new InvalidDataException($"Invalid surfacePreset on {obj.Name}")
        };
    }
}
