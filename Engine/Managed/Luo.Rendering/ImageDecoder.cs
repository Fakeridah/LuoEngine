using System.Runtime.InteropServices;

namespace Luo.Rendering;

// Windows GDI+ decodes common image formats without a NuGet dependency.
internal static unsafe class ImageDecoder
{
    private const int PixelFormat32bppArgb = 0x26200A;
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInput
    {
        public uint Version;
        public nint DebugCallback;
        public int SuppressBackgroundThread, SuppressExternalCodecs;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int X, Y, Width, Height; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapData
    {
        public uint Width, Height;
        public int Stride, PixelFormat;
        public nint Scan0;
        public nuint Reserved;
    }
    [DllImport("gdiplus.dll", ExactSpelling = true)]
    private static extern int GdiplusStartup(out nuint token, in StartupInput input, nint output);
    [DllImport("gdiplus.dll", ExactSpelling = true)]
    private static extern void GdiplusShutdown(nuint token);
    [DllImport("gdiplus.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern int GdipCreateBitmapFromFile(string filename, out nint bitmap);
    [DllImport("gdiplus.dll", ExactSpelling = true)]
    private static extern int GdipGetImageWidth(nint image, out uint width);
    [DllImport("gdiplus.dll", ExactSpelling = true)]
    private static extern int GdipGetImageHeight(nint image, out uint height);
    [DllImport("gdiplus.dll", ExactSpelling = true)]
    private static extern int GdipBitmapLockBits(nint bitmap, in Rect rect, uint flags, int format, out BitmapData data);
    [DllImport("gdiplus.dll", ExactSpelling = true)]
    private static extern int GdipBitmapUnlockBits(nint bitmap, in BitmapData data);
    [DllImport("gdiplus.dll", ExactSpelling = true)]
    private static extern int GdipDisposeImage(nint image);

    private static void Check(int status, string operation, string path)
    {
        if (status != 0) throw new InvalidDataException($"{operation} failed ({status}): {path}");
    }
    internal static (int Width, int Height, byte[] Rgba) Decode(string path)
    {
        var startup = new StartupInput { Version = 1 };
        Check(GdiplusStartup(out nuint token, in startup, 0), "GDI+ startup", path);
        nint image = 0;
        try
        {
            Check(GdipCreateBitmapFromFile(path, out image), "Image decode", path);
            Check(GdipGetImageWidth(image, out uint w), "Image width", path);
            Check(GdipGetImageHeight(image, out uint h), "Image height", path);
            if (w == 0 || h == 0 || w > 16384 || h > 16384) throw new InvalidDataException("Invalid image size: " + path);
            var rect = new Rect { Width = (int)w, Height = (int)h };
            Check(GdipBitmapLockBits(image, in rect, 1, PixelFormat32bppArgb, out var data), "Image lock", path);
            try
            {
                byte[] rgba = new byte[checked((int)w * (int)h * 4)];
                for (int y = 0; y < h; ++y)
                {
                    byte* src = (byte*)data.Scan0 + (nint)y * data.Stride;
                    int dest = y * (int)w * 4;
                    for (int x = 0; x < w; ++x, src += 4, dest += 4)
                    {
                        rgba[dest] = src[2]; rgba[dest + 1] = src[1];
                        rgba[dest + 2] = src[0]; rgba[dest + 3] = src[3];
                    }
                }
                return ((int)w, (int)h, rgba);
            }
            finally { GdipBitmapUnlockBits(image, in data); }
        }
        finally
        {
            if (image != 0) GdipDisposeImage(image);
            GdiplusShutdown(token);
        }
    }
}
