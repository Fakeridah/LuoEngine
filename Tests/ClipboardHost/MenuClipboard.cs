using System.Numerics;
using System.Reflection;
using System.Windows.Forms;
using Luo.Engine;
using Luo.Gameplay.Tests;
using Luo.Runtime;
using LUO.Game;
using LUO.Game.Gameplay;
using LuoPlayer;

namespace ClipboardHost;

internal static class MenuClipboard
{
    private sealed class MemoryStore : ISaveStore
    {
        private readonly Dictionary<string, object?> values = [];
        public T? Read<T>(string key) => values.TryGetValue(key, out var value) && value is T typed ? typed : default;
        public void Write<T>(string key, T value) => values[key] = value;
    }

    public static void Test(string project, Action<string> log)
    {
        static void Check(bool value, string description)
        {
            if (!value) throw new InvalidOperationException(description);
            Console.WriteLine("PASS " + description);
        }

        using var world = new BoxTestWorld();
        using var form = new PlayerForm(ProjectFile.Open(project), null, saves: new MemoryStore());
        var field = typeof(PlayerForm).GetField("presentation", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException("PlayerForm.presentation");
        var presentation = (ScreenPresentation)field.GetValue(form)!;
        presentation.Width = 1280; presentation.Height = 720;
        presentation.MeasureText = (text, size, _, _) => text.Length * size * .6f;
        var down = typeof(PlayerForm).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("PlayerForm.OnKeyDown");
        var up = typeof(PlayerForm).GetMethod("OnKeyUp", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException("PlayerForm.OnKeyUp");
        bool Shortcut(Keys key)
        {
            var e = new KeyEventArgs(Keys.Control | key);
            down.Invoke(form, [e]);
            up.Invoke(form, [new KeyEventArgs(key)]);
            return e.Handled && e.SuppressKeyPress;
        }
        var context = new GameContext
        {
            Physics = world, Level = new LevelData { Id = LuoGameModule.MenuLevel },
            Bodies = new Dictionary<uint, uint>(), Saves = new MemoryStore(), Presentation = presentation,
            RequestLevel = _ => { }, RequestExit = () => { }, Log = log
        };
        var game = new LuoGameModule();
        game.Initialize(context);
        try
        {
            void Draw(float dt = 0) { presentation.Reset(); game.Update(context, dt); }
            Draw(.3f);
            Check(game.ActivateHomeMenu(context, 1), "open catalog");
            Draw();
            var stage = MenuArtwork.FitStage(presentation.Width, presentation.Height);
            var rect = MenuArtwork.StageRect(stage, CatalogBrowserView.SearchRect);
            presentation.PointerClick!(new Vector2(rect.X + rect.Z / 2, rect.Y + rect.W / 2));
            Check(LuoPlayer.DesktopClipboard.WriteText("跑图🎮\r\n二", log), "set Unicode paste fixture");
            Check(Shortcut(Keys.V) && game.Browser.Search == "跑图🎮二", "host paste filters line breaks in search");
            Check(Shortcut(Keys.A) && Shortcut(Keys.C) &&
                LuoPlayer.DesktopClipboard.ReadText(log) == "跑图🎮二", "copy selected Unicode search");
            var writeClipboard = presentation.WriteClipboardText;
            presentation.WriteClipboardText = _ => false;
            Check(Shortcut(Keys.X) && game.Browser.Search == "跑图🎮二", "failed cut preserves search");
            presentation.WriteClipboardText = writeClipboard;
            Check(Shortcut(Keys.X) && game.Browser.Search == "" &&
                LuoPlayer.DesktopClipboard.ReadText(log) == "跑图🎮二", "cut selected Unicode search");
            Check(Shortcut(Keys.V) && game.Browser.Search == "跑图🎮二", "paste cut search");
            Check(LuoPlayer.Program.Messages.Count == 0, "player reports no clipboard errors");
        }
        finally { game.Shutdown(context); }
    }
}
