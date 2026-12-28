using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>Crosshair</c> — centre reticle + side markers tinted with <c>Portal.GetColour()</c>.</summary>
public static class PortalWeaponCrosshair
{
    private const string Center = "Content/UI/Weapons/Crosshair.png";
    private const string InPortal = "Content/UI/Weapons/Crosshair_InPortal.png";
    private const string OutPortal = "Content/UI/Weapons/Crosshair_OutPortal.png";
    private static readonly Vector2 DesignSize = new(1920f, 1080f);
    private static readonly Vector4 CrosshairRect = new(
        910f / 1920f, 490f / 1080f, 100f / 1920f, 100f / 1080f);

    public static void Draw(GameContext context, PlayerPortalPlacement placement)
    {
        if (context.Presentation is not { Width: > 0, Height: > 0 }) return;
        var output = context.Rendering.Main.ScreenSprites;
        output.Add(new(CrosshairRect, Vector4.One, Center, DesignSize: DesignSize, RotationDegrees: 45f));
        if (placement.BluePlaced)
        {
            var tint = placement.GetColour(0);
            output.Add(new(CrosshairRect, tint, InPortal, DesignSize: DesignSize, RotationDegrees: 45f));
        }
        if (placement.OrangePlaced)
        {
            var tint = placement.GetColour(1);
            output.Add(new(CrosshairRect, tint, OutPortal, DesignSize: DesignSize, RotationDegrees: 45f));
        }
    }
}
