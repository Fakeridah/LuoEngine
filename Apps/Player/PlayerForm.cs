using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Luo.Engine;
using Luo.Runtime;

namespace LuoPlayer;

internal interface IPlayerMouseCapture
{
    void Begin(Control viewport);
    Vector2 Read(Control viewport);
    void End();
}

internal sealed class DesktopMouseCapture(ProjectData project) : IPlayerMouseCapture
{
    private static Point Center(Control viewport) =>
        viewport.PointToScreen(new Point(viewport.ClientSize.Width / 2, viewport.ClientSize.Height / 2));

    public void Begin(Control viewport)
    {
        Cursor.Hide();
        try { Cursor.Position = Center(viewport); }
        catch { Cursor.Show(); throw; }
    }

    public Vector2 Read(Control viewport)
    {
        var center = Center(viewport);
        Point position = Cursor.Position;
        if (position != center) Cursor.Position = center;
        return project.MouseLookFromPixels(new Vector2(position.X - center.X, position.Y - center.Y));
    }

    public void End() => Cursor.Show();
}
internal sealed class PlayerForm : Form
{
    private sealed class Viewport : Panel
    {
        public Viewport() => SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        public bool ReleasingLeftButton { get; private set; }
        public Action<Message>? RawInput { get; set; }
        protected override void WndProc(ref Message message)
        {
            const int WmLeftButtonUp = 0x0202;
            const int WmInput = 0x00FF;
            if (message.Msg == WmInput)
            {
                RawInput?.Invoke(message);
                base.WndProc(ref message);
                return;
            }
            if (message.Msg != WmLeftButtonUp)
            {
                base.WndProc(ref message);
                return;
            }
            ReleasingLeftButton = true;
            try { base.WndProc(ref message); }
            finally { ReleasingLeftButton = false; }
        }
        protected override void OnPaintBackground(PaintEventArgs e) { }
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MessageData
    {
        public IntPtr Window;
        public uint Message;
        public UIntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X, Y;
    }
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(out MessageData message, IntPtr window, uint min, uint max, uint remove);

    private readonly ProjectFile project;
    private readonly string? initialLevel;
    private readonly Viewport viewport = new() { Dock = DockStyle.Fill, BackColor = Color.Black };
    private readonly Panel sidebar = new() { Dock = DockStyle.Right, Width = 320, Visible = false, Padding = new Padding(12) };
    private readonly FlowLayoutPanel menu = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
    private readonly Label hud = new() { Dock = DockStyle.Bottom, Height = 30, ForeColor = Color.White, BackColor = Color.FromArgb(32, 36, 42), TextAlign = ContentAlignment.MiddleLeft };
    private readonly IPlayerMouseCapture mouseCapture;
    private readonly ISaveStore? saves;
    private readonly Stopwatch clock = new();
    private readonly ScreenPresentation presentation = new();
    private readonly HashSet<Keys> held = new();
    private readonly HashSet<Keys> blockedUntilRelease = new();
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
    // Unity PortalPlacement.cs:43-58: Gamepad.current.buttonSouth / buttonEast fire edges.
    private ushort previousGamepadButtons;
    private bool gamepadSouthHeld, gamepadEastHeld;
    private Point pendingPointerStart;
    private string menuSignature = "";
    internal bool StartupFailed { get; private set; }

    public PlayerForm(ProjectFile project, string? initialLevel, IPlayerMouseCapture? mouseCapture = null, ISaveStore? saves = null)
    {
        this.project = project; this.initialLevel = initialLevel;
        this.mouseCapture = mouseCapture ?? new RawInputMouseCapture(project.Data);
        this.saves = saves;
        viewport.RawInput = message => (this.mouseCapture as RawInputMouseCapture)?.OnRawInput(message);
        Text = project.Data.Name + " | LuoEngine";
        ClientSize = new Size(1280, 720);
        MinimumSize = new Size(640, 400);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        presentation.ReadClipboardText = () => DesktopClipboard.ReadText(Program.Log);
        presentation.WriteClipboardText = text => DesktopClipboard.WriteText(text, Program.Log);
        sidebar.Controls.Add(menu);
        Controls.Add(viewport); Controls.Add(sidebar); Controls.Add(hud);
        viewport.HandleDestroyed += (_, _) =>
        {
            pendingPointerTarget = -1;
            leftPointerDown = false;
            var previous = renderer;
            renderer = null;
            previous?.Dispose();
        };
        viewport.MouseCaptureChanged += (_, _) =>
        {
            // WinForms can release capture while dispatching the normal button-up message.
            if (!viewport.ReleasingLeftButton && !viewport.Capture)
            {
                pendingPointerTarget = -1;
                leftPointerDown = false;
            }
        };
        viewport.MouseMove += (_, e) =>
        {
            if (pendingPointerTarget >= 0 && PointerMovedTooFar(e.Location))
                pendingPointerTarget = -1;
            // MouseMove's Button can reflect global state rather than the queued
            // button messages. Track the press through the viewport's capture.
            if (leftPointerDown && pendingPointerScope == presentation.PointerScope &&
                PresentationUiActive && presentation.PointerDrag != null)
            {
                try { presentation.PointerDrag?.Invoke(PresentationPoint(e.Location)); }
                catch (Exception ex) { Fail(ex); }
            }
            else PresentationPointer(e.Location, false);
        };
        viewport.MouseDown += (_, e) =>
        {
            if (!menuInputActive && !PresentationUiActive &&
                e.Button is MouseButtons.Left or MouseButtons.Right or MouseButtons.Middle)
            {
                if (e.Button == MouseButtons.Left) leftMouseHeld = true;
                else if (e.Button == MouseButtons.Right) rightMouseHeld = true;
                else middleMouseHeld = true;
                pressed.Add(e.Button switch
                {
                    MouseButtons.Left => "MouseLeft",
                    MouseButtons.Right => "MouseRight",
                    _ => "MouseMiddle",
                });
                if (!captured) SampleMouse(true);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            pendingPointerTarget = -1;
            pendingPointerScope = presentation.PointerScope;
            leftPointerDown = PresentationUiActive;
            if (presentation.PointerClickOnRelease)
            {
                pendingPointerStart = e.Location;
                pendingPointerScope = presentation.PointerScope;
                pendingPointerTarget = PresentationTarget(e.Location);
                if (PresentationUiActive)
                {
                    try { presentation.PointerPress?.Invoke(PresentationPoint(e.Location)); }
                    catch (Exception ex) { pendingPointerTarget = -1; Fail(ex); }
                }
            }
            else PresentationPointer(e.Location, true);
        };
        viewport.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) leftMouseHeld = false;
            if (e.Button == MouseButtons.Right) rightMouseHeld = false;
            if (e.Button == MouseButtons.Middle) middleMouseHeld = false;
            if (e.Button != MouseButtons.Left) return;
            int target = pendingPointerTarget;
            pendingPointerTarget = -1;
            leftPointerDown = false;
            if (target >= 0 && pendingPointerScope == presentation.PointerScope &&
                !PointerMovedTooFar(e.Location) && PresentationTarget(e.Location) == target)
                PresentationPointer(e.Location, true);
        };
        viewport.Resize += (_, _) =>
        {
            if (renderer != null && display?.IsApplying != true && viewport.ClientSize.Width > 0 && viewport.ClientSize.Height > 0 && WindowState != FormWindowState.Minimized)
                try { renderer.Resize(viewport.ClientSize.Width, viewport.ClientSize.Height); } catch (Exception ex) { Fail(ex); }
        };
        Deactivate += (_, _) =>
        {
            pendingPointerTarget = -1;
            leftPointerDown = false;
            held.Clear(); blockedUntilRelease.Clear(); pressed.Clear(); mouseLook = Vector2.Zero;
            leftMouseHeld = rightMouseHeld = middleMouseHeld = false;
            ReleaseMouse();
        };
    }
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            display = new HostDisplayControl(this, ApplyRendererDisplay);
            session = new GameSession(project, initialLevel, saves, Program.Log, display);
            _ = viewport.Handle;
            rendererStarted = true;
            EnsureRenderer();
            presentation.MeasureText = (text, size, file, bold) => renderer!.MeasureText(text, size, file, bold, project.Root);
            presentation.MeasureTextSize = (text, size, file, family, bold) => renderer!.MeasureTextSize(text, size, file, family, bold, project.Root);
            clock.Start(); last = clock.Elapsed.TotalSeconds;
            Application.Idle += OnIdle;
        }
        catch (Exception ex) { StartupFailed = true; Fail(ex); }
    }
    private void EnsureRenderer()
    {
        if (!rendererStarted || renderer != null || !viewport.IsHandleCreated) return;
        renderer = new RendererBridge(viewport.Handle, Math.Max(1, viewport.ClientSize.Width), Math.Max(1, viewport.ClientSize.Height));
        renderer.VSync = display?.Current.VSync ?? true;
    }
    private void ApplyRendererDisplay(bool vsync)
    {
        EnsureRenderer();
        if (renderer == null) return;
        renderer.Resize(Math.Max(1, viewport.ClientSize.Width), Math.Max(1, viewport.ClientSize.Height));
        renderer.VSync = vsync;
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // WinForms treats Tab as a dialog key before OnKeyDown.
        if ((keyData == Keys.Tab || keyData == (Keys.Shift | Keys.Tab)) && presentation.Enabled && presentation.MenuVisible)
        {
            if (session?.Context.WeaponRingMenuOpen == true && keyData == Keys.Tab)
                return false;
            PresentationKey(keyData == Keys.Tab ? "Tab" : "Shift+Tab");
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (session != null)
            SetMenuInputMode(session.Context.Paused || session.Context.Overlay.Visible || session.Context.WeaponRingMenuOpen);
        if (blockedUntilRelease.Contains(e.KeyCode)) { e.Handled = true; return; }
        bool first = held.Add(e.KeyCode);
        string key = PresentationKeyName(e);
        bool repeatable = e.KeyCode is Keys.Back or Keys.Delete or Keys.Left or Keys.Right or Keys.Home or Keys.End;
        if ((first || repeatable) && !e.Alt && presentation.Enabled && presentation.MenuVisible &&
            e.KeyCode != Keys.Escape && PresentationKey(key))
        {
            e.Handled = e.SuppressKeyPress = true;
            return;
        }
        if (!first) return;
        if (e.KeyCode == Keys.Escape && session != null && (session.Context.Paused || session.Context.Overlay.Visible))
        {
            try { session.Command("pause"); } catch (Exception ex) { Fail(ex); }
            e.SuppressKeyPress = true;
            return;
        }
        pressed.Add(e.KeyCode.ToString());
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        held.Remove(e.KeyCode); blockedUntilRelease.Remove(e.KeyCode); base.OnKeyUp(e);
    }
    protected override void OnKeyPress(KeyPressEventArgs e)
    {
        if (presentation.Enabled && presentation.MenuVisible && !char.IsControl(e.KeyChar))
        {
            try { if (presentation.TextInput?.Invoke(e.KeyChar) == true) { e.Handled = true; return; } }
            catch (Exception ex) { Fail(ex); e.Handled = true; return; }
        }
        base.OnKeyPress(e);
    }
    private static string PresentationKeyName(KeyEventArgs e)
    {
        string key = e.KeyCode == Keys.Return ? "Enter" : e.KeyCode.ToString();
        bool editing = e.KeyCode is Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.Back or Keys.Delete;
        bool shortcut = e.Control && e.KeyCode is Keys.A or Keys.C or Keys.X or Keys.V;
        if (!editing && !shortcut) return key;
        return (e.Control ? "Ctrl+" : "") + (e.Shift && editing ? "Shift+" : "") + key;
    }

    private bool PresentationKey(string key)
    {
        try { return presentation.KeyDown?.Invoke(key) == true; }
        catch (Exception ex) { Fail(ex); return true; }
    }
    private System.Numerics.Vector2 PresentationPoint(Point point) =>
        new(point.X / (float)Math.Max(1, viewport.ClientSize.Width), point.Y / (float)Math.Max(1, viewport.ClientSize.Height));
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
    private bool PointerMovedTooFar(Point point)
    {
        double x = point.X - (double)pendingPointerStart.X;
        double y = point.Y - (double)pendingPointerStart.Y;
        return x * x + y * y >= PointerDragThreshold * PointerDragThreshold;
    }
    private int PresentationTarget(Point point)
    {
        if (!PresentationUiActive || !presentation.PointerClickOnRelease) return -1;
        try { return presentation.PointerTarget?.Invoke(PresentationPoint(point)) ?? -1; }
        catch (Exception ex) { Fail(ex); return -1; }
    }
    private void PresentationPointer(Point point, bool click)
    {
        if (!PresentationUiActive) return;
        try
        {
            var p = PresentationPoint(point);
            if (click) presentation.PointerClick?.Invoke(p);
            else presentation.PointerMove?.Invoke(p);
        }
        catch (Exception ex) { Fail(ex); }
    }
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (PresentationUiActive)
        {
            try { presentation.PointerWheel?.Invoke(PresentationPoint(viewport.PointToClient(PointToScreen(e.Location))), e.Delta); }
            catch (Exception ex) { Fail(ex); }
            return;
        }
        if (e.Delta > 0 && captured && session is { } game &&
            !game.Context.Paused && !game.Context.Overlay.Visible)
            pressed.Add("WheelUp");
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

    private bool GameplayHeld(Keys key) => !menuInputActive && held.Contains(key) && !blockedUntilRelease.Contains(key);
    private bool Down(Keys a, Keys b) => GameplayHeld(a) || GameplayHeld(b);
    private void SampleMouse(bool shouldCapture)
    {
        if (!shouldCapture) { ReleaseMouse(); return; }
        if (!captured)
        {
            mouseCapture.Begin(viewport);
            captured = true;
            return;
        }
        mouseLook += mouseCapture.Read(viewport);
    }

    private void ReleaseMouse()
    {
        if (!captured) return;
        captured = false;
        try { mouseCapture.End(); }
        finally { mouseLook = Vector2.Zero; }
    }
    private InputState TakeInput(Vector2? lookOverride = null)
    {
        var move = new Vector2((Down(Keys.D, Keys.Right) ? 1 : 0) - (Down(Keys.A, Keys.Left) ? 1 : 0),
                               (Down(Keys.W, Keys.Up) ? 1 : 0) - (Down(Keys.S, Keys.Down) ? 1 : 0));
        var input = new InputState
        {
            Move = move, Look = menuInputActive ? Vector2.Zero : (lookOverride ?? mouseLook),
            JumpPressed = !menuInputActive && pressed.Contains(nameof(Keys.Space)),
            JumpHeld = GameplayHeld(Keys.Space), Crouch = GameplayHeld(Keys.ControlKey) || GameplayHeld(Keys.C),
            Sprint = GameplayHeld(Keys.ShiftKey),
            PrimaryFirePressed = (pressed.Contains("MouseLeft") || pressed.Contains("GamepadSouth")) &&
                (!menuInputActive || session?.Context.WeaponRingMenuOpen == true),
            SecondaryFirePressed = !menuInputActive && (pressed.Contains("MouseRight") || pressed.Contains("GamepadEast")),
            PrimaryFireHeld = !menuInputActive && (leftMouseHeld || gamepadSouthHeld),
            SecondaryFireHeld = !menuInputActive && (rightMouseHeld || gamepadEastHeld),
            AlternateFireHeld = !menuInputActive && middleMouseHeld,
            MoveLeftHeld = Down(Keys.A, Keys.Left), MoveRightHeld = Down(Keys.D, Keys.Right),
            MoveForwardHeld = Down(Keys.W, Keys.Up), MoveBackHeld = Down(Keys.S, Keys.Down),
            Pressed = new HashSet<string>(pressed, StringComparer.Ordinal),
            Held = new HashSet<string>(held.Where(key => GameplayHeld(key)).Select(key => key.ToString()), StringComparer.Ordinal)
        };
        pressed.Clear();
        if (lookOverride is null) mouseLook = Vector2.Zero;
        return input;
    }
    private void OnIdle(object? sender, EventArgs e)
    {
        while (!IsDisposed && !Disposing && !PeekMessage(out _, IntPtr.Zero, 0, 0, 0))
        {
            if (failed || session == null) return;
            long frameStart = Stopwatch.GetTimestamp();
            try
            {
                EnsureRenderer();
                if (renderer == null) return;
                Frame();
            }
            catch (Exception ex) { Fail(ex); return; }
            if (!IsDisposed) FramePacer.Wait(frameStart, display?.Current.FrameRateLimit ?? -1);
        }
    }
    private void Frame()
    {
        var game = session!;
        double now = clock.Elapsed.TotalSeconds;
        double elapsed = Math.Clamp(now - last, 0, .1);
        last = now;
        if (!ContainsFocus || WindowState == FormWindowState.Minimized)
        {
            ReleaseMouse(); accumulator = 0; Thread.Sleep(12); return;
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
            if (steps > 0)
            {
                // Spread this frame's accumulated look across every tick it runs,
                // otherwise tick 1 swallows the whole delta and the rest get zero.
                Vector2 lookPerStep = mouseLook / steps;
                for (int i = 0; i < steps; i++)
                {
                    game.FixedUpdate(TakeInput(lookPerStep), (float)step);
                    accumulator -= step;
                    if (game.Context.Paused || game.ExitRequested) { accumulator = 0; break; }
                }
                mouseLook = Vector2.Zero;
            }
        }
        presentation.Reset();
        presentation.Width = Math.Max(1, viewport.ClientSize.Width);
        presentation.Height = Math.Max(1, viewport.ClientSize.Height);
        game.Context.Presentation = presentation;
        game.Update((float)elapsed);
        CancelPointerIfInactive();
        if (game.ApplyPendingLevel())
        {
            pendingPointerTarget = -1;
            accumulator = 0; pressed.Clear(); mouseLook = Vector2.Zero;
            menuSignature = "";
        }
        if (game.TakeLoadError() is { } loadError)
        {
            accumulator = 0; pressed.Clear(); mouseLook = Vector2.Zero;
            ReleaseMouse();
            MessageBox.Show(this, loadError, "LuoEngine", MessageBoxButtons.OK, MessageBoxIcon.Error);
            last = clock.Elapsed.TotalSeconds;
        }
        if (game.ExitRequested) { Close(); return; }
        UpdateUi(game.Context);
        renderer!.Render(game.Context, game.Project.Root);
    }
    private void UpdateUi(GameContext ctx)
    {
        string title = ctx.Level.Id == project.Data.EntryLevel || string.IsNullOrWhiteSpace(ctx.Level.Name)
            ? project.Data.Name + " | LuoEngine"
            : project.Data.Name + " | " + ctx.Level.Name + " | LuoEngine";
        if (Text != title) Text = title;
        if (presentation.Enabled)
        {
            sidebar.Visible = false;
            hud.Visible = false;
            menuSignature = "";
            return;
        }
        hud.Visible = true;
        string status = string.Join("    ", ctx.HudLines);
        if (hud.Text != status) hud.Text = status;
        var overlay = ctx.Overlay;
        if (sidebar.Visible != overlay.Visible) sidebar.Visible = overlay.Visible;
        if (!overlay.Visible) { menuSignature = ""; return; }
        string signature = overlay.Title + "\n" + string.Join("\n", overlay.Lines) + "\n--\n" +
            string.Join("\n", overlay.Buttons.Select(b => b.Text));
        if (signature == menuSignature) return;
        menuSignature = signature;
        menu.SuspendLayout();
        try
        {
            foreach (Control child in menu.Controls.Cast<Control>().ToArray()) child.Dispose();
            menu.Controls.Clear();
            menu.Controls.Add(new Label { Text = overlay.Title, AutoSize = true, Font = new Font(Font.FontFamily, 13, FontStyle.Bold), Margin = new Padding(3, 8, 3, 8) });
            foreach (string line in overlay.Lines)
                menu.Controls.Add(new Label { Text = line, AutoSize = true, MaximumSize = new Size(280, 0) });
            for (int i = 0; i < overlay.Buttons.Count; i++)
            {
                int index = i;
                var button = new Button { Text = overlay.Buttons[i].Text, Width = 275, Height = 32, TextAlign = ContentAlignment.MiddleLeft };
                button.Click += (_, _) =>
                {
                    try
                    {
                        var buttons = session!.Context.Overlay.Buttons;
                        if (index < buttons.Count) buttons[index].Action();
                    }
                    catch (Exception ex) { Fail(ex); }
                };
                menu.Controls.Add(button);
            }
        }
        finally { menu.ResumeLayout(); }
    }
    // Unity PortalPlacement.cs:43-58 reads Gamepad.current.buttonSouth/buttonEast.wasPressedThisFrame.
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
        MessageBox.Show(this, ex.Message, "LuoEngine", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Close();
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        Application.Idle -= OnIdle;
        ReleaseMouse();
        rendererStarted = false;
        var oldRenderer = renderer; renderer = null;
        try { session?.Dispose(); }
        finally { display?.Dispose(); oldRenderer?.Dispose(); }
        base.OnFormClosed(e);
    }
}


