using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;
using LUO.Game;
using LUO.Game.Gameplay;

internal static class Program
{
    private const int Width = 1280, Height = 720;
    private sealed class MemorySaves : ISaveStore
    {
        private readonly Dictionary<string, string> data = new();
        public T? Read<T>(string key) => data.TryGetValue(key, out var s) ? JsonSerializer.Deserialize<T>(s, LuoJson.Options) : default;
        public void Write<T>(string key, T value) => data[key] = JsonSerializer.Serialize(value, LuoJson.Options);
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint CreateWindowExW(uint ex, string cls, string title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Arm(nint renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Read(nint renderer, uint target, nint data, nuint capacity);
    private static T Field<T>(object instance, string name) =>
        (T)(instance.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(instance)
            ?? throw new MissingFieldException(name));
    private static uint Crc(ReadOnlySpan<byte> bytes, uint crc = 0xffffffff)
    {
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0u);
        }
        return crc;
    }
    private static void Chunk(Stream file, string name, byte[] data)
    {
        Span<byte> word = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(word, (uint)data.Length); file.Write(word);
        byte[] tag = Encoding.ASCII.GetBytes(name); file.Write(tag); file.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(word, ~Crc(data, Crc(tag))); file.Write(word);
    }
    private static void WritePng(string path, byte[] pixels)
    {
        using var file = File.Create(path);
        file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), Height);
        header[8] = 8; header[9] = 6; Chunk(file, "IHDR", header);
        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Fastest, true))
            for (int y = 0; y < Height; y++) { z.WriteByte(0); z.Write(pixels, y * Width * 4, Width * 4); }
        Chunk(file, "IDAT", compressed.ToArray()); Chunk(file, "IEND", []);
    }
    private static int Main(string[] args)
    {
        bool menusOnly = args.Length == 4 && args[3] == "--menus-only";
        if (args.Length != 3 && !menusOnly) { Console.Error.WriteLine("ScreenCapture <project> <capture-native> <new-output-directory> [--menus-only]"); return 2; }
        nint window = 0;
        try
        {
            var project = ProjectFile.Open(Path.GetFullPath(args[0]));
            string output = Path.GetFullPath(args[2]);
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                throw new IOException("Output must be empty.");
            Directory.CreateDirectory(output);
            nint native = NativeLibrary.Load(Path.GetFullPath(args[1]));
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,
                (name, _, _) => name == "LuoNative" ? native : 0);
            var arm = Marshal.GetDelegateForFunctionPointer<Arm>(NativeLibrary.GetExport(native, "LuoCaptureArmMainReadback"));
            var read = Marshal.GetDelegateForFunctionPointer<Read>(NativeLibrary.GetExport(native, "LuoCaptureReadback"));
            window = CreateWindowExW(0, "STATIC", "Luo screen capture", 0x00cf0000, 0, 0, Width, Height, 0, 0, 0, 0);
            if (window == 0) throw new InvalidOperationException("Hidden window creation failed.");
            Environment.SetEnvironmentVariable("LUO_SHADER_PATH",
                Path.GetFullPath(Path.Combine(project.Root, "..", "..", "Engine", "Shaders", "Lit.hlsl")));
            var saves = new MemorySaves();
            saves.Write("luo.settings.v1", new GameSettings { MasterVolume = 0, UiVolume = 0, EffectsVolume = 0, MusicVolume = 0, AntialiasingMode = menusOnly ? SceneAntialiasingMode.Off : null, MsaaSamples = menusOnly ? 2 : 0 });
            using var game = new GameSession(project, saves: saves, log: _ => { });
            using var bridge = new RendererBridge(window, Width, Height);
            var module = Field<LuoGameModule>(game, "module");
            List<object> referenceCases = [];
            float Measure(string text, float size) => bridge.MeasureText(text, size, MenuArtwork.RegularFont, false, project.Root);
            object Row(string label, string? value, bool enabled, bool accent, bool slider = false, float fraction = 0, bool adjustable = false) =>
                new { label, value, enabled, accent, slider, fraction, adjustable };
            object Footer(string label, string? key, bool enabled, bool accent) => new { label, key, enabled, accent };
            void RecordCatalog()
            {
                var c = module.BuildCatalogBrowserView(Measure) ?? throw new InvalidOperationException("Missing catalog view.");
                int tab = module.Browser.Categories.ToList().FindIndex(x => x.Id == module.Browser.Category?.Id);
                string code = string.IsNullOrWhiteSpace(c.Search)
                    ? $"{Math.Max(0, tab) + 1:00} / {module.Browser.Categories.Count:00}  ·  {module.Browser.MatchCount}"
                    : $"SEARCH / {module.Browser.MatchCount}";
                referenceCases.Add(new { name = "chapters", title = "关卡选择", code, catalog = true,
                    tabs = c.Categories.Select(x => x.Label), selectedTab = tab,
                    rows = c.Levels.Select(x => Row(x.Label, x.Value, x.CanEnter, x.Selected)),
                    footer = c.Footer.Select(x => Footer(x.Label, x.Key, x.Enabled, x.Action == CatalogFooterAction.Start)),
                    previewTitle = c.PreviewTitle, previewBody = c.PreviewBody,
                    placeholder = c.Preview.ShowPlaceholder, placeholderText = c.Preview.PlaceholderText,
                    hasSearch = true, search = c.Search, searchPlaceholder = c.SearchPlaceholder });
            }
            void RecordSecondary()
            {
                var s = module.BuildSecondaryMenuView(Measure) ?? throw new InvalidOperationException("Missing settings view.");
                referenceCases.Add(new { name = "settings", title = s.Title, code = s.Code, catalog = false,
                    tabs = s.Tabs.Select(x => x.Label), selectedTab = s.Tabs.ToList().FindIndex(x => x.Active),
                    rows = s.Rows.Select(x => Row(x.Item.Label, x.Item.Value, x.Item.Enabled, x.Item.Accent,
                        x.Item.Slider.HasValue, x.Item.Slider ?? 0, x.Item.Adjustable)),
                    footer = s.Footer.Select(x => Footer(x.Item.Label, x.Item.Key, x.Item.Enabled, x.Item.Accent)),
                    previewTitle = s.Preview.Title, previewBody = s.Preview.Body,
                    placeholder = false, placeholderText = "", hasSearch = s.Search != null,
                    search = s.Search?.Value ?? "", searchPlaceholder = s.Search?.Placeholder ?? "" });
            }
            nint handle = Field<nint>(Field<Renderer>(bridge, "renderer"), "handle");
            var presentation = new ScreenPresentation { Width = Width, Height = Height,
                MeasureText = (text, size, file, bold) => bridge.MeasureText(text, size, file, bold, project.Root),
                MeasureTextSize = (text, size, file, family, bold) => bridge.MeasureTextSize(text, size, file, family, bold, project.Root) };
            void Update(float dt = 0)
            {
                presentation.Reset(); game.Context.Presentation = presentation; game.Update(dt);
            }
            byte[] Capture(string name)
            {
                if (arm(handle) != 1) throw new InvalidOperationException("Arm failed.");
                bridge.Render(game.Context, project.Root);
                byte[] pixels = new byte[Width * Height * 4];
                unsafe { fixed (byte* p = pixels)
                    if (read(handle, 0, (nint)p, (nuint)pixels.Length) != 1)
                        throw new InvalidOperationException("Readback failed."); }
                WritePng(Path.Combine(output, name + ".png"), pixels);
                Console.WriteLine("Captured " + name);
                return pixels;
            }
            Update(.3f); Capture("home");
            if (!module.ActivateHomeMenu(game.Context, 5)) throw new InvalidOperationException("About did not open.");
            Update(); Capture("about");
            if (!module.ActivateSecondaryMenuAction(game.Context, SecondaryMenuAction.Back))
                throw new InvalidOperationException("About did not close.");
            Update();
            if (!module.ActivateHomeMenu(game.Context, 6)) throw new InvalidOperationException("Confirmation did not open.");
            Update(); Capture("confirmation");
            if (!presentation.KeyDown!("Enter")) throw new InvalidOperationException("Confirmation did not cancel.");
            Update();
            game.Context.RequestLevel("missing-level");
            if (game.ApplyPendingLevel() || game.TakeLoadError() != null) throw new InvalidOperationException("Load failure was not handled by the game.");
            Update(); Capture("load-error");
            var mainMenuText = game.Context.Rendering.Main.ScreenTexts.Single(t => t.Text == "返回主菜单").Rect;
            var mainMenuRect = MenuArtwork.StageRect(MenuArtwork.FitStage(Width, Height), new(
                mainMenuText.X * MenuArtwork.DesignWidth, mainMenuText.Y * MenuArtwork.DesignHeight,
                mainMenuText.Z * MenuArtwork.DesignWidth, mainMenuText.W * MenuArtwork.DesignHeight));
            presentation.PointerClick!(new(mainMenuRect.X + mainMenuRect.Z / 2, mainMenuRect.Y + mainMenuRect.W / 2));
            Update();
            var homeRow = MenuArtwork.StageRect(MenuArtwork.FitStage(Width, Height), module.HomeMenu.Row(1));
            presentation.PointerClick!(new(homeRow.X + homeRow.Z * .5f, homeRow.Y + homeRow.W * .5f));
            Update(); Capture("chapters"); RecordCatalog();
            game.Command("pause"); Update(.3f);
            presentation.KeyDown!("Down"); presentation.KeyDown!("Down"); presentation.KeyDown!("Down");
            presentation.KeyDown!("Enter"); Update(); Capture("settings"); RecordSecondary();
            if (menusOnly)
            {
                File.WriteAllText(Path.Combine(output, "reference-input.json"), JsonSerializer.Serialize(
                    new { cases = referenceCases }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }));
                return 0;
            }
            if (!module.ActivateSecondaryMenuAction(game.Context, SecondaryMenuAction.SettingsFxaa) ||
                !module.FocusSecondaryMenu(new(SecondaryMenuRegion.Choice, 3)) ||
                !module.ActivateSecondaryMenuFocus(game.Context))
                throw new InvalidOperationException("TAA selection failed.");
            Update();
            var preview = module.BuildSecondaryMenuView(Measure);
            if (preview?.ShowTaaComparison != true || presentation.PointerDrag == null)
                throw new InvalidOperationException("TAA preview is unavailable.");
            byte[] initial = Capture("taa-preview-initial");
            var stage = MenuArtwork.FitStage(Width, Height);
            var bounds = MenuArtwork.StageRect(stage, TaaPreviewLayout.Bounds);
            presentation.PointerClick!(new(bounds.X + bounds.Z * .8f, bounds.Y + bounds.W * .7f));
            presentation.PointerDrag!(new(bounds.X + bounds.Z * .9f, bounds.Y + bounds.W * .7f));
            Update();
            byte[] moved = Capture("taa-preview-moved");
            int changed = 0;
            for (int y = (int)(bounds.Y * Height); y < (int)((bounds.Y + bounds.W) * Height); y++)
                for (int x = (int)(bounds.X * Width); x < (int)((bounds.X + bounds.Z) * Width); x++)
                {
                    int i = (y * Width + x) * 4;
                    if (Math.Max(Math.Abs(initial[i] - moved[i]), Math.Max(Math.Abs(initial[i + 1] - moved[i + 1]),
                        Math.Abs(initial[i + 2] - moved[i + 2]))) > 8) changed++;
                }
            if (changed < 1000) throw new InvalidOperationException("TAA preview split did not affect GPU pixels: " + changed);
            Console.WriteLine("TAA preview changed pixels over 8: " + changed);
            File.WriteAllText(Path.Combine(output, "reference-input.json"), JsonSerializer.Serialize(
                new { cases = referenceCases }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true }));
            game.Context.RequestLevel(LuoGameModule.MenuLevel);
            if (!game.ApplyPendingLevel()) throw new InvalidOperationException("Could not return to the LUO menu.");
            Update();
            var chapterRow = MenuArtwork.StageRect(stage, new HomeMenuPresentation().Row(1));
            presentation.PointerClick!(new(chapterRow.X + chapterRow.Z / 2, chapterRow.Y + chapterRow.W / 2));
            Update();
            var search = MenuArtwork.StageRect(stage, CatalogBrowserView.SearchRect);
            presentation.PointerClick!(new(search.X + search.Z / 2, search.Y + search.W / 2));
            foreach (char c in "传送门实验场")
                if (presentation.TextInput?.Invoke(c) != true) throw new InvalidOperationException("Demo search input failed.");
            Update(); Capture("portal-demo-catalog");
            var startText = game.Context.Rendering.Main.ScreenTexts.Single(t => t.Text == "开始游戏").Rect;
            var startRect = MenuArtwork.StageRect(stage, new(startText.X * MenuArtwork.DesignWidth,
                startText.Y * MenuArtwork.DesignHeight, startText.Z * MenuArtwork.DesignWidth, startText.W * MenuArtwork.DesignHeight));
            presentation.PointerClick!(new(startRect.X + startRect.Z / 2, startRect.Y + startRect.W / 2));
            if (!game.ApplyPendingLevel() || game.Context.Level.Id != LuoGameModule.PortalLabLevel || game.Context.Rendering.Views.Count != 6)
                throw new InvalidOperationException("Portal demo did not start from LUO.");
            Update(); Capture("portal-demo-entry");
            var character = game.Context.Level.Objects.Single(o => o.Id == 60);
            float characterStart = character.Position.X;
            for (int tick = 0; tick < 64; tick++) game.FixedUpdate(new InputState(), 1f / 128);
            if (character.Position.X - characterStart < .035f) throw new InvalidOperationException("Portal character did not move.");
            Update(); byte[] visibleCharacter = Capture("portal-demo-character-moving");
            game.Command("sm_hide");
            if (game.Context.Level.Objects.Any(o => o.Name.StartsWith(character.Name + " ", StringComparison.Ordinal) && o.Visible))
                throw new InvalidOperationException("Character remained visible.");
            Update(4.1f); byte[] hiddenCharacter = Capture("portal-demo-character-hidden");
            game.Command("sm_hide");
            Update(4.1f); byte[] restoredCharacter = Capture("portal-demo-character-restored");
            int changedPixels = 0;
            for (int y = 340; y <= 505; y++)
                for (int x = 550; x <= 610; x++)
                {
                    int i = (y * Width + x) * 4;
                    if (visibleCharacter[i] != hiddenCharacter[i] ||
                        visibleCharacter[i + 1] != hiddenCharacter[i + 1] ||
                        visibleCharacter[i + 2] != hiddenCharacter[i + 2]) changedPixels++;
                }
            if (changedPixels < 1000 || !visibleCharacter.SequenceEqual(restoredCharacter))
                throw new InvalidOperationException($"Character GPU visibility mismatch: {changedPixels} changed pixels.");
            Console.WriteLine($"Portal character visibility: {changedPixels} changed pixels, restored frame matches.");
            bool crossed = false;
            for (int tick = 0; tick < 700 && !game.Context.Paused; tick++)
            {
                game.FixedUpdate(new InputState { Move = new(0, 1) }, 1f / 128);
                Update(1f / 128);
                if (game.Context.Camera.Position.X > 9)
                {
                    crossed = true;
                    Capture("portal-demo-exit");
                    Console.WriteLine("Portal demo crossed at tick " + tick);
                    break;
                }
            }
            if (!crossed) throw new InvalidOperationException("Portal demo traversal did not complete.");
            game.Context.RequestLevel(LuoGameModule.MenuLevel);
            if (!game.ApplyPendingLevel()) throw new InvalidOperationException("Could not return to the LUO menu.");
            Update();
            presentation.PointerClick!(new(chapterRow.X + chapterRow.Z / 2, chapterRow.Y + chapterRow.W / 2));
            Update(); Capture("first-level-catalog");
            var firstModule = Field<LuoGameModule>(game, "module");
            if (firstModule.Browser.Selected?.Level.Id != LuoGameModule.FirstLevel)
                throw new InvalidOperationException("First level was not selected.");
            var firstStart = game.Context.Rendering.Main.ScreenTexts.Single(t => t.Text == "开始游戏").Rect;
            var firstButton = MenuArtwork.StageRect(stage, new(firstStart.X * MenuArtwork.DesignWidth,
                firstStart.Y * MenuArtwork.DesignHeight, firstStart.Z * MenuArtwork.DesignWidth,
                firstStart.W * MenuArtwork.DesignHeight));
            presentation.PointerClick!(new(firstButton.X + firstButton.Z / 2, firstButton.Y + firstButton.W / 2));
            if (!game.ApplyPendingLevel() || game.Context.Level.Id != LuoGameModule.FirstLevel)
                throw new InvalidOperationException("First level did not start.");
            Update(); Capture("first-level-spawn");
            // Inspect the exported material from a fixed camera without moving the player.
            var cube = game.Context.Level.Objects.Single(o => o.Name == "Cube (3)");
            var camera = game.Context.Camera;
            Vector3 oldPosition = camera.Position;
            Quaternion oldRotation = camera.Rotation;
            Vector4 originalColor = cube.Material.BaseColor;
            if (cube.Properties.GetValueOrDefault("materialStatus") != "resolved-urp-package" ||
                MathF.Abs(originalColor.X - .21404114f) > .00001f)
                throw new InvalidOperationException("First-level URP Lit material was not imported.");
            try
            {
                camera.Position = cube.Position - Vector3.UnitZ * 3;
                camera.Rotation = Quaternion.Identity;
                byte[] imported = Capture("first-level-lit-imported");
                cube.Material.BaseColor = new Vector4(.5f, .5f, .5f, 1);
                byte[] fallback = Capture("first-level-lit-fallback");
                cube.Material.BaseColor = originalColor;
                byte[] restored = Capture("first-level-lit-restored");
                int materialChangedPixels = 0;
                for (int y = 260; y < 460; y++)
                    for (int x = 540; x < 740; x++)
                    {
                        int i = (y * Width + x) * 4;
                        if (imported[i] != fallback[i] || imported[i + 1] != fallback[i + 1] ||
                            imported[i + 2] != fallback[i + 2]) materialChangedPixels++;
                    }
                if (materialChangedPixels < 1000 || !imported.SequenceEqual(restored))
                    throw new InvalidOperationException($"First-level material GPU comparison failed: {materialChangedPixels} pixels.");
                Console.WriteLine($"First-level URP Lit GPU comparison: {materialChangedPixels} changed pixels, restored frame matches.");
            }
            finally
            {
                camera.Position = oldPosition;
                camera.Rotation = oldRotation;
                cube.Material.BaseColor = originalColor;
            }

            for (int tick = 0; tick < 64; tick++)
                game.FixedUpdate(new InputState { Move = new(0, 1) }, 1f / 128);
            Update(.5f); Capture("first-level-move");
            game.Command("pause"); Update(); Capture("first-level-pause");
            game.Command("restart");
            if (!game.ApplyPendingLevel()) throw new InvalidOperationException("First level restart failed.");
            Console.WriteLine("First level menu, movement, pause and restart captured.");
            foreach (string id in new[] { "test.coordinate.start", "test.coordinate.checkpoint", "test.progress.finish" })
            {
                game.Context.RequestLevel(id);
                if (!game.ApplyPendingLevel()) throw new InvalidOperationException(game.TakeLoadError());
                Update(); Capture(id.Replace('.', '-'));
            }
            // Layout-only capture with authored text. Trigger and audio behavior are tested separately.
            var dialogueModule = Field<LuoGameModule>(game, "module");
            if (!dialogueModule.Dialogue.Start(uint.MaxValue, new SelfDialogueDefinition
                { AnimateText = false, Lines = [new() { Text = "Welcome to the scene." }] }))
                throw new InvalidOperationException("Dialogue layout did not start.");
            Update(); Capture("self-dialogue-layout");
            dialogueModule.Dialogue.Stop();
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (window != 0) DestroyWindow(window); }
    }
}
