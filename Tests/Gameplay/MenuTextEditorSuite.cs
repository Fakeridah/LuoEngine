using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

public static class MenuTextEditorSuite
{
    public static void Run(Action<string, Action> run)
    {
        run("menu text editing and Unicode boundaries", () =>
        {
            static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
            var editor = new MenuTextEditor();
            string text = "";
            text = editor.Insert(text, 'a');
            text = editor.Insert(text, 'b');
            Check(editor.Handle(text, "Left", out text), "left");
            text = editor.Insert(text, 'X');
            Check(text == "aXb" && editor.Caret == 2, "insert at caret");
            Check(editor.Handle(text, "Delete", out text) && text == "aX", "delete");
            Check(editor.Handle(text, "Home", out text) && editor.Caret == 0, "home");
            Check(editor.Handle(text, "End", out text) && editor.Caret == 2, "end");
            text = editor.Insert(text, '\ud83d');
            text = editor.Insert(text, '\ude00');
            Check(editor.Handle(text, "Back", out text) && text == "aX" && editor.Caret == 2, "surrogate backspace");
            text = editor.Insert(text, '\u0301');
            Check(editor.Handle(text, "Back", out text) && text == "a", "combining backspace");
            Check(!editor.Handle(text, "Tab", out _), "unhandled key");
        });
        run("menu text selection and word navigation", () =>
        {
            static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
            var editor = new MenuTextEditor();
            const string initial = "one two";
            Check(editor.Handle(initial, "Ctrl+A", out _) && editor.SelectedText(initial) == initial, "select all");
            Check(editor.Handle(initial, "Left", out _) && !editor.HasSelection && editor.Caret == 0, "collapse left");
            Check(editor.Handle(initial, "Ctrl+Shift+Right", out _) && editor.SelectedText(initial) == "one ", "word selection");
            string text = editor.ReplaceSelection(initial, "three ");
            Check(text == "three two" && !editor.HasSelection && editor.Caret == 6, "replace selection");
            Check(editor.Handle(text, "Ctrl+Back", out text) && text == "two", "word deletion");
            Check(editor.Handle(text, "Shift+End", out _) && editor.SelectedText(text) == "two", "select to end");
            Check(editor.Handle(text, "Delete", out text) && text == "", "delete selection");
        });
        run("menu text caret placement and scrolling", () =>
        {
            static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
            static float Measure(string s) => s.Length * 10;
            var editor = new MenuTextEditor();
            const string text = "abcdef";
            editor.Place(text, 24, Measure);
            Check(editor.Caret == 2, "nearest position");
            editor.Handle(text, "End", out _);
            Check(editor.CaretPosition(text, 32, Measure) == 30 && editor.Scroll == 30, "scroll to end");
            editor.Handle(text, "Home", out _);
            Check(editor.CaretPosition(text, 32, Measure) == 0 && editor.Scroll == 0, "scroll to home");
            editor.Reset();
            Check(editor.Caret == 0 && editor.Scroll == 0, "reset");
        });
    }
}
