using System.Numerics;
using Luo.Engine;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private bool HandleDiagnosticsCommand(GameContext context, string verb, string arguments)
    {
        if (verb != "diagnostics") return false;
        string[] args = arguments.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        bool invalidate = args.Length > 0 && args[0].Equals("invalidate", StringComparison.OrdinalIgnoreCase);
        int valueIndex = invalidate ? 1 : 0;
        bool currentValue = invalidate ? settings.InvalidateOnViolation : settings.DiagnosticsEnabled;
        if (args.Length <= valueIndex)
        {
            Notify(context, $"Diagnostics {(currentValue ? "on" : "off")}, invalidate {(settings.InvalidateOnViolation ? "on" : "off")}.");
            return true;
        }
        if (args.Length != valueIndex + 1 || !TryHudToggle(args[valueIndex], currentValue, out bool enabled))
        {
            Notify(context, "diagnostics [on|off|toggle] 或 diagnostics invalidate [on|off|toggle]");
            return true;
        }
        var previous = settings.Copy();
        if (invalidate) settings.InvalidateOnViolation = enabled;
        else settings.DiagnosticsEnabled = enabled;
        if (!SaveSettings(context))
        {
            settings = previous;
            if (!SaveSettings(context)) context.Log("诊断设置恢复写入失败。");
            Notify(context, "诊断设置保存失败。");
            return true;
        }
        if (!invalidate && currentValue != enabled) Diagnostics.Reset(player?.Feet ?? Vector3.Zero, false);
        Notify(context, (invalidate ? "Diagnostics invalidate " : "Diagnostics ") + (enabled ? "on" : "off"));
        return true;
    }
}
