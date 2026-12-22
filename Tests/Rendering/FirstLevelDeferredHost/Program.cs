using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Luo.Engine;
using Luo.Rendering;
using Luo.Runtime;
using LuoPlayer;

internal static class Program
{
    const int Width = 640, Height = 360;
    sealed class Saves : ISaveStore
    {
        public T? Read<T>(string key) => default;
        public void Write<T>(string key, T value) { }
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)] static extern bool DestroyWindow(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Arm(nint renderer);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Read(nint renderer, uint target, nint data, nuint size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Inspect(nint renderer,
        out int width, out int height, out int samples, out int precise, out int draws);
    static T Export<T>(nint lib, string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(lib, name));
    static T Field<T>(object obj, string name) => (T)(obj.GetType()
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(obj)
        ?? throw new MissingFieldException(obj.GetType().FullName, name));
    static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
    static void Save(string path, byte[] rgba)
    {
        byte[] bgra = (byte[])rgba.Clone();
        for (int i = 0; i < bgra.Length; i += 4) (bgra[i], bgra[i + 2]) = (bgra[i + 2], bgra[i]);
        using var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(bgra, 0, data.Scan0, bgra.Length); } finally { bitmap.UnlockBits(data); }
        bitmap.Save(path, ImageFormat.Png);
    }
    static unsafe int Main(string[] args)
    {
        if (args.Length != 4) throw new ArgumentException("project, native capture, shaders, output");
        var project = ProjectFile.Open(args[0]);
        nint lib = NativeLibrary.Load(Path.GetFullPath(args[1]));
        NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly, (n, a, p) => n == "LuoNative" ? lib : 0);
        var arm = Export<Arm>(lib, "LuoCaptureArmMainReadback");
        var read = Export<Read>(lib, "LuoCaptureReadback");
        var inspect = Export<Inspect>(lib, "LuoCaptureGetMainGBuffer");
        Environment.SetEnvironmentVariable("LUO_SHADER_PATH", Path.Combine(Path.GetFullPath(args[2]), "Lit.hlsl"));
        nint window = CreateWindowExW(0, "STATIC", "Luo first level deferred", 0x00cf0000, 0, 0, Width, Height, 0, 0, 0, 0);
        Check(window != 0, "Hidden window");
        Directory.CreateDirectory(args[3]);
        try
        {
            using var game = new GameSession(project, "luo.first-level", new Saves(), _ => { });
            game.Update(0);
            var ctx = game.Context;
            Check(ctx.Level.Id == "luo.first-level", "Unexpected level");
            int objects = ctx.Level.Objects.Count(o => o.Visible && !string.IsNullOrWhiteSpace(o.Mesh));
            Check(objects >= 9, "First-level geometry missing");
            Check(ctx.Level.LightDirection.LengthSquared() > .5f && ctx.Level.LightIntensity > 0, "Directional light missing");
            using var bridge = new RendererBridge(window, Width, Height);
            var renderer = Field<Renderer>(bridge, "renderer");
            nint handle = Field<nint>(renderer, "handle");
            Check(arm(handle) == 1, "Arm capture");
            bridge.Render(ctx, project.Root);
            byte[] pixels = new byte[Width * Height * 4];
            fixed (byte* p = pixels) Check(read(handle, 0, (nint)p, (nuint)pixels.Length) == 1, "Read capture");
            Check(inspect(handle, out int w, out int h, out int samples, out int precise, out int draws) == 1, "Inspect GBuffer");
            Check(w == Width && h == Height && samples == 1 && draws >= objects, "Unexpected main GBuffer");
            var colors = new HashSet<int>();
            for (int i = 0; i < pixels.Length; i += 4) colors.Add((pixels[i] << 16) | (pixels[i + 1] << 8) | pixels[i + 2]);
            Check(colors.Count > 32, "Main frame is blank or uniform");
            Save(Path.Combine(args[3], "first-level.png"), pixels);
            var cam = ctx.Camera; var light = ctx.Level.LightDirection;
            File.WriteAllText(Path.Combine(args[3], "results.json"), JsonSerializer.Serialize(new {
                level = ctx.Level.Id, visibleMeshes = objects, gbufferWidth = w, gbufferHeight = h,
                samples, fullPrecision = precise == 1, submittedDraws = draws, distinctRgb = colors.Count,
                lightDirection = new { light.X, light.Y, light.Z }, intensity = ctx.Level.LightIntensity,
                camera = new { cam.Position.X, cam.Position.Y, cam.Position.Z, cam.VerticalFov, cam.Near, cam.Far },
                defaultConfiguration = true
            }, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine("First-level default deferred path verified.");
            return 0;
        }
        finally { DestroyWindow(window); }
    }
}
