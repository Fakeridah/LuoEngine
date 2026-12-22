using LUO.Game.Gameplay;
using Luo.Engine;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private sealed record SecondaryDefinition(SecondaryMenuKind Kind, string Title, string Code,
        SecondaryMenuItem[] Rows, SecondaryMenuItem[] Footer, string PreviewTitle, string PreviewBody);

    private readonly Dictionary<SecondaryMenuKind, SecondaryMenuFocus> secondaryFocus = new();
    private readonly Dictionary<SecondaryMenuKind, float> secondaryScroll = new();

    private string AboutBody => English
        ? "A framework for spatial, rendering and movement experiments.\n\nCurrent content: Test A / B / C.\nVersion 0.1 · Unity 6.6"
        : "空间、渲染与运动系统的测试框架。\n\n当前内容包含测试场景 A / B / C。\n版本 0.1 · Unity 6.6";

    private SecondaryDefinition? SecondaryDefinitionForScreen()
    {
        string L(string zh, string en) => English ? en : zh;
        if (screen == Screen.Error)
        {
            var main = new SecondaryMenuItem(SecondaryMenuAction.MainMenu, L("返回主菜单", "Main menu"),
                Key: string.IsNullOrEmpty(failedLoadLevel) ? "Enter" : null, Accent: string.IsNullOrEmpty(failedLoadLevel));
            SecondaryMenuItem[] footer = string.IsNullOrEmpty(failedLoadLevel) ? [main] :
                [main, new(SecondaryMenuAction.RetryLoad, L("重试", "Retry"), Key: "Enter", Accent: true)];
            return new(SecondaryMenuKind.Error, L("加载失败", "Could not load"), "ERROR",
                [new(SecondaryMenuAction.None, "")], footer, L("失败原因", "Reason"), levelLoadError);
        }
        if (screen == Screen.About)
        {
            return new(SecondaryMenuKind.About, L("关于游戏", "About"), "ABOUT",
                [new(SecondaryMenuAction.None, L("项目介绍", "Project")),
                 new(SecondaryMenuAction.None, L("当前内容", "Current content"))],
                [new(SecondaryMenuAction.Back, L("返回", "Back"), Key: "ESC")], "LUO",
                AboutBody);
        }
        if (screen == Screen.Bindings) return BindingMenuDefinition();
        if (screen == Screen.EntrySettings) return EntryMenuDefinition();
        if (screen == Screen.Settings) return SettingsMenuDefinition();
        if (current == null || screen is not (Screen.Pause or Screen.Technical or Screen.Results)) return null;
        string name = Localized(English, current.NameZh, current.NameEn);
        string description = Localized(English, current.DescriptionZh, current.DescriptionEn);
        string notes = Localized(English, current.TechnicalNotesZh, current.TechnicalNotesEn);
        SecondaryMenuItem Item(SecondaryMenuAction action, string zh, string en, bool enabled = true) =>
            new(action, L(zh, en), enabled);
        SecondaryMenuItem Footer(SecondaryMenuAction action, string zh, string en, string key, bool accent = false) =>
            new(action, L(zh, en), true, key, accent);
        var detail = new SecondaryMenuItem(SecondaryMenuAction.None, "");
        if (screen == Screen.Pause)
        {
            return new(SecondaryMenuKind.Pause, L("已暂停", "Paused"), "PAUSE",
                [Item(SecondaryMenuAction.Resume, "继续", "Resume"),
                 Item(SecondaryMenuAction.Restart, "重新开始", "Restart"),
                 Item(SecondaryMenuAction.LoadCheckpoint, "读取检查点", "Load checkpoint", current.CheckpointIds.Length > 0),
                 Item(SecondaryMenuAction.Technical, "章节信息", "Chapter information"),
                 Item(SecondaryMenuAction.LevelSettings, "关卡设置", "Level settings"),
                 Item(SecondaryMenuAction.GameSettings, "游戏设置", "Game settings"),
                 Item(SecondaryMenuAction.Chapters, "返回章节", "Return to chapters"),
                 Item(SecondaryMenuAction.MainMenu, "返回主菜单", "Main menu"),
                 Item(SecondaryMenuAction.Quit, "退出游戏", "Quit")],
                [Footer(SecondaryMenuAction.Resume, "继续", "Resume", "ESC", true)], name, description);
        }
        if (screen == Screen.Technical)
        {
            string body = description + "\n\n" + notes;
            return new(SecondaryMenuKind.Technical, L("关卡信息", "Level Information"), "TECHNICAL",
                [detail], [Footer(SecondaryMenuAction.Back, "返回", "Back", "ESC")],
                current.Number + "  " + name, body);
        }
        var record = CurrentProgress();
        var next = resultNext;
        string best = record.BestSeconds is double seconds ? FormatTime(seconds) : "--:--.---";
        string result = FormatTime(resultSeconds) + "\n\n" + L("历史最佳：", "Best: ") + best + "\n" +
            L("尝试：", "Attempts: ") + record.Attempts + "\n" +
            L("检查点读取：", "Checkpoint loads: ") + record.CheckpointUses;
        List<SecondaryMenuItem> resultRows = [detail, Item(SecondaryMenuAction.Restart, "重试", "Retry"),
            Item(SecondaryMenuAction.Chapters, "章节选择", "Chapter Select"),
            Item(SecondaryMenuAction.MainMenu, "主菜单", "Main menu")];
        if (next != null) resultRows.Add(Item(SecondaryMenuAction.NextLevel, "下一关", "Next level"));
        return new(SecondaryMenuKind.Results, L("关卡结算", "Level Results"), "RESULTS", resultRows.ToArray(),
            [next != null ? Footer(SecondaryMenuAction.NextLevel, "下一关", "Next level", "Enter", true) :
                Footer(SecondaryMenuAction.Chapters, "章节选择", "Chapter Select", "Enter", true)],
            L("本次成绩", "Current time"), result);
    }

    public SecondaryMenuView? BuildSecondaryMenuView(Func<string, float, float> measure)
    {
        if (LibraryOpen) return BuildLibraryMenuView(measure);
        var d = SecondaryDefinitionForScreen();
        if (d == null) return null;
        var view = SecondaryMenuView.Create(d.Kind, d.Title, d.Code, d.Rows, d.Footer, d.PreviewTitle, d.PreviewBody,
            secondaryFocus.GetValueOrDefault(d.Kind), measure, secondaryScroll.GetValueOrDefault(d.Kind));
        view = view with { HighContrast = d.Kind == SecondaryMenuKind.Settings
            ? settingsDraft?.HighContrast == true : settings.HighContrast,
            ReducedMotion = d.Kind == SecondaryMenuKind.Settings ? settingsDraft?.ReduceMotion == true : settings.ReduceMotion };
        if (d.Kind == SecondaryMenuKind.Settings)
        {
            view = view with { Tabs = SettingsMenuTabs.Create(English, settingsTab, view.Focus, measure) };
            bool showTaa = HasTaaPreview(d);
            if (!showTaa) { taaPreviewSplit = TaaPreviewLayout.InitialSplit; taaPreviewDragging = false; }
            view = view with { ShowTaaComparison = showTaa, TaaSplit = taaPreviewSplit };
            if (settingsChoiceAction is { } action && SettingsChoiceOptions(action) is { } options)
                view = view with { Focus = new(SecondaryMenuRegion.Choice, settingsChoiceFocus),
                    Choice = SecondaryMenuChoicePopup.Create(options.Labels, options.Selected, settingsChoiceFocus, settingsChoiceOffset, measure,
                        i => SettingsChoiceEnabled(action, i)) };
            return view;
        }
        if (d.Kind == SecondaryMenuKind.Bindings && bindingChoice is { } binding)
            return view with { Focus = new(SecondaryMenuRegion.Choice, bindingChoiceFocus),
                Choice = SecondaryMenuChoicePopup.Create(BindingOptions(binding), bindingChoiceSelected, bindingChoiceFocus,
                    bindingChoiceScroll, measure) };
        if (d.Kind == SecondaryMenuKind.Entry && entryChoiceOpen && entrySettingsTarget is { } level && entryDraft is { } entryOptions)
        {
            var points = LevelSessionPolicy.StartPoints(level);
            int selected = Array.IndexOf(points, entryOptions.StartPointId);
            return view with { Focus = new(SecondaryMenuRegion.Choice, entryChoiceFocus),
                Choice = SecondaryMenuChoicePopup.Create(points, selected, entryChoiceFocus, entryChoiceOffset, measure) };
        }
        return view;
    }

    public bool FocusSecondaryMenu(SecondaryMenuFocus focus)
    {
        if (LibraryOpen) return FocusLibraryMenu(focus);
        var d = SecondaryDefinitionForScreen();
        if (d == null || focus.Index < 0) return false;
        if (d.Kind == SecondaryMenuKind.Bindings && bindingChoice is { } binding)
        {
            int bindingCount = BindingOptions(binding).Length;
            if (focus.Region != SecondaryMenuRegion.Choice || focus.Index >= bindingCount) return false;
            bindingChoiceFocus = focus.Index;
            bindingChoiceScroll = SecondaryMenuChoicePopup.EnsureVisible(focus.Index, bindingCount, bindingChoiceScroll);
            return true;
        }
        if (entryChoiceOpen && d.Kind == SecondaryMenuKind.Entry && entrySettingsTarget is { } level)
        {
            int choices = LevelSessionPolicy.StartPoints(level).Length;
            if (focus.Region != SecondaryMenuRegion.Choice || focus.Index >= choices) return false;
            entryChoiceFocus = focus.Index;
            entryChoiceOffset = SecondaryMenuChoicePopup.EnsureVisible(focus.Index, choices, entryChoiceOffset);
            return true;
        }
        if (settingsChoiceAction is { } action && d.Kind == SecondaryMenuKind.Settings && SettingsChoiceOptions(action) is { } options)
        {
            if (focus.Region != SecondaryMenuRegion.Choice || focus.Index >= options.Labels.Length || !SettingsChoiceEnabled(action, focus.Index)) return false;
            settingsChoiceFocus = focus.Index;
            settingsChoiceOffset = SecondaryMenuChoicePopup.EnsureVisible(focus.Index, options.Labels.Length, settingsChoiceOffset);
            return true;
        }
        int count = focus.Region == SecondaryMenuRegion.Preview && HasTaaPreview(d) ? 1 :
            focus.Region == SecondaryMenuRegion.Rows ? d.Rows.Length :
            focus.Region == SecondaryMenuRegion.Footer ? d.Footer.Length :
            focus.Region == SecondaryMenuRegion.Tabs && d.Kind == SecondaryMenuKind.Settings ? 6 : 0;
        if (focus.Index >= count) return false;
        secondaryFocus[d.Kind] = focus;
        if (focus.Region == SecondaryMenuRegion.Rows)
        {
            secondaryScroll[d.Kind] = SecondaryMenuView.EnsureRowVisible(focus.Index, count,
                secondaryScroll.GetValueOrDefault(d.Kind));
            if (d.Kind == SecondaryMenuKind.Entry) entryPreviewIndex = focus.Index;
            if (d.Kind == SecondaryMenuKind.Settings) settingsPreviewIndex = focus.Index;
        }
        return true;
    }

    public bool MoveSecondaryMenuFocus(int direction, bool changeRegion = false)
    {
        if (LibraryOpen) return MoveLibraryMenuFocus(direction, changeRegion);
        var d = SecondaryDefinitionForScreen();
        if (d == null || direction == 0) return false;
        if (d.Kind == SecondaryMenuKind.Bindings && bindingChoice is { } binding)
        {
            int bindingCount = BindingOptions(binding).Length;
            return !changeRegion && bindingCount > 0 &&
                FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, (bindingChoiceFocus + Math.Sign(direction) + bindingCount) % bindingCount));
        }
        if (entryChoiceOpen && d.Kind == SecondaryMenuKind.Entry && entrySettingsTarget is { } level)
        {
            if (changeRegion) return false;
            int choiceCount = LevelSessionPolicy.StartPoints(level).Length;
            return FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, (entryChoiceFocus + Math.Sign(direction) + choiceCount) % choiceCount));
        }
        if (settingsChoiceAction is { } action && d.Kind == SecondaryMenuKind.Settings && SettingsChoiceOptions(action) is { } options)
        {
            if (changeRegion) return false;
            int choiceCount = options.Labels.Length;
            int next = settingsChoiceFocus;
            for (int i = 0; i < choiceCount; i++)
            {
                next = (next + Math.Sign(direction) + choiceCount) % choiceCount;
                if (SettingsChoiceEnabled(action, next)) return FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, next));
            }
            return false;
        }
        var f = secondaryFocus.GetValueOrDefault(d.Kind);
        if (d.Kind == SecondaryMenuKind.Settings)
        {
            if (changeRegion)
            {
                SecondaryMenuRegion[] regions = HasTaaPreview(d)
                    ? [SecondaryMenuRegion.Tabs, SecondaryMenuRegion.Rows, SecondaryMenuRegion.Preview, SecondaryMenuRegion.Footer]
                    : [SecondaryMenuRegion.Tabs, SecondaryMenuRegion.Rows, SecondaryMenuRegion.Footer];
                int region = Array.IndexOf(regions, f.Region);
                var next = regions[(region + Math.Sign(direction) + regions.Length) % regions.Length];
                return FocusSecondaryMenu(next == SecondaryMenuRegion.Tabs ? new(next, (int)settingsTab) :
                    next == SecondaryMenuRegion.Rows ? new(next, settingsPreviewIndex) : new(next, 0));
            }
            if (f.Region == SecondaryMenuRegion.Preview) return false;
            if (f.Region == SecondaryMenuRegion.Tabs)
                return SelectSettingsTab((SettingsMenuTab)((f.Index + Math.Sign(direction) + 6) % 6));
        }
        if (changeRegion)
            return FocusSecondaryMenu(new(f.Region == SecondaryMenuRegion.Rows ?
                SecondaryMenuRegion.Footer : SecondaryMenuRegion.Rows, 0));
        int count = f.Region == SecondaryMenuRegion.Rows ? d.Rows.Length : d.Footer.Length;
        if (count == 0) return false;
        return FocusSecondaryMenu(new(f.Region, (f.Index + Math.Sign(direction) + count) % count));
    }

    private bool ScrollSecondaryMenuBy(float delta)
    {
        if (!float.IsFinite(delta)) return false;
        if (LibraryOpen) return SetLibraryMenuScroll((libraryChoice != null ? libraryChoiceScroll : libraryScroll) + delta);
        var d = SecondaryDefinitionForScreen();
        if (d == null) return false;
        float offset = d.Kind switch
        {
            SecondaryMenuKind.Bindings when bindingChoice != null => bindingChoiceScroll,
            SecondaryMenuKind.Entry when entryChoiceOpen => entryChoiceOffset,
            SecondaryMenuKind.Settings when settingsChoiceAction != null => settingsChoiceOffset,
            _ => secondaryScroll.GetValueOrDefault(d.Kind)
        };
        return SetSecondaryMenuScroll(offset + delta);
    }

    public bool SetSecondaryMenuScroll(float offset)
    {
        if (LibraryOpen) return SetLibraryMenuScroll(offset);
        var d = SecondaryDefinitionForScreen();
        if (d == null || !float.IsFinite(offset)) return false;
        if (d.Kind == SecondaryMenuKind.Bindings && bindingChoice is { } binding)
        {
            bindingChoiceScroll = Math.Clamp(offset, 0, MathF.Max(0, BindingOptions(binding).Length * 54 - 432));
            return true;
        }
        if (entryChoiceOpen && d.Kind == SecondaryMenuKind.Entry && entrySettingsTarget is { } level)
        {
            entryChoiceOffset = Math.Clamp(offset, 0, MathF.Max(0, LevelSessionPolicy.StartPoints(level).Length * 54 - 432));
            return true;
        }
        if (settingsChoiceAction is { } action && d.Kind == SecondaryMenuKind.Settings && SettingsChoiceOptions(action) is { } options)
        {
            settingsChoiceOffset = Math.Clamp(offset, 0, MathF.Max(0, options.Labels.Length * 54 - 432));
            return true;
        }
        secondaryScroll[d.Kind] = Math.Clamp(offset, 0, SecondaryMenuView.ScrollLimit(d.Rows.Length));
        return true;
    }

    public bool ActivateSecondaryMenuFocus(GameContext context)
    {
        if (LibraryOpen) return ActivateLibraryMenuFocus(context);
        var d = SecondaryDefinitionForScreen();
        if (d == null) return false;
        if (d.Kind == SecondaryMenuKind.Bindings && bindingChoice != null) return SelectBindingChoice(context);
        if (entryChoiceOpen && d.Kind == SecondaryMenuKind.Entry) return SelectEntryChoice(context);
        if (settingsChoiceAction != null && d.Kind == SecondaryMenuKind.Settings) return SelectSettingsChoice(context);
        var f = secondaryFocus.GetValueOrDefault(d.Kind);
        if (f.Region == SecondaryMenuRegion.Preview) return HasTaaPreview(d);
        if (d.Kind == SecondaryMenuKind.Bindings && f.Region == SecondaryMenuRegion.Rows) return OpenBindingChoice(context, f.Index);
        if (d.Kind == SecondaryMenuKind.Settings && f.Region == SecondaryMenuRegion.Tabs)
        {
            PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
            return SelectSettingsTab((SettingsMenuTab)f.Index);
        }
        var items = f.Region == SecondaryMenuRegion.Rows ? d.Rows : d.Footer;
        if (f.Index < 0 || f.Index >= items.Length || !items[f.Index].Enabled) return false;
        return ActivateSecondaryMenuAction(context, items[f.Index].Action);
    }

    public bool ActivateSecondaryMenuAction(GameContext context, SecondaryMenuAction action)
    {
        if (LibraryOpen) return ActivateLibraryMenuAction(context, action);
        var d = SecondaryDefinitionForScreen();
        if (entryChoiceOpen || settingsChoiceAction != null || d == null || action == SecondaryMenuAction.None ||
            !d.Rows.Concat(d.Footer).Any(item => item.Enabled && item.Action == action && !item.Slider.HasValue)) return false;
        if (d.Kind == SecondaryMenuKind.Bindings) return ExecuteBindingMenuAction(context, action);
        PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
        if (d.Kind == SecondaryMenuKind.Settings) return ExecuteSettingsMenuAction(context, action);
        switch (action)
        {
            case SecondaryMenuAction.Resume: Resume(context); break;
            case SecondaryMenuAction.Restart:
                if (d.Kind == SecondaryMenuKind.Pause)
                    ConfirmAction(context, "重新开始", "重新开始当前关卡？", () => RestartSession(context), ShowPause);
                else RestartSession(context);
                break;
            case SecondaryMenuAction.LoadCheckpoint: LoadLevelCheckpoint(context); Resume(context); break;
            case SecondaryMenuAction.Technical: ShowTechnical(context); break;
            case SecondaryMenuAction.LevelSettings: OpenPausedLevelSettings(context); break;
            case SecondaryMenuAction.GameSettings: ShowSettings(context); break;
            case SecondaryMenuAction.Chapters:
                if (d.Kind == SecondaryMenuKind.Pause)
                    ConfirmAction(context, "返回章节", "返回章节目录？", () => ReturnToChapters(context), ShowPause);
                else ReturnToChapters(context);
                break;
            case SecondaryMenuAction.MainMenu:
                if (d.Kind == SecondaryMenuKind.Error) ReturnFromLoadError(context);
                else if (d.Kind == SecondaryMenuKind.Pause)
                    ConfirmAction(context, "返回主菜单", "返回主菜单？", () => Request(context, MenuLevel), ShowPause);
                else Request(context, MenuLevel);
                break;
            case SecondaryMenuAction.RetryLoad:
                if (failedLoadLevel != null) context.RequestLevel(failedLoadLevel);
                break;
            case SecondaryMenuAction.Quit: ConfirmQuit(context, ShowPause); break;
            case SecondaryMenuAction.NextLevel: if (resultNext != null) Request(context, resultNext.Id); break;
            case SecondaryMenuAction.Back:
                if (d.Kind == SecondaryMenuKind.About) ShowMain(context);
                else if (d.Kind == SecondaryMenuKind.Entry && entrySettingsTarget is { } target) ReturnFromEntrySettings(context, target);
                else ShowPause(context);
                break;
            case SecondaryMenuAction.Defaults:
                if (entrySettingsTarget is { } defaultsLevel)
                    ShowEntrySettings(context, defaultsLevel, LevelSessionPolicy.Normalize(defaultsLevel, null));
                break;
            case SecondaryMenuAction.Start:
                if (entrySettingsTarget is { } startLevel && entryDraft is { } options)
                    Request(context, startLevel.Id, options: options);
                break;
            case SecondaryMenuAction.EntryStart: OpenEntryChoice(); break;
            case SecondaryMenuAction.EntryTimer:
            case SecondaryMenuAction.EntrySpeed:
            case SecondaryMenuAction.EntryMovement:
            case SecondaryMenuAction.EntryTips:
            case SecondaryMenuAction.EntryAutoSave: AdjustEntryMenu(context, action, 1); break;
            case SecondaryMenuAction.RunTools: ShowRunTools(context); break;
            case SecondaryMenuAction.ReplayTools: ShowReplayTools(context); break;
            default: return false;
        }
        return true;
    }

    private void ReturnToChapters(GameContext context)
    {
        string? id = current?.Id;
        Request(context, MenuLevel);
        chapterReturnIntent = id;
    }

    private void OpenPausedLevelSettings(GameContext context)
    {
        if (current == null) return;
        entrySettingsReturnToBrowser = false;
        entrySettingsReturnToPause = true;
        ShowEntrySettings(context, current, activeSession);
    }

    private void ShowTechnical(GameContext context)
    {
        if (current == null) { ShowPause(context); return; }
        screen = Screen.Technical;
        BeginOverlay(context, "关卡信息");
        string description = Localized(English, current.DescriptionZh, current.DescriptionEn);
        string notes = Localized(English, current.TechnicalNotesZh, current.TechnicalNotesEn);
        Line(context, CatalogLabel(current));
        if (!string.IsNullOrWhiteSpace(description)) Line(context, description);
        if (!string.IsNullOrWhiteSpace(notes)) Line(context, notes);
        Button(context, "返回", () => ShowPause(context));
    }

    private void ShowRunTools(GameContext context)
    {
        screen = Screen.RunTools;
        BeginOverlay(context, "跑图工具");
        Button(context, "跑图检查点", () => ShowCheckpoints(context));
        Button(context, "跳跃统计与测距", () => ShowAnalysis(context));
        Button(context, "跑图成绩", () => ShowRecords(context));
        Button(context, "本地竞速", () => ShowRace(context));
        Button(context, "回放", () => ShowReplayTools(context));
        Button(context, "涂鸦", () => ShowPaint(context));
        Button(context, "图鉴", () => OpenAtlas(context));
        Button(context, "关卡记录", () => OpenLevelRecords(context));
        if (playback != null) Button(context, "结束回放", () => StopReplay(context));
        Button(context, "返回", () => ShowPause(context));
    }
}
