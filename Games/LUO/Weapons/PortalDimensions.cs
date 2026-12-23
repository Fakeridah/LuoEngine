using System.Numerics;
using LUO.Game.Movement;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>Portal.cs</c> Source HU aperture (52.4934 HU/unit).</summary>
internal static class PortalDimensions
{
    public const float SourceHalfWidthHu = 32f;
    public const float SourceHalfHeightHu = 56f;

    public static readonly Vector2 HalfSize = new(
        SourceHalfWidthHu * SourcePlayer.UnitPerHu,
        SourceHalfHeightHu * SourcePlayer.UnitPerHu);
}