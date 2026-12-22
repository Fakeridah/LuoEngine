using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LuoPlayer;

internal static class DesktopClipboard
{
    public static string? ReadText(Action<string> log)
    {
        try { return Clipboard.ContainsText(TextDataFormat.UnicodeText) ? Clipboard.GetText(TextDataFormat.UnicodeText) : null; }
        catch (Exception ex) when (ex is ExternalException or ThreadStateException)
        { log("Clipboard read unavailable: " + ex.GetType().Name); return null; }
    }

    public static bool WriteText(string text, Action<string> log)
    {
        if (string.IsNullOrEmpty(text)) return false;
        try { Clipboard.SetText(text, TextDataFormat.UnicodeText); return true; }
        catch (Exception ex) when (ex is ExternalException or ThreadStateException)
        { log("Clipboard write unavailable: " + ex.GetType().Name); return false; }
    }
}
