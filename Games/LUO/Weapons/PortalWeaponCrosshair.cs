using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>Crosshair</c> — centre reticle + side markers tinted with <c>Portal.GetColour()</c>.</summary>
public static class PortalWeaponCrosshair
{
    private const string Center = "Content/UI/Weapons/Crosshair.png";
    private const string InPortal = "Content/UI/Weapons/Crosshair_InPortal.png";
    private const string OutPortal = "Content/UI/Weapons/Crosshair_OutPortal.png";
    private const float CrosshairPixelSize = 100f;

    public static void Draw(GameContext context, PlayerPortalPlacement placement)
    {
        var presentation = context.Presentation;
        if (presentation is null || presentation.Width <= 0 || presentation.Height <= 0) return;
        float width = presentation.Width;
        float height = presentation.Height;
        var designSize = new Vector2(width, height);
        var crosshairRect = new Vector4(
            (width - CrosshairPixelSize) * 0.5f / width,
            (height - CrosshairPixelSize) * 0.5f / height,
            CrosshairPixelSize / width,
            CrosshairPixelSize / height);
        var output = context.Rendering.Main.ScreenSprites;
        output.Add(new(crosshairRect, Vector4.One, Center, DesignSize: designSize, RotationDegrees: 45f));
        if (placement.BluePlaced)
        {
            var tint = placement.GetColour(0);
            output.Add(new(crosshairRect, tint, InPortal, DesignSize: designSize, RotationDegrees: 45f));
        }
        if (placement.OrangePlaced)
        {
            var tint = placement.GetColour(1);
            output.Add(new(crosshairRect, tint, OutPortal, DesignSize: designSize, RotationDegrees: 45f));
        }
    }
}
