using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using LUO.Game.Movement;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed class CatalogEntry
{
    public string Id { get; set; } = "";
    public string ParentId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Number { get; set; } = "";
    public string NameZh { get; set; } = "";
    public string NameEn { get; set; } = "";
    public string DescriptionZh { get; set; } = "";
    public string DescriptionEn { get; set; } = "";
    public string TechnicalNotesZh { get; set; } = "";
    public string TechnicalNotesEn { get; set; } = "";
    public int SortOrder { get; set; }
    public int Status { get; set; }
    public string ScenePath { get; set; } = "";
    public bool Playable { get; set; }
    public string[] Prerequisites { get; set; } = [];
    public string[] Aliases { get; set; } = [];
    public bool SaveCheckpoints { get; set; } = true;
    public bool SaveCompletion { get; set; } = true;
    public bool RecordBestTime { get; set; } = true;
    public string StartPointId { get; set; } = "start";
    public string[] CheckpointIds { get; set; } = [];
    public bool AllowTimerSetting { get; set; } = true;
    public bool AllowSpeedSetting { get; set; } = true;
    public bool AllowMovementSetting { get; set; } = true;
    public bool AllowTipsSetting { get; set; } = true;
    public bool AllowAutoSaveSetting { get; set; } = true;
    public bool? ForcedTimer { get; set; }
    public bool? ForcedSpeed { get; set; }
    public bool? ForcedMovement { get; set; }
    public bool? ForcedTips { get; set; }
    public bool ForceAntiAliasing { get; set; }
    public int ForcedAntiAliasing { get; set; } = 2;
    public string Label => Number + "  " + (string.IsNullOrWhiteSpace(NameZh) ? NameEn : NameZh);
}

public static class GameCatalog
{
    private static readonly Lazy<CatalogEntry[]> entries = new(() =>
    {
        using var stream = typeof(GameCatalog).Assembly.GetManifestResourceStream("LUO.Game.catalog.json")
            ?? throw new InvalidDataException("Embedded catalog missing");
        return JsonSerializer.Deserialize<CatalogEntry[]>(stream, LuoJson.Options)
            ?? throw new InvalidDataException("Empty catalog");
    });
    public static IReadOnlyList<CatalogEntry> Entries => entries.Value;
    // The recovered first scene is outside the serialized Unity catalog.
    public static IReadOnlyList<CatalogEntry> FirstLevelEntries { get; } =
    [
        new() { Id = "first.category", Kind = "category", NameZh = "第一关", NameEn = "First level", SortOrder = int.MinValue },
        new() { Id = "first.chapter", ParentId = "first.category", Kind = "chapter", NameZh = "关卡 1", NameEn = "Level 1" },
        new() { Id = LuoGameModule.FirstLevel, ParentId = "first.chapter", Kind = "level", Number = "1",
            NameZh = "第一关", NameEn = "Level 1", ScenePath = "Levels/FirstLevel.json", Playable = true,
            Aliases = ["关卡 1", "0.unity"], DescriptionZh = "原项目第一关。",
            DescriptionEn = "The first scene from the original project." }
    ];
    // Engine demonstrations are separate from the exported Unity catalog.
    public static IReadOnlyList<CatalogEntry> Demonstrations { get; } =
    [
        new() { Id = "demo.category", Kind = "category", NameZh = "引擎演示", NameEn = "Engine demos", SortOrder = int.MaxValue },
        new() { Id = "demo.portal", ParentId = "demo.category", Kind = "chapter", NameZh = "传送门", NameEn = "Portals" },
        new() { Id = LuoGameModule.PortalLabLevel, ParentId = "demo.portal", Kind = "level", Number = "D01",
            NameZh = "传送门实验场", NameEn = "Portal Lab", ScenePath = "Levels/PortalLab.json", Playable = true,
            DescriptionZh = "穿过固定门对，观察门内画面和角色穿越。", DescriptionEn = "Walk through the linked gates to explore their views and traversal.",
            SaveCheckpoints = false, SaveCompletion = false, RecordBestTime = false }
    ];
    public static CatalogEntry? Find(string id) => Entries.FirstOrDefault(x => x.Id == id) ??
        FirstLevelEntries.FirstOrDefault(x => x.Id == id) ?? Demonstrations.FirstOrDefault(x => x.Id == id);
    public static IEnumerable<CatalogEntry> Children(string id) => Entries.Where(x => x.ParentId == id)
        .OrderBy(x => x.SortOrder).ThenBy(x => x.Id, StringComparer.Ordinal);
    public static IEnumerable<CatalogEntry> Search(string query)
    {
        query = query.Trim();
        var index = Entries.ToDictionary(x => x.Id, StringComparer.Ordinal);
        bool Match(CatalogEntry entry) =>
            new[] { entry.Id, entry.Number, entry.NameZh, entry.NameEn }.Concat(entry.Aliases ?? [])
                .Any(s => !string.IsNullOrEmpty(s) && s.Contains(query, StringComparison.OrdinalIgnoreCase));
        bool MatchesHierarchy(CatalogEntry entry)
        {
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (visited.Add(entry.Id))
            {
                if (Match(entry)) return true;
                if (!index.TryGetValue(entry.ParentId, out var parent)) break;
                entry = parent;
            }
            return false;
        }
        return Entries.Where(x => x.Kind == "level" && MatchesHierarchy(x));
    }
    public static bool CanEnter(CatalogEntry? entry, GameProgress progress) =>
        entry is { Kind: "level", Status: 0, Playable: true } &&
        entry.Prerequisites.All(progress.IsContentComplete) &&
        AncestorsUnlocked(entry, progress);

    public static string UnavailableReason(CatalogEntry entry, GameProgress progress, bool english)
    {
        if (CanEnter(entry, progress)) return "";
        if (string.IsNullOrWhiteSpace(entry.ScenePath))
            return english ? "Map not assigned." : "地图未配置。";
        if (entry.Status == 2) return english ? "Not published yet." : "尚未发布。";
        if (entry.Status == 1) return english ? "In development." : "开发中。";
        foreach (string id in entry.Prerequisites)
            if (!progress.IsContentComplete(id))
                return english ? $"Complete prerequisite {id} first." : $"请先完成前置内容 {id}。";
        if (!entry.Playable) return english ? "Scene has not been migrated." : "场景尚未迁移。";
        return english ? "Parent content is locked." : "所属目录尚未开放。";
    }

    private static bool AncestorsUnlocked(CatalogEntry entry, GameProgress progress)
    {
        var seen = new HashSet<string>();
        while (!string.IsNullOrEmpty(entry.ParentId))
        {
            if (!seen.Add(entry.ParentId)) return false;
            var parent = Find(entry.ParentId);
            if (parent == null || parent.Status != 0 || !parent.Prerequisites.All(progress.IsContentComplete)) return false;
            entry = parent;
        }
        return true;
    }
}

public sealed class GameSettings
{
    public int Version { get; set; } = 1;
    public bool AutoSave { get; set; } = true;
    public int MsaaSamples { get; set; } = 0;
    // Unity editor reference starts at High Fidelity. Standalone Unity platform default is Performant.
    public int QualityLevel { get; set; } = 2;
    // Null follows the project quality preset. Values 0, 1, 2 select low, medium, high.
    public int? ShadowQuality { get; set; }
    public int RenderScalePercent { get; set; } = 100;
    public int PortalRecursionDepth { get; set; } = PortalRecursionSettings.DefaultDepth;
    public float PortalTextureScale { get; set; } = PortalRecursionSettings.DefaultTextureScale;
    // 0 selects linear, 1 selects FSR1, 2 selects the engine temporal upscaler.
    public int UpscalingMode { get; set; } = 1;
    public bool AnisotropicFiltering { get; set; } = true;
    public bool? FastApproximateAntialiasing { get; set; }
    // Null preserves the legacy FXAA setting or the authored scene default.
    public SceneAntialiasingMode? AntialiasingMode { get; set; }
    public bool? AmbientOcclusion { get; set; }
    public bool? Bloom { get; set; }
    public int LegacyKeyboardLayout { get; set; }
    public bool LegacyAutoBhop { get; set; } = true;
    public bool LegacyWheelJump { get; set; }
    public DisplayConfiguration? Display { get; set; }
    public bool ShowPlayers { get; set; } = true;
    public bool ShowCenterPanel { get; set; } = true;
    public bool ShowTimeType { get; set; } = true;
    public bool ShowSpeed { get; set; } = true;
    public bool ShowTimer { get; set; } = true;
    public bool ShowTips { get; set; } = true;
    public bool ShowControls { get; set; }
    public bool ShowKeys { get; set; } = true;
    public bool ShowDeadStrafe { get; set; } = true;
    public bool ShowCheckpointMessages { get; set; }
    public bool SlayOnEnd { get; set; }
    public bool CheckpointSounds { get; set; } = true;
    public bool TeleportSounds { get; set; } = false;
    public bool ErrorSounds { get; set; } = true;
    public bool JumpStatsChatReport { get; set; } = true;
    public bool JumpStatsConsoleReport { get; set; } = false;
    public bool JumpStatsSounds { get; set; } = true;
    public bool JumpStatsFailstatsChat { get; set; } = false;
    public bool JumpStatsFailstatsConsole { get; set; } = false;
    // Legacy profile values retained until their runtime behavior is verified.
    public bool VirtualButtonIndicators { get; set; }
    public bool ButtonThroughPlayers { get; set; } = true;
    public int Safeguard { get; set; }
    public bool TpAngleFix { get; set; }
    public bool QuietSoundscapes { get; set; } = false;
    public bool QuietFallDamageSound { get; set; } = false;
    public bool QuietAmbientSounds { get; set; } = false;
    public float CheckpointVolume { get; set; } = 1;
    public float TeleportVolume { get; set; } = 1;
    public float TimerVolume { get; set; } = 1;
    public float ErrorVolume { get; set; } = 1;
    public float JumpStatsVolume { get; set; } = 1;
    public int JumpStatsMinimumBroadcastTier { get; set; } = 5;
    public bool ShowSubtitles { get; set; } = true;
    public bool ShowJumpStats { get; set; } = true;
    public bool ShowStrafeStats { get; set; } = true;
    public bool AtlasEnglish { get; set; }
    public bool ReduceMotion { get; set; }
    public bool HighContrast { get; set; }
    public string PaintColor { get; set; } = "red";
    public PaintSize PaintSize { get; set; } = PaintSize.Medium;
    public float? PaintDiameterHu { get; set; }
    public bool DiagnosticsEnabled { get; set; }
    public bool InvalidateOnViolation { get; set; }
    public float DiagnosticToleranceHu { get; set; } = 8;
    public float Sensitivity { get; set; } = LookSensitivity.Default;
    public float SpeedFontSize { get; set; } = SpeedFontPolicy.Default;
    public float MasterVolume { get; set; } = 1;
    public float MusicVolume { get; set; } = 1;
    public float UiVolume { get; set; } = .7f;
    public float EffectsVolume { get; set; } = .7f;
    public MovementMode Mode { get; set; } = MovementMode.SimpleKz;
    public Dictionary<string, string> ShortcutKeys { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> ControlKeys { get; set; } = new(StringComparer.Ordinal);
    internal GameSettings Copy()
    {
        var copy = (GameSettings)MemberwiseClone();
        copy.ShortcutKeys = new(ShortcutKeys ?? new(), StringComparer.Ordinal);
        copy.ControlKeys = new(ControlKeys ?? new(), StringComparer.Ordinal);
        return copy;
    }
}

public sealed class PlayerLocation
{
    public Vector3 Feet { get; set; }
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public Vector3 Velocity { get; set; }
    public int GravitySign { get; set; } = 1;
    public bool Crouched { get; set; }
    public float DuckAmount { get; set; }
    public bool OnLadder { get; set; }
    public Vector3 LadderNormal { get; set; }
    public int RunCourse { get; set; }
    public int RunCheckpoint { get; set; }
}

public sealed class LevelProgress
{
    public bool Completed { get; set; }
    public int Attempts { get; set; }
    public int CheckpointUses { get; set; }
    public double? BestSeconds { get; set; }
    public double? LastSeconds { get; set; }
    public long LastPlayedUtcTicks { get; set; }
    public string CheckpointId { get; set; } = "";
    // Legacy independent-version fields. Unity stores the anchor ID only.
    public double CheckpointSeconds { get; set; }
    public int CheckpointJumps { get; set; }
    public PlayerLocation? Checkpoint { get; set; }
}

public sealed class GameProgress
{
    public int Version { get; set; } = 1;
    public string LastLevelId { get; set; } = "";
    public bool ResumeEligible { get; set; }
    public Dictionary<string, LevelProgress> Levels { get; set; } = new();
    public HashSet<string> CompletedIds { get; set; } = new();
    public bool IsContentComplete(string id) => CompletedIds.Contains(id) || CompletedIds.Contains("legacy:" + id);
    public LevelProgress Level(string id)
    {
        if (!Levels.TryGetValue(id, out var level)) Levels[id] = level = new();
        return level;
    }
}

// Replay files contain sampled poses. Playback does not re-simulate inputs.
public sealed class RunRecord
{
    public string LevelId { get; set; } = "";
    public string TimestampUtc { get; set; } = "";
    public bool Valid { get; set; } = true;
    public double Seconds { get; set; }
    public int Course { get; set; }
    public int Teleports { get; set; }
    public MovementMode Mode { get; set; }
}

public sealed class ReplayData
{
    public int Version { get; set; } = 1;
    public string LevelId { get; set; } = "";
    public float TickInterval { get; set; } = SourcePlayer.TickInterval;
    public List<PlayerLocation> Frames { get; set; } = [];
}

public readonly record struct GameEvent(string Kind, string Detail, long Tick);
