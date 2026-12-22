namespace LUO.Game.Gameplay;

public sealed record CheckpointMenuItem(int Number, string Label, bool Enabled);
public sealed record CheckpointMenuView(string Time, bool NoTeleports, bool ShowTimeType, IReadOnlyList<CheckpointMenuItem> Items);

// The GOKZ checkpoint panel is independent of the pause screen.
public static class CheckpointMenu
{
    public static CheckpointMenuView Build(RunClock run, int count, bool canMake, bool canPause, bool hasPlayer, bool showTimeType, bool preciseTimer = false)
    {
        string state = run.State == RunState.Paused ? " (PAUSED)" :
            run.State == RunState.Finished ? " (FINISHED)" : "";
        bool canTeleport = hasPlayer && count > 0;
        return new(PlayerHud.FormatRunTime((float)run.Seconds, preciseTimer) + state, run.Teleports == 0, showTimeType,
        [
            new(1, $"CP #{count + 1}", canMake && hasPlayer),
            new(2, $"TP #{run.Teleports}", canTeleport),
            new(3, "PC", canTeleport && run.Checkpoint > 1),
            new(4, "NC", canTeleport && run.Checkpoint < count),
            new(5, run.State == RunState.Paused ? "Resume" : "Pause",
                run.State == RunState.Paused || canPause && hasPlayer),
            new(6, run.State == RunState.Stopped ? "Start" : "Restart", hasPlayer)
        ]);
    }

    // WinForms supplies D1 and NumPad1 for the two rows of number keys.
    public static int PressedNumber(IReadOnlySet<string> pressed)
    {
        for (int n = 1; n <= 6; n++)
            if (pressed.Contains("D" + n) || pressed.Contains("NumPad" + n) || pressed.Contains(n.ToString()))
                return n;
        return 0;
    }
}
