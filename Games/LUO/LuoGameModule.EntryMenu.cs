using LUO.Game.Gameplay;
using Luo.Engine;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private LevelSessionOptions? entryDraft;
    private GameSettings? entryDisplayDefaults;
    private int entryPreviewIndex, entryChoiceFocus;
    private bool entryChoiceOpen;
    private float entryChoiceOffset;

    private SecondaryDefinition? EntryMenuDefinition()
    {
        if (screen != Screen.EntrySettings || entrySettingsTarget is not { } level ||
            entryDraft is not { } options || entryDisplayDefaults is not { } defaults) return null;
        string L(string zh, string en) => English ? en : zh;
        string On(bool value) => value ? L("开启", "On") : L("关闭", "Off");
        var points = LevelSessionPolicy.StartPoints(level);
        SecondaryMenuItem Toggle(SecondaryMenuAction action, string label, bool value, bool enabled) =>
            new(action, label, enabled, Value: On(value), Adjustable: true);
        SecondaryMenuItem[] rows =
        [
            new(SecondaryMenuAction.None, L("模式", "Mode"), false, Value: L("标准", "Standard")),
            new(SecondaryMenuAction.EntryStart, L("出生位置", "Start position"), points.Length > 1,
                Value: options.StartPointId, Adjustable: points.Length > 1, Dropdown: points.Length > 1),
            Toggle(SecondaryMenuAction.EntryTimer, L("显示计时", "Show timer"), LevelSessionPolicy.Timer(level, options, defaults),
                level.AllowTimerSetting && level.ForcedTimer == null),
            Toggle(SecondaryMenuAction.EntrySpeed, L("显示速度", "Show speed"), LevelSessionPolicy.Speed(level, options, defaults),
                level.AllowSpeedSetting && level.ForcedSpeed == null),
            Toggle(SecondaryMenuAction.EntryMovement, L("显示移动数据", "Movement data"),
                LevelSessionPolicy.Movement(level, options, defaults.ShowJumpStats),
                level.AllowMovementSetting && level.ForcedMovement == null),
            Toggle(SecondaryMenuAction.EntryTips, L("显示操作提示", "Control tips"), LevelSessionPolicy.Tips(level, options, defaults),
                level.AllowTipsSetting && level.ForcedTips == null),
            Toggle(SecondaryMenuAction.EntryAutoSave, L("自动保存检查点", "Autosave checkpoints"),
                LevelSessionPolicy.AutoSave(options, defaults), level.AllowAutoSaveSetting)
        ];
        int index = Math.Clamp(entryPreviewIndex, 0, rows.Length - 1);
        string description = index switch
        {
            0 => L("当前仅开放标准模式。", "Only Standard mode is available."),
            1 => L("选择本次游玩的起点或检查点。", "Choose a start or checkpoint for this session."),
            _ when !rows[index].Enabled => L("本关强制指定或不允许覆盖。", "This level does not allow overriding this option."),
            _ => L("仅对本次游玩生效。", "Applies only to this session.")
        };
        bool playable = GameCatalog.CanEnter(level, progress) &&
            (level.Id == PortalLabLevel || !string.IsNullOrWhiteSpace(level.ScenePath));
        return new(SecondaryMenuKind.Entry, L("进入设置", "Entry Settings"), "ENTRY", rows,
            [new(SecondaryMenuAction.Back, L("返回", "Back"), Key: "ESC"),
             new(SecondaryMenuAction.Defaults, L("恢复全局默认", "Use global defaults")),
             new(SecondaryMenuAction.Start, L("开始游戏", "Start"), playable, "Enter", true)],
            rows[index].Label, description);
    }

    private void AdjustEntryMenu(GameContext context, SecondaryMenuAction action, int direction)
    {
        if (entrySettingsTarget is not { } level || entryDraft is not { } options ||
            entryDisplayDefaults is not { } defaults || direction == 0) return;
        switch (action)
        {
            case SecondaryMenuAction.EntryStart:
                var points = LevelSessionPolicy.StartPoints(level);
                int index = Array.IndexOf(points, options.StartPointId);
                options = options with { StartPointId = points[(index + Math.Sign(direction) + points.Length) % points.Length] };
                break;
            case SecondaryMenuAction.EntryTimer:
                options = options with { Timer = !LevelSessionPolicy.Timer(level, options, defaults) }; break;
            case SecondaryMenuAction.EntrySpeed:
                options = options with { Speed = !LevelSessionPolicy.Speed(level, options, defaults) }; break;
            case SecondaryMenuAction.EntryMovement:
                options = options with { Movement = !LevelSessionPolicy.Movement(level, options, defaults.ShowJumpStats) }; break;
            case SecondaryMenuAction.EntryTips:
                options = options with { Tips = !LevelSessionPolicy.Tips(level, options, defaults) }; break;
            case SecondaryMenuAction.EntryAutoSave:
                options = options with { AutoSave = !LevelSessionPolicy.AutoSave(options, defaults) }; break;
            default: return;
        }
        ShowEntrySettings(context, level, options);
    }

    private void OpenEntryChoice()
    {
        if (entrySettingsTarget is not { } level || entryDraft is not { } options) return;
        var points = LevelSessionPolicy.StartPoints(level);
        entryChoiceFocus = Math.Max(0, Array.IndexOf(points, options.StartPointId));
        entryChoiceOffset = SecondaryMenuChoicePopup.EnsureVisible(entryChoiceFocus, points.Length, 0);
        entryChoiceOpen = true;
        entryPreviewIndex = 1;
        secondaryFocus[SecondaryMenuKind.Entry] = new(SecondaryMenuRegion.Rows, 1);
    }

    public bool DismissSecondaryMenuChoice()
    {
        if (DismissLibraryMenuChoice() || DismissBindingChoice()) return true;
        if (settingsChoiceAction != null) { settingsChoiceAction = null; return true; }
        if (!entryChoiceOpen) return false;
        entryChoiceOpen = false;
        return true;
    }

    private bool SelectEntryChoice(GameContext context)
    {
        if (!entryChoiceOpen || entrySettingsTarget is not { } level || entryDraft is not { } options) return false;
        var points = LevelSessionPolicy.StartPoints(level);
        if (entryChoiceFocus < 0 || entryChoiceFocus >= points.Length) return false;
        entryChoiceOpen = false;
        PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        ShowEntrySettings(context, level, options with { StartPointId = points[entryChoiceFocus] });
        return true;
    }

    public bool AdjustSecondaryMenuAction(GameContext context, SecondaryMenuAction action, int direction)
    {
        if (entryChoiceOpen || settingsChoiceAction != null || direction == 0) return false;
        var settingsMenu = SettingsMenuDefinition();
        if (settingsMenu != null)
        {
            var row = settingsMenu.Rows.FirstOrDefault(r => r.Action == action && r.Enabled && r.Adjustable);
            if (row == null) return false;
            if (row.Slider is float fraction)
            {
                float step = action == SecondaryMenuAction.SettingsPortalRecursionDepth
                    ? 1f / (PortalRecursionSettings.MaximumDepth - PortalRecursionSettings.MinimumDepth)
                    : .02f;
                return SetSecondaryMenuSlider(context, action, fraction + Math.Sign(direction) * step);
            }
            PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
            ApplySettingsMenuChange(context, action, direction);
            return true;
        }
        var d = EntryMenuDefinition();
        if (d == null || !d.Rows.Any(r => r.Action == action && r.Enabled && r.Adjustable)) return false;
        PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        AdjustEntryMenu(context, action, direction);
        return true;
    }

    public bool AdjustSecondaryMenuFocus(GameContext context, int direction)
    {
        var d = SecondaryDefinitionForScreen();
        var focus = d == null ? default : secondaryFocus.GetValueOrDefault(d.Kind);
        if (d != null && focus.Region == SecondaryMenuRegion.Preview && HasTaaPreview(d) && direction != 0)
        {
            taaPreviewSplit = Math.Clamp(taaPreviewSplit + Math.Sign(direction) * TaaPreviewLayout.KeyboardStep,
                TaaPreviewLayout.MinSplit, TaaPreviewLayout.MaxSplit);
            return true;
        }
        if (d == null || focus.Region != SecondaryMenuRegion.Rows || focus.Index < 0 || focus.Index >= d.Rows.Length)
            return false;
        return AdjustSecondaryMenuAction(context, d.Rows[focus.Index].Action, direction);
    }
}
