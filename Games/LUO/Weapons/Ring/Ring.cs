namespace LUO.Game.Weapons.Ring;

/// <summary>Unity <c>Ring</c> ScriptableObject — element list for one radial menu level.</summary>
public sealed class Ring
{
    public List<RingElement> Elements { get; init; } = [];
}