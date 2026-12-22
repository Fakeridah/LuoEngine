namespace LuoPlayer;

internal static class Program
{
    internal static readonly List<string> Messages = [];
    public static void Log(string message) { Messages.Add(message); Console.WriteLine(message); }
}
