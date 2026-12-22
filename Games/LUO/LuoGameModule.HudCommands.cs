using Luo.Engine;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    // GOKZ sm_hide toggles the visibility of other players.
    private bool HandleQuietCommand(GameContext context, string command)
    {
        if (command is not ("hide" or "sm_hide")) return false;
        if (player == null || screen != Screen.Play) return true;
        bool previous = settings.ShowPlayers;
        settings.ShowPlayers = !previous;
        if (!SaveSettings(context))
        {
            settings.ShowPlayers = previous;
            if (!SaveSettings(context)) context.Log("玩家显示设置恢复写入失败。");
            Notify(context, "玩家显示设置保存失败。");
            return true;
        }
        characterVisuals?.SetPlayersVisible(settings.ShowPlayers);
        Notify(context, "Other players display " + (settings.ShowPlayers ? "enabled" : "disabled"));
        return true;
    }

    // GOKZ's speed, HUD options and jumpstats option commands share the scene profile.
    private bool HandleHudCommand(GameContext context, string command, string arguments)
    {
        bool speedCommand = command is "speed" or "sm_speed";
        bool jumpstatsCommand = command is "jso" or "sm_jso";
        bool optionsCommand = command is "options" or "sm_options" || jumpstatsCommand;
        if (!speedCommand && !optionsCommand) return false;
        if (player == null || screen != Screen.Play) return true;

        string[] args = arguments.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (jumpstatsCommand && args.Length == 0)
        {
            Notify(context, $"Jumpstats: {Label(settings.ShowJumpStats)}, strafe details: {Label(settings.ShowStrafeStats)}. " +
                "Use sm_jso <jumpstats|strafe> [on|off|toggle].");
            return true;
        }
        if (optionsCommand && args.Length == 0)
        {
            Notify(context, $"HUD: speed={Label(settings.ShowSpeed)}, keys={Label(settings.ShowKeys)}, " +
                $"deadstrafe={Label(settings.ShowDeadStrafe)}, jumpstats={Label(settings.ShowJumpStats)}, " +
                $"strafe={Label(settings.ShowStrafeStats)}");
            return true;
        }

        string option = speedCommand ? "speed" : args[0].ToLowerInvariant();
        int valueIndex = speedCommand ? 0 : 1;
        if (args.Length > valueIndex + 1)
        {
            Notify(context, "HUD 用法 speed [on|off|toggle] 或 options <speed|keys|deadstrafe|jumpstats|strafe> [on|off|toggle]");
            return true;
        }

        Func<bool>? get = null;
        Action<bool>? set = null;
        switch (option)
        {
            case "speed": case "speedtext":
                get = () => settings.ShowSpeed; set = v => settings.ShowSpeed = v; break;
            case "center":
                get = () => settings.ShowCenterPanel; set = v => settings.ShowCenterPanel = v; break;
            case "timetype":
                get = () => settings.ShowTimeType; set = v => settings.ShowTimeType = v; break;
            case "messages":
                get = () => settings.ShowCheckpointMessages; set = v => settings.ShowCheckpointMessages = v; break;
            case "controls":
                get = () => settings.ShowControls; set = v => settings.ShowControls = v; break;
            case "keys": case "showkeys":
                get = () => settings.ShowKeys; set = v => settings.ShowKeys = v; break;
            case "deadstrafe":
                get = () => settings.ShowDeadStrafe; set = v => settings.ShowDeadStrafe = v; break;
            case "jumpstats": case "js":
                get = () => settings.ShowJumpStats; set = v => settings.ShowJumpStats = v; break;
            case "strafe": case "strafes": case "strafestats": case "strafedetails":
                get = () => settings.ShowStrafeStats; set = v => settings.ShowStrafeStats = v; break;
            default:
                Notify(context, "HUD 选项 speed、center、timetype、messages、controls、keys、deadstrafe、jumpstats 或 strafe。");
                return true;
        }

        bool currentValue = get(), enabled = !currentValue;
        if (args.Length > valueIndex && !TryHudToggle(args[valueIndex], currentValue, out enabled))
        {
            Notify(context, "HUD 选项值应为 on、off 或 toggle。");
            return true;
        }
        if (enabled != currentValue)
        {
            GameSettings previous = settings.Copy();
            set(enabled);
            if (!SaveSettings(context))
            {
                settings = previous;
                if (!SaveSettings(context)) context.Log("HUD 设置恢复写入失败。");
                Notify(context, "HUD 设置保存失败。");
                return true;
            }
            if (option is "jumpstats" or "js") JumpStats.Cancel(player.JumpCount);
        }
        Notify(context, option + " display " + (enabled ? "enabled" : "disabled"));
        return true;
    }

    private static string Label(bool value) => value ? "on" : "off";

    private static bool TryHudToggle(string value, bool current, out bool enabled)
    {
        switch (value.ToLowerInvariant())
        {
            case "on": case "always": case "enabled": case "true": case "1":
                enabled = true; return true;
            case "off": case "disabled": case "false": case "0":
                enabled = false; return true;
            case "toggle":
                enabled = !current; return true;
            default:
                enabled = current; return false;
        }
    }
}
