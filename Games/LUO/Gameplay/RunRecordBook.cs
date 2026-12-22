using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

public sealed class RunRecordData
{
    public int Version { get; set; } = 1;
    public bool SuppressLegacyImport { get; set; }
    public List<RunRecord> Records { get; set; } = [];
}

// Local records are kept per level. Ranking follows the source's course-only comparison.
public sealed class RunRecordBook
{
    public const int Capacity = 100;
    private readonly List<RunRecord> records = [];
    public IReadOnlyList<RunRecord> Records => records;
    public string LevelId { get; }
    public int MaximumRecords { get; }
    public bool SuppressLegacyImport { get; private set; }

    public RunRecordBook(string levelId = "", RunRecordData? data = null, int maximumRecords = Capacity)
    {
        LevelId = levelId;
        MaximumRecords = Math.Max(1, maximumRecords);
        if (data is not { Version: 1, Records: not null }) return;
        SuppressLegacyImport = data.SuppressLegacyImport;
        foreach (var item in data.Records)
            if (ValidRecord(item) && (item.LevelId == levelId || string.IsNullOrEmpty(item.LevelId)))
                records.Add(item);
        SortAndTrim();
    }

    private static bool ValidRecord(RunRecord? record) =>
        record != null && double.IsFinite(record.Seconds) && record.Seconds >= 0 &&
        record.Teleports >= 0 && Enum.IsDefined(record.Mode);

    private void SortAndTrim()
    {
        var sorted = records.OrderBy(r => r.Seconds).Take(MaximumRecords).ToArray();
        records.Clear(); records.AddRange(sorted);
    }

    public int Rank(RunRecord record) =>
        1 + records.Count(r => r.Course == record.Course && r.Seconds < record.Seconds);

    public RunRecord? PersonalBest(int course, bool validOnly = false, MovementMode? mode = null) =>
        records.FirstOrDefault(r => r.Course == course && (!validOnly || r.Valid) &&
            (!mode.HasValue || r.Mode == mode.Value));

    public int Add(RunRecord record)
    {
        if (!ValidRecord(record) || (!string.IsNullOrEmpty(record.LevelId) && record.LevelId != LevelId))
            throw new ArgumentException("Invalid local run record.", nameof(record));
        int rank = Rank(record);
        records.Add(record);
        SortAndTrim();
        return rank;
    }

    public void Clear() { records.Clear(); SuppressLegacyImport = true; }

    public RunRecordData Snapshot() => new() { Records = records.ToList(), SuppressLegacyImport = SuppressLegacyImport };
}
