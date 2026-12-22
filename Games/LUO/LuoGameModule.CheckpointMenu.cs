using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private bool checkpointMenuVisible = true, checkpointMenuPaused;
    public CheckpointMenuView? CheckpointPanel { get; private set; }

    private bool CanMakeCheckpoint(GameContext context) =>
        player != null && (player.Grounded || player.OnLadder) && checkpointLockout <= 0 &&
        !context.Level.Objects.Any(o => inside.Contains(o.Id) && IsBhopTeleport(o)) &&
        (Run.State != RunState.Running || !InZone(context, "anti-checkpoint"));

    private bool CanPauseCheckpointRun(GameContext context) =>
        Run.State == RunState.Running && player != null && !InZone(context, "anti-pause");

    private void PauseCheckpointRun(GameContext context)
    {
        if (CanPauseCheckpointRun(context) && Run.Pause(false))
        {
            checkpointMenuPaused = true;
            hudKeys = default;
        }
    }

    private void ResumeCheckpointRun()
    {
        if (Run.Resume()) checkpointMenuPaused = false;
    }

    private void RestoreRunStartPose(GameContext context, Vector3 position, Quaternion rotation)
    {
        if (player == null) return;
        var previousView = player.ViewRotation;
        player.RestorePose(position, rotation, Vector3.Zero, player.GravitySign);
        if (!playerFeatures.TeleportAngleFixEnabled) player.SetViewRotation(previousView);
        context.Camera.RequestTemporalHistoryReset();
    }

    private bool RestartCheckpointRun(GameContext context)
    {
        if (player == null || !TrySessionSpawn(context.Level, player, out var spawn)) return false;
        int course = Run.Course, jumpCount = player.JumpCount;
        RestoreRunStartPose(context, spawn.Position, spawn.Rotation);
        JumpStats.Cancel(jumpCount);
        inside.Clear(); pendingTeleports.Clear();
        StartRun(context, course);
        UpdateCamera(context);
        return true;
    }

    private void ReturnToRunStart(GameContext context)
    {
        if (player == null || !TrySessionSpawn(context.Level, player, out var spawn))
        { Notify(context, "起点被占用。"); return; }
        int jumpCount = player.JumpCount;
        RestoreRunStartPose(context, spawn.Position, spawn.Rotation);
        JumpStats.Cancel(jumpCount);
        inside.Clear(); pendingTeleports.Clear();
        Run.RestoreCourse(Run.Course, 0); manualIndex = -1; Run.Teleported();
        UpdateCamera(context);
        Notify(context, "已返回起点。");
    }

    private void SyncCheckpointIndex() =>
        manualIndex = Math.Clamp(Run.Checkpoint - 1, -1, manualCheckpoints.Count - 1);

    private void NavigateCheckpoint(GameContext context, int direction)
    {
        int count = manualCheckpoints.Count, current = Run.Checkpoint;
        if (count == 0 || direction < 0 && current <= 1 || direction > 0 && current >= count) return;
        LoadCheckpoint(context, Math.Clamp(current + direction, 1, count) - 1);
    }

    private void HandleCheckpointMenuInput(GameContext context, IReadOnlySet<string> pressed)
    {
        if (!checkpointMenuVisible || player == null || playback != null) return;
        string? command = CheckpointMenu.PressedNumber(pressed) switch
        {
            1 when CanMakeCheckpoint(context) => "cp",
            2 when manualCheckpoints.Count > 0 => "tp",
            3 when manualCheckpoints.Count > 0 && Run.Checkpoint > 1 => "prev",
            4 when manualCheckpoints.Count > 0 && Run.Checkpoint < manualCheckpoints.Count => "next",
            5 when Run.State == RunState.Paused => "resume",
            5 when CanPauseCheckpointRun(context) => "pause",
            6 => "restart",
            _ => null
        };
        if (command != null) Command(context, "gokz " + command);
    }

    private void UpdateCheckpointPanel(GameContext context)
    {
        CheckpointPanel = null;
        if (!checkpointMenuVisible || player == null || playback != null) return;
        CheckpointPanel = CheckpointMenu.Build(Run, manualCheckpoints.Count,
            CanMakeCheckpoint(context), CanPauseCheckpointRun(context), true, settings.ShowTimeType,
            HudTimerSettings.FirstLevel.PreciseTimer);
        // Text fallback until the host exposes positioned HUD elements.
        string type = CheckpointPanel.ShowTimeType ? (CheckpointPanel.NoTeleports ? "PRO " : "NUB ") : "";
        HudLine(context, type + CheckpointPanel.Time);
        foreach (var item in CheckpointPanel.Items)
            HudLine(context, $"{item.Number}. {item.Label}");
    }

    private void GokzCommandFailure(GameContext context, string text)
    {
        notice = Text(text); noticeIsGokzCommand = true; noticeTime = 4;
        SetHudCommandFeedback(notice);
        context.Log(text); Emit("command-feedback", text);
    }

    private bool HandleGokzCheckpointCommand(GameContext context, string command)
    {
        string[] parts = command.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;
        string verb = parts[0].ToLowerInvariant().TrimStart('/');
        if (verb == "menu")
        {
            if (player != null) SetCheckpointMenu(parts.Length > 1 ? parts[1] : "", context);
            return true;
        }
        if (screen != Screen.Play || player == null || playback != null) return false;
        switch (verb)
        {
            case "pause":
                if (CanPauseCheckpointRun(context)) { PauseCheckpointRun(context); Notify(context, "计时已暂停。"); }
                else GokzCommandFailure(context, "此处无法暂停计时。");
                return true;
            case "resume":
                if (Run.State == RunState.Paused) { ResumeCheckpointRun(); Notify(context, "计时已恢复。"); }
                else GokzCommandFailure(context, "计时未暂停。");
                return true;
            case "restart":
                if (RestartCheckpointRun(context)) Notify(context, "跑图已重新开始。");
                else GokzCommandFailure(context, "起点被占用。");
                return true;
            case "startpos":
            case "returnstart": ReturnToRunStart(context); return true;
            case "start": StartRun(context, Run.Course); Notify(context, "计时已开始。"); return true;
            case "stop": Run.Stop(); checkpointMenuPaused = false; Notify(context, "计时已停止。"); return true;
            case "cp":
            case "checkpoint":
                if (CanMakeCheckpoint(context)) MakeCheckpoint(context);
                else GokzCommandFailure(context, "当前无法建立检查点。");
                return true;
            case "tp":
            case "teleport": LoadCheckpoint(context); return true;
            case "prev":
                if (manualCheckpoints.Count == 0 || Run.Checkpoint <= 1) GokzCommandFailure(context, "没有上一个检查点。");
                else NavigateCheckpoint(context, -1);
                return true;
            case "next":
                if (manualCheckpoints.Count == 0 || Run.Checkpoint >= manualCheckpoints.Count) GokzCommandFailure(context, "没有下一个检查点。");
                else NavigateCheckpoint(context, 1);
                return true;
            default: return false;
        }
    }

    private void SetCheckpointMenu(string value, GameContext context)
    {
        bool? show = value.Trim().ToLowerInvariant() switch
        {
            "" or "toggle" => !checkpointMenuVisible,
            "on" or "1" or "true" => true,
            "off" or "0" or "false" => false,
            _ => null
        };
        if (show == null) { Notify(context, "用法 gokz menu [on|off|toggle]"); return; }
        checkpointMenuVisible = show.Value;
        if (!checkpointMenuVisible) CheckpointPanel = null;
        Notify(context, show.Value ? "检查点菜单已显示。" : "检查点菜单已隐藏。");
    }
}
