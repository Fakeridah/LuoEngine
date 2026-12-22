using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using Luo.Physics;
using Luo.Runtime;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

static void Expect(bool value, string message)
{
    if (!value) throw new Exception(message);
    Console.WriteLine("PASS " + message);
}
static bool Near(float a, float b) => MathF.Abs(a - b) < .001f;
if (args.Length != 2) throw new ArgumentException("Pass the LUO project directory and an isolated fixture directory.");
string projectRoot = Path.GetFullPath(args[0]);
foreach (string name in new[] { "LUO.luoproject", "PortalLab.luoproject", "Test1.luoproject" })
{
    var project = ProjectFile.Open(Path.Combine(projectRoot, name)).Data;
    var look = project.MouseLookFromPixels(new(100, 100));
    // Unity 6000.6.8f1 measured: 1 raw WM_INPUT count = 0.05 axis units at the
    // default 0.1 mouse-axis sensitivity, so 100 counts = 5 degrees.
    Expect(Near(look.X * 180 / MathF.PI, 5) && Near(look.Y * 180 / MathF.PI, 5), name + " count conversion");
}
var data = ProjectFile.Open(Path.Combine(projectRoot, "LUO.luoproject")).Data;
using var world = new NativePhysicsWorld();
foreach (float sensitivity in new[] { .01f, .3f, 2f })
{
    var player = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
    float scale = LookSensitivity.Scale(sensitivity);
    player.Step(new InputState { Look = data.MouseLookFromPixels(new(100, 100)) }, 1f / 128, scale);
    float expectedDegrees = 5 * (sensitivity * 3 + .1f);
    Vector3 forward = Vector3.Transform(Vector3.UnitZ, player.ViewRotation);
    float pitchDegrees = MathF.Asin(Math.Clamp(forward.Y, -1, 1)) * 180 / MathF.PI;
    Console.WriteLine($"sensitivity={sensitivity:R} yaw={player.ViewYawDeltaDegrees:R} pitch={pitchDegrees:R}");
    Expect(Near(player.ViewYawDeltaDegrees, expectedDegrees) && Near(pitchDegrees, -expectedDegrees),
        "simulated yaw and pitch at " + sensitivity);
    var split = new SourcePlayer(world, Vector3.Zero, Quaternion.Identity);
    float totalYaw = 0;
    for (int i = 0; i < 4; i++)
    {
        split.Step(new InputState { Look = data.MouseLookFromPixels(new(25, 0)) }, 1f / 128, scale);
        totalYaw += split.ViewYawDeltaDegrees;
    }
    Expect(Near(totalYaw, expectedDegrees), "split input preserves total yaw");
}
string fixture = Path.GetFullPath(args[1]);
Directory.CreateDirectory(fixture);
var invalid = new ProjectData {
    ProjectId = "invalid", ModuleType = "unused", EntryLevel = "one",
    Levels = new() { ["one"] = "one.json" }, MouseRadiansPerPixel = new(0, 1)
};
string file = Path.Combine(fixture, "invalid.luoproject");
File.WriteAllText(file, JsonSerializer.Serialize(invalid, LuoJson.Options));
try { ProjectFile.Open(file); throw new Exception("invalid calibration accepted"); }
catch (InvalidDataException) { Console.WriteLine("PASS invalid calibration rejected"); }
Console.WriteLine("Mouse look contract passed.");
