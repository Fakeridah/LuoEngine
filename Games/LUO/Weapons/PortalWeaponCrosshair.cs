using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Weapons;

/// <summary>Unity <c>Crosshair</c> — centre reticle + side markers tinted with <c>Portal.GetColour()</c>.</summary>
public static class PortalWeaponCrosshair
{
    private const string Center = "Content/UI/Weapons/Crosshair.png";
    private const string InPortal = "Content/UI/Weapons/Crosshair_InPortal.png";
    private const string OutPortal = "Content/UI/Weapons/Crosshair_OutPortal.png";
    private static readonly Vector2 Design = new(1920, 1080);

    public static void Draw(GameContext context, PlayerPortalPlacement placement)
    {
        var output = context.Rendering.Main.ScreenSprites;
        const float cx = .5f, cy = .5f;
        float s = 32f / Design.X;
        output.Add(new(new(cx - s, cy - s, s * 2, s * 2), Vector4.One, Center, DesignSize: Design));
        if (placement.BluePlaced)
        {
            var tint = placement.GetColour(0);
            output.Add(new(new(cx - s * 1.4f, cy - s, s * 1.1f, s * 2), tint, InPortal, DesignSize: Design));
        }
        if (placement.OrangePlaced)
        {
            var tint = placement.GetColour(1);
            output.Add(new(new(cx + s * .3f, cy - s, s * 1.1f, s * 2), tint, OutPortal, DesignSize: Design));
        }
    }
}