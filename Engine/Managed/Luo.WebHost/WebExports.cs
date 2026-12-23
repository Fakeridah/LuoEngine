using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using Luo.Engine;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("browser")]

namespace Luo.WebHost;

public static partial class WebExports
{
    private static readonly WebGameHost Host = new();

    [JSExport]
    public static string LoadProject(string projectJson, string projectRoot, string? initialLevel) =>
        JsonSerializer.Serialize(Try(() =>
        {
            Host.LoadProjectFromJson(projectJson, projectRoot, initialLevel);
            return new { ok = true };
        }));

    [JSExport]
    public static string InjectInput(string inputJson) =>
        JsonSerializer.Serialize(Try(() =>
        {
            var input = JsonSerializer.Deserialize<InputState>(inputJson, LuoJson.Options) ?? new InputState();
            Host.InjectInput(input);
            return new { ok = true };
        }));

    [JSExport]
    public static string FixedTick(int steps) =>
        JsonSerializer.Serialize(Try(() =>
        {
            Host.FixedTick(steps);
            return new { ok = true };
        }));

    [JSExport]
    public static string GetRenderPlan() => Host.GetRenderPlanJson();

    [JSExport]
    public static void Reset() => Host.Reset();

    private static object Try(Func<object> action)
    {
        try { return action(); }
        catch (Exception ex) { return new { ok = false, error = ex.Message }; }
    }
}