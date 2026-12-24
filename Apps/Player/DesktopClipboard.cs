using System.Runtime.InteropServices;

namespace LuoPlayer;

internal static class DesktopClipboard
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr hwnd);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr SetClipboardData(uint format, IntPtr data);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern IntPtr GlobalLock(IntPtr handle);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(IntPtr handle);

    public static string? ReadText(Action<string> log)
    {
        try
        {
            if (!IsClipboardFormatAvailable(CfUnicodeText) || !OpenClipboard(IntPtr.Zero)) return null;
            try
            {
                IntPtr data = GetClipboardData(CfUnicodeText);
                if (data == IntPtr.Zero) return null;
                IntPtr mem = GlobalLock(data);
                if (mem == IntPtr.Zero) return null;
                try { return Marshal.PtrToStringUni(mem); }
                finally { GlobalUnlock(data); }
            }
            finally { CloseClipboard(); }
        }
        catch (Exception ex) when (ex is ExternalException)
        {
            log("Clipboard read unavailable: " + ex.GetType().Name);
            return null;
        }
    }

    public static bool WriteText(string text, Action<string> log)
    {
        if (string.IsNullOrEmpty(text)) return false;
        try
        {
            int bytes = (text.Length + 1) * 2;
            IntPtr mem = GlobalAlloc(GmemMoveable, new UIntPtr((uint)bytes));
            if (mem == IntPtr.Zero) return false;
            IntPtr locked = GlobalLock(mem);
            if (locked == IntPtr.Zero) return false;
            try { Marshal.Copy(text.ToCharArray(), 0, locked, text.Length); Marshal.WriteInt16(locked, text.Length * 2, 0); }
            finally { GlobalUnlock(mem); }
            if (!OpenClipboard(IntPtr.Zero)) return false;
            try
            {
                if (!EmptyClipboard()) return false;
                if (SetClipboardData(CfUnicodeText, mem) == IntPtr.Zero) return false;
                mem = IntPtr.Zero; // Ownership transferred to clipboard.
                return true;
            }
            finally { CloseClipboard(); }
        }
        catch (Exception ex) when (ex is ExternalException)
        {
            log("Clipboard write unavailable: " + ex.GetType().Name);
            return false;
        }
    }
}
