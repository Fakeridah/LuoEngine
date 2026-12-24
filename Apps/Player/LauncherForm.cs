using System.Runtime.InteropServices;

namespace LuoPlayer;

// Native file picker for the optional --launcher flow. No WinForms dependency.
internal static class Launcher
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        public uint LStructSize;
        public IntPtr HwndOwner;
        public IntPtr HInstance;
        public string? LpstrFilter;
        public string? LpstrFile;
        public uint NMaxFile;
        public string? LpstrFileTitle;
        public uint NMaxFileTitle;
        public string? LpstrInitialDir;
        public string? LpstrTitle;
        public uint Flags;
        public ushort NFileOffset;
        public ushort NFileExtension;
        public string? LpstrDefExt;
        public IntPtr LCustData;
        public IntPtr LpfnHook;
        public string? LpTemplateName;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetOpenFileNameW(ref OpenFileName ofn);

    public static string? PickProject(string? initialProject = null)
    {
        var buffer = new char[1024];
        if (!string.IsNullOrEmpty(initialProject))
            initialProject.CopyTo(0, buffer, 0, Math.Min(initialProject.Length, buffer.Length - 1));
        var ofn = new OpenFileName
        {
            LStructSize = (uint)Marshal.SizeOf<OpenFileName>(),
            LpstrFilter = "LuoEngine 项目 (*.luoproject)\0*.luoproject\0所有文件 (*.*)\0*.*\0\0",
            LpstrFile = new string(buffer),
            NMaxFile = (uint)buffer.Length,
            LpstrTitle = "选择独立项目文件",
            Flags = 0x00000800 | 0x00000004 | 0x00001000 // OFN_EXPLORER | OFN_FILEMUSTEXIST | OFN_NOCHANGEDIR
        };
        if (!GetOpenFileNameW(ref ofn)) return null;
        string path = ofn.LpstrFile ?? "";
        int nul = path.IndexOf('\0');
        return nul >= 0 ? path[..nul] : path;
    }

    public static string? DefaultProject()
    {
        foreach (string candidate in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Games", "LUO", "LUO.luoproject"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "Games", "LUO", "LUO.luoproject")
        })
        {
            string full = Path.GetFullPath(candidate);
            if (File.Exists(full)) return full;
        }
        return null;
    }
}
