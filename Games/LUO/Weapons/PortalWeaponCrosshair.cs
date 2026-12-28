using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>Crosshair</c> — centre reticle + side markers tinted with <c>Portal.GetColour()</c>.</summary>
public static class PortalWeaponCrosshair
{
    private const string Center = "Content/UI/Weapons/Crosshair.png";
    private const string InPortal = "Content/UI/Weapons/Crosshair_InPortal.png";
    private const string OutPortal = "Content/UI/Weapons/Crosshair_OutPortal.png";

    public static void Draw(GameContext context, PlayerPortalPlacement placement)
    {
        if (context.Presentation is not { Width: > 0, Height: > 0 } presentation) return;
        var output = context.Rendering.Main.ScreenSprites;
        const float cx = .5f, cy = .5f;
        float halfWidth = 50f / presentation.Width;
        float halfHeight = 50f / presentation.Height;
        var rect = new Vector4(cx - halfWidth, cy - halfHeight, halfWidth * 2f, halfHeight * 2f);
        output.Add(new(rect, Vector4.One, Center, RotationDegrees: 45f));
        if (placement.BluePlaced)
        {
            var tint = placement.GetColour(0);
            output.Add(new(rect, tint, InPortal, RotationDegrees: 45f));
        }
        if (placement.OrangePlaced)
        {
            var tint = placement.GetColour(1);
            output.Add(new(rect, tint, OutPortal, RotationDegrees: 45f));
        }
    }
}
