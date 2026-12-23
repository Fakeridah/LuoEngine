using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private readonly MenuKeyGeometry menuKeyGeometry = new();
    private SecondaryMenuAction? draggedSettingsSlider;
    private static readonly Vector2 MenuDesign = new(MenuArtwork.DesignWidth, MenuArtwork.DesignHeight);
    private static Vector4 UiColor(float r, float g, float b, float a = 1)
    {
        static float Linear(float c) => c <= .04045f ? c / 12.92f : MathF.Pow((c + .055f) / 1.055f, 2.4f);
        return new(Linear(r), Linear(g), Linear(b), a);
    }
    // LuoApprovedMenuBuilder and LuoApprovedMenuView use these source colors.
    private static readonly Vector4 Ink = UiColor(.012f, .012f, .012f);
    // The archived Unity secondary-menu background reads back as RGB 0.
    private static readonly Vector4 MenuBackground = new(0, 0, 0, 1);
    private static readonly Vector4 Paper = UiColor(.97f, .97f, .96f);
    private static readonly Vector4 Muted = UiColor(.54f, .54f, .54f);
    private static readonly Vector4 AccessibleMuted = UiColor(.82f, .82f, .82f);
    private static readonly Vector4 DetailText = UiColor(.78f, .78f, .78f);
    private static readonly Vector4 Accent = UiColor(1, .51f, 0);
    private static readonly Vector4 LineColor = UiColor(1, 1, 1, .23f);
    private static readonly Vector4 RowLine = UiColor(1, 1, 1, .025f);
    private static readonly Vector4 AccessibleLine = UiColor(1, 1, 1, .65f);
    private static readonly Vector4 FieldColor = UiColor(.02f, .02f, .02f);
    private int presentationFocus, presentationScroll;
    private bool presentationSearch;
    private readonly MenuTextEditor presentationEditor = new();
    private Screen? presentationScreen;
    private string presentationSignature = "";
    private readonly Dictionary<(string Text, float Size, float Width, bool Bold), string> wrappedScreenText = new();
    private readonly Dictionary<(string Text, float Size, float Width), string> truncatedScreenText = new();

    private static Vector4 DesignRect(Vector4 r) =>
        new(r.X / MenuDesign.X, r.Y / MenuDesign.Y, r.Z / MenuDesign.X, r.W / MenuDesign.Y);

    private static bool Inside(Vector4 r, Vector2 p) =>
        p.X >= r.X && p.Y >= r.Y && p.X < r.X + r.Z && p.Y < r.Y + r.W;

    private static Vector4 StagePoint(Vector2 p, int width, int height)
    {
        var stage = MenuArtwork.FitStage(width, height);
        return new((p.X - stage.X) / stage.Z * MenuDesign.X,
            (p.Y - stage.Y) / stage.W * MenuDesign.Y, 0, 0);
    }

    private void PresentScreen(GameContext context)
    {
        BuildScreenPresentation(context);
        if (context.Presentation is not { KeyDown: { } handler } host) return;
        string choose = PlayerControlBindings.KeyFor(settings.ControlKeys, PlayerControlAction.Choose);
        host.KeyDown = key =>
        {
            if (key == choose && (!presentationSearch || key == "Tab")) return handler("Tab");
            if (key == "Tab" && choose != "Tab" && !presentationSearch) return false;
            return handler(key);
        };
    }

    private void BuildScreenPresentation(GameContext context)
    {
        var host = context.Presentation;
        if (host == null || host.Width <= 0 || host.Height <= 0) return;
        host.PointerDrag = null;
        host.PointerClickOnRelease = false;
        host.PointerTarget = null;
        host.PointerPress = null;
        host.PointerCapture = false;
        host.PointerScope = (int)screen;
        if (screen != Screen.Settings) draggedSettingsSlider = null;
        if (screen == Screen.Confirm && confirmationBackground is { } background)
        {
            BuildConfirmationPresentation(context, host, background);
            return;
        }
        if (presentationScreen != screen)
        {
            presentationScreen = screen;
            presentationSearch = false;
            presentationEditor.Reset();
            presentationFocus = presentationScroll = 0;
            presentationSignature = "";
        }
        host.Enabled = true;
        host.MenuVisible = context.Overlay.Visible;
        var output = context.Rendering.Main;
        output.ScreenSprites.Clear();
        output.ScreenTexts.Clear();
        float Measure(string text, float size, string? file = null, bool bold = false) =>
            host.MeasureText?.Invoke(text, size, file ?? MenuArtwork.FontFor(text, bold), bold) ?? text.Length * size * .6f;
        void Box(Vector4 rect, Vector4 color, Vector4? clip = null)
        {
            if (rect.Z <= 0 || rect.W <= 0) return;
            output.ScreenSprites.Add(new(DesignRect(rect), color, DesignSize: MenuDesign,
                ClipRect: clip is { } c ? DesignRect(c) : null));
        }
        string Wrap(string value, float size, float width, bool bold)
        {
            var key = (value, size, width, bold);
            if (wrappedScreenText.TryGetValue(key, out var cached)) return cached;
            string font = MenuArtwork.FontFor(value, bold);
            List<string> lines = [];
            foreach (string paragraph in value.Replace("\r\n", "\n").Split('\n'))
            {
                string line = "";
                var elements = System.Globalization.StringInfo.GetTextElementEnumerator(paragraph);
                while (elements.MoveNext())
                {
                    string next = elements.GetTextElement();
                    if (line.Length > 0 && Measure(line + next, size, font, bold) > width)
                    {
                        int space = line.LastIndexOf(' ');
                        if (space > 0)
                        {
                            lines.Add(line[..space]);
                            line = line[(space + 1)..];
                        }
                        else { lines.Add(line); line = ""; }
                    }
                    line += next;
                }
                lines.Add(line);
            }
            string result = string.Join("\n", lines);
            if (wrappedScreenText.Count >= 64) wrappedScreenText.Clear();
            wrappedScreenText.Add(key, result);
            return result;
        }
        string Ellipsize(string value, float size, float width)
        {
            var key = (value, size, width);
            if (truncatedScreenText.TryGetValue(key, out var cached)) return cached;
            string result = value;
            if (Measure(value, size) > width)
            {
                const string ellipsis = "…";
                string prefix = "";
                result = Measure(ellipsis, size) <= width ? ellipsis : "";
                var elements = System.Globalization.StringInfo.GetTextElementEnumerator(value);
                while (elements.MoveNext())
                {
                    string next = prefix + elements.GetTextElement();
                    string candidate = next.TrimEnd() + ellipsis;
                    if (Measure(candidate, size) > width) break;
                    prefix = next;
                    result = candidate;
                }
            }
            if (truncatedScreenText.Count >= 256) truncatedScreenText.Clear();
            truncatedScreenText.Add(key, result);
            return result;
        }
        void Text(string text, Vector4 rect, float size, Vector4? color = null, bool bold = false,
            bool center = false, Vector4? clip = null, bool top = false, bool right = false)
        {
            if (string.IsNullOrEmpty(text) || rect.Z <= 0 || rect.W <= 0) return;
            if (top) text = Wrap(text, size, rect.Z - size * .3f, bold);
            // The typographic rasterizer shares the font metrics used by layout. Allow
            // room for the final glyph when texture dimensions are rounded to pixels.
            if (!center && !right) rect.Z += size * .7f;
            output.ScreenTexts.Add(new(text, DesignRect(rect), color ?? Paper, size,
                MenuArtwork.FontFor(text, bold), Bold: bold,
                Horizontal: center ? SceneScreenTextAlign.Center : right ? SceneScreenTextAlign.Far : SceneScreenTextAlign.Near,
                Vertical: top ? SceneScreenTextAlign.Near : SceneScreenTextAlign.Center,
                Layout: top ? SceneScreenTextLayout.Typographic : SceneScreenTextLayout.Midline, DesignSize: MenuDesign, ClipRect: clip is { } c ? DesignRect(c) : null) { AlignToPixels=true });
        }
        void SearchText(string value, string placeholder, Vector4 bounds, float placeholderSize)
        {
            if (!presentationSearch)
            {
                Text(value.Length == 0 ? placeholder : value, bounds, value.Length == 0 ? placeholderSize : 27,
                    value.Length == 0 ? UiColor(.6f, .6f, .6f) : Paper, clip: bounds);
                return;
            }
            string font = MenuArtwork.FontFor(value);
            float caret = presentationEditor.CaretPosition(value, bounds.Z, s => Measure(s, 27, font));
            float scroll = presentationEditor.Scroll;
            if (presentationEditor.HasSelection)
            {
                float left = Measure(value[..presentationEditor.SelectionStart], 27, font) - scroll;
                float right = Measure(value[..presentationEditor.SelectionEnd], 27, font) - scroll;
                Box(new(bounds.X + left, bounds.Y + 7, Math.Max(0, right - left), bounds.W - 14), LineColor, bounds);
            }
            Text(value.Length == 0 ? placeholder : value,
                new(bounds.X - scroll, bounds.Y, Math.Max(bounds.Z + scroll, Measure(value, 27, font)), bounds.W),
                value.Length == 0 ? placeholderSize : 27, value.Length == 0 ? UiColor(.6f, .6f, .6f) : Paper, clip: bounds);
            Box(new(bounds.X + caret, bounds.Y + 9, 1.5f, bounds.W - 18), Paper, bounds);
        }
        void PlaceSearch(Vector2 point, Vector4 bounds, string value)
        {
            if (!presentationSearch) presentationEditor.Reset();
            presentationSearch = true;
            string font = MenuArtwork.FontFor(value);
            presentationEditor.Place(value, StagePoint(point, host.Width, host.Height).X - bounds.X, s => Measure(s, 27, font));
        }
        bool EditSearch(string key, string value, Action<string> set)
        {
            if (!presentationSearch) return false;
            if (key is "Ctrl+C" or "Ctrl+X")
            {
                string selection = presentationEditor.SelectedText(value);
                if (selection.Length > 0 && host.WriteClipboardText?.Invoke(selection) == true && key == "Ctrl+X")
                    set(presentationEditor.ReplaceSelection(value, ""));
                return true;
            }
            if (key == "Ctrl+V")
            {
                if (host.ReadClipboardText?.Invoke() is { } clipboard)
                {
                    string singleLine = string.Concat(clipboard.Where(c => !char.IsControl(c)));
                    if (singleLine.Length > 0) set(presentationEditor.ReplaceSelection(value, singleLine));
                }
                return true;
            }
            if (!presentationEditor.Handle(value, key, out string result)) return false;
            if (result != value) set(result);
            return true;
        }
        void CodeText(string text, float yOffset = 0)
        {
            var rect = SecondaryMenuView.CodeBounds;
            const float size = SecondaryMenuView.CodeFontSize;
            const float spacing = size * .61f; // TMP Code.characterSpacing in hundredths of an em.
            var glyphs = System.Globalization.StringInfo.GetTextElementEnumerator(text);
            List<(string Text, float Width)> parts = [];
            while (glyphs.MoveNext())
            {
                string glyph = glyphs.GetTextElement();
                parts.Add((glyph, Measure(glyph, size)));
            }
            float width = parts.Sum(p => p.Width) + Math.Max(0, parts.Count - 1) * spacing;
            float x = rect.X + rect.Z - width;
            foreach (var part in parts)
            {
                output.ScreenTexts.Add(new(part.Text, DesignRect(new(x, rect.Y + yOffset, part.Width + size * .7f, rect.W)),
                    Paper, size, MenuArtwork.FontFor(part.Text), Vertical: SceneScreenTextAlign.Center,
                    DesignSize: MenuDesign, Layout: SceneScreenTextLayout.Typographic) { AlignToPixels=true });
                x += part.Width + spacing;
            }
        }
        void Background(bool highContrast = false)
        {
            output.ScreenSprites.Add(new(new(0, 0, 1, 1), MenuBackground));
            output.ScreenSprites.Add(new(DesignRect(new(72, 44, 160, 54)), Paper,
                MenuArtwork.BrandPath, DesignSize: MenuDesign));
            Box(new(275, 47, 2, 44), LineColor);
            Box(SecondaryMenuView.HeaderRule, highContrast ? AccessibleLine : LineColor);
            Box(SecondaryMenuView.FooterRule, highContrast ? AccessibleLine : LineColor);
        }
        void Key(string? key, Vector4 rect, Vector4 color)
        {
            if (string.IsNullOrEmpty(key)) return;
            void Mark(Vector4 bounds, bool isReturn)
            {
                foreach (var span in menuKeyGeometry.Get(bounds, host.Width, host.Height, isReturn))
                    output.ScreenSprites.Add(new(span, color));
            }
            Mark(rect, false);
            if (key == "Enter") Mark(new(rect.X + 15, rect.Y + 4, 26, 22), true);
            else Text(key, rect, 17, color, center: true);
        }
        void Sprite(MenuSpriteSpec s) =>
            output.ScreenSprites.Add(new(s.Rect, s.Tint ?? Vector4.One, s.Texture,
                DesignSize: MenuDesign, FadeOutsideDesign: s.FadeOutsideDesign));
        void MenuText(MenuTextSpec t) =>
            output.ScreenTexts.Add(new(t.Text, t.Rect, t.Color, t.FontSize, t.FontFile, Bold: t.Bold,
                Horizontal: t.Center ? SceneScreenTextAlign.Center : SceneScreenTextAlign.Near,
                DesignSize: MenuDesign, BaselineOffsetEm: t.BaselineOffsetEm,
                Layout: (SceneScreenTextLayout)t.Layout) { AlignToPixels=screen != Screen.Main });
        if (!host.MenuVisible)
        {
            // Match the measured HUD mapping used by the renderer's HudHost reference.
            static bool Cjk(string text) => text.Any(c => c > 127);
            Vector2 HudMeasure(string text, float size)
            {
                var metric = host.MeasureTextSize?.Invoke(text, size, null, "Arial", false)
                    ?? new Vector2(Measure(text, size), size * 1.2f);
                if (Cjk(text)) metric.X = Measure(text, size);
                return metric;
            }
            Vector2 DialogueMeasure(string text, float size) => host.MeasureTextSize?.Invoke(text, size,
                Cjk(text) ? MenuArtwork.RegularFont : SelfDialogueLayout.FontPath, "Arial", false) ?? HudMeasure(text, size);
            var hud = BuildHudScreen(context, host.Width, host.Height, HudMeasure, DialogueMeasure);
            Vector4 Pixels(Vector4 r) => new(r.X / host.Width, r.Y / host.Height,
                r.Z / host.Width, r.W / host.Height);
            void HudText(string text, Vector4 bounds, Vector4 color, float size, string? fontFile = null)
            {
                bool fallback = Cjk(text);
                if (fallback && host.MeasureTextSize is { } measure)
                {
                    float line = measure("", size, MenuArtwork.RegularFont, "Arial", false).Y;
                    bounds.Y -= (line - bounds.W) * .5f;
                    bounds.W = line;
                }
                bounds.Z = MathF.Ceiling(bounds.Z) + 2;
                bounds.W = MathF.Ceiling(bounds.W) + 2;
                output.ScreenTexts.Add(new(text, Pixels(bounds), color, size,
                    fallback ? MenuArtwork.RegularFont : fontFile, FontFamily: "Arial",
                    Vertical: SceneScreenTextAlign.Near, Layout: SceneScreenTextLayout.Typographic));
            }
            foreach (var b in hud.Backgrounds)
                if (b.Pixels.Z > 0 && b.Pixels.W > 0)
                    output.ScreenSprites.Add(new(Pixels(b.Pixels), b.Color, b.Texture, b.Uv, Slice: b.Slice));
            foreach (var t in hud.Texts)
                if (t.Pixels.Z > 0 && t.Pixels.W > 0) HudText(t.Text, t.Pixels, t.Color, t.FontSize, t.FontFile);
            for (int i = 0; i < hud.SupplementalLines.Count; i++)
            {
                string line = hud.SupplementalLines[i];
                var size = HudMeasure(line, 16);
                HudText(line, new(8, 8 + i * 23, size.X, size.Y), Paper, 16);
            }
            return;
        }
        if (screen == Screen.Main)
        {
            foreach (var s in MenuArtwork.HomeSprites()) Sprite(s);
            foreach (var s in HomeMenu.TrailSprites(English, t => Measure(t.Text, t.FontSize, t.FontFile, t.Bold))) Sprite(s);
            foreach (var t in HomeMenu.Texts(English, t => Measure(t.Text, t.FontSize, t.FontFile, t.Bold))) MenuText(t);
            host.PointerClickOnRelease = true;
            host.PointerTarget = p => HomeMenu.Hit(p, host.Width, host.Height);
            host.PointerMove = p => HomeMenu.PointerMove(p, host.Width, host.Height);
            host.PointerClick = p =>
            {
                int index = HomeMenu.Click(p, host.Width, host.Height);
                if (index >= 0) { PlayCue(context, "Audio/ui.wav", AudioBus.Ui); ActivateHomeMenu(context, index); }
            };
            host.KeyDown = key =>
            {
                if (key is "Up" or "Down" or "Tab")
                {
                    HomeMenu.Move(key == "Up" ? -1 : 1);
                    return true;
                }
                if (key is "Enter" or "Space")
                {
                    ActivateHomeMenu(context, HomeMenu.FocusedIndex);
                    return true;
                }
                return false;
            };
            return;
        }
        if (BuildCatalogBrowserView((s, size) => Measure(s, size)) is { } catalog)
        {
            Background(settings.HighContrast);
            Text(English ? "Level Select" : "关卡选择", SecondaryMenuView.HeadingBounds, 46);
            int categoryIndex = Browser.Categories.ToList().FindIndex(c => c.Id == Browser.Category?.Id);
            string code = string.IsNullOrWhiteSpace(catalog.Search)
                ? $"{Math.Max(0, categoryIndex) + 1:00} / {Browser.Categories.Count:00}  ·  {Browser.MatchCount}"
                : $"SEARCH / {Browser.MatchCount}";
            CodeText(code);
            Text(English ? "Categories" : "分类", new(75, 124, 355, 62), 24);
            Text(English ? "Levels" : "关卡", new(463, 124, 550, 62), 24);
            Text(English ? "Details" : "详情", new(1050, 124, 540, 62), 24);
            Box(new(463, 238, 550, 54), FieldColor);
            Box(new(463, 291, 550, 1.5f), presentationSearch ? Accent : settings.HighContrast ? AccessibleLine : LineColor);
            SearchText(catalog.Search, catalog.SearchPlaceholder, new(477, 238, 521, 54), 25);
            foreach (var row in catalog.Categories)
            {
                string label = Ellipsize(row.Label, 24, row.LabelRect.Z);
                Text(label, row.LabelRect, 24, row.Focused || row.Selected ? Accent : Paper, clip: row.Clip);
                if (row.Selected)
                    Box(new(row.LabelRect.X, row.Bounds.Y + 44, Math.Min(row.LabelRect.Z, Measure(label, 24) + 8), 3), Accent, row.Clip);
            }
            foreach (var row in catalog.Levels)
            {
                Vector4 color = !row.CanEnter ? settings.HighContrast ? AccessibleMuted : Muted : row.Focused || row.Selected ? Accent : Paper;
                Text(Ellipsize(row.Label, 24, row.LabelRect.Z), row.LabelRect, 24, color, clip: row.Clip);
                if (row.ValueRect is { } value && row.Value != null)
                    Text(row.Value, value, 19, color, clip: row.Clip, right: true);
                Box(new(row.Bounds.X, row.Bounds.Y + 47, 550, 1), settings.HighContrast ? AccessibleLine : RowLine, row.Clip);
                if (row.Focused || row.Selected)
                    Box(new(444, row.Bounds.Y + 22.5f, 12, 3), Accent);
            }
            var preview = catalog.Preview;
            if (preview.ShowPlaceholder)
            {
                foreach (var corner in preview.Corners) Box(corner, Paper);
                Text(preview.PlaceholderText ?? "", preview.PlaceholderBounds, CatalogPreviewLayout.PlaceholderFontSize,
                    UiColor(.65f, .65f, .65f), center: true);
            }
            Text(catalog.PreviewTitle, preview.TitleBounds, CatalogPreviewLayout.TitleFontSize);
            Text(catalog.PreviewBody, preview.BodyClip, CatalogPreviewLayout.BodyFontSize, settings.HighContrast ? Paper : DetailText, top: true);
            foreach (var f in catalog.Footer)
            {
                Vector4 color = !f.Enabled ? settings.HighContrast ? AccessibleMuted : Muted : f.Focused || f.Action == CatalogFooterAction.Start ? Accent : Paper;
                Text(f.Label, f.LabelRect, f.FontSize, color, right: f.Key == "Enter");
                if (f.KeyRect is { } key) Key(f.Key, key, color);
            }
            void Focus(CatalogPointerHit hit)
            {
                var region = hit.Kind switch
                {
                    CatalogHitKind.Category => CatalogFocusRegion.Categories,
                    CatalogHitKind.Level => CatalogFocusRegion.Levels,
                    CatalogHitKind.Footer => CatalogFocusRegion.Footer,
                    _ => (CatalogFocusRegion)0
                };
                if ((int)region != 0) Browser.Focus(region, hit.Index);
            }
            host.PointerMove = p => { if (catalog.HitTest(p, host.Width, host.Height) is { } hit) Focus(hit); };
            void ClickCatalog(Vector2 p)
            {
                var target = catalog.HitTest(p, host.Width, host.Height);
                if (target is { Kind: CatalogHitKind.Search }) { PlaceSearch(p, new(477, 238, 521, 54), Browser.Search); return; }
                presentationSearch = false;
                if (target is not { } hit) return;
                Focus(hit);
                if (hit.Enabled && hit.Kind is CatalogHitKind.Category or CatalogHitKind.Level or CatalogHitKind.Footer)
                    ActivateCatalogFocus(context);
            }
            host.PointerClickOnRelease = true;
            host.PointerTarget = p => catalog.HitTest(p, host.Width, host.Height) is { Enabled: true } hit &&
                hit.Kind is CatalogHitKind.Category or CatalogHitKind.Level or CatalogHitKind.Footer
                ? ((int)hit.Kind << 24) | hit.Index : -1;
            host.PointerPress = p =>
            {
                if (catalog.HitTest(p, host.Width, host.Height) is { Kind: CatalogHitKind.Search }) ClickCatalog(p);
            };
            host.PointerClick = ClickCatalog;
            host.PointerWheel = (p, delta) =>
            {
                if (catalog.HitTest(p, host.Width, host.Height) is not { Kind: CatalogHitKind.Category or CatalogHitKind.Level } hit) return;
                var region = hit.Kind == CatalogHitKind.Category ? CatalogFocusRegion.Categories : CatalogFocusRegion.Levels;
                float offset = region == CatalogFocusRegion.Categories ? Browser.CategoryOffset : Browser.LevelOffset;
                Browser.SetScroll(region, offset - delta / 120f * 144);
            };
            void Search(string value) { SearchCatalog(context, value); }
            host.TextInput = c =>
            {
                if (!presentationSearch) return false;
                Search(presentationEditor.Insert(Browser.Search, c)); return true;
            };
            host.KeyDown = key =>
            {
                if (EditSearch(key, Browser.Search, Search)) return true;
                if (key is "Tab" or "Shift+Tab") { presentationSearch = false; CycleCatalogFocus(context, key == "Shift+Tab"); return true; }
                if (key is "Up" or "Down") { presentationSearch = false; MoveCatalogFocus(context, key == "Up" ? -1 : 1); return true; }
                if (key is "Left" or "Right") { presentationSearch = false; MoveCatalogFocus(context, key == "Left" ? -1 : 1, true); return true; }
                if (key == "Enter" && !presentationSearch) { ActivateCatalogFocus(context); return true; }
                return false;
            };
            return;
        }
        if (BuildSecondaryMenuView((s, size) => Measure(s, size)) is { } secondary)
        {
            Background(secondary.HighContrast);
            Text(secondary.Title, SecondaryMenuView.HeadingBounds, SecondaryMenuView.HeadingFontSize);
            CodeText(secondary.Code, secondary.Kind == SecondaryMenuKind.Settings ? -2.61f : 0);
            foreach (var tab in secondary.Tabs)
            {
                Text(tab.Label, tab.Bounds, 30, tab.Active || tab.Focused ? Accent : Paper);
                if (tab.Underline is { } line) Box(line, Accent);
            }
            if (secondary.Search is { } search)
            {
                Box(new(75, 238, 704, 54), FieldColor);
                Box(SecondaryMenuSearch.RuleBounds, presentationSearch ? Accent : secondary.HighContrast ? AccessibleLine : LineColor);
                SearchText(search.Value, search.Placeholder, SecondaryMenuSearch.TextBounds, 25);
            }
            foreach (var row in secondary.Rows)
            {
                Vector4 color = !row.Item.Enabled ? secondary.HighContrast ? AccessibleMuted : Muted : row.Focused || row.Item.Accent ? Accent : Paper;
                // Rules straddle row boundaries and the focus dash lies outside the list.
                // Clip both to the viewport so subpixel rules remain visible.
                var viewport = secondary.ListViewport;
                var verticalClip = new Vector4(0, viewport.Y, MenuDesign.X, viewport.W);
                Box(row.RuleBounds, secondary.HighContrast ? AccessibleLine : RowLine, verticalClip);
                if (row.FocusDashBounds is { } dash) Box(dash, Accent, verticalClip);
                Text(row.Item.Label, row.LabelBounds, SecondaryMenuView.RowFontSize, color, clip: row.Clip);
                if (row.ValueBounds is { } value && row.Item.Value != null)
                {
                    if (secondary.Kind == SecondaryMenuKind.Settings && !row.Item.Slider.HasValue)
                        value.Y += 1.3f;
                    Text(row.Item.Value, value, row.Item.Slider.HasValue ? 27 : 30, color, clip: row.Clip,
                        center: !row.Item.Slider.HasValue, right: row.Item.Slider.HasValue);
                }
                Vector4 arrowColor = row.Item.Enabled && !row.Focused && !row.Item.Accent ? DetailText : color;
                void Arrow(Vector4 bounds, string direction) =>
                    output.ScreenSprites.Add(new(DesignRect(bounds), arrowColor,
                        "Content/UI/MenuArrow" + direction + ".png", DesignSize: MenuDesign, ClipRect: DesignRect(row.Clip)));
                if (row.PreviousBounds is { } previous) Arrow(previous, "Left");
                if (row.NextBounds is { } next) Arrow(next, "Right");
                if (row.TrackBounds is { } track && row.Item.Slider is float fraction)
                {
                    Box(track, Paper, row.Clip);
                    float knobX = track.X + track.Z * Math.Clamp(fraction, 0, 1);
                    Box(new(knobX - 3, track.Y - 7.5f, 6, 17), Paper, row.Clip);
                }
            }
            if (secondary.ShowTaaComparison)
            {
                var bounds = TaaPreviewLayout.Bounds;
                float x = TaaPreviewLayout.DividerX(secondary.TaaSplit);
                output.ScreenSprites.Add(new(DesignRect(bounds), Vector4.One, "Content/UI/TaaPreviewOn.png", DesignSize: MenuDesign));
                output.ScreenSprites.Add(new(DesignRect(bounds), Vector4.One, "Content/UI/TaaPreviewOff.png", DesignSize: MenuDesign,
                    ClipRect: DesignRect(new(bounds.X, bounds.Y, x - bounds.X, bounds.W))));
                bool focused = secondary.Focus.Region == SecondaryMenuRegion.Preview;
                Box(new(x - .75f, bounds.Y, 1.5f, bounds.W), focused ? Accent : UiColor(1, 1, 1, .85f));
                // The original handle is a small circular mark.
                for (int row = 0; row < 13; row++)
                {
                    float half = MathF.Sqrt(Math.Max(0, 42.25f - MathF.Pow(row - 6, 2)));
                    Box(new(x - half, bounds.Y + 237.5f + row, half * 2, 1), focused ? Accent : Paper);
                }
                Text("OFF", new(bounds.X + 20, bounds.Y + 4, 100, 30), 18);
                Text("TAA", new(bounds.X + 625, bounds.Y + 4, 100, 30), 18, right: true);
            }
            if (secondary.ShowTaaComparison && secondary.Preview.Title.EndsWith("  TAA", StringComparison.Ordinal))
            {
                string prefix = secondary.Preview.Title[..^5];
                var title = secondary.Preview.TitleBounds;
                float size = SecondaryMenuView.PreviewTitleFontSize;
                Text(prefix, title, size);
                float offset = Measure(prefix + "  ", size);
                Text("TAA", new(title.X + offset, title.Y, Math.Max(1, title.Z - offset), title.W), size, Accent);
            }
            else Text(secondary.Preview.Title, secondary.Preview.TitleBounds, SecondaryMenuView.PreviewTitleFontSize);
            Text(secondary.Preview.Body, secondary.Preview.BodyClip, SecondaryMenuView.PreviewBodyFontSize, secondary.HighContrast ? Paper : DetailText, top: true);
            foreach (var f in secondary.Footer)
            {
                Vector4 color = !f.Item.Enabled ? secondary.HighContrast ? AccessibleMuted : Muted : f.Focused || f.Item.Accent ? Accent : Paper;
                var labelBounds = f.LabelBounds;
                if (secondary.Kind == SecondaryMenuKind.Settings && f.Item.Key == "Enter")
                    labelBounds.X -= 2.61f;
                Text(f.Item.Label, labelBounds, f.FontSize, color, right: f.Item.Key == "Enter");
                if (f.KeyBounds is { } k) Key(f.Item.Key, k, color);
            }
            if (secondary.Choice is { } choice)
            {
                Box(choice.Viewport, Ink);
                foreach (var option in choice.Options)
                {
                    if (option.Focused) Box(option.Clip, LineColor);
                    Text(option.Label, option.LabelBounds, SecondaryMenuChoicePopup.FontSize, option.Enabled ? Paper : secondary.HighContrast ? AccessibleMuted : Muted, clip: option.Clip);
                }
            }
            void MoveSecondaryPointer(Vector2 p)
            {
                if (secondary.HitTestFocus(p, host.Width, host.Height) is { } focus) FocusSecondaryMenu(focus);
            }
            host.PointerMove = MoveSecondaryPointer;
            host.PointerDrag = p =>
            {
                if (secondary.ShowTaaComparison && taaPreviewDragging)
                    MoveTaaPreview(StagePoint(p, host.Width, host.Height).X);
                else if (draggedSettingsSlider is { } action &&
                    secondary.Rows.FirstOrDefault(row => row.Item.Action == action)?.TrackBounds is { } track)
                {
                    float x = StagePoint(p, host.Width, host.Height).X;
                    if (!SetSecondaryMenuSlider(context, action, (x - track.X) / track.Z)) draggedSettingsSlider = null;
                }
                else MoveSecondaryPointer(p);
            };
            void ClickSecondary(Vector2 p)
            {
                draggedSettingsSlider = null;
                var point = StagePoint(p, host.Width, host.Height);
                taaPreviewDragging = secondary.ShowTaaComparison && secondary.Choice == null && TaaPreviewLayout.Contains(point);
                if (taaPreviewDragging)
                {
                    MoveTaaPreview(point.X);
                    FocusSecondaryMenu(new(SecondaryMenuRegion.Rows, settingsPreviewIndex));
                    return;
                }
                var focus = secondary.HitTestFocus(p, host.Width, host.Height);
                if (focus?.Region == SecondaryMenuRegion.Search)
                {
                    FocusSecondaryMenu(focus.Value);
                    PlaceSearch(p, SecondaryMenuSearch.TextBounds, atlasQuery); return;
                }
                presentationSearch = false;
                if (focus == null) return;
                if (secondary.HitTestSlider(p, host.Width, host.Height) is { } slider)
                {
                    draggedSettingsSlider = slider.Action;
                    FocusSecondaryMenu(focus.Value);
                    SetSecondaryMenuSlider(context, slider.Action, slider.Fraction);
                    return;
                }
                if (secondary.HitTestAdjustment(p, host.Width, host.Height) is { } adjust)
                { AdjustSecondaryMenuAction(context, adjust.Action, adjust.Direction); return; }
                if (FocusSecondaryMenu(focus.Value)) ActivateSecondaryMenuFocus(context);
            }
            bool Immediate(Vector2 p) =>
                (secondary.ShowTaaComparison && secondary.Choice == null &&
                    TaaPreviewLayout.Contains(StagePoint(p, host.Width, host.Height))) ||
                secondary.HitTestFocus(p, host.Width, host.Height)?.Region == SecondaryMenuRegion.Search ||
                secondary.HitTestSlider(p, host.Width, host.Height).HasValue;
            host.PointerClickOnRelease = true;
            host.PointerTarget = p =>
            {
                if (Immediate(p) || secondary.HitTestFocus(p, host.Width, host.Height) is not { } focus) return -1;
                int action = 0, direction = 0;
                if (focus.Region == SecondaryMenuRegion.Rows)
                {
                    var item = secondary.Rows.First(r => r.Index == focus.Index).Item;
                    if (!item.Enabled) return -1;
                    action = (int)item.Action;
                }
                else if (focus.Region == SecondaryMenuRegion.Footer)
                {
                    var item = secondary.Footer[focus.Index].Item;
                    if (!item.Enabled) return -1;
                    action = (int)item.Action;
                }
                if (secondary.HitTestAdjustment(p, host.Width, host.Height) is { } adjust)
                    direction = adjust.Direction < 0 ? 1 : 2;
                // Keep region, item, action and adjustment side distinct across frames.
                if (focus.Index < 0 || focus.Index >= 16384 || action < 0 || action >= 256) return -1;
                return ((int)focus.Region << 24) | (focus.Index << 10) | (action << 2) | direction;
            };
            host.PointerPress = p =>
            {
                draggedSettingsSlider = null;
                taaPreviewDragging = false;
                if (Immediate(p)) ClickSecondary(p);
            };
            host.PointerClick = ClickSecondary;
            host.PointerWheel = (_, delta) => ScrollSecondaryMenuBy(-delta / 120f * 100);
            host.TextInput = c =>
            {
                if (!presentationSearch) return false;
                SearchLibraryMenu(context, presentationEditor.Insert(atlasQuery, c)); return true;
            };
            host.KeyDown = key =>
            {
                if (EditSearch(key, atlasQuery, value => SearchLibraryMenu(context, value))) return true;
                if (key is "Tab" or "Shift+Tab") { presentationSearch = false; MoveSecondaryMenuFocus(key == "Shift+Tab" ? -1 : 1, true); return true; }
                if (key is "Up" or "Down") { presentationSearch = false; MoveSecondaryMenuFocus(key == "Up" ? -1 : 1); return true; }
                if (key is "Left" or "Right") { AdjustSecondaryMenuFocus(context, key == "Left" ? -1 : 1); return true; }
                if (key == "Enter" && !presentationSearch) { ActivateSecondaryMenuFocus(context); return true; }
                return false;
            };
            return;
        }
        // Screens without a dedicated layout still use the game's actions in the viewport.
        string signature = context.Overlay.Title + "\n" + string.Join("\n", context.Overlay.Buttons.Select(b => b.Text));
        if (signature != presentationSignature)
        { presentationSignature = signature; presentationFocus = presentationScroll = 0; presentationSearch = false; }
        Background();
        Text(context.Overlay.Title, new(315, 34, 1000, 68), 46, Paper, true);
        float y = 220;
        foreach (string line in context.Overlay.Lines.Take(3))
        { Text(line, new(75, y, 1510, 38), 23, Muted); y += 40; }
        float top = Math.Max(340, y + 12);
        const float rowHeight = 48;
        int count = context.Overlay.Buttons.Count;
        int visible = Math.Max(1, (int)((810 - top) / rowHeight));
        presentationScroll = Math.Clamp(presentationScroll, 0, Math.Max(0, count - visible));
        for (int i = presentationScroll; i < Math.Min(count, presentationScroll + visible); i++)
        {
            float rowY = top + (i - presentationScroll) * rowHeight;
            if (i == presentationFocus) Box(new(75, rowY, 1450, rowHeight), LineColor);
            Text(context.Overlay.Buttons[i].Text, new(92, rowY, 1410, rowHeight), 26,
                i == presentationFocus ? Accent : Paper);
        }
        int Hit(Vector2 p)
        {
            var q = StagePoint(p, host.Width, host.Height);
            if (!Inside(new(75, top, 1450, visible * rowHeight), new(q.X, q.Y))) return -1;
            int index = presentationScroll + (int)((q.Y - top) / rowHeight);
            return index < count ? index : -1;
        }
        void Activate(int index)
        {
            if (index >= 0 && index < context.Overlay.Buttons.Count) context.Overlay.Buttons[index].Action();
        }
        host.PointerMove = p => { int index = Hit(p); if (index >= 0) presentationFocus = index; };
        host.PointerClick = p => Activate(Hit(p));
        host.PointerWheel = (_, delta) =>
            presentationScroll = Math.Clamp(presentationScroll - Math.Sign(delta) * 3, 0, Math.Max(0, count - visible));
        host.KeyDown = key =>
        {
            if (count == 0) return false;
            if (key is "Up" or "Down" or "Tab")
            {
                presentationFocus = (presentationFocus + (key == "Up" ? count - 1 : 1)) % count;
                if (presentationFocus < presentationScroll) presentationScroll = presentationFocus;
                if (presentationFocus >= presentationScroll + visible) presentationScroll = presentationFocus - visible + 1;
                return true;
            }
            if (key is "Enter" or "Space") { Activate(presentationFocus); return true; }
            return false;
        };
    }
}
