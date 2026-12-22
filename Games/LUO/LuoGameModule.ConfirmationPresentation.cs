using System.Globalization;
using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private sealed record ConfirmationBackground(Screen Screen, string Title, bool Visible,
        string[] Lines, UiButton[] Buttons);

    private ConfirmationBackground? confirmationBackground;
    private int confirmationFocus;

    private void BuildConfirmationPresentation(GameContext context, ScreenPresentation host, ConfirmationBackground background)
    {
        var overlay = context.Overlay;
        string title = overlay.Title;
        bool visible = overlay.Visible;
        string[] lines = overlay.Lines.ToArray();
        UiButton[] buttons = overlay.Buttons.ToArray();
        void RestoreOverlay(string t, bool v, string[] l, UiButton[] b)
        {
            overlay.Title = t;
            overlay.Visible = v;
            overlay.Lines.Clear();
            overlay.Lines.AddRange(l);
            overlay.Buttons.Clear();
            overlay.Buttons.AddRange(b);
        }

        // Draw the page that opened the modal without allowing its input handlers to escape.
        bool english;
        screen = background.Screen;
        try
        {
            english = English;
            RestoreOverlay(background.Title, background.Visible, background.Lines, background.Buttons);
            BuildScreenPresentation(context);
        }
        finally
        {
            screen = Screen.Confirm;
            RestoreOverlay(title, visible, lines, buttons);
        }

        host.Enabled = host.MenuVisible = true;
        host.PointerScope = (int)Screen.Confirm;
        host.PointerPress = null;
        host.PointerDrag = null;
        host.PointerWheel = null;
        host.TextInput = null;
        var output = context.Rendering.Main;
        // Screen text is rendered after sprites, so apply the backdrop shade to it as well.
        for (int i = 0; i < output.ScreenTexts.Count; i++)
        {
            var text = output.ScreenTexts[i];
            var c = text.Color;
            output.ScreenTexts[i] = text with { Color = new(c.X * .04f, c.Y * .04f, c.Z * .04f, c.W) };
        }
        output.ScreenSprites.Add(new(new(0, 0, 1, 1), new(0, 0, 0, .96f)));

        void Box(Vector4 r, Vector4 color) =>
            output.ScreenSprites.Add(new(DesignRect(r), color, DesignSize: MenuDesign));
        void Text(string value, Vector4 r, float size, Vector4 color, bool top = false, bool center = false, bool right = false)
        {
            if (value.Length == 0) return;
            output.ScreenTexts.Add(new(value, DesignRect(r), color, size, MenuArtwork.FontFor(value),
                Horizontal: center ? SceneScreenTextAlign.Center : right ? SceneScreenTextAlign.Far : SceneScreenTextAlign.Near,
                Vertical: top ? SceneScreenTextAlign.Near : SceneScreenTextAlign.Center,
                DesignSize: MenuDesign, Layout: top ? SceneScreenTextLayout.Typographic : SceneScreenTextLayout.Midline));
        }
        string Wrap(string value)
        {
            string font = MenuArtwork.FontFor(value);
            float Measure(string s) => host.MeasureText?.Invoke(s, 25, font, false) ?? s.Length * 15;
            List<string> result = [];
            foreach (string paragraph in value.Replace("\r\n", "\n").Split('\n'))
            {
                string line = "";
                var elements = StringInfo.GetTextElementEnumerator(paragraph);
                while (elements.MoveNext())
                {
                    string next = elements.GetTextElement();
                    if (line.Length > 0 && Measure(line + next) > 632)
                    {
                        int space = line.LastIndexOf(' ');
                        if (space > 0) { result.Add(line[..space]); line = line[(space + 1)..]; }
                        else { result.Add(line); line = ""; }
                    }
                    line += next;
                }
                result.Add(line);
            }
            return string.Join("\n", result);
        }
        Text(english ? "Confirm action" : "确认操作", new(520, 258, 640, 55), 36, Paper);
        Box(new(480, 322, 712, 1.5f), LineColor);
        Text(Wrap(lines.FirstOrDefault() ?? ""), new(520, 345, 640, 100), 25, Paper, top: true);
        Vector4[] bounds = [new(520, 453, 280, 60), new(830, 453, 280, 60)];
        for (int i = 0; i < bounds.Length; i++)
        {
            var r = bounds[i];
            Vector4 color = i == 1 || confirmationFocus == i ? Accent : Paper;
            float keyWidth = i == 0 ? 56 : 58;
            float keyX = i == 0 ? r.X : r.X + r.Z - keyWidth;
            float keyY = r.Y + 16;
            Box(new(keyX + 4, keyY, keyWidth - 8, 1.5f), color);
            Box(new(keyX + 4, keyY + 28.5f, keyWidth - 8, 1.5f), color);
            Box(new(keyX, keyY + 4, 1.5f, 22), color);
            Box(new(keyX + keyWidth - 1.5f, keyY + 4, 1.5f, 22), color);
            Text(i == 0 ? "ESC" : "↵", new(keyX, keyY, keyWidth, 30), 17, color, center: true);
            var label = i == 0
                ? new Vector4(r.X + keyWidth + 15, r.Y - 2, r.Z - keyWidth - 15, 62)
                : new Vector4(r.X, r.Y - 2, r.Z - keyWidth - 14, 62);
            Text(i == 0 ? english ? "Cancel" : "取消" : english ? "Confirm" : "确认", label,
                i == 0 ? 22 : 28, color, right: i == 1);
        }

        int Hit(Vector2 p)
        {
            var q = StagePoint(p, host.Width, host.Height);
            for (int i = 0; i < bounds.Length; i++) if (Inside(bounds[i], new(q.X, q.Y))) return i;
            return -1;
        }
        void Activate(int index)
        {
            // The overlay stores confirmation before cancellation.
            int action = index == 0 ? 1 : 0;
            if (action < buttons.Length) buttons[action].Action();
        }
        host.PointerClickOnRelease = true;
        host.PointerTarget = Hit;
        host.PointerMove = p => { int hit = Hit(p); if (hit >= 0) confirmationFocus = hit; };
        host.PointerClick = p => { int hit = Hit(p); if (hit >= 0) { confirmationFocus = hit; Activate(hit); } };
        host.KeyDown = key =>
        {
            if (key is "Tab" or "Shift+Tab" or "Left" or "Right" or "Up" or "Down")
            { confirmationFocus = 1 - confirmationFocus; return true; }
            if (key is "Enter" or "Space") { Activate(confirmationFocus); return true; }
            return false;
        };
    }
}
