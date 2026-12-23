using System.Numerics;
using Luo.Engine;
using Luo.Runtime;

namespace LuoPlayer;

// A hidden window exercises the same renderer path as the player without showing a game window.
internal sealed class RenderCheckWindow : NativeWindow, IDisposable
{
    public RenderCheckWindow() => CreateHandle(new CreateParams
    {
        Caption = "LuoEngine render check", Width = 640, Height = 480, Style = 0x00CF0000
    });
    public void Dispose() => DestroyHandle();
}
internal static class RenderCheck
{
    public static void Run(ProjectFile project, string? level, ISaveStore saves)
    {
        using var window = new RenderCheckWindow();
        using var game = new GameSession(project, level, saves, Console.WriteLine);
        using var renderer = new RendererBridge(window.Handle, 640, 480);
        var presentation = new ScreenPresentation
        {
            Width = 640, Height = 480,
            MeasureText = (text, size, file, bold) => renderer.MeasureText(text, size, file, bold, project.Root),
            MeasureTextSize = (text, size, file, family, bold) => renderer.MeasureTextSize(text, size, file, family, bold, project.Root)
        };
        for (int i = 0; i < 3; i++)
        {
            game.FixedUpdate(new InputState(), 1f / project.Data.TickRate);
            presentation.Reset();
            game.Context.Presentation = presentation;
            game.Update(1f / project.Data.TickRate);
            renderer.Render(game.Context, project.Root);
            if (i == 0)
            {
                renderer.Resize(800, 600);
                presentation.Width = 800; presentation.Height = 600;
            }
        }
        Console.WriteLine("Render check passed: " + game.Context.Level.Id);
    }

    public static void Capture(ProjectFile project, string? level, ISaveStore saves, string outputPng, bool weaponRing, bool shootPortals = false, bool walkPortal = false)
    {
        using var window = new RenderCheckWindow();
        const int width = 1280, height = 720;
        using var game = new GameSession(project, level, saves, Console.WriteLine);
        using var renderer = new RendererBridge(window.Handle, width, height);
        var presentation = new ScreenPresentation
        {
            Width = width, Height = height,
            MeasureText = (text, size, file, bold) => renderer.MeasureText(text, size, file, bold, project.Root),
            MeasureTextSize = (text, size, file, family, bold) => renderer.MeasureTextSize(text, size, file, family, bold, project.Root)
        };
        float dt = 1f / project.Data.TickRate;
        for (int i = 0; i < 256; i++)
        {
            var pressed = new HashSet<string>(StringComparer.Ordinal);
            if (weaponRing && i == 8) pressed.Add("Tab");
            var look = Vector2.Zero;
            bool primary = false, secondary = false;
            if (shootPortals)
            {
                if (i == 10) look = new Vector2(-0.45f, 0.45f);
                else if (i == 20) primary = true;
                else if (i == 30) look = new Vector2(0.90f, 0f);
                else if (i == 40) secondary = true;
                else if (i == 50) look = new Vector2(-0.45f, 0f);
            }
            game.FixedUpdate(new InputState
            {
                Pressed = pressed,
                Look = look,
                Move = walkPortal ? new Vector2(0f, 1f) : Vector2.Zero,
                MoveForwardHeld = walkPortal,
                PrimaryFirePressed = primary,
                PrimaryFireHeld = primary,
                SecondaryFirePressed = secondary,
                SecondaryFireHeld = secondary
            }, dt);
            presentation.Reset();
            presentation.Width = width;
            presentation.Height = height;
            game.Context.Presentation = presentation;
            if (weaponRing && game.Context.WeaponRingMenuOpen)
                presentation.PointerMove?.Invoke(new Vector2(.52f, .26f));
            game.Update(dt);
            renderer.Render(game.Context, project.Root);
        }
        string path = Path.GetFullPath(outputPng);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        game.Context.FrameCaptures.Request(frame =>
        {
            using var stream = File.Create(path);
            frame.WritePng(stream);
        });
        renderer.Render(game.Context, project.Root);
        Console.WriteLine("Capture saved: " + path + " level=" + game.Context.Level.Id +
                          " ring=" + game.Context.WeaponRingMenuOpen +
                          " cam=" + game.Context.Camera.Position);
    }
}
