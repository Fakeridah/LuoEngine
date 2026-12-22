namespace Luo.Runtime;

public static class UserDataPaths
{
    public static string? LocalApplicationData() => ResolveLocalApplicationData(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        Environment.GetEnvironmentVariable("LOCALAPPDATA"),
        Environment.GetEnvironmentVariable(OperatingSystem.IsWindows() ? "USERPROFILE" : "HOME"));

    public static string? ResolveLocalApplicationData(string? knownFolder, string? localData, string? profile)
    {
        static bool Absolute(string? path) => !string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path);
        if (Absolute(knownFolder)) return knownFolder;
        if (Absolute(localData)) return localData;
        if (!Absolute(profile)) return null;
        return OperatingSystem.IsWindows()
            ? Path.Combine(profile!, "AppData", "Local")
            : Path.Combine(profile!, ".local", "share");
    }
}
