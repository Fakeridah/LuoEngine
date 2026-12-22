using Luo.Engine;
using LUO.Game.Gameplay;

namespace Luo.Gameplay.Tests;

internal static class ScreenshotSuite
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private static (int Width, int Height) JpegSize(byte[] bytes)
    {
        Check(bytes.Length > 4 && bytes[0] == 0xff && bytes[1] == 0xd8 &&
            bytes[^2] == 0xff && bytes[^1] == 0xd9, "JPEG markers");
        int pos = 2;
        while (pos + 4 < bytes.Length)
        {
            Check(bytes[pos++] == 0xff, "JPEG segment");
            while (pos < bytes.Length && bytes[pos] == 0xff) pos++;
            int marker = bytes[pos++];
            int length = (bytes[pos] << 8) | bytes[pos + 1];
            Check(length >= 2 && pos + length <= bytes.Length, "JPEG segment length");
            if (marker is 0xc0 or 0xc1 or 0xc2)
                return ((bytes[pos + 5] << 8) | bytes[pos + 6], (bytes[pos + 3] << 8) | bytes[pos + 4]);
            pos += length;
        }
        throw new InvalidOperationException("JPEG dimensions missing");
    }

    internal static void Run(Action<string, Action> run)
    {
        run("screenshot queue reports readback and capacity failures", () =>
        {
            var queue = new FrameCaptureQueue();
            int failures = 0;
            for (int i = 0; i < 8; i++)
                GameScreenshotCapture.Request(queue, ".", DateTime.Now, _ => throw new Exception("Unexpected save"), _ => failures++);
            GameScreenshotCapture.Request(queue, ".", DateTime.Now, _ => throw new Exception("Unexpected save"), _ => failures++);
            Check(failures == 1, "bounded queue");
            queue.Process(() => throw new IOException("readback test"), _ => { });
            Check(failures == 9, "readback errors delivered");
        });
        run("screenshot JPEG output and collision handling", () =>
        {
            if (!OperatingSystem.IsWindows()) return;
            string directory = Path.Combine(Path.GetTempPath(), "LuoScreenshotTest-" + Guid.NewGuid().ToString("N"));
            var queue = new FrameCaptureQueue();
            var frame = new FrameImage(8, 4, Enumerable.Repeat(new byte[] { 255, 0, 0, 255 }, 32).SelectMany(x => x).ToArray());
            var time = new DateTime(2026, 12, 20, 23, 1, 2);
            List<string> paths = [];
            List<Exception> errors = [];
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    GameScreenshotCapture.Request(queue, directory, time, paths.Add, errors.Add);
                    queue.Process(() => frame, _ => { });
                }
                Check(errors.Count == 0 && paths.Count == 2, "JPEG save " + string.Join(", ", errors));
                Check(Path.GetFileName(paths[0]) == "2026-12-20-23-01-02.jpg" &&
                    Path.GetFileName(paths[1]) == "2026-12-20-23-01-02_001.jpg", "unique names");
                foreach (string path in paths)
                    Check(JpegSize(File.ReadAllBytes(path)) == (8, 4), "JPEG dimensions");
                string blocked = Path.Combine(directory, "not-a-directory");
                File.WriteAllText(blocked, "test");
                GameScreenshotCapture.Request(queue, blocked, time, paths.Add, errors.Add);
                queue.Process(() => frame, _ => { });
                Check(errors.Count == 1 && paths.Count == 2, "filesystem failure");
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    foreach (string file in Directory.EnumerateFiles(directory)) File.Delete(file);
                    Directory.Delete(directory);
                }
            }
        });
    }
}
