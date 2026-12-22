using System.Numerics;
using System.Text.Json;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// The three saved test scenes share the captured procedural sky and Unity ambient probe.
public static class UnityTestEnvironment
{
    public const string SkyTexture = "Content/UnityProcedural.hdr";
    private static readonly string[] Basis = ["x", "y", "z", "1", "xy", "yz", "zz", "zx", "xx-yy"];
    private static readonly Lazy<Vector3[]> Coefficients = new(ReadProbe);

    public static bool Supports(string id) => id is
        "test.coordinate.start" or "test.coordinate.checkpoint" or "test.progress.finish";

    // A copy keeps the embedded source immutable when handed to a render view.
    public static Vector3[] CreateProbe() => (Vector3[])Coefficients.Value.Clone();

    private static Vector3[] ReadProbe()
    {
        using var stream = typeof(UnityTestEnvironment).Assembly
            .GetManifestResourceStream("LUO.Game.UnityAmbientProbe.json")
            ?? throw new InvalidDataException("Missing Unity ambient probe");
        using var json = JsonDocument.Parse(stream);
        var root = json.RootElement;
        if (root.GetProperty("formatVersion").GetInt32() != 1 ||
            !root.GetProperty("basis").EnumerateArray().Select(v => v.GetString()).SequenceEqual(Basis) ||
            root.GetProperty("units").GetString() != "linear RGB, evaluated for a unit world-space normal")
            throw new InvalidDataException("Unsupported Unity ambient probe format");
        var result = root.GetProperty("coefficients").EnumerateArray().Select(v => new Vector3(
            v.GetProperty("x").GetSingle(), v.GetProperty("y").GetSingle(), v.GetProperty("z").GetSingle())).ToArray();
        if (result.Length != Basis.Length || result.Any(v => !float.IsFinite(v.X) || !float.IsFinite(v.Y) || !float.IsFinite(v.Z)))
            throw new InvalidDataException("Invalid Unity ambient probe coefficients");
        return result;
    }

    public static void Apply(LevelData level, SceneRenderPlan plan)
    {
        bool supported = Supports(level.Id);
        plan.Skybox = supported ? new SceneSkybox(SkyTexture) : null;
        plan.ImageBasedLighting = supported ? new SceneImageBasedLighting(SkyTexture, PreserveSceneAmbient: false) : null;
        plan.Main.AmbientProbe = supported ? CreateProbe() : null;
        plan.PostProcess = supported ? new ScenePostProcess(0, 0, 1, 0, false)
        {
            FastApproximateAntialiasing = true, Dithering = true
        } : null;
    }
}
