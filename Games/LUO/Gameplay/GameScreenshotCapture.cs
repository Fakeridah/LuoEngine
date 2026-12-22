using System.Globalization;
using System.Runtime.InteropServices;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Capture only the engine's rendered frame. No desktop or other windows are read.
public static class GameScreenshotCapture
{
    public static string DefaultDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LuoEngine", "Screenshots", "LUO");

    public static void Request(FrameCaptureQueue queue, string directory, DateTime localTime,
        Action<string> completed, Action<Exception> failed)
    {
        ArgumentNullException.ThrowIfNull(queue);
        ArgumentNullException.ThrowIfNull(completed);
        ArgumentNullException.ThrowIfNull(failed);
        try
        {
            queue.Request(frame =>
            {
                string path;
                try { path = SaveJpeg(frame, directory, localTime); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                    NotSupportedException or ExternalException or DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
                {
                    failed(error);
                    return;
                }
                completed(path);
            }, failed);
        }
        catch (InvalidOperationException error) { failed(error); }
    }

    private static string SaveJpeg(FrameImage frame, string directory, DateTime localTime)
    {
        Directory.CreateDirectory(directory);
        string name = localTime.ToString("yyyy-MM-dd-HH-mm-ss", CultureInfo.InvariantCulture);
        string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            JpegWriter.Write(frame, temporary);
            for (int index = 0; index < 1000; index++)
            {
                string suffix = index == 0 ? "" : "_" + index.ToString("D3", CultureInfo.InvariantCulture);
                string destination = Path.Combine(directory, name + suffix + ".jpg");
                try { File.Move(temporary, destination, false); return destination; }
                catch (IOException) when (File.Exists(destination)) { }
            }
            throw new IOException("Screenshot filename limit reached.");
        }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // Windows GDI+ supplies the JPEG encoder without a managed imaging dependency.
    private static class JpegWriter
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInput
        {
            public uint Version;
            public nint DebugCallback;
            public int SuppressBackgroundThread;
            public int SuppressExternalCodecs;
        }

        [DllImport("gdiplus.dll", ExactSpelling = true)]
        private static extern int GdiplusStartup(out nuint token, ref StartupInput input, nint output);
        [DllImport("gdiplus.dll", ExactSpelling = true)]
        private static extern void GdiplusShutdown(nuint token);
        [DllImport("gdiplus.dll", ExactSpelling = true)]
        private static extern int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, nint scan0, out nint bitmap);
        [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int GdipSaveImageToFile(nint image, string filename, ref Guid encoder, nint parameters);
        [DllImport("gdiplus.dll", ExactSpelling = true)]
        private static extern int GdipDisposeImage(nint image);

        private static void Check(int status)
        {
            if (status != 0) throw new IOException("GDI+ JPEG encoding failed with status " + status);
        }

        public static void Write(FrameImage frame, string path)
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("JPEG capture requires Windows.");
            var startup = new StartupInput { Version = 1 };
            Check(GdiplusStartup(out nuint token, ref startup, 0));
            nint bitmap = 0;
            GCHandle pinned = default;
            try
            {
                var rgba = frame.Rgba.Span;
                byte[] bgra = rgba.ToArray();
                for (int i = 0; i < bgra.Length; i += 4)
                    (bgra[i], bgra[i + 2]) = (bgra[i + 2], bgra[i]);
                pinned = GCHandle.Alloc(bgra, GCHandleType.Pinned);
                const int PixelFormat32bppArgb = 0x26200A;
                Check(GdipCreateBitmapFromScan0(frame.Width, frame.Height, checked(frame.Width * 4),
                    PixelFormat32bppArgb, pinned.AddrOfPinnedObject(), out bitmap));
                var jpeg = new Guid("557cf401-1a04-11d3-9a73-0000f81ef32e");
                Check(GdipSaveImageToFile(bitmap, path, ref jpeg, 0));
            }
            finally
            {
                if (bitmap != 0) GdipDisposeImage(bitmap);
                if (pinned.IsAllocated) pinned.Free();
                GdiplusShutdown(token);
            }
        }
    }
}
