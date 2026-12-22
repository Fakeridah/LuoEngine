using System.Numerics;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

public static class SecondaryMenuSuite
{
    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run(Action<string, Action> run)
    {
        run("secondary menu rows scroll, clip and hit test fitted stages", () =>
        {
            var rows = Enumerable.Range(0, 9).Select(i => new SecondaryMenuItem(
                (SecondaryMenuAction)(i + 1), "row " + i, i != 2)).ToArray();
            SecondaryMenuItem[] footer = [new(SecondaryMenuAction.Resume, "Resume", Key: "ESC", Accent: true),
                new(SecondaryMenuAction.RunTools, "Run tools")];
            SecondaryMenuView Make(float offset = 0) => SecondaryMenuView.Create(SecondaryMenuKind.Pause,
                "Paused", "PAUSE", rows, footer, "Level", "Description", new(SecondaryMenuRegion.Rows, 8),
                (s, size) => s.Length * size / 2, offset);
            var start = Make();
            Check(start.Rows.Count == 8 && start.MaxScroll == 143 && start.Rows[^1].Clip.W == 3,
                "initial viewport and partial row");
            Check(start.Rows[0].LabelBounds == new Vector4(103, 244, 380, 72) &&
                start.Rows[1].RuleBounds == new Vector4(75, 391.25f, 704, 1.5f), "source row geometry");
            Check(SecondaryMenuView.EnsureRowVisible(8, 9, 0) == 143 &&
                SecondaryMenuView.EnsureRowVisible(0, 9, 143) == 0, "focus scrolling");
            var end = Make(999);
            Check(end.ScrollOffset == 143 && end.Rows[^1].Index == 8 &&
                end.Rows[^1].Focused && end.Rows[0].Clip.Y == 244, "clamped scroll");
            Check(end.Footer[0].KeyBounds == new Vector4(64, 863, 60, 30) &&
                end.Footer[1].Bounds.X + end.Footer[1].Bounds.Z == 1612, "footer geometry");
            foreach (var (w, h) in new[] { (1672, 941), (1280, 960), (2560, 1080) })
            {
                var stage = MenuArtwork.FitStage(w, h);
                Vector2 Point(float x, float y) => new(stage.X + x / 1672 * stage.Z, stage.Y + y / 941 * stage.W);
                var row = end.Rows[^1];
                Check(end.HitTestFocus(Point(100, row.Clip.Y + 1), w, h) ==
                    new SecondaryMenuFocus(SecondaryMenuRegion.Rows, 8), "last row hit");
                Check(end.HitTest(Point(100, row.Clip.Y + 1), w, h) == rows[8].Action, "action hit");
                Check(start.HitTest(Point(100, 430), w, h) == null &&
                    start.HitTestFocus(Point(100, 430), w, h) == new SecondaryMenuFocus(SecondaryMenuRegion.Rows, 2),
                    "disabled row focus");
                Check(end.HitTest(Point(70, 875), w, h) == SecondaryMenuAction.Resume, "footer hit");
            }
            Check(end.HitTest(new(float.NaN, 0), 100, 100) == null &&
                end.HitTest(new(.5f, .5f), 0, 100) == null, "invalid pointer");
        });
        run("settings tabs use measured labels and fitted hit targets", () =>
        {
            var tabs = SettingsMenuTabs.Create(true, SettingsMenuTab.Audio,
                new(SecondaryMenuRegion.Tabs, 2), (s, size) => s.Length * 12);
            Check(tabs.Count == 6 && tabs[2].Active && tabs[2].Focused &&
                tabs[2].Underline == new Vector4(606, 190, 68, 3), "tab geometry");
            var view = SecondaryMenuView.Create(SecondaryMenuKind.Settings, "Game Settings", "SETTINGS / 03",
                [new(SecondaryMenuAction.SettingsMaster, "Master", Value: "50%", Slider: .5f)],
                [new(SecondaryMenuAction.Back, "Back")], "", "", default, (s, size) => s.Length * size)
                with { Tabs = tabs };
            foreach (var (w, h) in new[] { (1672, 941), (1280, 960), (2560, 1080) })
            {
                var stage = MenuArtwork.FitStage(w, h);
                Vector2 Point(float x, float y) => new(stage.X + x / 1672 * stage.Z, stage.Y + y / 941 * stage.W);
                Check(view.HitTestFocus(Point(610, 130), w, h) == new SecondaryMenuFocus(SecondaryMenuRegion.Tabs, 2) &&
                    view.HitTest(Point(610, 130), w, h) == null, "tab hit");
                var slider = view.HitTestSlider(Point(584, 280), w, h);
                Check(slider.HasValue && slider.Value.Action == SecondaryMenuAction.SettingsMaster &&
                    MathF.Abs(slider.Value.Fraction - .5f) < .001f, "slider hit");
            }
        });
        run("secondary choice popup measures, clips and traps pointer focus", () =>
        {
            var labels = Enumerable.Range(0, 12).Select(i => "option " + i).ToArray();
            var popup = SecondaryMenuChoicePopup.Create(labels, 1, 11, 999, (s, size) => s.Length * 10);
            Check(popup.Viewport.Z == 122 && popup.Viewport.W == 432 && popup.MaxScroll == 216 &&
                popup.ScrollOffset == 216 && popup.Options[^1].Focused &&
                SecondaryMenuChoicePopup.EnsureVisible(11, 12, 0) == 216, "popup geometry");
            var view = SecondaryMenuView.Create(SecondaryMenuKind.Entry, "Entry", "ENTRY",
                [new(SecondaryMenuAction.EntryStart, "Start", Value: "start", Adjustable: true)],
                [new(SecondaryMenuAction.Back, "Back")], "", "", default, (s, size) => s.Length * size)
                with { Choice = popup };
            var last = popup.Options[^1];
            Vector2 Point(float x, float y) => new(x / 1672, y / 941);
            Check(view.HitTestFocus(Point(last.Clip.X + 2, last.Clip.Y + 2), 1672, 941) ==
                new SecondaryMenuFocus(SecondaryMenuRegion.Choice, 11) &&
                view.HitTest(Point(last.Clip.X + 2, last.Clip.Y + 2), 1672, 941) == null &&
                view.HitTestFocus(Point(100, 260), 1672, 941) == null, "popup prevents click through");
        });
        run("secondary menu validates text measurement and handles short lists", () =>
        {
            var view = SecondaryMenuView.Create(SecondaryMenuKind.Technical, "Information", "TECHNICAL",
                [new(SecondaryMenuAction.None, "")], [new(SecondaryMenuAction.Back, "Back", Key: "ESC")],
                "Title", "Body", default, (s, size) => 31.2f);
            Check(view.MaxScroll == 0 && view.Footer[0].Bounds.Z == 110 &&
                view.Preview.TitleBounds == new Vector4(864, 247, 736, 48) &&
                view.Preview.BodyClip == new Vector4(864, 295, 736, 520), "preview and measured footer");
            bool rejected = false;
            try
            {
                SecondaryMenuView.Create(SecondaryMenuKind.Technical, "", "", [], [new(SecondaryMenuAction.Back, "Back")],
                    "", "", default, (_, _) => float.NaN);
            }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "invalid measurement");
        });
    }
}
