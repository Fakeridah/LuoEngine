namespace LUO.Game.Weapons.Ring;

/// <summary>Unity <c>RingElement</c> — icon, optional child ring, Callable events.</summary>
public sealed class RingElement
{
    public string Name { get; init; } = "";
    public RingSprite? Icon { get; init; }
    public Ring? NextRing { get; init; }
    public bool Trigger { get; init; } = true;
    public Action? Events { get; init; }

    /// <summary>Unity always instantiates 8 cake pieces; empty pickup slots keep the piece but no icon.</summary>
    public bool HasCakePiece => Icon is not null || NextRing is not null;
}