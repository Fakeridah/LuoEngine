namespace Luo.Engine;

/// <summary>
/// Project-wide Unity-compatible layer names, tags, and the 32 by 32
/// physics collision matrix.
/// </summary>
public sealed class LayerTagSettings
{
    public const int LayerCount = 32;

    public Dictionary<int, string> Layers { get; set; } = new()
    {
        [0] = "Default",
        [1] = "TransparentFX",
        [2] = "Ignore Raycast",
        [4] = "Water",
        [5] = "UI"
    };

    public List<string> Tags { get; set; } = new()
    {
        "Untagged", "Respawn", "Finish", "EditorOnly", "MainCamera", "Player", "GameController"
    };

    // Older projects without explicit settings retain Unity's all-enabled matrix.
    public uint[] CollisionMasks { get; set; } = Enumerable.Repeat(uint.MaxValue, LayerCount).ToArray();

    public int NameToLayer(string? name)
    {
        if (string.IsNullOrEmpty(name)) return -1;
        foreach (var (index, layerName) in Layers)
            if (string.Equals(layerName, name, StringComparison.Ordinal)) return index;
        return -1;
    }

    public string LayerToName(int layer) =>
        Layers.TryGetValue(layer, out string? name) ? name : "";

    public bool HasTag(string? tag) =>
        tag is not null && Tags.Contains(tag, StringComparer.Ordinal);

    public bool CompareTag(SceneObject sceneObject, string tag)
    {
        ArgumentNullException.ThrowIfNull(sceneObject);
        if (!HasTag(tag)) throw new ArgumentException($"Unknown project tag '{tag}'.", nameof(tag));
        return string.Equals(sceneObject.Tag, tag, StringComparison.Ordinal);
    }

    public uint GetMask(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        uint mask = 0;
        foreach (string name in names)
        {
            int layer = NameToLayer(name);
            if (layer < 0) continue;
            mask |= 1u << layer;
        }
        return mask;
    }

    public bool GetCollision(int layer, int otherLayer)
    {
        ValidateLayerIndex(layer, nameof(layer));
        ValidateLayerIndex(otherLayer, nameof(otherLayer));
        ValidateMatrixShape();
        return (CollisionMasks[layer] & (1u << otherLayer)) != 0;
    }

    public void SetCollision(int layer, int otherLayer, bool enabled)
    {
        ValidateLayerIndex(layer, nameof(layer));
        ValidateLayerIndex(otherLayer, nameof(otherLayer));
        ValidateMatrixShape();
        uint otherBit = 1u << otherLayer;
        uint layerBit = 1u << layer;
        if (enabled)
        {
            CollisionMasks[layer] |= otherBit;
            CollisionMasks[otherLayer] |= layerBit;
        }
        else
        {
            CollisionMasks[layer] &= ~otherBit;
            CollisionMasks[otherLayer] &= ~layerBit;
        }
    }

    public void Validate()
    {
        if (Layers is null || Tags is null || CollisionMasks is null)
            throw new InvalidDataException("Layer and tag settings cannot be null.");
        ValidateMatrixShape();

        var layerNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (index, name) in Layers)
        {
            ValidateLayerIndex(index, nameof(Layers));
            if (string.IsNullOrWhiteSpace(name))
                throw new InvalidDataException($"Layer {index} has an empty name.");
            if (!layerNames.Add(name))
                throw new InvalidDataException($"Layer name '{name}' is assigned more than once.");
        }

        var tags = new HashSet<string>(StringComparer.Ordinal);
        foreach (string? tag in Tags)
        {
            if (string.IsNullOrWhiteSpace(tag))
                throw new InvalidDataException("Tag names cannot be empty.");
            if (!tags.Add(tag))
                throw new InvalidDataException($"Tag '{tag}' is assigned more than once.");
        }
        if (!tags.Contains("Untagged"))
            throw new InvalidDataException("The project tag list must contain 'Untagged'.");

        for (int layer = 0; layer < LayerCount; layer++)
            for (int otherLayer = layer + 1; otherLayer < LayerCount; otherLayer++)
            {
                bool forward = (CollisionMasks[layer] & (1u << otherLayer)) != 0;
                bool reverse = (CollisionMasks[otherLayer] & (1u << layer)) != 0;
                if (forward != reverse)
                    throw new InvalidDataException(
                        $"Collision matrix must be symmetric for layers {layer} and {otherLayer}.");
            }
    }

    private void ValidateMatrixShape()
    {
        if (CollisionMasks is null || CollisionMasks.Length != LayerCount)
            throw new InvalidDataException($"The collision matrix must contain {LayerCount} masks.");
    }

    private static void ValidateLayerIndex(int layer, string parameter)
    {
        if ((uint)layer >= LayerCount)
            throw new ArgumentOutOfRangeException(parameter, layer, "Layer index must be between 0 and 31.");
    }
}
