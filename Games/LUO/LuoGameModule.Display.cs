using System.Globalization;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private IDisplayControl? displayControl;
    private DisplayPreview? displayPreview;

    private void InitializeDisplay(GameContext context)
    {
        displayPreview = null;
        displayControl = context.Display;
        if (displayControl == null || settings.Display is not { } saved) return;
        var actual = displayControl.Current;
        if (DisplaySettingsPolicy.SameVideoMode(saved, actual) && saved.VSync == actual.VSync &&
            saved.FrameRateLimit == actual.FrameRateLimit) return;
        if (!DisplaySettingsPolicy.Valid(saved, displayControl.Capabilities, actual))
        { context.Log("已保存的显示设置在当前设备上不可用。"); return; }
        if (!displayControl.TryApply(saved, out var error)) context.Log("显示设置应用失败：" + error);
    }

    private void ShutdownDisplay(GameContext context)
    {
        if (displayPreview is { } preview && !preview.Restore(out var error))
            context.Log("退出时恢复显示设置失败：" + error);
        displayPreview = null; displayControl = null;
    }

    private string WindowModeLabel(DisplayWindowMode mode) => (mode, English) switch
    {
        (DisplayWindowMode.Exclusive, false) => "独占全屏", (DisplayWindowMode.Exclusive, true) => "Exclusive fullscreen",
        (DisplayWindowMode.Borderless, false) => "无边框全屏", (DisplayWindowMode.Borderless, true) => "Borderless fullscreen",
        (DisplayWindowMode.Maximized, false) => "最大化窗口", (DisplayWindowMode.Maximized, true) => "Maximized window",
        (DisplayWindowMode.Windowed, false) => "窗口化", (DisplayWindowMode.Windowed, true) => "Windowed",
        _ => mode.ToString()
    };

    private string FrameLimitLabel(int value) => value == -1 ? (English ? "Unlimited" : "不限") : value.ToString(CultureInfo.InvariantCulture);
    private static string SizeLabel(DisplayResolution r) => r.Width + " × " + r.Height;
    private static string RateLabel(DisplayResolution r) => r.Hertz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";

    private (string[] Labels, DisplayConfiguration[] Values, int Selected)? DisplayChoices(SecondaryMenuAction action)
    {
        if (displayControl == null || settingsDraft?.Display is not { } draft) return null;
        var caps = displayControl.Capabilities;
        var resolutions = DisplaySettingsPolicy.Resolutions(caps, displayControl.Current.Resolution);
        List<(string Label, DisplayConfiguration Value, bool Selected)> choices = [];
        switch (action)
        {
            case SecondaryMenuAction.SettingsWindowMode:
                foreach (var mode in caps.WindowModes.Where(Enum.IsDefined).Distinct())
                    choices.Add((WindowModeLabel(mode), draft with { Mode = mode }, mode == draft.Mode));
                break;
            case SecondaryMenuAction.SettingsResolution:
                foreach (var group in resolutions.GroupBy(r => (r.Width, r.Height)))
                {
                    var r = DisplaySettingsPolicy.SelectSize(group, group.Key.Width, group.Key.Height, draft.Resolution);
                    choices.Add((SizeLabel(r), draft with { Resolution = r },
                        r.Width == draft.Resolution.Width && r.Height == draft.Resolution.Height));
                }
                break;
            case SecondaryMenuAction.SettingsRefreshRate:
                foreach (var r in resolutions.Where(r => r.Width == draft.Resolution.Width && r.Height == draft.Resolution.Height))
                    choices.Add((RateLabel(r), draft with { Resolution = r }, r.Equivalent(draft.Resolution)));
                break;
            case SecondaryMenuAction.SettingsFrameRate when caps.SupportsFrameRateLimit:
                foreach (int limit in DisplaySettingsPolicy.FrameLimits.Append(draft.FrameRateLimit).Distinct())
                    choices.Add((FrameLimitLabel(limit), draft with { FrameRateLimit = limit }, limit == draft.FrameRateLimit));
                break;
            default: return null;
        }
        if (choices.Count == 0) return null;
        return (choices.Select(c => c.Label).ToArray(), choices.Select(c => c.Value).ToArray(),
            Math.Max(0, choices.FindIndex(c => c.Selected)));
    }

    private bool SelectDisplayChoice(SecondaryMenuAction action, int index)
    {
        if (settingsDraft == null || DisplayChoices(action) is not { } choices || index < 0 || index >= choices.Values.Length)
            return false;
        settingsDraft.Display = choices.Values[index]; return true;
    }

    private bool CycleDisplayChoice(SecondaryMenuAction action, int direction)
    {
        if (DisplayChoices(action) is not { } choices) return false;
        int index = (choices.Selected + Math.Sign(direction) + choices.Values.Length) % choices.Values.Length;
        return SelectDisplayChoice(action, index);
    }

    private void ApplyDisplayDraft(GameContext context)
    {
        if (settingsDraft is not { } draft || displayControl == null || draft.Display is not { } target)
        { CommitSettingsDraft(context); return; }
        var original = displayControl.Current;
        bool sameVideo = DisplaySettingsPolicy.SameVideoMode(target, original);
        if (sameVideo && target.VSync == original.VSync && target.FrameRateLimit == original.FrameRateLimit)
        { CommitSettingsDraft(context); return; }
        if (!DisplaySettingsPolicy.Valid(target, displayControl.Capabilities, original))
        { Notify(context, "所选显示设置不可用。"); RenderSettings(context); return; }
        if (!sameVideo)
        {
            displayPreview = DisplayPreview.Begin(displayControl, target, out var error);
            if (displayPreview == null)
            { context.Log("显示预览失败：" + error); Notify(context, "显示预览失败。"); RenderSettings(context); return; }
            draft.Display = displayPreview.Applied;
            if (displayPreview.RecoveryRequired) context.Log(error ?? "显示预览恢复失败。");
            ShowDisplayConfirmation(context, displayPreview.RecoveryRequired);
            return;
        }
        if (!displayControl.TryApply(target, out var applyError))
        { context.Log("显示设置应用失败：" + applyError); Notify(context, "显示设置应用失败。"); RenderSettings(context); return; }
        draft.Display = displayControl.Current;
        if (!CommitSettingsDraft(context) && !displayControl.TryApply(original, out var restoreError))
            context.Log("保存失败后恢复显示设置失败：" + restoreError);
    }

    private string DisplayCountdown(DisplayPreview preview) => English
        ? "Keep this display mode? Reverting in " + MathF.Ceiling(preview.Remaining).ToString(CultureInfo.InvariantCulture) + " seconds."
        : "保留当前显示模式？剩余 " + MathF.Ceiling(preview.Remaining).ToString(CultureInfo.InvariantCulture) + " 秒，超时还原。";

    private void ShowDisplayConfirmation(GameContext context, bool restoreFailed = false)
    {
        if (displayPreview is not { } preview) return;
        string message = restoreFailed ? (English ? "Restoring failed. Retry or keep this mode." : "恢复失败，请重试或保留当前模式。")
            : DisplayCountdown(preview);
        ConfirmAction(context, English ? "Confirm display" : "确认显示设置", message, () => AcceptDisplayPreview(context),
            _ => CancelDisplayPreview(context));
    }

    private void AcceptDisplayPreview(GameContext context)
    {
        if (displayPreview is not { } preview || settingsDraft == null) return;
        // A window-thread deadline may have expired while game updates were suspended.
        if (preview.Expired) { CancelDisplayPreview(context); return; }
        settingsDraft.Display = preview.Applied;
        if (CommitSettingsDraft(context))
        { preview.Accept(); displayPreview = null; }
        else CancelDisplayPreview(context);
    }

    private void CancelDisplayPreview(GameContext context)
    {
        if (displayPreview is not { } preview) return;
        if (!preview.Restore(out var error))
        {
            context.Log("显示设置恢复失败：" + error);
            ShowDisplayConfirmation(context, true); return;
        }
        if (settingsDraft?.Display is { } draft)
            settingsDraft.Display = draft with { Mode = preview.Original.Mode, Resolution = preview.Original.Resolution };
        displayPreview = null;
        RenderSettings(context);
    }

    private void UpdateDisplayPreview(GameContext context, float dt)
    {
        if (displayPreview is not { } preview || screen != Screen.Confirm) return;
        if (preview.Advance(dt)) { CancelConfirmation(); return; }
        if (preview.Remaining > 0 && context.Overlay.Lines.Count > 0)
            context.Overlay.Lines[0] = DisplayCountdown(preview);
    }
}
