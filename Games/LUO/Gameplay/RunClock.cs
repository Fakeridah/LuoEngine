namespace LUO.Game.Gameplay;

public enum RunState { Stopped, Running, Paused, Finished }

// The map timer is independent of the LUO level-completion timer.
public sealed class RunClock
{
    public RunState State { get; private set; }
    private float seconds;
    public double Seconds => seconds;
    public int Course { get; private set; }
    public int Checkpoint { get; private set; }
    public int Teleports { get; private set; }
    public bool Valid { get; private set; } = true;

    public void Start(int course)
    {
        Reset();
        Course = Math.Max(0, course);
        State = RunState.Running;
    }
    public void Reset()
    {
        // The source retains the current course when resetting a run.
        State = RunState.Stopped; seconds = 0; Checkpoint = Teleports = 0; Valid = true;
    }
    public void Tick(float dt)
    {
        if (!float.IsFinite(dt) || dt < 0) throw new ArgumentOutOfRangeException(nameof(dt));
        if (State == RunState.Running) seconds += dt;
    }
    public bool Pause(bool restricted)
    {
        if (State != RunState.Running || restricted) return false;
        State = RunState.Paused; return true;
    }
    public bool Resume()
    {
        if (State != RunState.Paused) return false;
        State = RunState.Running; return true;
    }
    public bool Finish()
    {
        if (State is not (RunState.Running or RunState.Paused)) return false;
        State = RunState.Finished; return true;
    }
    public void Stop() => State = RunState.Stopped;
    // GokzRuntime updates the course on entry to each GOKZ zone.
    public void EnterZone(int course) => Course = course;
    public void CheckpointReached(int index) => Checkpoint = Math.Max(Checkpoint, index);
    public void Teleported() { Teleports++; Valid = false; }
    public void Invalidate() => Valid = false;
    public void RestoreCourse(int course, int checkpoint)
    { Course = course; Checkpoint = checkpoint; }
}
