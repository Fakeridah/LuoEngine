using System.Text.Json;
using Luo.Engine;
using LUO.Game;
using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

public sealed record SceneMovementPreference
{
    public MovementMode Mode { get; set; } = MovementMode.KzTimer;
}

// The original player profile is stored per active scene.
public sealed record ScenePlayerProfile
{
    public int Version { get; set; } = 1;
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
    public bool ShowJumpStats { get; set; } = true;
    public bool ShowStrafeStats { get; set; } = true;
    public string PaintColor { get; set; } = "red";
    public PaintSize PaintSize { get; set; } = PaintSize.Medium;
    public float? PaintDiameterHu { get; set; }

    public static ScenePlayerProfile FirstLevelDefaults()
    {
        using var stream = typeof(ScenePlayerProfile).Assembly.GetManifestResourceStream("LUO.Game.first-level-player-profile.json")
            ?? throw new InvalidDataException("Missing first-level player profile.");
        var profile = JsonSerializer.Deserialize<ScenePlayerProfile>(stream, LuoJson.Options)
            ?? throw new InvalidDataException("Empty first-level player profile.");
        if (profile.Version != 1) throw new InvalidDataException("Unsupported first-level player profile.");
        return profile;
    }

    public static ScenePlayerProfile From(GameSettings settings)
    {
        var profile = new ScenePlayerProfile();
        profile.Capture(settings);
        return profile;
    }

    private void Capture(GameSettings s)
    {
        ShowPlayers = s.ShowPlayers;
        ShowCenterPanel = s.ShowCenterPanel; ShowTimeType = s.ShowTimeType;
        ShowSpeed = s.ShowSpeed; ShowTimer = s.ShowTimer; ShowTips = s.ShowTips;
        ShowControls = s.ShowControls; ShowKeys = s.ShowKeys; ShowDeadStrafe = s.ShowDeadStrafe;
        ShowCheckpointMessages = s.ShowCheckpointMessages;
        SlayOnEnd = s.SlayOnEnd;
        CheckpointSounds = s.CheckpointSounds;
        TeleportSounds = s.TeleportSounds;
        ErrorSounds = s.ErrorSounds;
        JumpStatsChatReport = s.JumpStatsChatReport;
        JumpStatsConsoleReport = s.JumpStatsConsoleReport;
        JumpStatsSounds = s.JumpStatsSounds;
        JumpStatsFailstatsChat = s.JumpStatsFailstatsChat;
        JumpStatsFailstatsConsole = s.JumpStatsFailstatsConsole;
        VirtualButtonIndicators = s.VirtualButtonIndicators; ButtonThroughPlayers = s.ButtonThroughPlayers;
        Safeguard = s.Safeguard; TpAngleFix = s.TpAngleFix;
        QuietSoundscapes = s.QuietSoundscapes;
        QuietFallDamageSound = s.QuietFallDamageSound;
        QuietAmbientSounds = s.QuietAmbientSounds;
        CheckpointVolume = s.CheckpointVolume;
        TeleportVolume = s.TeleportVolume;
        TimerVolume = s.TimerVolume;
        ErrorVolume = s.ErrorVolume;
        JumpStatsVolume = s.JumpStatsVolume;
        JumpStatsMinimumBroadcastTier = s.JumpStatsMinimumBroadcastTier;
        ShowJumpStats = s.ShowJumpStats; ShowStrafeStats = s.ShowStrafeStats;
        PaintColor = s.PaintColor; PaintSize = s.PaintSize; PaintDiameterHu = s.PaintDiameterHu;
    }

    public void Apply(GameSettings s)
    {
        if (Version != 1) return;
        s.ShowPlayers = ShowPlayers;
        s.ShowCenterPanel = ShowCenterPanel; s.ShowTimeType = ShowTimeType;
        s.ShowSpeed = ShowSpeed; s.ShowTimer = ShowTimer; s.ShowTips = ShowTips;
        s.ShowControls = ShowControls; s.ShowKeys = ShowKeys; s.ShowDeadStrafe = ShowDeadStrafe;
        s.ShowCheckpointMessages = ShowCheckpointMessages;
        s.SlayOnEnd = SlayOnEnd;
        s.CheckpointSounds = CheckpointSounds;
        s.TeleportSounds = TeleportSounds;
        s.ErrorSounds = ErrorSounds;
        s.JumpStatsChatReport = JumpStatsChatReport;
        s.JumpStatsConsoleReport = JumpStatsConsoleReport;
        s.JumpStatsSounds = JumpStatsSounds;
        s.JumpStatsFailstatsChat = JumpStatsFailstatsChat;
        s.JumpStatsFailstatsConsole = JumpStatsFailstatsConsole;
        s.VirtualButtonIndicators = VirtualButtonIndicators; s.ButtonThroughPlayers = ButtonThroughPlayers;
        s.Safeguard = Safeguard; s.TpAngleFix = TpAngleFix;
        s.QuietSoundscapes = QuietSoundscapes;
        s.QuietFallDamageSound = QuietFallDamageSound;
        s.QuietAmbientSounds = QuietAmbientSounds;
        s.CheckpointVolume = CheckpointVolume;
        s.TeleportVolume = TeleportVolume;
        s.TimerVolume = TimerVolume;
        s.ErrorVolume = ErrorVolume;
        s.JumpStatsVolume = JumpStatsVolume;
        s.JumpStatsMinimumBroadcastTier = JumpStatsMinimumBroadcastTier;
        s.ShowJumpStats = ShowJumpStats; s.ShowStrafeStats = ShowStrafeStats;
        s.PaintColor = PaintTool.ValidColor(PaintColor) ? PaintColor : "red";
        s.PaintSize = Enum.IsDefined(PaintSize) ? PaintSize : PaintSize.Medium;
        s.PaintDiameterHu = PaintDiameterHu is { } diameter && PaintTool.ValidDiameter(diameter) ? diameter : null;
    }
}
