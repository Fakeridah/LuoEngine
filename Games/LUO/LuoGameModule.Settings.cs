using System.Numerics;
using Luo.Engine;
using LUO.Game.Movement;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private GameSettings? settingsDraft;

    private void ShowSettings(GameContext context)
    {
        settingsReturn = screen;
        settingsPreviewIndex = 0; settingsPositions.Clear(); settingsChoiceAction = null;
        taaPreviewSplit = TaaPreviewLayout.InitialSplit; taaPreviewDragging = false;
        secondaryFocus.Remove(SecondaryMenuKind.Settings); secondaryScroll.Remove(SecondaryMenuKind.Settings);
        settingsDraft = settings.Copy();
        if (displayControl != null) settingsDraft.Display = displayControl.Current;
        RenderSettings(context);
    }

    private void RenderSettings(GameContext context)
    {
        if (settingsDraft is not { } draft) return;
        screen = Screen.Settings;
        BeginOverlay(context, "游戏设置");
        Line(context, current == null ? "玩家设置作为新关卡的默认值。" : "玩家显示和涂鸦设置仅用于当前关卡。");
        Line(context, "修改保存在草稿中，应用后生效。");

        void Change(Action<GameSettings> change)
        {
            change(draft);
            RenderSettings(context);
        }
        void Toggle(string label, bool value, Action<GameSettings> change) =>
            Button(context, label + (value ? " 开" : " 关"), () => Change(change));

        if (displayControl != null && draft.Display is { } display)
        {
            void NextDisplay(SecondaryMenuAction action)
            {
                CycleDisplayChoice(action, 1);
                RenderSettings(context);
            }
            Button(context, "窗口模式 " + WindowModeLabel(display.Mode), () => NextDisplay(SecondaryMenuAction.SettingsWindowMode));
            Button(context, "分辨率 " + SizeLabel(display.Resolution), () => NextDisplay(SecondaryMenuAction.SettingsResolution));
            Button(context, "刷新率 " + RateLabel(display.Resolution), () => NextDisplay(SecondaryMenuAction.SettingsRefreshRate));
            if (displayControl.Capabilities.SupportsFrameRateLimit)
                Button(context, "帧率限制 " + FrameLimitLabel(display.FrameRateLimit), () => NextDisplay(SecondaryMenuAction.SettingsFrameRate));
            if (displayControl.Capabilities.SupportsVSync)
                Toggle("垂直同步", display.VSync, s => s.Display = display with { VSync = !display.VSync });
        }
        Toggle("自动保存", draft.AutoSave, s => s.AutoSave = !s.AutoSave);
        Toggle("中心面板", draft.ShowCenterPanel, s => s.ShowCenterPanel = !s.ShowCenterPanel);
        Toggle("跑图类型标记", draft.ShowTimeType, s => s.ShowTimeType = !s.ShowTimeType);
        Toggle("速度显示", draft.ShowSpeed, s => s.ShowSpeed = !s.ShowSpeed);
        Line(context, $"速度字号 {draft.SpeedFontSize:F2}");
        Button(context, "速度字号 −0.1", () => Change(s => s.SpeedFontSize = SpeedFontPolicy.Adjust(s.SpeedFontSize, -.1f)));
        Button(context, "速度字号 +0.1", () => Change(s => s.SpeedFontSize = SpeedFontPolicy.Adjust(s.SpeedFontSize, .1f)));
        Toggle("按键显示", draft.ShowKeys, s => s.ShowKeys = !s.ShowKeys);
        Toggle("死转向提示", draft.ShowDeadStrafe, s => s.ShowDeadStrafe = !s.ShowDeadStrafe);
        Toggle("操作说明", draft.ShowControls, s => s.ShowControls = !s.ShowControls);
        Toggle("跑图检查点消息", draft.ShowCheckpointMessages, s => s.ShowCheckpointMessages = !s.ShowCheckpointMessages);
        Toggle("计时显示", draft.ShowTimer, s => s.ShowTimer = !s.ShowTimer);
        if (current?.ForceAntiAliasing == true)
            Line(context, "多重采样 " + (current.ForcedAntiAliasing <= 0 ? "关闭" : MsaaPolicy.Normalize(current.ForcedAntiAliasing) + "×") + "，本关固定。");
        else
            Button(context, "多重采样 " + (draft.MsaaSamples == 0 ? "关闭" : draft.MsaaSamples + "×"),
                () => Change(s => s.MsaaSamples = MsaaPolicy.NextSelectable(s.MsaaSamples)));
        Toggle("减少动态效果", draft.ReduceMotion, s => s.ReduceMotion = !s.ReduceMotion);
        Toggle("高对比度", draft.HighContrast, s => s.HighContrast = !s.HighContrast);
        Button(context, "语言 " + (draft.AtlasEnglish ? "English" : "中文"),
            () => Change(s => s.AtlasEnglish = !s.AtlasEnglish));
        Button(context, "快捷键设置", () => ShowBindings(context));
        if (current == null) Button(context, "导入 Unity 设置", () => BeginUnitySettingsImport(context, null));
        else Button(context, "导入 GOKZ 配置", () => BeginGokzProfileImport(context, null));
        Toggle("运动诊断", draft.DiagnosticsEnabled, s => s.DiagnosticsEnabled = !s.DiagnosticsEnabled);
        Toggle("异常成绩失效", draft.InvalidateOnViolation, s => s.InvalidateOnViolation = !s.InvalidateOnViolation);
        Toggle("显示其他玩家", draft.ShowPlayers, s => s.ShowPlayers = !s.ShowPlayers);
        Toggle("跳跃统计", draft.ShowJumpStats, s => s.ShowJumpStats = !s.ShowJumpStats);
        Toggle("转向统计", draft.ShowStrafeStats, s => s.ShowStrafeStats = !s.ShowStrafeStats);
        Toggle("字幕", draft.ShowSubtitles, s => s.ShowSubtitles = !s.ShowSubtitles);
        Toggle("定时提示", draft.ShowTips, s => s.ShowTips = !s.ShowTips);
        Line(context, $"视角灵敏度 {draft.Sensitivity:F2}");
        Button(context, "灵敏度 −0.05", () => Change(s => s.Sensitivity = LookSensitivity.Adjust(s.Sensitivity, -.05f)));
        Button(context, "灵敏度 −0.01", () => Change(s => s.Sensitivity = LookSensitivity.Adjust(s.Sensitivity, -.01f)));
        Button(context, "灵敏度 +0.01", () => Change(s => s.Sensitivity = LookSensitivity.Adjust(s.Sensitivity, .01f)));
        Button(context, "灵敏度 +0.05", () => Change(s => s.Sensitivity = LookSensitivity.Adjust(s.Sensitivity, .05f)));
        Button(context, "音频设置", () => RenderAudioSettings(context));
        Button(context, "运动模式 " + draft.Mode,
            () => Change(s => s.Mode = (MovementMode)(((int)s.Mode + 1) % 3)));
        Button(context, "恢复默认", () => ResetSettingsDraft(context));
        Button(context, "应用更改", () => ApplySettingsDraft(context));
        Button(context, "取消并返回", () => ReturnFromSettings(context));
    }

    private void RenderAudioSettings(GameContext context)
    {
        if (settingsDraft is not { } draft) return;
        screen = Screen.AudioSettings;
        BeginOverlay(context, "音频设置");
        void Channel(string label, Func<float> get, Action<float> set)
        {
            Line(context, label + " " + get().ToString("P0"));
            void Adjust(float delta)
            {
                set(AudioLevels.Adjust(get(), delta));
                RenderAudioSettings(context);
            }
            Button(context, label + " −5%", () => Adjust(-.05f));
            Button(context, label + " +5%", () => Adjust(.05f));
        }
        Channel("主音量", () => draft.MasterVolume, v => draft.MasterVolume = v);
        Channel("音乐音量", () => draft.MusicVolume, v => draft.MusicVolume = v);
        Channel("界面音量", () => draft.UiVolume, v => draft.UiVolume = v);
        Channel("效果音量", () => draft.EffectsVolume, v => draft.EffectsVolume = v);
        Button(context, "返回设置", () => RenderSettings(context));
    }

    private void ResetSettingsDraft(GameContext context)
    {
        settingsDraft = new();
        if (displayControl != null) settingsDraft.Display = displayControl.Current;
        RenderSettings(context);
    }

    private void ApplySettingsDraft(GameContext context)
    {
        if (settingsDraft == null) return;
        ApplyDisplayDraft(context);
    }

    private bool CommitSettingsDraft(GameContext context)
    {
        if (settingsDraft == null) return false;
        GameSettings previous = settings;
        settings = settingsDraft.Copy();
        if (!SaveSettings(context))
        {
            // Global and scene profiles use separate keys. Restore any key that
            // succeeded before the other write failed, and retain the draft.
            settings = previous;
            if (!SaveSettings(context)) context.Log("设置恢复写入失败，部分存储值可能已更新。");
            Notify(context, "设置保存失败，草稿已保留。");
            RenderSettings(context);
            return false;
        }
        characterVisuals?.SetPlayersVisible(settings.ShowPlayers);
        context.Rendering.Samples = MsaaPolicy.RenderSamples(settings, current);
        SceneGraphicsSettings.Apply(context.Rendering, graphicsDefaults, settings);
        if (portalViews != null && player != null && weaponLoadout != null &&
            (settings.PortalRecursionDepthOverride != previous.PortalRecursionDepthOverride ||
             settings.PortalTextureScale != previous.PortalTextureScale))
        {
            var unpaired = weaponLoadout.PortalPlacement.GetUnpairedSides();
            RefreshPortalPresentation(context, player.Portals, unpaired,
                player.Portals.Any || unpaired.Count > 0, topologyChanged: true);
        }
        if (settings.Mode != previous.Mode) player?.SetMode(settings.Mode);
        if (settings.DiagnosticsEnabled != previous.DiagnosticsEnabled)
            Diagnostics.Reset(player?.Feet ?? Vector3.Zero, false);
        if (settings.ShowJumpStats != previous.ShowJumpStats) JumpStats.Cancel(player?.JumpCount ?? 0);
        if (!settings.ShowSubtitles && previous.ShowSubtitles) Subtitles.Stop();
        if (settings.MasterVolume != previous.MasterVolume || settings.MusicVolume != previous.MusicVolume ||
            settings.UiVolume != previous.UiVolume || settings.EffectsVolume != previous.EffectsVolume)
            AudioLevels.Apply(context.Audio, settings);
        settingsDraft = settings.Copy();
        Notify(context, "设置已应用并保存。");
        RenderSettings(context);
        return true;
    }

    private void ReturnFromSettings(GameContext context)
    {
        settingsDraft = null;
        if (settingsReturn == Screen.Main) ShowMain(context);
        else ShowPause(context);
    }
}
