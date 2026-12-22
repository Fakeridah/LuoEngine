namespace LUO.Game.Gameplay;

public readonly record struct RacerFinish(string Racer, int Placement, double Seconds);

// Local participants report their own finish; no network service is required.
public sealed class RaceSession
{
    public const string LocalRacer = "local";
    private readonly HashSet<string> racers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RacerFinish> finishes = new(StringComparer.Ordinal);
    public bool Active { get; private set; }
    public double Seconds { get; private set; }
    public IReadOnlyCollection<string> Racers => racers;
    public IReadOnlyCollection<RacerFinish> Finishes => finishes.Values;
    public event Action? Started;
    public event Action<RacerFinish>? RacerFinished;
    public event Action? Ended;

    public bool Register(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("A racer ID is required.", nameof(id));
        return racers.Add(id);
    }

    public bool Unregister(string id)
    {
        return !string.IsNullOrWhiteSpace(id) && racers.Remove(id);
    }

    public void Reset()
    {
        Active = false; Seconds = 0;
        racers.Clear(); finishes.Clear();
    }

    public void Begin()
    {
        Seconds = 0; finishes.Clear(); Active = true; Started?.Invoke();
    }

    public void Tick(float dt)
    {
        if (!float.IsFinite(dt) || dt < 0) throw new ArgumentOutOfRangeException(nameof(dt));
        if (Active) Seconds += dt;
    }

    public bool Finish(string id)
    {
        if (!Active || string.IsNullOrWhiteSpace(id) || finishes.ContainsKey(id)) return false;
        int place = finishes.Count + 1;
        var finish = new RacerFinish(id, place, Seconds);
        finishes.Add(id, finish); RacerFinished?.Invoke(finish);
        if (finishes.Count >= Math.Max(1, racers.Count)) End();
        return true;
    }

    public void End()
    {
        if (!Active) return;
        Active = false; Ended?.Invoke();
    }
}
