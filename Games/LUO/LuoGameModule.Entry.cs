using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private bool ShowSessionTips => current != null && LevelSessionPolicy.Tips(current, activeSession, settings);
    private bool ShowMovementData => playerFeatures.JumpStatsEnabled && current != null && LevelSessionPolicy.Movement(current, activeSession, settings.ShowJumpStats);
    private bool ShowStrafeData => current != null && LevelSessionPolicy.Movement(current, activeSession, settings.ShowStrafeStats);

    private static (Vector3 Position, Quaternion Rotation) DefaultSpawn(LevelData level)
    {
        if (level.Id != FirstLevel) return (level.SpawnPosition, level.SpawnRotation);
        var spawn = FirstLevelPlayerSpawn.Default;
        var rootRotation = Quaternion.Normalize(level.SpawnRotation);
        var position = level.SpawnPosition + Vector3.Transform(spawn.MovementLocalPosition * spawn.SceneRootScale, rootRotation);
        return (position, Quaternion.Normalize(rootRotation * spawn.MovementLocalRotation));
    }

    private (Vector3 Position, Quaternion Rotation) SessionSpawn(LevelData level)
    {
        // LuoLevelRuntime.RestoreStart searches anchors before the default spawn.
        var anchor = level.Objects.FirstOrDefault(o => o.Role == "checkpoint" &&
            string.Equals(o.Properties.GetValueOrDefault("checkpointId"), activeSession.StartPointId,
                StringComparison.OrdinalIgnoreCase));
        return anchor == null ? DefaultSpawn(level) : (anchor.Position, anchor.Rotation);
    }

    private bool TrySessionSpawn(LevelData level, SourcePlayer mover, out (Vector3 Position, Quaternion Rotation) spawn)
    {
        spawn = SessionSpawn(level);
        if (mover.TryRecoverPosition(spawn.Position, mover.GravitySign, false, out var safe))
        {
            spawn.Position = safe;
            return true;
        }
        var fallback = DefaultSpawn(level);
        if (!mover.TryRecoverPosition(fallback.Position, mover.GravitySign, false, out safe)) return false;
        spawn = (safe, fallback.Rotation);
        return true;
    }

    private void RestartSession(GameContext context)
    {
        if (current != null) Request(context, current.Id, options: activeSession);
    }

    private void ShowEntrySettings(GameContext context, CatalogEntry level, LevelSessionOptions options)
    {
        options = LevelSessionPolicy.Normalize(level, options);
        if (screen != Screen.EntrySettings || entrySettingsTarget?.Id != level.Id)
        {
            entryPreviewIndex = 0; entryChoiceOpen = false;
            secondaryFocus.Remove(SecondaryMenuKind.Entry);
            secondaryScroll.Remove(SecondaryMenuKind.Entry);
        }
        entrySettingsTarget = level;
        entryDraft = options;
        screen = Screen.EntrySettings;
        BeginOverlay(context, "进入设置");
        Line(context, CatalogLabel(level));
        Line(context, "模式 标准");
        var defaults = globalSettings.Copy();
        Read(context, ProfileKey(level.Id), ScenePlayerProfile.From(defaults)).Apply(defaults);
        entryDisplayDefaults = defaults;
        var points = LevelSessionPolicy.StartPoints(level);
        if (points.Length > 1)
        {
            Button(context, "出生位置 " + options.StartPointId, () =>
            {
                int index = Array.IndexOf(points, options.StartPointId);
                ShowEntrySettings(context, level, options with { StartPointId = points[(index + 1) % points.Length] });
            });
        }
        else Line(context, "出生位置 " + options.StartPointId);

        void Toggle(string label, bool allowed, bool value, Func<LevelSessionOptions, bool, LevelSessionOptions> change)
        {
            if (allowed) Button(context, label + (value ? " 开" : " 关"),
                () => ShowEntrySettings(context, level, change(options, !value)));
            else Line(context, label + (value ? " 开" : " 关"));
        }
        Toggle("计时显示", level.AllowTimerSetting && level.ForcedTimer == null,
            LevelSessionPolicy.Timer(level, options, defaults), (s, v) => s with { Timer = v });
        Toggle("速度显示", level.AllowSpeedSetting && level.ForcedSpeed == null,
            LevelSessionPolicy.Speed(level, options, defaults), (s, v) => s with { Speed = v });
        Toggle("移动数据", level.AllowMovementSetting && level.ForcedMovement == null,
            LevelSessionPolicy.Movement(level, options, defaults.ShowJumpStats), (s, v) => s with { Movement = v });
        Toggle("操作提示", level.AllowTipsSetting && level.ForcedTips == null,
            LevelSessionPolicy.Tips(level, options, defaults), (s, v) => s with { Tips = v });
        Toggle("自动保存", level.AllowAutoSaveSetting,
            LevelSessionPolicy.AutoSave(options, defaults), (s, v) => s with { AutoSave = v });
        Button(context, "恢复全局默认", () => ShowEntrySettings(context, level, LevelSessionPolicy.Normalize(level, null)));
        Button(context, "开始", () => Request(context, level.Id, options: options));
        Button(context, "返回", () => ReturnFromEntrySettings(context, level));
    }
}
