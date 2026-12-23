using System.Numerics;

namespace LUO.Game.Weapons.Ring;

/// <summary>UV rectangle for a sprite inside <c>symbols.png</c> (Unity sprite sheet).</summary>
public readonly record struct RingSprite(string Texture, Vector4 Uv)
{
    public const string Symbols = "Content/UI/Weapons/symbols.png";
    private const float SheetWidth = 512f;
    private const float SheetHeight = 510f;

    public static RingSprite FromUnityRect(float x, float y, float width, float height) =>
        new(Symbols, new Vector4(x / SheetWidth, (SheetHeight - y - height) / SheetHeight,
            width / SheetWidth, height / SheetHeight));

    public static readonly RingSprite Blue = FromUnityRect(384, 384, 128, 126);
    public static readonly RingSprite Red = FromUnityRect(0, 384, 128, 125);
    public static readonly RingSprite Yellow = FromUnityRect(128, 384, 128, 126);
    public static readonly RingSprite Green = FromUnityRect(256, 384, 128, 126);
    public static readonly RingSprite Four = FromUnityRect(128, 256, 128, 128);
    public static readonly RingSprite Eight = FromUnityRect(0, 256, 128, 128);
    public static readonly RingSprite White = FromUnityRect(256, 256, 128, 128);
    /// <summary>PickUp — <c>PickUpER.prefab</c> <c>T_1_cursor_al.png</c>.</summary>
    public static readonly RingSprite PickUpCursor = new("Content/UI/Weapons/T_1_cursor_al.png", new Vector4(0, 0, 1, 1));
    /// <summary>PortalGun — <c>Player.prefab</c> <c>TaichiIcon.png</c>.</summary>
    public static readonly RingSprite PortalTaichi = new("Content/UI/Weapons/TaichiIcon.png", new Vector4(0, 0, 1, 1));
    /// <summary>Pointer — <c>Player.prefab</c> overrides Icon to <c>PointerIcon.png</c>.</summary>
    public static readonly RingSprite Pointer = new("Content/UI/Weapons/PointerIcon.png", new Vector4(0, 0, 1, 1));
}