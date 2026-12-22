using System.Drawing;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;
using LUO.Game;
using LUO.Game.Gameplay;

namespace WindowInputProbe;

internal sealed record State(long Tick, float X, float Y, float Z, float VX, float VY, float VZ,
    float QX, float QY, float QZ, float QW, bool Grounded, int Jumps, int Crossings,
    bool Paused, bool Focus, bool Captured, string Screen = "", int HomeFocus = -1,
    string Selected = "", string Level = "", int MenuFocus = -1, string[]? Buttons = null,
    string BrowserRegion = "", int BrowserIndex = -1, int Generation = 0, string SecondaryRegion = "", int SecondaryIndex = -1, int SavedScale = 0, string DraftScale = "", string SelectedNumber = "", string SelectedName = "", string MovementMode = "", bool FirstProfileMatches = false,
    float CameraFov = 0, float CameraNear = 0, float CameraFar = 0,
    int SavedUpscaling = -1, int DraftUpscaling = -1, int RenderUpscaling = -1,
    int SavedAntialiasing = -1, int DraftAntialiasing = -1, int RenderAntialiasing = -1,
    string SettingsTab = "", string SecondaryPreview = "");

// Only this adapter differs from the production cursor path. Mouse messages are
// delivered to the real viewport on the private desktop, and the normal host
// consumes the resulting look delta in its fixed-step loop.
internal sealed class MessageMouseCapture : IPlayerMouseCapture
{
    private Control? control;
    private Point? previous;
    private Vector2 pending;
    public bool Active => control != null;
    private void Move(object? sender, MouseEventArgs e)
    {
        if (previous is { } p) pending += new Vector2(e.X - p.X, e.Y - p.Y) * .0022f;
        previous = e.Location;
    }
    public void Begin(Control viewport)
    {
        if (control != null) throw new InvalidOperationException("Mouse capture already active.");
        control = viewport; previous = null; pending = Vector2.Zero;
        control.MouseMove += Move;
    }
    public Vector2 Read(Control viewport) { var value = pending; pending = Vector2.Zero; return value; }
    public void End()
    {
        if (control != null) control.MouseMove -= Move;
        control = null; previous = null; pending = Vector2.Zero;
    }
}

internal static class Child
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Arm(nint renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Read(nint renderer, uint target, nint data, nuint size);
    private static T Field<T>(object obj, string name) =>
        (T)(obj.GetType().GetField(name, Private)?.GetValue(obj)
            ?? throw new MissingFieldException(obj.GetType().FullName, name));

    public static int Run(string projectPath, string shaderPath, string capturePath, string output, string level)
    {
        try
        {
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH", shaderPath);
            nint native = NativeLibrary.Load(capturePath);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly, (name, _, _) => name == "LuoNative" ? native : 0);
            var arm = Marshal.GetDelegateForFunctionPointer<Arm>(NativeLibrary.GetExport(native, "LuoCaptureArmMainReadback"));
            var read = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(native, "LuoCaptureReadback"));
            ApplicationConfiguration.Initialize();
            var mouse = new MessageMouseCapture();
            var project = ProjectFile.Open(projectPath);
            var saves = new SaveStore(project.Data.ProjectId, Path.Combine(Path.GetDirectoryName(output)!, "probe-saves"));
            using var form = new PlayerForm(project, level, mouse, saves);
            var firstProfile = ScenePlayerProfile.FirstLevelDefaults();
            using var timer = new System.Windows.Forms.Timer { Interval = 80 };
            LuoGameModule? observed = null;
            int crossings = 0;
            int generation = 0;
            string? pending = null;
            FrameImage? capturedFrame = null;
            Exception? captureError = null;
            var handled = new HashSet<string>(StringComparer.Ordinal);
            timer.Tick += (_, _) =>
            {
                try
                {
                    var session = Field<GameSession>(form, "session");
                    var game = Field<LuoGameModule>(session, "module");
                    if (!ReferenceEquals(observed, game))
                    {
                        observed = game;
                        generation++;
                        game.Event += e => { if (e.Kind == "portal-traversal") crossings++; };
                    }
                    var secondary = game.BuildSecondaryMenuView((text, size) => text.Length * size * .6f);
                    var draft = (GameSettings?)typeof(LuoGameModule).GetField("settingsDraft", Private)?.GetValue(game);
                    var player = game.Player;
                    var p = player?.Feet ?? Vector3.Zero; var v = player?.Velocity ?? Vector3.Zero;
                    var q = player?.ViewRotation ?? Quaternion.Identity;
                    var state = new State(player?.Tick ?? 0, p.X, p.Y, p.Z, v.X, v.Y, v.Z,
                        q.X, q.Y, q.Z, q.W, player?.Grounded ?? false, player?.JumpCount ?? 0, crossings,
                        session.Context.Paused, form.ContainsFocus, mouse.Active,
                        Field<object>(game, "screen").ToString()!, game.HomeMenu.FocusedIndex,
                        game.Browser.Selected?.Level.Id ?? "", session.Context.Level.Id,
                        Field<int>(game, "presentationFocus"), session.Context.Overlay.Buttons.Select(b => b.Text).ToArray(),
                        game.Browser.FocusRegion.ToString(), game.Browser.FocusIndex, generation,
                        secondary?.Focus.Region.ToString() ?? "", secondary?.Focus.Index ?? -1, game.Settings.RenderScalePercent,
                        secondary?.Rows.FirstOrDefault(r => r.Item.Action == SecondaryMenuAction.SettingsRenderScale)?.Item.Value ?? "",
                        game.Browser.Selected?.Level.Number ?? "", game.Browser.Selected?.Level.NameZh ?? "",
                        player?.Mode.ToString() ?? "", session.Context.Level.Id == "luo.first-level" &&
                            ScenePlayerProfile.From(game.Settings) == firstProfile,
                        session.Context.Camera.VerticalFov, session.Context.Camera.Near, session.Context.Camera.Far,
                        game.Settings.UpscalingMode, draft?.UpscalingMode ?? -1, (int)session.Context.Rendering.Upscaling,
                        (int?)game.Settings.AntialiasingMode ?? -1, (int?)draft?.AntialiasingMode ?? -1,
                        (int?)session.Context.Rendering.PostProcess?.Antialiasing ?? -1,
                        Field<SettingsMenuTab>(game, "settingsTab").ToString(), secondary?.Preview.Body ?? "");
                    string json = JsonSerializer.Serialize(state);
                    File.AppendAllText(Path.Combine(output, "trace.jsonl"), json + Environment.NewLine);
                    string statePath = Path.Combine(output, "state.json");
                    File.WriteAllText(statePath + ".tmp", json);
                    try { File.Move(statePath + ".tmp", statePath, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }

                    var bridge = Field<RendererBridge>(form, "renderer");
                    var renderer = Field<Renderer>(bridge, "renderer");
                    nint handle = Field<nint>(renderer, "handle");
                    var viewport = Field<Control>(form, "viewport");
                    if (pending != null)
                    {
                        if (captureError != null) throw new InvalidOperationException("Production capture failed.", captureError);
                        if (capturedFrame == null) return;
                        int w = viewport.ClientSize.Width, h = viewport.ClientSize.Height;
                        if (capturedFrame.Width != w || capturedFrame.Height != h)
                            throw new InvalidOperationException("Capture dimensions changed.");
                        byte[] pixels = new byte[checked(w * h * 4)];
                        var buffer = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                        try
                        {
                            if (read(handle, 0, buffer.AddrOfPinnedObject(), (nuint)pixels.Length) != 1)
                                throw new InvalidOperationException("Main view readback failed.");
                        }
                        finally { buffer.Free(); }
                        var actual = capturedFrame.Rgba.Span;
                        for (int i=0;i<pixels.Length;i+=4)
                            if (actual[i]!=pixels[i] || actual[i+1]!=pixels[i+1] || actual[i+2]!=pixels[i+2] || actual[i+3]!=255)
                                throw new InvalidOperationException("Production and reference capture pixels differ.");
                        string path = Path.Combine(output, pending + ".png");
                        using (var stream = File.Create(path + ".tmp")) capturedFrame.WritePng(stream);
                        File.Move(path + ".tmp", path);
                        capturedFrame = null;
                        pending = null;
                    }
                    else
                    {
                        string? request = Directory.EnumerateFiles(output, "*.request")
                            .FirstOrDefault(p => !handled.Contains(p));
                        if (request != null)
                        {
                            handled.Add(request);
                            pending = Path.GetFileNameWithoutExtension(request);
                            if (arm(handle) != 1) throw new InvalidOperationException("Could not arm capture.");
                            captureError = null;
                            session.Context.FrameCaptures.Request(frame => capturedFrame = frame, error => captureError = error);
                        }
                    }
                }
                catch (Exception ex)
                {
                    File.WriteAllText(Path.Combine(output, "child-error.log"), ex.ToString());
                    timer.Stop(); form.Close();
                }
            };
            form.FormClosing += (_, _) => timer.Stop();
            timer.Start();
            Application.Run(form);
            return File.Exists(Path.Combine(output, "child-error.log")) ? 1 : 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "child-error.log"), ex.ToString());
            return 1;
        }
    }
}



