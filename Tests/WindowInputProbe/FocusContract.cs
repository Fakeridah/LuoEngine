using System.Numerics;
using System.Reflection;
using System.Windows.Forms;
using Luo.Engine;
using Luo.Runtime;
using LuoPlayer;

namespace WindowInputProbe;

internal static class FocusContract
{
    private sealed class MouseCapture : IPlayerMouseCapture
    {
        public bool Active { get; private set; }
        public int Ends { get; private set; }
        public void Begin(Control viewport) => Active = true;
        public Vector2 Read(Control viewport) => Vector2.Zero;
        public void End() { Active = false; Ends++; }
    }

    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Console.WriteLine("PASS " + description);
    }

    public static int Run(string project)
    {
        try
        {
            var mouse = new MouseCapture();
            using var form = new PlayerForm(ProjectFile.Open(project), null, mouse);
            var type = typeof(PlayerForm);
            MethodInfo Method(string name) => type.GetMethod(name, Private) ?? throw new MissingMethodException(name);
            FieldInfo Field(string name) => type.GetField(name, Private) ?? throw new MissingFieldException(name);
            void Key(Keys key) => Method("OnKeyDown").Invoke(form, [new KeyEventArgs(key)]);
            InputState Take() => (InputState)Method("TakeInput").Invoke(form, null)!;
            Key(Keys.W); Key(Keys.Space);
            mouse.Begin(form);
            Field("captured").SetValue(form, true);
            Field("mouseLook").SetValue(form, new Vector2(.25f, -.5f));
            Method("OnDeactivate").Invoke(form, [EventArgs.Empty]);
            var released = Take();
            Check(!mouse.Active && mouse.Ends == 1, "deactivation releases mouse once");
            Check(released.Move == Vector2.Zero && released.Look == Vector2.Zero && !released.JumpPressed &&
                !released.JumpHeld && released.Pressed.Count == 0 && released.Held?.Count == 0,
                "deactivation clears held keys, pending input and look");
            Method("OnDeactivate").Invoke(form, [EventArgs.Empty]);
            Check(mouse.Ends == 1, "repeated deactivation does not release twice");
            Method("OnActivated").Invoke(form, [EventArgs.Empty]);
            Key(Keys.W); Key(Keys.Space);
            var resumed = Take();
            Check(resumed.Move == new Vector2(0, 1) && resumed.JumpPressed && resumed.JumpHeld,
                "new input is accepted after activation");
            // Movement held while a menu is open cannot carry into the next play frame.
            Method("OnKeyUp").Invoke(form, [new KeyEventArgs(Keys.W)]);
            Method("OnKeyUp").Invoke(form, [new KeyEventArgs(Keys.Space)]);
            void Menu(bool active) => Method("SetMenuInputMode").Invoke(form, [active]);
            Menu(true);
            Key(Keys.W); Key(Keys.Space);
            var inMenu = Take();
            Check(inMenu.Move == Vector2.Zero && !inMenu.JumpHeld && !inMenu.JumpPressed && inMenu.Held?.Count == 0,
                "menu keys do not become gameplay movement");
            Key(Keys.A);
            Menu(false);
            var resumedMenu = Take();
            Check(resumedMenu.Move == Vector2.Zero && !resumedMenu.JumpHeld && !resumedMenu.JumpPressed &&
                resumedMenu.Pressed.Count == 0 && resumedMenu.Held?.Count == 0,
                "menu input edges and held keys are cleared on resume");
            Key(Keys.W); Key(Keys.Space);
            var repeated = Take();
            Check(repeated.Move == Vector2.Zero && !repeated.JumpHeld && repeated.Pressed.Count == 0,
                "held menu keys remain blocked during key repeat");
            Method("OnKeyUp").Invoke(form, [new KeyEventArgs(Keys.W)]);
            Method("OnKeyUp").Invoke(form, [new KeyEventArgs(Keys.Space)]);
            Key(Keys.W); Key(Keys.Space);
            var fresh = Take();
            Check(fresh.Move == new Vector2(0, 1) && fresh.JumpHeld && fresh.JumpPressed,
                "released keys work again in gameplay");
            Menu(true);
            Menu(false);
            Method("OnDeactivate").Invoke(form, [EventArgs.Empty]);
            Method("OnActivated").Invoke(form, [EventArgs.Empty]);
            Key(Keys.W);
            Check(Take().Move == new Vector2(0, 1), "deactivation clears blocked keys");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
