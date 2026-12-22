using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private bool paintCommandHeld;
    public PaintTool Paint { get; } = new();

    private static string PaintColorLabel(string color) => color.ToLowerInvariant() switch
    {
        "red" => "红", "white" => "白", "black" => "黑", "blue" => "蓝",
        "brown" => "棕", "green" => "绿", "yellow" => "黄", "purple" => "紫", _ => color
    };

    private static string PaintSizeLabel(PaintSize size) => size switch
    {
        PaintSize.Small => "小", PaintSize.Big => "大", _ => "中"
    };

    private void ShowPaint(GameContext context)
    {
        paintCommandHeld = false; Paint.StopHolding();
        screen = Screen.Paint; BeginOverlay(context, "涂鸦");
        string sizeLabel = settings.PaintDiameterHu is { } diameter
            ? diameter.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " HU"
            : PaintSizeLabel(settings.PaintSize);
        Line(context, $"颜色 {PaintColorLabel(settings.PaintColor)} · 大小 {sizeLabel}");
        Line(context, $"已放置 {Paint.Count} 个标记");
        foreach (string color in PaintTool.ColorNames)
            Button(context, (settings.PaintColor.Equals(color, StringComparison.OrdinalIgnoreCase) ? "✓ " : "") + PaintColorLabel(color), () =>
            {
                settings.PaintColor = color; SaveSettings(context); ShowPaint(context);
            });
        foreach (PaintSize size in Enum.GetValues<PaintSize>())
            Button(context, (settings.PaintDiameterHu == null && settings.PaintSize == size ? "✓ " : "") + "大小 " + PaintSizeLabel(size), () =>
            {
                settings.PaintSize = size; settings.PaintDiameterHu = null; SaveSettings(context); ShowPaint(context);
            });
        Button(context, "清除标记", () => { Paint.Clear(); ShowPaint(context); });
        Button(context, "返回", () => { if (player == null) ShowMain(context); else ShowPause(context); });
    }

    private bool HandlePaintCommand(GameContext context, string verb, string arguments)
    {
        if (verb == "sm_paintoptions")
        {
            Notify(context, "涂鸦支持 color、size、clear 和 options。"); return true;
        }
        if (verb == "sm_paint") { verb = "paint"; arguments = ""; }
        if (verb == "-paint")
        { paintCommandHeld = false; Paint.StopHolding(); Notify(context, "涂鸦已停止。"); return true; }
        if (verb == "+paint")
        {
            if (screen == Screen.Play && player != null && playback == null && !context.Paused)
            { paintCommandHeld = true; Notify(context, "涂鸦已开始。"); }
            return true;
        }
        if (verb != "paint") return false;
        string[] parts = arguments.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            if (screen != Screen.Play || player == null || playback != null) ShowPaint(context);
            else if (Paint.Place(context, settings.PaintColor, PaintTool.DiameterHu(settings.PaintSize, settings.PaintDiameterHu)))
            { Emit("paint-placed", ""); Notify(context, "涂鸦已放置。"); }
            else Notify(context, "视线内没有可用表面或标记距离过近。");
            return true;
        }
        switch (parts[0].ToLowerInvariant())
        {
            case "color" when parts.Length == 2 && PaintTool.ValidColor(parts[1]):
                settings.PaintColor = parts[1].ToLowerInvariant(); SaveSettings(context);
                Notify(context, "涂鸦颜色 " + PaintColorLabel(settings.PaintColor)); break;
            case "size" when parts.Length == 2:
                PaintSize? size = parts[1].ToLowerInvariant() switch
                {
                    "small" => PaintSize.Small, "medium" or "med" => PaintSize.Medium,
                    "big" or "large" => PaintSize.Big, _ => null
                };
                if (size is { } selected)
                {
                    settings.PaintSize = selected; settings.PaintDiameterHu = null; SaveSettings(context);
                    Notify(context, "涂鸦大小 " + PaintSizeLabel(selected));
                }
                else Notify(context, "大小可选 small、medium、big。");
                break;
            case "clear":
                Paint.Clear(); Notify(context, "涂鸦标记已清除。");
                if (screen == Screen.Paint) ShowPaint(context);
                break;
            case "options": ShowPaint(context); break;
            default: Notify(context, "涂鸦支持 color、size、clear 和 options。"); break;
        }
        return true;
    }
}
