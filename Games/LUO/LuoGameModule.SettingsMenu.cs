using System.Globalization;
using LUO.Game.Gameplay;
using LUO.Game.Movement;
using Luo.Engine;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private SettingsMenuTab settingsTab = SettingsMenuTab.Graphics;
    private int settingsPreviewIndex, settingsChoiceFocus;
    private SecondaryMenuAction? settingsChoiceAction;
    private float settingsChoiceOffset;
    private float taaPreviewSplit = TaaPreviewLayout.InitialSplit;
    private bool taaPreviewDragging;

    private bool HasTaaPreview(SecondaryDefinition d) =>
        d.Kind == SecondaryMenuKind.Settings && settingsTab == SettingsMenuTab.Graphics &&
        settingsDraft is { } draft && settingsPreviewIndex >= 0 && settingsPreviewIndex < d.Rows.Length &&
        d.Rows[settingsPreviewIndex].Action == SecondaryMenuAction.SettingsFxaa &&
        SceneGraphicsSettings.Antialiasing(draft, graphicsDefaults) == SceneAntialiasingMode.Taa;

    private void MoveTaaPreview(float designX) => taaPreviewSplit = TaaPreviewLayout.FromX(designX);
    private readonly Dictionary<SettingsMenuTab, (int Row, float Scroll)> settingsPositions = new();

    private SecondaryDefinition? SettingsMenuDefinition()
    {
        if (screen != Screen.Settings || settingsDraft is not { } s) return null;
        string L(string zh, string en) => English ? en : zh;
        string On(bool v) => v ? L("开启", "On") : L("关闭", "Off");
        string Percent(float v) => MathF.Round(v * 100).ToString(CultureInfo.InvariantCulture) + "%";
        List<(SecondaryMenuItem Item, string Description)> rows = [];
        void Add(SecondaryMenuAction action, string zh, string en, string? value, string descZh, string descEn,
            bool enabled = true, bool adjustable = false, float? slider = null, bool dropdown = false) =>
            rows.Add((new(action, L(zh, en), enabled, Value: value, Adjustable: adjustable, Slider: slider, Dropdown: dropdown), L(descZh, descEn)));
        void Toggle(SecondaryMenuAction action, string zh, string en, bool value, string descZh, string descEn) =>
            Add(action, zh, en, On(value), descZh, descEn, adjustable: true);
        void Slider(SecondaryMenuAction action, string zh, string en, float fraction, string value, string descZh, string descEn)
        {
            fraction = float.IsFinite(fraction) ? Math.Clamp(fraction, 0, 1) : 0;
            Add(action, zh, en, value, descZh, descEn, adjustable: true, slider: fraction);
        }
        switch (settingsTab)
        {
            case SettingsMenuTab.Display:
                if (displayControl == null || s.Display is not { } display)
                {
                    Add(SecondaryMenuAction.None, "显示设置", "Display settings", L("不可用", "Unavailable"),
                        "宿主未提供显示控制接口。", "The host does not provide display controls.", false);
                    break;
                }
                void DisplayDropdown(SecondaryMenuAction action, string zh, string en, string value)
                {
                    var choices = DisplayChoices(action);
                    Add(action, zh, en, value, "修改显示设置，应用后生效。", "Apply display changes from the settings page.",
                        choices is { } c && c.Values.Length > 1, dropdown: true, adjustable: true);
                }
                DisplayDropdown(SecondaryMenuAction.SettingsWindowMode, "窗口模式", "Window mode", WindowModeLabel(display.Mode));
                DisplayDropdown(SecondaryMenuAction.SettingsResolution, "分辨率", "Resolution", SizeLabel(display.Resolution));
                DisplayDropdown(SecondaryMenuAction.SettingsRefreshRate, "刷新率", "Refresh rate", RateLabel(display.Resolution));
                if (displayControl.Capabilities.SupportsFrameRateLimit)
                    DisplayDropdown(SecondaryMenuAction.SettingsFrameRate, "帧率限制", "Frame rate limit", FrameLimitLabel(display.FrameRateLimit));
                if (displayControl.Capabilities.SupportsVSync)
                    Toggle(SecondaryMenuAction.SettingsVSync, "垂直同步", "VSync", display.VSync,
                        "同步画面呈现。", "Synchronize presentation.");
                break;
            case SettingsMenuTab.Graphics:
                Add(SecondaryMenuAction.SettingsQualityPreset, "画质预设", "Quality preset", QualityLabels[QualityIndex(s)],
                    "选择预设会恢复独立阴影、环境光遮蔽和泛光的预设值。", "Selecting a preset restores shadow, ambient occlusion and bloom defaults.",
                    adjustable: true, dropdown: true);
                int renderScale = Math.Clamp(s.RenderScalePercent, 50, 100);
                Slider(SecondaryMenuAction.SettingsRenderScale, "渲染比例", "Render scale", (renderScale - 50) / 50f,
                    renderScale + "%", "调整主场景内部渲染分辨率。", "Adjust the main scene render resolution.");
                var aa = SceneGraphicsSettings.Antialiasing(s, graphicsDefaults);
                Add(SecondaryMenuAction.SettingsFxaa, "抗锯齿", "Anti-aliasing", AntialiasingLabels[(int)aa],
                    aa == SceneAntialiasingMode.Taa ? "结合历史帧，减少边缘锯齿与画面闪烁。" : "选择相机抗锯齿方式。",
                    aa == SceneAntialiasingMode.Taa ? "Uses previous frames to reduce jagged edges and flicker." : "Choose the camera anti-aliasing method.",
                    adjustable: true, dropdown: true);
                Toggle(SecondaryMenuAction.SettingsAnisotropicFiltering, "各向异性过滤", "Anisotropic filtering", s.AnisotropicFiltering,
                    "使用纹理的原始过滤级别。", "Use the imported texture filtering levels.");
                Add(SecondaryMenuAction.SettingsShadowQuality, "阴影质量", "Shadow quality", ShadowLabels[ShadowIndex(s)],
                    "调整方向光阴影贴图分辨率。", "Adjust directional shadow-map resolution.", adjustable: true, dropdown: true);
                Toggle(SecondaryMenuAction.SettingsAmbientOcclusion, "环境光遮蔽", "Ambient occlusion",
                    s.AmbientOcclusion ?? graphicsDefaults.AoEnabled, "调整渲染器的环境光遮蔽。", "Toggle renderer ambient occlusion.");
                Toggle(SecondaryMenuAction.SettingsBloom, "泛光", "Bloom",
                    s.Bloom ?? graphicsDefaults.BloomEnabled, "调整相机的泛光效果。", "Toggle camera bloom.");
                int samples = MsaaPolicy.Normalize(current?.ForceAntiAliasing == true ? current.ForcedAntiAliasing : s.MsaaSamples);
                bool unlocked = current?.ForceAntiAliasing != true;
                Add(SecondaryMenuAction.SettingsMsaa, "多重采样", "MSAA", samples == 0 ? On(false) : samples + "×",
                    unlocked ? "多重采样独立于相机抗锯齿。" : "本关强制指定多重采样。",
                    unlocked ? "Multisampling is separate from camera anti-aliasing." : "This level forces the MSAA value.",
                    unlocked, unlocked, dropdown: unlocked);
                Add(SecondaryMenuAction.SettingsUpscaling, "升频", "Upscaling", UpscalingLabels[SceneGraphicsSettings.NormalizeUpscalingMode(s.UpscalingMode)],
                    "选择主场景升频方式。Temporal 使用历史帧重建。", "Choose the main scene upscaler. Temporal reconstructs from previous frames.", adjustable: true, dropdown: true);
                int portalDepth = PortalRecursionSettings.ResolveDepth(s.PortalRecursionDepthOverride,
                    scenePortalRecursionDepth);
                Slider(SecondaryMenuAction.SettingsPortalRecursionDepth, "递归深度", "Recursion Depth",
                    (float)(portalDepth - PortalRecursionSettings.MinimumDepth) /
                    (PortalRecursionSettings.MaximumDepth - PortalRecursionSettings.MinimumDepth),
                    portalDepth.ToString(CultureInfo.InvariantCulture),
                    "设置传送门递归层数，范围 1–10。", "Set portal recursion depth from 1 to 10.");
                float portalScale = PortalRecursionSettings.NormalizeTextureScale(s.PortalTextureScale);
                Slider(SecondaryMenuAction.SettingsPortalTextureScale, "传送门纹理缩放", "Portal Texture Scale",
                    (portalScale - PortalRecursionSettings.MinimumTextureScale) /
                    (PortalRecursionSettings.MaximumTextureScale - PortalRecursionSettings.MinimumTextureScale),
                    portalScale.ToString("0.00", CultureInfo.InvariantCulture),
                    "以此倍率分配所有递归深度的纹理。", "Use this scale for render textures at every recursion depth.");
                break;
            case SettingsMenuTab.Audio:
                Slider(SecondaryMenuAction.SettingsMaster, "主音量", "Master volume", s.MasterVolume, Percent(s.MasterVolume),
                    "调整游戏主音量。", "Adjust the game master volume.");
                Slider(SecondaryMenuAction.SettingsMusic, "音乐音量", "Music volume", s.MusicVolume, Percent(s.MusicVolume),
                    "调整背景音乐音量。", "Adjust background music volume.");
                Slider(SecondaryMenuAction.SettingsUi, "界面音量", "UI volume", s.UiVolume, Percent(s.UiVolume),
                    "调整界面提示音量。", "Adjust interface sound volume.");
                Slider(SecondaryMenuAction.SettingsEffects, "效果音量", "Effects volume", s.EffectsVolume, Percent(s.EffectsVolume),
                    "调整效果音量。", "Adjust effects volume.");
                Toggle(SecondaryMenuAction.SettingsSubtitles, "字幕", "Subtitles", s.ShowSubtitles,
                    "显示语音字幕。", "Display spoken dialogue subtitles.");
                break;
            case SettingsMenuTab.Controls:
                float sensitivity = LookSensitivity.Normalize(s.Sensitivity);
                Slider(SecondaryMenuAction.SettingsSensitivity, "灵敏度", "Sensitivity",
                    (sensitivity - LookSensitivity.Minimum) / (LookSensitivity.Maximum - LookSensitivity.Minimum),
                    sensitivity.ToString("0.00", CultureInfo.InvariantCulture), "调整视角灵敏度。", "Adjust view sensitivity.");
                int layout = Math.Clamp(s.LegacyKeyboardLayout, 0, 2);
                Add(SecondaryMenuAction.SettingsKeyboardLayout, "键盘布局", "Keyboard layout",
                    new[] { "WASD", "IJKL", "ZQSD" }[layout], "保留旧版键盘布局偏好，当前玩家动作优先使用绑定表。",
                    "Legacy layout preference. Current player actions use the binding table first.", adjustable: true, dropdown: true);
                Toggle(SecondaryMenuAction.SettingsAutoBhop, "自动连跳", "Auto bunny hop", s.LegacyAutoBhop,
                    "保留旧版偏好。当前 KZ 运动由独立配置控制。", "Legacy preference. KZ movement uses its own configuration.");
                Toggle(SecondaryMenuAction.SettingsWheelJump, "滚轮跳跃", "Wheel jump", s.LegacyWheelJump,
                    "保留旧版滚轮跳跃偏好。", "Retain the legacy mouse-wheel jump preference.");
                Add(SecondaryMenuAction.SettingsMode, "运动模式", "Movement mode", s.Mode.ToString(),
                    "选择玩家运动模式。", "Select the player movement mode.", adjustable: true, dropdown: true);
                void Bind(SecondaryMenuAction action, string zh, string en)
                {
                    int index = SettingsBindingIndex(action);
                    Add(action, zh, en, BindingKey(s, index), "选择未占用的按键，应用后保存。",
                        "Choose an unused key. Apply changes to save.", dropdown: true);
                }
                Bind(SecondaryMenuAction.SettingsBindForward, "前进", "Forward");
                Bind(SecondaryMenuAction.SettingsBindBack, "后退", "Back");
                Bind(SecondaryMenuAction.SettingsBindLeft, "向左", "Left");
                Bind(SecondaryMenuAction.SettingsBindRight, "向右", "Right");
                Bind(SecondaryMenuAction.SettingsBindJump, "跳跃", "Jump");
                Bind(SecondaryMenuAction.SettingsBindCrouch, "蹲下", "Crouch");
                Bind(SecondaryMenuAction.SettingsBindInteract, "交互", "Interact");
                Bind(SecondaryMenuAction.SettingsBindChoose, "选择", "Choose");
                Add(SecondaryMenuAction.SettingsBindings, "全部按键设置", "All key bindings", null,
                    "打开全部动作和快捷键的绑定设置。", "Open bindings for all actions and shortcuts.");
                Add(SecondaryMenuAction.SettingsResetBindings, "恢复默认按键", "Reset bindings", null,
                    "恢复所有按键的默认值。", "Restore default key bindings.");
                break;
            case SettingsMenuTab.Interface:
                Toggle(SecondaryMenuAction.SettingsLanguage, "语言", "Language", s.AtlasEnglish,
                    "切换菜单语言草稿。", "Change the draft menu language.");
                rows[^1] = (rows[^1].Item with { Value = s.AtlasEnglish ? "English" : "简体中文" }, rows[^1].Description);
                Toggle(SecondaryMenuAction.SettingsSpeed, "显示速度", "Show speed", s.ShowSpeed, "显示玩家速度。", "Show player speed.");
                float font = SpeedFontPolicy.Normalize(s.SpeedFontSize);
                Slider(SecondaryMenuAction.SettingsSpeedFont, "速度字号", "Speed text size",
                    (font - .1f) / .9f, Percent(font), "调整速度文字大小。", "Adjust speed text size.");
                Toggle(SecondaryMenuAction.SettingsCenter, "中心面板", "Center panel", s.ShowCenterPanel,
                    "显示中央玩家信息面板。", "Show the central player information panel.");
                Toggle(SecondaryMenuAction.SettingsKeys, "按键显示", "Show keys", s.ShowKeys,
                    "在中心面板显示移动按键。", "Show movement keys in the center panel.");
                Toggle(SecondaryMenuAction.SettingsDeadStrafe, "死转向提示", "Deadstrafe indicator", s.ShowDeadStrafe,
                    "显示死转向速度提示。", "Show the deadstrafe speed indicator.");
                Toggle(SecondaryMenuAction.SettingsCheckpointMessages, "检查点消息", "Checkpoint messages", s.ShowCheckpointMessages,
                    "显示跑图检查点消息。", "Show run checkpoint messages.");
                Toggle(SecondaryMenuAction.SettingsTimeType, "跑图类型标记", "Run type label", s.ShowTimeType,
                    "在检查点菜单显示跑图类型。", "Show the run type in the checkpoint menu.");
                Toggle(SecondaryMenuAction.SettingsControls, "操作说明", "Control hints", s.ShowControls,
                    "显示快捷键操作说明。", "Show shortcut hints.");
                Toggle(SecondaryMenuAction.SettingsShowPlayers, "显示其他玩家", "Show other players", s.ShowPlayers,
                    "显示场景中的其他玩家。", "Show other players in the scene.");
                Toggle(SecondaryMenuAction.SettingsTimer, "显示计时", "Show timer", s.ShowTimer, "显示当前计时。", "Show the current timer.");
                Toggle(SecondaryMenuAction.SettingsMovement, "显示移动数据", "Movement data", s.ShowJumpStats,
                    "显示跳跃统计，转向明细可单独设置。", "Show jump statistics. Strafe details have a separate setting.");
                Toggle(SecondaryMenuAction.SettingsStrafes, "转向统计", "Strafe details", s.ShowStrafeStats,
                    "在跳跃统计中显示转向明细。", "Show strafe details in jump statistics.");
                Toggle(SecondaryMenuAction.SettingsTips, "操作提示", "Control tips", s.ShowTips, "显示操作提示。", "Show control hints.");
                Toggle(SecondaryMenuAction.SettingsAutoSave, "自动保存检查点", "Autosave checkpoints", s.AutoSave,
                    "按关卡允许范围保存检查点。", "Save checkpoints where the level permits.");
                break;
            case SettingsMenuTab.Accessibility:
                Toggle(SecondaryMenuAction.SettingsHighContrast, "高对比度", "High contrast", s.HighContrast,
                    "提高界面文字与背景对比度。", "Increase text and background contrast.");
                Toggle(SecondaryMenuAction.SettingsReduceMotion, "减少动态效果", "Reduce motion", s.ReduceMotion,
                    "减少菜单动态效果。", "Reduce menu motion.");
                Toggle(SecondaryMenuAction.SettingsDiagnostics, "运动诊断", "Movement diagnostics", s.DiagnosticsEnabled,
                    "显示并记录运动诊断。", "Display and record movement diagnostics.");
                Toggle(SecondaryMenuAction.SettingsInvalidate, "异常成绩失效", "Invalidate on violation", s.InvalidateOnViolation,
                    "检测到运动异常时使成绩失效。", "Invalidate a run when a movement violation is detected.");
                Add(SecondaryMenuAction.SettingsImport, current == null ? "导入 Unity 设置" : "导入 GOKZ 配置",
                    current == null ? "Import Unity settings" : "Import GOKZ profile", null,
                    "打开设置导入预览。", "Open the settings import preview.");
                Add(SecondaryMenuAction.SettingsOpenAudio, "字幕设置", "Subtitle settings", null,
                    "打开声音设置中的字幕选项。", "Open subtitles in audio settings.");
                Add(SecondaryMenuAction.SettingsOpenInterface, "速度字号", "Speed text size", null,
                    "打开界面设置中的速度字号。", "Open speed text size in interface settings.");
                break;
        }
        int index = Math.Clamp(settingsPreviewIndex, 0, Math.Max(0, rows.Count - 1));
        return new(SecondaryMenuKind.Settings, L("游戏设置", "Game Settings"), $"SETTINGS / {(int)settingsTab + 1:00}",
            rows.Select(r => r.Item).ToArray(),
            [new(SecondaryMenuAction.Back, L("返回", "Back"), Key: "ESC"),
             new(SecondaryMenuAction.Defaults, L("恢复默认", "Defaults"), Key: "R"),
             new(SecondaryMenuAction.ApplySettings, L("应用更改", "Apply changes"), true, "Enter", true)],
            rows[index].Item.Action == SecondaryMenuAction.SettingsFxaa &&
                SceneGraphicsSettings.Antialiasing(s, graphicsDefaults) == SceneAntialiasingMode.Taa
                ? L("时间抗锯齿  TAA", "Temporal anti-aliasing  TAA") : rows[index].Item.Label, rows[index].Description);
    }

    private bool SelectSettingsTab(SettingsMenuTab tab)
    {
        if (screen != Screen.Settings || !Enum.IsDefined(tab)) return false;
        settingsPositions[settingsTab] = (settingsPreviewIndex, secondaryScroll.GetValueOrDefault(SecondaryMenuKind.Settings));
        settingsTab = tab;
        var position = settingsPositions.GetValueOrDefault(tab);
        settingsPreviewIndex = position.Row;
        secondaryScroll[SecondaryMenuKind.Settings] = position.Scroll;
        secondaryFocus[SecondaryMenuKind.Settings] = new(SecondaryMenuRegion.Tabs, (int)tab);
        return true;
    }

    private static bool SettingsChoiceEnabled(SecondaryMenuAction action, int index) => action switch
    {
        SecondaryMenuAction.SettingsFxaa => index < 4,
        SecondaryMenuAction.SettingsUpscaling => index is >= 0 and < 3,
        SecondaryMenuAction.SettingsQualityPreset => index < 3,
        _ => true
    };

    private string[] AntialiasingLabels => English ? ["Off", "FXAA", "SMAA", "TAA"] : ["关闭", "FXAA", "SMAA", "TAA"];
    private string[] QualityLabels => English ? ["Performant", "Balanced", "High Fidelity", "Custom"] : ["性能优先", "均衡", "高保真", "自定义"];
    private int QualityIndex(GameSettings s) => SceneGraphicsSettings.DiffersFromQualityLevel(s, graphicsDefaults)
        ? 3 : SceneGraphicsSettings.NormalizeQualityLevel(s.QualityLevel);
    private string[] UpscalingLabels => English ? ["Linear", "FSR", "Temporal"] : ["线性", "FSR", "Temporal"];
    private string[] ShadowLabels => English ? ["Low", "Medium", "High", "Preset"] : ["低", "中", "高", "跟随预设"];
    private int ShadowIndex(GameSettings s) => s.ShadowQuality is >= 0 and <= 2 ? s.ShadowQuality.Value :
        graphicsDefaults.ShadowResolution >= 4096 ? 2 : graphicsDefaults.ShadowResolution >= 2048 ? 1 : 0;

    private static int SettingsBindingIndex(SecondaryMenuAction action) => action switch
    {
        SecondaryMenuAction.SettingsBindForward => ShortcutCount + (int)PlayerControlAction.Forward,
        SecondaryMenuAction.SettingsBindBack => ShortcutCount + (int)PlayerControlAction.Back,
        SecondaryMenuAction.SettingsBindLeft => ShortcutCount + (int)PlayerControlAction.Left,
        SecondaryMenuAction.SettingsBindRight => ShortcutCount + (int)PlayerControlAction.Right,
        SecondaryMenuAction.SettingsBindJump => ShortcutCount + (int)PlayerControlAction.Jump,
        SecondaryMenuAction.SettingsBindCrouch => ShortcutCount + (int)PlayerControlAction.Crouch,
        SecondaryMenuAction.SettingsBindInteract => (int)ShortcutAction.Interact,
        SecondaryMenuAction.SettingsBindChoose => ShortcutCount + (int)PlayerControlAction.Choose,
        _ => -1
    };

    private (string[] Labels, int Selected)? SettingsChoiceOptions(SecondaryMenuAction action)
    {
        if (settingsDraft is not { } s) return null;
        if (action == SecondaryMenuAction.SettingsQualityPreset)
        {
            int index = QualityIndex(s);
            return (QualityLabels.Take(index == 3 ? 4 : 3).ToArray(), index);
        }
        if (action == SecondaryMenuAction.SettingsMsaa)
            return (English ? ["Off", "2×"] : ["关闭", "2×"], MsaaPolicy.Normalize(s.MsaaSamples) == 0 ? 0 : 1);
        if (action == SecondaryMenuAction.SettingsFxaa)
            return (AntialiasingLabels, (int)SceneGraphicsSettings.Antialiasing(s, graphicsDefaults));
        if (action == SecondaryMenuAction.SettingsUpscaling) return (UpscalingLabels, SceneGraphicsSettings.NormalizeUpscalingMode(s.UpscalingMode));
        if (action == SecondaryMenuAction.SettingsShadowQuality) return (ShadowLabels, ShadowIndex(s));
        if (action == SecondaryMenuAction.SettingsKeyboardLayout)
            return (["WASD", "IJKL", "ZQSD"], Math.Clamp(s.LegacyKeyboardLayout, 0, 2));
        int binding = SettingsBindingIndex(action);
        if (binding >= 0)
        {
            var keys = BindingOptions(binding);
            return (keys, Math.Max(0, Array.IndexOf(keys, BindingKey(s, binding))));
        }
        if (DisplayChoices(action) is { } display)
            return (display.Labels, display.Selected);
        if (action == SecondaryMenuAction.SettingsMode)
        {
            var modes = Enum.GetValues<MovementMode>();
            return (modes.Select(m => m.ToString()).ToArray(), Math.Max(0, Array.IndexOf(modes, s.Mode)));
        }
        return null;
    }

    private bool OpenSettingsChoice(SecondaryMenuAction action)
    {
        if (SettingsChoiceOptions(action) is not { } options) return false;
        var rows = SettingsMenuDefinition()!.Rows;
        int row = Array.FindIndex(rows, r => r.Action == action);
        if (row >= 0) FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, row));
        settingsChoiceAction = action;
        settingsChoiceFocus = SettingsChoiceEnabled(action, options.Selected) ? options.Selected :
            action == SecondaryMenuAction.SettingsQualityPreset && settingsDraft is { } s
                ? SceneGraphicsSettings.NormalizeQualityLevel(s.QualityLevel) : 0;
        settingsChoiceOffset = SecondaryMenuChoicePopup.EnsureVisible(settingsChoiceFocus, options.Labels.Length, 0);
        return true;
    }

    private static void SetAntialiasing(GameSettings settings, int mode)
    {
        settings.AntialiasingMode = (SceneAntialiasingMode)mode;
        settings.FastApproximateAntialiasing = mode == (int)SceneAntialiasingMode.Fxaa;
    }

    private bool SelectSettingsChoice(GameContext context)
    {
        if (settingsChoiceAction is not { } action || settingsDraft is not { } draft ||
            SettingsChoiceOptions(action) is not { } options || settingsChoiceFocus < 0 || settingsChoiceFocus >= options.Labels.Length ||
            !SettingsChoiceEnabled(action, settingsChoiceFocus))
            return false;
        if (action == SecondaryMenuAction.SettingsQualityPreset) SceneGraphicsSettings.SelectQualityLevel(draft, settingsChoiceFocus);
        else if (action == SecondaryMenuAction.SettingsMsaa) draft.MsaaSamples = settingsChoiceFocus == 0 ? 0 : 2;
        else if (action == SecondaryMenuAction.SettingsFxaa) SetAntialiasing(draft, settingsChoiceFocus);
        else if (action == SecondaryMenuAction.SettingsUpscaling) draft.UpscalingMode = settingsChoiceFocus;
        else if (action == SecondaryMenuAction.SettingsShadowQuality) draft.ShadowQuality = settingsChoiceFocus == 3 ? null : settingsChoiceFocus;
        else if (action == SecondaryMenuAction.SettingsKeyboardLayout) draft.LegacyKeyboardLayout = settingsChoiceFocus;
        else if (SettingsBindingIndex(action) is int index && index >= 0)
        {
            if (!SetBinding(draft, index, options.Labels[settingsChoiceFocus])) return false;
        }
        else if (action == SecondaryMenuAction.SettingsMode) draft.Mode = Enum.GetValues<MovementMode>()[settingsChoiceFocus];
        else if (!SelectDisplayChoice(action, settingsChoiceFocus)) return false;
        settingsChoiceAction = null;
        PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        RenderSettings(context);
        return true;
    }

    private void ApplySettingsMenuChange(GameContext context, SecondaryMenuAction action, int direction)
    {
        if (settingsDraft is not { } s || direction == 0) return;
        if (CycleDisplayChoice(action, direction)) { RenderSettings(context); return; }
        switch (action)
        {
            case SecondaryMenuAction.SettingsVSync when s.Display is { } display:
                s.Display = display with { VSync = !display.VSync }; break;
            case SecondaryMenuAction.SettingsQualityPreset:
                int quality = QualityIndex(s);
                int nextQuality = quality == 3 ? (direction > 0 ? 0 : 2) : (quality + Math.Sign(direction) + 3) % 3;
                SceneGraphicsSettings.SelectQualityLevel(s, nextQuality); break;
            case SecondaryMenuAction.SettingsUpscaling: s.UpscalingMode = (SceneGraphicsSettings.NormalizeUpscalingMode(s.UpscalingMode) + Math.Sign(direction) + 3) % 3; break;
            case SecondaryMenuAction.SettingsShadowQuality:
                int shadow = (ShadowIndex(s) + Math.Sign(direction) + 4) % 4;
                s.ShadowQuality = shadow == 3 ? null : shadow; break;
            case SecondaryMenuAction.SettingsMsaa: s.MsaaSamples = MsaaPolicy.NextSelectable(s.MsaaSamples); break;
            case SecondaryMenuAction.SettingsFxaa:
                int aa = (int)SceneGraphicsSettings.Antialiasing(s, graphicsDefaults);
                SetAntialiasing(s, (aa + Math.Sign(direction) + 4) % 4); break;
            case SecondaryMenuAction.SettingsAmbientOcclusion:
                s.AmbientOcclusion = !(s.AmbientOcclusion ?? graphicsDefaults.AoEnabled); break;
            case SecondaryMenuAction.SettingsBloom: s.Bloom = !(s.Bloom ?? graphicsDefaults.BloomEnabled); break;
            case SecondaryMenuAction.SettingsAnisotropicFiltering: s.AnisotropicFiltering = !s.AnisotropicFiltering; break;
            case SecondaryMenuAction.SettingsKeyboardLayout:
                s.LegacyKeyboardLayout = (Math.Clamp(s.LegacyKeyboardLayout, 0, 2) + Math.Sign(direction) + 3) % 3; break;
            case SecondaryMenuAction.SettingsAutoBhop: s.LegacyAutoBhop = !s.LegacyAutoBhop; break;
            case SecondaryMenuAction.SettingsWheelJump: s.LegacyWheelJump = !s.LegacyWheelJump; break;
            case SecondaryMenuAction.SettingsMode: s.Mode = (MovementMode)(((int)s.Mode + Math.Sign(direction) + 3) % 3); break;
            case SecondaryMenuAction.SettingsSubtitles: s.ShowSubtitles = !s.ShowSubtitles; break;
            case SecondaryMenuAction.SettingsLanguage: s.AtlasEnglish = !s.AtlasEnglish; break;
            case SecondaryMenuAction.SettingsSpeed: s.ShowSpeed = !s.ShowSpeed; break;
            case SecondaryMenuAction.SettingsTimer: s.ShowTimer = !s.ShowTimer; break;
            case SecondaryMenuAction.SettingsMovement:
                s.ShowJumpStats = !s.ShowJumpStats; break;
            case SecondaryMenuAction.SettingsTips: s.ShowTips = !s.ShowTips; break;
            case SecondaryMenuAction.SettingsAutoSave: s.AutoSave = !s.AutoSave; break;
            case SecondaryMenuAction.SettingsCenter: s.ShowCenterPanel = !s.ShowCenterPanel; break;
            case SecondaryMenuAction.SettingsKeys: s.ShowKeys = !s.ShowKeys; break;
            case SecondaryMenuAction.SettingsShowPlayers: s.ShowPlayers = !s.ShowPlayers; break;
            case SecondaryMenuAction.SettingsDeadStrafe: s.ShowDeadStrafe = !s.ShowDeadStrafe; break;
            case SecondaryMenuAction.SettingsCheckpointMessages: s.ShowCheckpointMessages = !s.ShowCheckpointMessages; break;
            case SecondaryMenuAction.SettingsStrafes: s.ShowStrafeStats = !s.ShowStrafeStats; break;
            case SecondaryMenuAction.SettingsTimeType: s.ShowTimeType = !s.ShowTimeType; break;
            case SecondaryMenuAction.SettingsControls: s.ShowControls = !s.ShowControls; break;
            case SecondaryMenuAction.SettingsHighContrast: s.HighContrast = !s.HighContrast; break;
            case SecondaryMenuAction.SettingsReduceMotion: s.ReduceMotion = !s.ReduceMotion; break;
            case SecondaryMenuAction.SettingsDiagnostics: s.DiagnosticsEnabled = !s.DiagnosticsEnabled; break;
            case SecondaryMenuAction.SettingsInvalidate: s.InvalidateOnViolation = !s.InvalidateOnViolation; break;
            default: return;
        }
        RenderSettings(context);
    }

    public bool SetSecondaryMenuSlider(GameContext context, SecondaryMenuAction action, float fraction)
    {
        var d = SettingsMenuDefinition();
        if (settingsChoiceAction != null || d == null || !float.IsFinite(fraction) ||
            !d.Rows.Any(r => r.Action == action && r.Enabled && r.Slider.HasValue)) return false;
        float f = Math.Clamp(fraction, 0, 1);
        var s = settingsDraft!;
        switch (action)
        {
            case SecondaryMenuAction.SettingsRenderScale: s.RenderScalePercent = (int)MathF.Round(50 + 50 * f); break;
            case SecondaryMenuAction.SettingsPortalRecursionDepth:
                s.PortalRecursionDepthOverride = PortalRecursionSettings.NormalizeDepth(
                    (int)MathF.Round(PortalRecursionSettings.MinimumDepth + f *
                        (PortalRecursionSettings.MaximumDepth - PortalRecursionSettings.MinimumDepth), MidpointRounding.AwayFromZero));
                break;
            case SecondaryMenuAction.SettingsPortalTextureScale:
                s.PortalTextureScale = PortalRecursionSettings.NormalizeTextureScale(
                    PortalRecursionSettings.MinimumTextureScale + f *
                        (PortalRecursionSettings.MaximumTextureScale - PortalRecursionSettings.MinimumTextureScale));
                break;
            case SecondaryMenuAction.SettingsMaster: s.MasterVolume = f; break;
            case SecondaryMenuAction.SettingsMusic: s.MusicVolume = f; break;
            case SecondaryMenuAction.SettingsUi: s.UiVolume = f; break;
            case SecondaryMenuAction.SettingsEffects: s.EffectsVolume = f; break;
            case SecondaryMenuAction.SettingsSensitivity:
                s.Sensitivity = LookSensitivity.Normalize(LookSensitivity.Minimum + f * (LookSensitivity.Maximum - LookSensitivity.Minimum)); break;
            case SecondaryMenuAction.SettingsSpeedFont: s.SpeedFontSize = SpeedFontPolicy.Normalize(.1f + .9f * f); break;
            default: return false;
        }
        RenderSettings(context);
        return true;
    }

    private bool ExecuteSettingsMenuAction(GameContext context, SecondaryMenuAction action)
    {
        switch (action)
        {
            case SecondaryMenuAction.Back: ReturnFromSettings(context); return true;
            case SecondaryMenuAction.Defaults: ResetSettingsDraft(context); return true;
            case SecondaryMenuAction.ApplySettings: ApplySettingsDraft(context); return true;
            case SecondaryMenuAction.SettingsBindings: ShowBindings(context); return true;
            case SecondaryMenuAction.SettingsImport:
                if (current == null) BeginUnitySettingsImport(context, null); else BeginGokzProfileImport(context, null);
                return true;
            case SecondaryMenuAction.SettingsOpenAudio: return SelectSettingsTab(SettingsMenuTab.Audio);
            case SecondaryMenuAction.SettingsOpenInterface: return SelectSettingsTab(SettingsMenuTab.Interface);
            case SecondaryMenuAction.SettingsResetBindings:
                if (settingsDraft == null) return false;
                ResetBindings(settingsDraft); RenderSettings(context); return true;
            case SecondaryMenuAction.SettingsQualityPreset:
            case SecondaryMenuAction.SettingsUpscaling:
            case SecondaryMenuAction.SettingsShadowQuality:
            case SecondaryMenuAction.SettingsMsaa:
            case SecondaryMenuAction.SettingsFxaa:
            case SecondaryMenuAction.SettingsKeyboardLayout:
            case SecondaryMenuAction.SettingsBindForward:
            case SecondaryMenuAction.SettingsBindBack:
            case SecondaryMenuAction.SettingsBindLeft:
            case SecondaryMenuAction.SettingsBindRight:
            case SecondaryMenuAction.SettingsBindJump:
            case SecondaryMenuAction.SettingsBindCrouch:
            case SecondaryMenuAction.SettingsBindInteract:
            case SecondaryMenuAction.SettingsBindChoose:
            case SecondaryMenuAction.SettingsMode:
            case SecondaryMenuAction.SettingsWindowMode:
            case SecondaryMenuAction.SettingsResolution:
            case SecondaryMenuAction.SettingsRefreshRate:
            case SecondaryMenuAction.SettingsFrameRate: return OpenSettingsChoice(action);
            default:
                var row = SettingsMenuDefinition()?.Rows.FirstOrDefault(r => r.Action == action);
                if (row == null || !row.Enabled || !row.Adjustable || row.Slider.HasValue) return false;
                ApplySettingsMenuChange(context, action, 1);
                return true;
        }
    }
}
