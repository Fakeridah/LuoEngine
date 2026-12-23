using System.Numerics;

namespace Luo.Engine;

// Optional screen-space presentation provided by a game to a window host.
public sealed class ScreenPresentation
{
    public int Width { get; set; }
    public int Height { get; set; }
    public Func<string, float, string?, bool, float>? MeasureText { get; set; }
    public Func<string, float, string?, string, bool, Vector2>? MeasureTextSize { get; set; }
    public bool Enabled { get; set; }
    public bool MenuVisible { get; set; }
    /// <summary>Weapon ring / overlay that needs viewport pointer without hiding gameplay HUD.</summary>
    public bool PointerCapture { get; set; }
    public Action<Vector2>? PointerMove { get; set; }
    public Action<Vector2>? PointerClick { get; set; }
    // Optional release-click behavior for screens with stable hit targets.
    public bool PointerClickOnRelease { get; set; }
    public int PointerScope { get; set; }
    public Func<Vector2, int>? PointerTarget { get; set; }
    public Action<Vector2>? PointerPress { get; set; }
    public Action<Vector2>? PointerDrag { get; set; }
    public Action<Vector2, int>? PointerWheel { get; set; }
    public Func<string, bool>? KeyDown { get; set; }
    public Func<char, bool>? TextInput { get; set; }
    // Invoked only for explicit text-editing shortcuts in a focused field.
    public Func<string?>? ReadClipboardText { get; set; }
    public Func<string, bool>? WriteClipboardText { get; set; }

    public void Reset()
    {
        Enabled = MenuVisible = PointerCapture = false;
        PointerMove = PointerClick = null;
        PointerClickOnRelease = false;
        PointerTarget = null;
        PointerScope = 0;
        PointerPress = null;
        PointerDrag = null;
        PointerWheel = null;
        KeyDown = null;
        TextInput = null;
    }
}
