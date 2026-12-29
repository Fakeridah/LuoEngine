using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Runtime;

namespace LuoPlayer;

internal interface IPlayerMouseCapture
{
    void Begin(Win32Window viewport);
    Vector2 Read(Win32Window viewport);
    void End();
}

internal sealed class DesktopMouseCapture(ProjectData project) : IPlayerMouseCapture
{
    private Win32Window? viewport;

    private static Win32.Point Center(Win32Window viewport)
    {
        var (w, h) = viewport.ClientSize;
        var (sx, sy) = viewport.ClientToScreen(w / 2, h / 2);
        return new Win32.Point(sx, sy);
    }

    public void Begin(Win32Window viewport)
    {
        this.viewport = viewport;
        viewport.CursorHidden = true;
        Win32.HideCursor();
        try
        {
            var center = Center(viewport);
            Win32.SetCursorPos(center.X, center.Y);
        }
        catch { viewport.CursorHidden = false; Win32.ShowCursorNow(); throw; }
    }

    public Vector2 Read(Win32Window viewport)
    {
        var center = Center(viewport);
        Win32.GetCursorPos(out var position);
        if (position.X != center.X || position.Y != center.Y) Win32.SetCursorPos(center.X, center.Y);
        return project.MouseLookFromPixels(new Vector2(position.X - center.X, position.Y - center.Y));
    }

    public void End()
    {
        if (viewport is { IsDisposed: false }) viewport.CursorHidden = false;
        viewport = null;
        Win32.ShowCursorNow();
        try { Win32.ClipCursor(IntPtr.Zero); } catch { }
    }
}

internal sealed class PlayerWindow : IDisposable
{
    private readonly ProjectFile project;
    private readonly string? initialLevel;
    private readonly Win32Window window;
    private readonly IPlayerMouseCapture mouseCapture;
    private readonly ISaveStore? saves;
    private readonly Stopwatch clock = new();
    private readonly ScreenPresentation presentation = new();
    private readonly HashSet<string> held = new(StringComparer.Ordinal);
    private readonly HashSet<string> blockedUntilRelease = new(StringComparer.Ordinal);
    private bool menuInputActive;
    private readonly HashSet<string> pressed = new(StringComparer.Ordinal);
    private GameSession? session;
    private RendererBridge? renderer;
    private HostDisplayControl? display;
    private bool rendererStarted;
    private double last, accumulator;
    private Vector2 mouseLook;
    private bool captured, failed;
    // Unity's default EventSystem drag threshold is 10 pixels.
    private const int PointerDragThreshold = 10;
    private int pendingPointerTarget = -1;
    private int pendingPointerScope;
    private bool leftPointerDown;
    private bool leftMouseHeld, rightMouseHeld, middleMouseHeld;
    private float pendingWheelScroll;
    // Unity PortalPlacement.cs:43-58: Gamepad.current.buttonSouth / buttonEast fire edges.
    private ushort previousGamepadButtons;
    private bool gamepadSouthHeld, gamepadEastHeld;
    private Win32.Point pendingPointerStart;
    internal bool StartupFailed { get; private set; }

    public PlayerWindow(ProjectFile project, string? initialLevel, IPlayerMouseCapture? mouseCapture = null, ISaveStore? saves = null)
    {
        this.project = project; this.initialLevel = initialLevel;
        this.mouseCapture = mouseCapture ?? new RawInputMouseCapture(project.Data);
        this.saves = saves;
        window = new Win32Window(project.Data.Name + " | LuoEngine", 1280, 720);
        window.SetMinimumSize(640, 400);
        presentation.ReadClipboardText = () => DesktopClipboard.ReadText(Program.Log);
        presentation.WriteClipboardText = text => DesktopClipboard.WriteText(text, Program.Log);

        window.Shown += OnShown;
        window.Deactivate += OnDeactivate;
        window.KeyDown += OnKeyDown;
        window.KeyUp += OnKeyUp;
        window.KeyPress += OnKeyPress;
        window.MouseDown += OnMouseDown;
        window.MouseUp += OnMouseUp;
        window.MouseMove += OnMouseMove;
        window.MouseWheel += OnMouseWheel;
        window.RawInput += lParam => (this.mouseCapture as RawInputMouseCapture)?.OnRawInput(lParam);
        window.ClientSizeChanged += OnResize;
        window.Closed += OnClosed;
    }

    internal void Run()
    {
        window.RaiseShown();
        while (!window.IsDisposed && !failed)
        {
            if (Win32Window.PumpOneMessage(out var msg))
            {
                if (msg.Message == Win32.WmQuit) break;
                Win32.TranslateMessage(ref msg);
                Win32.DispatchMessageW(ref msg);
                continue;
            }
            if (failed || session == null) return;
            long frameStart = Stopwatch.GetTimestamp();
            try
            {
                EnsureRenderer();
                if (renderer == null) return;
                display?.TickPreview();
                Frame();
            }
            catch (Exception ex) { Fail(ex); return; }
            FramePacer.Wait(frameStart, display?.Current.FrameRateLimit ?? -1);
        }
    }

    private void OnShown()
    {
        try
        {
            display = new HostDisplayControl(window, ApplyRendererDisplay);
            session = new GameSession(project, initialLevel, saves, Program.Log, display);
            rendererStarted = true;
            EnsureRenderer();
            presentation.MeasureText = (text, size, file, bold) => renderer!.MeasureText(text, size, file, bold, project.Root);
            presentation.MeasureTextSize = (text, size, file, family, bold) => renderer!.MeasureTextSize(text, size, file, family, bold, project.Root);
            clock.Start(); last = clock.Elapsed.TotalSeconds;
        }
        catch (Exception ex) { StartupFailed = true; Fail(ex); }
    }

    private void EnsureRenderer()
    {
        if (!rendererStarted || renderer != null || window.IsDisposed) return;
        var (w, h) = window.ClientSize;
        if (w <= 0 || h <= 0) return;
        renderer = new RendererBridge(window.Handle, w, h);
        renderer.VSync = display?.Current.VSync ?? true;
    }

    private void ApplyRendererDisplay(bool vsync)
    {
        EnsureRenderer();
        if (renderer == null) return;
        var (w, h) = window.ClientSize;
        renderer.Resize(Math.Max(1, w), Math.Max(1, h));
        renderer.VSync = vsync;
    }

    private void OnResize()
    {
        if (renderer != null && display?.IsApplying != true && !window.IsMinimized)
        {
            var (w, h) = window.ClientSize;
            if (w > 0 && h > 0)
                try { renderer.Resize(w, h); } catch (Exception ex) { Fail(ex); }
        }
    }

    private void OnDeactivate()
    {
        pendingPointerTarget = -1;
        leftPointerDown = false;
        held.Clear(); blockedUntilRelease.Clear(); pressed.Clear(); mouseLook = Vector2.Zero;
        leftMouseHeld = rightMouseHeld = middleMouseHeld = false;
        ReleaseMouse();
    }

    private void OnKeyDown(Win32Window.KeyArgs e)
    {
        if (session != null)
            SetMenuInputMode(session.Context.Paused || session.Context.Overlay.Visible || session.Context.WeaponRingMenuOpen);
        if (blockedUntilRelease.Contains(e.Name)) return;
        bool first = held.Add(e.Name);
        bool repeatable = e.Name is "Back" or "Delete" or "Left" or "Right" or "Home" or "End";
        if ((first || repeatable) && !e.Alt && presentation.Enabled && presentation.MenuVisible &&
            e.Name != "Escape" && PresentationKey(e.PresentationName))
            return;
        if (!first) return;
        if (e.Name == "Escape" && session != null && (session.Context.Paused || session.Context.Overlay.Visible))
        {
            try { session.Command("pause"); } catch (Exception ex) { Fail(ex); }
            return;
        }
        pressed.Add(e.Name);
    }

    private void OnKeyUp(Win32Window.KeyArgs e)
    {
        held.Remove(e.Name);
        blockedUntilRelease.Remove(e.Name);
    }

    private void OnKeyPress(Win32Window.CharArgs e)
    {
        if (presentation.Enabled && presentation.MenuVisible && !char.IsControl(e.KeyChar))
        {
            try { presentation.TextInput?.Invoke(e.KeyChar); }
            catch (Exception ex) { Fail(ex); }
        }
    }

    private bool PresentationKey(string key)
    {
        try { return presentation.KeyDown?.Invoke(key) == true; }
        catch (Exception ex) { Fail(ex); return true; }
    }

    private System.Numerics.Vector2 PresentationPoint(int x, int y)
    {
        var (w, h) = window.ClientSize;
        return new(x / (float)Math.Max(1, w), y / (float)Math.Max(1, h));
    }

    private bool PresentationUiActive => presentation.Enabled &&
        (presentation.MenuVisible || presentation.PointerCapture ||
         session?.Context.WeaponRingMenuOpen == true);

    private void CancelPointerIfInactive()
    {
        if (!PresentationUiActive || pendingPointerScope != presentation.PointerScope)
        {
            pendingPointerTarget = -1;
            leftPointerDown = false;
        }
        if (!presentation.PointerClickOnRelease) pendingPointerTarget = -1;
    }

    private bool PointerMovedTooFar(int x, int y)
    {
        double dx = x - (double)pendingPointerStart.X;
        double dy = y - (double)pendingPointerStart.Y;
        return dx * dx + dy * dy >= PointerDragThreshold * PointerDragThreshold;
    }

    private int PresentationTarget(int x, int y)
    {
        if (!PresentationUiActive || !presentation.PointerClickOnRelease) return -1;
        try { return presentation.PointerTarget?.Invoke(PresentationPoint(x, y)) ?? -1; }
        catch (Exception ex) { Fail(ex); return -1; }
    }

    private void PresentationPointer(int x, int y, bool click)
    {
        if (!PresentationUiActive) return;
        try
        {
            var p = PresentationPoint(x, y);
            if (click) presentation.PointerClick?.Invoke(p);
            else presentation.PointerMove?.Invoke(p);
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void OnMouseMove(Win32Window.MouseArgs e)
    {
        if (pendingPointerTarget >= 0 && PointerMovedTooFar(e.X, e.Y))
            pendingPointerTarget = -1;
        if (leftPointerDown && pendingPointerScope == presentation.PointerScope &&
            PresentationUiActive && presentation.PointerDrag != null)
        {
            try { presentation.PointerDrag?.Invoke(PresentationPoint(e.X, e.Y)); }
            catch (Exception ex) { Fail(ex); }
        }
        else PresentationPointer(e.X, e.Y, false);
    }

    private void OnMouseDown(Win32Window.MouseArgs e)
    {
        if (!menuInputActive && !PresentationUiActive && e.Button is "MouseLeft" or "MouseRight" or "MouseMiddle")
        {
            if (e.Button == "MouseLeft") leftMouseHeld = true;
            else if (e.Button == "MouseRight") rightMouseHeld = true;
            else middleMouseHeld = true;
            pressed.Add(e.Button);
            if (!captured) SampleMouse(true);
            return;
        }
        if (e.Button != "MouseLeft") return;
        pendingPointerTarget = -1;
        pendingPointerScope = presentation.PointerScope;
        leftPointerDown = PresentationUiActive;
        if (presentation.PointerClickOnRelease)
        {
            pendingPointerStart = new Win32.Point(e.X, e.Y);
            pendingPointerScope = presentation.PointerScope;
            pendingPointerTarget = PresentationTarget(e.X, e.Y);
            if (PresentationUiActive)
            {
                try { presentation.PointerPress?.Invoke(PresentationPoint(e.X, e.Y)); }
                catch (Exception ex) { pendingPointerTarget = -1; Fail(ex); }
            }
        }
        else PresentationPointer(e.X, e.Y, true);
    }

    private void OnMouseUp(Win32Window.MouseArgs e)
    {
        if (e.Button == "MouseLeft") leftMouseHeld = false;
        if (e.Button == "MouseRight") rightMouseHeld = false;
        if (e.Button == "MouseMiddle") middleMouseHeld = false;
        if (e.Button != "MouseLeft") return;
        int target = pendingPointerTarget;
        pendingPointerTarget = -1;
        leftPointerDown = false;
        if (target >= 0 && pendingPointerScope == presentation.PointerScope &&
            !PointerMovedTooFar(e.X, e.Y) && PresentationTarget(e.X, e.Y) == target)
            PresentationPointer(e.X, e.Y, true);
    }

    private void OnMouseWheel(Win32Window.MouseArgs e)
    {
        if (PresentationUiActive)
        {
            Win32.GetCursorPos(out var cursor);
            var (cx, cy) = window.ScreenToClient(cursor.X, cursor.Y);
            try { presentation.PointerWheel?.Invoke(PresentationPoint(cx, cy), e.Delta); }
            catch (Exception ex) { Fail(ex); }
            return;
        }
        if (captured && session is { } game && !game.Context.Paused && !game.Context.Overlay.Visible)
        {
            pendingWheelScroll += e.Delta / 120f;
            if (e.Delta > 0)
                pressed.Add("WheelUp");
        }
    }

    // Keys held in a menu must be released before they can drive gameplay.
    private void SetMenuInputMode(bool active)
    {
        if (menuInputActive == active) return;
        menuInputActive = active;
        pressed.Clear(); mouseLook = Vector2.Zero;
        if (active)
        {
            blockedUntilRelease.Clear();
            ReleaseMouse();
        }
        else blockedUntilRelease.UnionWith(held);
    }

    private bool GameplayHeld(string key) => !menuInputActive && held.Contains(key) && !blockedUntilRelease.Contains(key);

    private void SampleMouse(bool shouldCapture)
    {
        if (!shouldCapture) { ReleaseMouse(); return; }
        if (!captured)
        {
            mouseCapture.Begin(window);
            captured = true;
            return;
        }
        mouseLook += mouseCapture.Read(window);
    }

    private void ReleaseMouse()
    {
        if (!captured) return;
        captured = false;
        try { mouseCapture.End(); }
        finally { mouseLook = Vector2.Zero; }
    }

    private InputState TakeInput(Vector2? lookOverride = null, bool applyWheelScroll = false)
    {
        var move = new Vector2((GameplayHeld("D") || GameplayHeld("Right") ? 1 : 0) - (GameplayHeld("A") || GameplayHeld("Left") ? 1 : 0),
                               (GameplayHeld("W") || GameplayHeld("Up") ? 1 : 0) - (GameplayHeld("S") || GameplayHeld("Down") ? 1 : 0));
        float wheelScroll = applyWheelScroll ? pendingWheelScroll : 0f;
        if (applyWheelScroll) pendingWheelScroll = 0f;
        var input = new InputState
        {
            Move = move, Look = menuInputActive ? Vector2.Zero : (lookOverride ?? mouseLook),
            WheelScrollDelta = wheelScroll,
            JumpPressed = !menuInputActive && pressed.Contains("Space"),
            JumpHeld = GameplayHeld("Space"),
            Crouch = GameplayHeld("ControlKey"),
            Sprint = GameplayHeld("ShiftKey"),
            PrimaryFirePressed = (pressed.Contains("MouseLeft") || pressed.Contains("GamepadSouth")) &&
                (!menuInputActive || session?.Context.WeaponRingMenuOpen == true),
            SecondaryFirePressed = !menuInputActive && (pressed.Contains("MouseRight") || pressed.Contains("GamepadEast")),
            PrimaryFireHeld = !menuInputActive && (leftMouseHeld || gamepadSouthHeld),
            SecondaryFireHeld = !menuInputActive && (rightMouseHeld || gamepadEastHeld),
            AlternateFireHeld = !menuInputActive && middleMouseHeld,
            MoveLeftHeld = GameplayHeld("A") || GameplayHeld("Left"),
            MoveRightHeld = GameplayHeld("D") || GameplayHeld("Right"),
            MoveForwardHeld = GameplayHeld("W") || GameplayHeld("Up"),
            MoveBackHeld = GameplayHeld("S") || GameplayHeld("Down"),
            Pressed = new HashSet<string>(pressed, StringComparer.Ordinal),
            Held = new HashSet<string>(held.Where(GameplayHeld), StringComparer.Ordinal)
        };
        pressed.Clear();
        if (lookOverride is null) mouseLook = Vector2.Zero;
        return input;
    }

    private void Frame()
    {
        var game = session!;
        double now = clock.Elapsed.TotalSeconds;
        double elapsed = Math.Clamp(now - last, 0, .1);
        last = now;
        if (!window.ContainsFocus || window.IsMinimized)
        {
            // Drop input received while unfocused so it cannot fire on refocus.
            ReleaseMouse(); accumulator = 0; pressed.Clear(); mouseLook = Vector2.Zero;
            Thread.Sleep(12); return;
        }
        SetMenuInputMode(game.Context.Paused || game.Context.Overlay.Visible || game.Context.WeaponRingMenuOpen);
        SampleMouse(!menuInputActive);
        SampleGamepad();
        double step = 1.0 / project.Data.TickRate;
        if (game.Context.Paused)
        {
            accumulator = 0;
            if (pressed.Count > 0) game.PausedInput(TakeInput());
            pressed.Clear(); mouseLook = Vector2.Zero;
            if (!game.Context.Paused) elapsed = 0;
        }
        else
        {
            accumulator += elapsed;
            int steps = (int)(accumulator / step);
            bool renderPrimaryFire = !menuInputActive && (pressed.Contains("MouseLeft") || pressed.Contains("GamepadSouth"));
            bool renderSecondaryFire = !menuInputActive && (pressed.Contains("MouseRight") || pressed.Contains("GamepadEast"));
            if (steps > 0)
            {
                Vector2 lookPerStep = mouseLook / steps;
                for (int i = 0; i < steps; i++)
                {
                    var tickInput = TakeInput(lookPerStep, applyWheelScroll: i == 0);
                    game.FixedUpdate(tickInput, (float)step);
                    accumulator -= step;
                    if (game.Context.Paused || game.ExitRequested) { accumulator = 0; break; }
                }
                mouseLook = Vector2.Zero;
            }
            else if (renderPrimaryFire || renderSecondaryFire)
            {
                if (renderPrimaryFire)
                {
                    pressed.Remove("MouseLeft");
                    pressed.Remove("GamepadSouth");
                }
                if (renderSecondaryFire)
                {
                    pressed.Remove("MouseRight");
                    pressed.Remove("GamepadEast");
                }
            }
            game.Context.RenderFrameWeaponInput = new InputState
            {
                PrimaryFirePressed = renderPrimaryFire,
                SecondaryFirePressed = renderSecondaryFire,
                PrimaryFireHeld = !menuInputActive && (leftMouseHeld || gamepadSouthHeld),
                SecondaryFireHeld = !menuInputActive && (rightMouseHeld || gamepadEastHeld),
                AlternateFireHeld = !menuInputActive && middleMouseHeld,
                Look = menuInputActive ? Vector2.Zero : mouseLook,
            };
        }
        var (cw, ch) = window.ClientSize;
        presentation.Reset();
        presentation.Width = Math.Max(1, cw);
        presentation.Height = Math.Max(1, ch);
        game.Context.Presentation = presentation;
        game.Update((float)elapsed);
        if (!game.Context.Paused && game.Context.RenderFrameWeaponInput.Look != Vector2.Zero)
            mouseLook = Vector2.Zero;
        CancelPointerIfInactive();
        if (game.ApplyPendingLevel())
        {
            pendingPointerTarget = -1;
            accumulator = 0; pressed.Clear(); mouseLook = Vector2.Zero;
        }
        if (game.TakeLoadError() is { } loadError)
        {
            accumulator = 0; pressed.Clear(); mouseLook = Vector2.Zero;
            ReleaseMouse();
            window.ShowError(loadError);
            last = clock.Elapsed.TotalSeconds;
        }
        if (game.ExitRequested) { window.Close(); return; }
        UpdateTitle(game.Context);
        DrawLegacyUi(game.Context, cw, ch);
        renderer!.Render(game.Context, game.Project.Root);
    }

    private void UpdateTitle(GameContext ctx)
    {
        string title = ctx.Level.Id == project.Data.EntryLevel || string.IsNullOrWhiteSpace(ctx.Level.Name)
            ? project.Data.Name + " | LuoEngine"
            : project.Data.Name + " | " + ctx.Level.Name + " | LuoEngine";
        window.Title = title;
    }

    // The native renderer draws the status HUD and any legacy overlay directly
    // into the render plan so no WinForms controls are needed.
    private void DrawLegacyUi(GameContext ctx, int width, int height)
    {
        if (presentation.Enabled) return;
        var main = ctx.Rendering.Main;
        string status = string.Join("    ", ctx.HudLines);
        if (!string.IsNullOrEmpty(status))
        {
            const float barHeight = 30f;
            main.ScreenSprites.Add(new SceneScreenSprite(
                new Vector4(0, height - barHeight, width, barHeight), new Vector4(32 / 255f, 36 / 255f, 42 / 255f, 1f)));
            main.ScreenTexts.Add(new SceneScreenText(status,
                new Vector4(8, height - barHeight, width - 16, barHeight),
                new Vector4(1, 1, 1, 1), 13f));
        }
        var overlay = ctx.Overlay;
        if (!overlay.Visible) return;
        float y = 40f;
        main.ScreenTexts.Add(new SceneScreenText(overlay.Title, new Vector4(24, y, width - 48, 36f),
            new Vector4(1, 1, 1, 1), 24f, Bold: true));
        y += 42f;
        foreach (string line in overlay.Lines)
        {
            main.ScreenTexts.Add(new SceneScreenText(line, new Vector4(24, y, width - 48, 24f),
                new Vector4(.9f, .9f, .9f, 1f), 14f));
            y += 26f;
        }
        for (int i = 0; i < overlay.Buttons.Count && i < 9; i++)
        {
            int index = i;
            string label = (i + 1) + ". " + overlay.Buttons[i].Text;
            main.ScreenTexts.Add(new SceneScreenText(label, new Vector4(24, y, width - 48, 28f),
                new Vector4(1, .7f, .35f, 1f), 16f));
            y += 30f;
            if (pressed.Contains((i + 1).ToString()))
            {
                try { overlay.Buttons[index].Action(); }
                catch (Exception ex) { Fail(ex); }
                break;
            }
        }
    }

    private const ushort XInputButtonSouth = 0x2000;
    private const ushort XInputButtonEast = 0x8000;

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public ushort Buttons;
        public sbyte LeftTrigger, RightTrigger;
        public short ThumbLX, ThumbLY, ThumbRX, ThumbRY;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern int XInputGetState(uint userIndex, out XInputState state);

    private void SampleGamepad()
    {
        ushort current = 0;
        try
        {
            if (XInputGetState(0, out var state) == 0) current = state.Buttons;
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        ushort edges = (ushort)(current & (ushort)~previousGamepadButtons);
        if ((edges & XInputButtonSouth) != 0) pressed.Add("GamepadSouth");
        if ((edges & XInputButtonEast) != 0) pressed.Add("GamepadEast");
        gamepadSouthHeld = (current & XInputButtonSouth) != 0;
        gamepadEastHeld = (current & XInputButtonEast) != 0;
        previousGamepadButtons = current;
    }

    private void Fail(Exception ex)
    {
        if (failed) return;
        failed = true; Program.Log(ex.ToString()); ReleaseMouse();
        if (!window.IsDisposed) window.ShowError(ex.Message);
        window.Close();
    }

    private void OnClosed()
    {
        ReleaseMouse();
        rendererStarted = false;
        var oldRenderer = renderer; renderer = null;
        try { session?.Dispose(); }
        finally { display?.Dispose(); oldRenderer?.Dispose(); }
    }

    public void Dispose()
    {
        window.Dispose();
    }
}
