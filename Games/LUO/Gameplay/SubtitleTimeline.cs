namespace LUO.Game.Gameplay;

// Times are seconds from the start of an audio cue. Empty text hides the current line.
public readonly record struct SubtitleCue(float Time, string Text);

public sealed class SubtitleTimeline
{
    private SubtitleCue[] cues = [];
    private int next;
    private double elapsed;
    public string Current { get; private set; } = "";
    public double Elapsed => elapsed;

    public void Start(IEnumerable<SubtitleCue> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var ordered = entries.ToArray();
        if (ordered.Any(c => !float.IsFinite(c.Time) || c.Time < 0))
            throw new ArgumentException("Subtitle times must be finite and nonnegative.", nameof(entries));
        cues = ordered.OrderBy(c => c.Time).ToArray();
        next = 0; elapsed = 0; Current = "";
        Advance(0);
    }

    public void Advance(float dt)
    {
        if (!float.IsFinite(dt) || dt < 0) throw new ArgumentOutOfRangeException(nameof(dt));
        if (cues.Length == 0) return;
        elapsed += dt;
        while (next < cues.Length && cues[next].Time <= elapsed)
            Current = cues[next++].Text ?? "";
    }

    public void Stop()
    {
        cues = []; next = 0; elapsed = 0; Current = "";
    }
}
