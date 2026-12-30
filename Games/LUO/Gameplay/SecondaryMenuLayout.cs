using System.Numerics;

namespace LUO.Game.Gameplay;

public enum SecondaryMenuKind { Pause, Technical, Results, Entry, Settings, Atlas, Records, Bindings, About, Error }
public enum SecondaryMenuRegion { Rows, Footer, Choice, Tabs, Search, Preview }
public enum SettingsMenuTab { Display, Graphics, Audio, Controls, Interface, Accessibility }
public enum SecondaryMenuAction
{
    None, Resume, Restart, LoadCheckpoint, Technical, LevelSettings, GameSettings,
    Chapters, MainMenu, Quit, NextLevel, Back, RunTools, ReplayTools, Defaults, Start,
    EntryStart, EntryTimer, EntrySpeed, EntryMovement, EntryTips, EntryAutoSave,
    ApplySettings, SettingsMsaa, SettingsMaster, SettingsMusic, SettingsUi, SettingsEffects, SettingsSubtitles,
    SettingsSensitivity, SettingsMode, SettingsBindings, SettingsImport, SettingsLanguage, SettingsSpeed,
    SettingsSpeedFont, SettingsTimer, SettingsMovement, SettingsTips, SettingsAutoSave, SettingsCenter,
    SettingsKeys, SettingsDeadStrafe, SettingsCheckpointMessages, SettingsStrafes, SettingsHighContrast,
    SettingsReduceMotion, SettingsDiagnostics, SettingsInvalidate, SettingsOpenAudio, SettingsOpenInterface,
    SettingsTimeType, SettingsControls, LibraryCategory, LibraryChapter, LibraryStatus, LibraryBack, LibraryFavorite, LibraryRelated, LibraryView,
    BindingSelect, BindingsReset, BindingsImport, BindingsBack,
    SettingsWindowMode, SettingsResolution, SettingsRefreshRate, SettingsFrameRate, SettingsVSync,
    SettingsFxaa, SettingsAmbientOcclusion, SettingsBloom,
    SettingsKeyboardLayout, SettingsAutoBhop, SettingsWheelJump,
    SettingsBindForward, SettingsBindBack, SettingsBindLeft, SettingsBindRight, SettingsBindJump,
    SettingsBindCrouch, SettingsBindInteract, SettingsBindChoose, SettingsResetBindings, SettingsAnisotropicFiltering, SettingsShadowQuality, SettingsRenderScale, SettingsUpscaling, SettingsQualityPreset, SettingsPortalRecursionDepth, SettingsPortalTextureScale, RetryLoad, SettingsShowPlayers
}
public readonly record struct SecondaryMenuFocus(SecondaryMenuRegion Region, int Index);
public sealed record SecondaryMenuItem(SecondaryMenuAction Action, string Label, bool Enabled = true,
    string? Key = null, bool Accent = false, string? Value = null, bool Adjustable = false, float? Slider = null,
    bool Dropdown = false);
public sealed record SecondaryMenuRow(int Index, SecondaryMenuItem Item, Vector4 Bounds, Vector4 Clip,
    Vector4 LabelBounds, Vector4 RuleBounds, bool Focused)
{
    public Vector4? FocusDashBounds => Focused ? new Vector4(56, LabelBounds.Y + 34.5f, 28, 3) : null;
    public Vector4? ValueBounds => Item.Value == null ? null : Item.Slider.HasValue
        ? new Vector4(697, LabelBounds.Y, 82, 72) : new Vector4(505, LabelBounds.Y, 260, 72);
    public Vector4? PreviousBounds => Item.Adjustable && !Item.Slider.HasValue ? new Vector4(504.5f, LabelBounds.Y + 24, 34, 26) : null;
    public Vector4? NextBounds => Item.Adjustable && !Item.Slider.HasValue ? new Vector4(735.25f, LabelBounds.Y + 24, 34, 26) : null;
    public Vector4? TrackBounds => Item.Slider.HasValue ? new Vector4(480, LabelBounds.Y + 35, 208, 2) : null;
}
public sealed record SecondaryMenuFooter(SecondaryMenuItem Item, Vector4 Bounds, Vector4 LabelBounds,
    Vector4? KeyBounds, float FontSize, bool Focused);
public sealed record SecondaryMenuPreview(string Title, string Body, Vector4 TitleBounds, Vector4 BodyClip);
public sealed record SecondaryMenuSearch(string Value, string Placeholder, bool Focused)
{
    public static readonly Vector4 Bounds = new(75, 238, 704, 56);
    public static readonly Vector4 TextBounds = new(89, 238, 675, 54);
    public static readonly Vector4 RuleBounds = new(75, 291, 704, 1.5f);
}
public sealed record SecondaryMenuView(SecondaryMenuKind Kind, string Title, string Code,
    IReadOnlyList<SecondaryMenuRow> Rows, IReadOnlyList<SecondaryMenuFooter> Footer,
    SecondaryMenuPreview Preview, SecondaryMenuFocus Focus, float ScrollOffset, float MaxScroll)
{
    public SecondaryMenuChoicePopup? Choice { get; init; }
    public SecondaryMenuSearch? Search { get; init; }
    public bool ShowTaaComparison { get; init; }
    public float TaaSplit { get; init; } = TaaPreviewLayout.InitialSplit;
    public Vector4 ListViewport => Search != null ? SearchListBounds : ListBounds;
    public bool HighContrast { get; init; }
    public bool ReducedMotion { get; init; }
    public IReadOnlyList<SecondaryMenuTab> Tabs { get; init; } = [];
    // Coordinates are top-left design pixels in the 1672 x 941 menu stage.
    public const float HeadingFontSize = 46, CodeFontSize = 18, CodeCharacterSpacing = 61,
        RowFontSize = 30, PreviewTitleFontSize = 31, PreviewBodyFontSize = 24;
    public static readonly Vector4 HeadingBounds = new(315, 34, 790, 68);
    public static readonly Vector4 CodeBounds = new(1240, 40, 376, 45);
    public static readonly Vector4 ListBounds = new(75, 244, 704, 514);
    public static readonly Vector4 SearchListBounds = new(75, 306, 704, 450);
    public static readonly Vector4 FooterBounds = new(64, 847, 1548, 62);
    public static readonly Vector4 PreviewBounds = new(859, 237, 746, 560);
    public static readonly Vector4 HeaderRule = new(64, 191, 1548, 1.5f);
    public static readonly Vector4 FooterRule = new(64, 831, 1548, 1.5f);
    private static readonly float[] Edges = [0, 75, 148, 224, 295, 367, 438, 511];
    private static readonly float[] Centers = [36, 110, 185, 258, 329, 400, 472];
    private static float Top(int i) => i <= 7 ? Edges[i] : 511 + (i - 7) * 73;
    private static float Center(int i) => i < 7 ? Centers[i] : Top(i) + 36;
    private static bool Contains(Vector4 r, Vector2 p) => p.X >= r.X && p.Y >= r.Y &&
        p.X < r.X + r.Z && p.Y < r.Y + r.W;

    public SecondaryMenuFocus? HitTestFocus(Vector2 pointer, int width, int height)
    {
        if (width <= 0 || height <= 0 || !float.IsFinite(pointer.X) || !float.IsFinite(pointer.Y) ||
            pointer.X < 0 || pointer.Y < 0 || pointer.X >= 1 || pointer.Y >= 1) return null;
        var stage = MenuArtwork.FitStage(width, height);
        if (!Contains(stage, pointer)) return null;
        Vector2 p = new((pointer.X - stage.X) / stage.Z * MenuArtwork.DesignWidth,
            (pointer.Y - stage.Y) / stage.W * MenuArtwork.DesignHeight);
        if (Choice != null)
        {
            foreach (var option in Choice.Options)
                if (option.Enabled && Contains(option.Clip, p)) return new(SecondaryMenuRegion.Choice, option.Index);
            return null;
        }
        if (Search != null && Contains(SecondaryMenuSearch.Bounds, p)) return new(SecondaryMenuRegion.Search, 0);
        foreach (var tab in Tabs)
            if (Contains(tab.Bounds, p)) return new(SecondaryMenuRegion.Tabs, tab.Index);
        foreach (var row in Rows)
            if (Contains(row.Clip, p)) return new(SecondaryMenuRegion.Rows, row.Index);
        for (int i = 0; i < Footer.Count; i++)
            if (Contains(Footer[i].Bounds, p)) return new(SecondaryMenuRegion.Footer, i);
        return null;
    }

    public (SecondaryMenuAction Action, int Direction)? HitTestAdjustment(Vector2 pointer, int width, int height)
    {
        if (HitTestFocus(pointer, width, height) is not { Region: SecondaryMenuRegion.Rows } focus) return null;
        var row = Rows.First(r => r.Index == focus.Index);
        if (!row.Item.Enabled || !row.Item.Adjustable || row.Item.Slider.HasValue) return null;
        var stage = MenuArtwork.FitStage(width, height);
        Vector2 p = new((pointer.X - stage.X) / stage.Z * MenuArtwork.DesignWidth,
            (pointer.Y - stage.Y) / stage.W * MenuArtwork.DesignHeight);
        if (row.PreviousBounds is { } previous && Contains(previous, p)) return (row.Item.Action, -1);
        if (row.NextBounds is { } next && Contains(next, p)) return (row.Item.Action, 1);
        return null;
    }

    public (SecondaryMenuAction Action, float Fraction)? HitTestSlider(Vector2 pointer, int width, int height)
    {
        if (HitTestFocus(pointer, width, height) is not { Region: SecondaryMenuRegion.Rows } focus) return null;
        var row = Rows.First(r => r.Index == focus.Index);
        if (!row.Item.Enabled || !row.Item.Slider.HasValue || row.TrackBounds is not { } track) return null;
        var stage = MenuArtwork.FitStage(width, height);
        float x = (pointer.X - stage.X) / stage.Z * MenuArtwork.DesignWidth;
        float y = (pointer.Y - stage.Y) / stage.W * MenuArtwork.DesignHeight;
        if (x < track.X - 6 || x > track.X + track.Z + 6 || y < track.Y - 12 || y > track.Y + track.W + 12) return null;
        return (row.Item.Action, Math.Clamp((x - track.X) / track.Z, 0, 1));
    }

    public SecondaryMenuAction? HitTest(Vector2 pointer, int width, int height)
    {
        if (HitTestFocus(pointer, width, height) is not { } focus || focus.Region is SecondaryMenuRegion.Choice or SecondaryMenuRegion.Tabs or SecondaryMenuRegion.Search) return null;
        var item = focus.Region == SecondaryMenuRegion.Rows
            ? Rows.First(r => r.Index == focus.Index).Item : Footer[focus.Index].Item;
        return item.Enabled && item.Action != SecondaryMenuAction.None ? item.Action : null;
    }

    public static float ScrollLimit(int count, bool search = false) =>
        MathF.Max(0, Top(Math.Max(0, count)) - (search ? SearchListBounds.W : ListBounds.W));

    public static float EnsureRowVisible(int index, int count, float offset, bool search = false)
    {
        if (count <= 0 || index < 0 || index >= count) return offset;
        float height = search ? SearchListBounds.W : ListBounds.W;
        float top = Top(index), bottom = Top(index + 1), max = ScrollLimit(count, search);
        if (top < offset) offset = top;
        if (bottom > offset + height) offset = bottom - height;
        return Math.Clamp(offset, 0, max);
    }

    public static SecondaryMenuView Create(SecondaryMenuKind kind, string title, string code,
        IReadOnlyList<SecondaryMenuItem> rows, IReadOnlyList<SecondaryMenuItem> footer,
        string previewTitle, string previewBody, SecondaryMenuFocus focus, Func<string, float, float> measure, float scrollOffset = 0,
        SecondaryMenuSearch? search = null)
    {
        ArgumentNullException.ThrowIfNull(measure);
        List<SecondaryMenuRow> rr = [];
        var list = search != null ? SearchListBounds : ListBounds;
        float maxScroll = ScrollLimit(rows.Count, search != null);
        scrollOffset = float.IsFinite(scrollOffset) ? Math.Clamp(scrollOffset, 0, maxScroll) : 0;
        for (int i = 0; i < rows.Count; i++)
        {
            float top = Top(i) - scrollOffset, height = Top(i + 1) - Top(i);
            float y = list.Y + top, textY = list.Y + Center(i) - scrollOffset - 36;
            float clipTop = MathF.Max(0, top), clipBottom = MathF.Min(list.W, top + height);
            if (clipBottom <= clipTop) continue;
            rr.Add(new(i, rows[i], new(75, y, 704, height), new(75, list.Y + clipTop, 704, clipBottom - clipTop),
                new(103, textY, 380, 72), new(75, y + height - .75f, 704, 1.5f),
                focus == new SecondaryMenuFocus(SecondaryMenuRegion.Rows, i)));
        }
        List<SecondaryMenuFooter> ff = [];
        float next = 0;
        for (int i = 0; i < footer.Count; i++)
        {
            var item = footer[i];
            float font = item.Accent ? 28 : 22;
            float preferred = measure(item.Label, font);
            if (!float.IsFinite(preferred) || preferred < 0) throw new ArgumentException("Invalid text width", nameof(measure));
            float textWidth = MathF.Ceiling(preferred) + 4;
            float keyWidth = item.Key switch { "Enter" => 58, "ESC" => 60, null => 0, _ => 36 };
            float gap = item.Key == "R" ? 23 : 14;
            float width = textWidth + (keyWidth > 0 ? keyWidth + gap : 0);
            bool right = i > 0 && i == footer.Count - 1;
            float x = FooterBounds.X + (right ? FooterBounds.Z - width : next);
            float y = FooterBounds.Y;
            Vector4? key = keyWidth > 0 ? new Vector4(right ? x + width - keyWidth : x, y + 16, keyWidth, 30) : null;
            float offset = keyWidth > 0 && !right ? keyWidth + gap + (item.Key == "ESC" ? 1 : 0) : 0;
            ff.Add(new(item, new(x, y, width, 62), new(x + offset, y - 2, width - offset - (right ? keyWidth + gap : 0), 62),
                key, font, focus == new SecondaryMenuFocus(SecondaryMenuRegion.Footer, i)));
            if (!right) next = i == 0 ? MathF.Max(179, width + 24) : next + width + 36;
        }
        return new(kind, title, code, rr, ff,
            new(previewTitle, previewBody, new(864, 247, 736, 48), new(864, 295, 736, 520)), focus, scrollOffset, maxScroll) { Search = search };
    }
}
