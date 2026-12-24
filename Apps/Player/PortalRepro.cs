using System.Numerics;
using Luo.Engine;
using Luo.Runtime;
using LUO.Game.Movement;

namespace LuoPlayer;

// Scripted offline repro for the portal crossing complaints: places a portal
// pair, then drives the player along paths that pass BESIDE the apertures
// (parallel offset from the hole edge) while the game's own [PortalX]
// diagnostics stream to stdout — no playtest session required.
internal static class PortalRepro
{
    private sealed class Driver(GameSession game, float dt)
    {
        public Vector2 Look; // per-tick (yaw, pitch) delta
        public Vector2 Move;
        public bool Primary, Secondary, Forward;

        public void Apply(GameSession g)
        {
            var input = new InputState
            {
                Look = Look,
                Move = Move,
                PrimaryFirePressed = Primary,
                SecondaryFirePressed = Secondary,
                MoveForwardHeld = Forward
            };
            g.FixedUpdate(input, dt);
            g.Update(dt);
            Look = Vector2.Zero;
            Primary = false;
            Secondary = false;
            Forward = false;
        }
    }

    public static int Run(ProjectFile project, string? level, bool wallScenario, string? replayFile)
    {
        using var window = new RenderCheckWindow();
        using var game = new GameSession(project, level, new Program.MemorySaves(), Console.WriteLine);
        var driver = new Driver(game, 1f / project.Data.TickRate);
        if (replayFile is not null)
        {
            ReplayInputs(game, driver, replayFile);
            Console.WriteLine("[Repro] done");
            return 0;
        }
        if (wallScenario)
        {
            RunWall(game, driver);
            Console.WriteLine("[Repro] done");
            return 0;
        }
        RunFloor(game, driver);
        Console.WriteLine("[Repro] done");
        return 0;
    }

    // Feeds a recorded session's inputs through a fresh simulation so the
    // player's exact repro runs under the [PortalX] diagnostics.
    private static void ReplayInputs(GameSession game, Driver driver, string replayFile)
    {
        foreach (var line in File.ReadLines(replayFile))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed[0] != '{') continue;
            var json = System.Text.Json.JsonDocument.Parse(trimmed).RootElement;
            driver.Look = new Vector2(
                (float)json.GetProperty("look")[0].GetDouble(),
                (float)json.GetProperty("look")[1].GetDouble());
            driver.Move = new Vector2(
                (float)json.GetProperty("move")[0].GetDouble(),
                (float)json.GetProperty("move")[1].GetDouble());
            driver.Primary = json.GetProperty("pf").GetInt32() != 0;
            driver.Secondary = json.GetProperty("sf").GetInt32() != 0;
            driver.Forward = json.GetProperty("fw").GetInt32() != 0;
            driver.Apply(game);
        }
        LogEye(game, "replay-end");
    }

    // Original complaint #2: WALL portals — place a pair on a wall slab's
    // face, then walk along the wall past the apertures and around the slab
    // end. Any crossing while the hull never touches the wall plane is the
    // beside-teleport bug.
    private static void RunWall(GameSession game, Driver driver)
    {
        for (int i = 0; i < 30; i++) driver.Apply(game);
        Goto(game, driver, new Vector3(-25.4f, 0f, 17.3f), 900);
        driver.Primary = true; // facing the wall from the goto above
        driver.Apply(game);
        for (int i = 0; i < 6; i++) driver.Apply(game);
        driver.Look = new Vector2(0.6f, 0f);
        driver.Apply(game);
        driver.Secondary = true;
        driver.Apply(game);
        for (int i = 0; i < 10; i++) driver.Apply(game);
        LogEye(game, "after-wall-place");

        Goto(game, driver, new Vector3(-27.4f, 0f, 13.0f), 600);
        Goto(game, driver, new Vector3(-28.6f, 0f, 14.0f), 600);
        Goto(game, driver, new Vector3(-28.6f, 0f, 20.0f), 600);
        Goto(game, driver, new Vector3(-27.4f, 0f, 19.0f), 600);
        Goto(game, driver, new Vector3(-27.4f, 0f, 13.5f), 600);
    }

    private static void RunFloor(GameSession game, Driver driver)
    {
        // Phase A: settle, then aim down-forward and place both portals on the
        // ground ahead (yaw turns between shots separate the two apertures).
        for (int i = 0; i < 30; i++) driver.Apply(game);
        driver.Look = new Vector2(0f, 0.55f);
        driver.Apply(game);
        driver.Primary = true;
        driver.Apply(game);
        for (int i = 32; i < 55; i++) driver.Apply(game);
        driver.Look = new Vector2(0.55f, 0.55f);
        driver.Apply(game);
        driver.Secondary = true;
        driver.Apply(game);
        for (int i = 57; i < 70; i++) driver.Apply(game);

        // Collect the placed aperture positions from the fringe visuals.
        var portals = new List<Vector3>();
        foreach (var o in game.Context.Level.Objects)
            if (o.Properties.ContainsKey("portalFringe"))
                portals.Add(o.Position);
        if (portals.Count < 2)
        {
            Console.WriteLine("[Repro] FAILED to place a portal pair");
            return;
        }
        Console.WriteLine($"[Repro] portals: {portals[0]:F2} {portals[1]:F2}");
        LogEye(game, "after-place");
        DumpSlantedBrushes(game, portals, "after-place");

        // Phase B: sanity — walk into the first aperture; a crossing MUST fire.
        Goto(game, driver, portals[0]);

        // Phase C: the beside path — a line parallel to the portal pair,
        // offset ~1.1m from the line between the two apertures (hole half
        // 0.61m + hull half 0.31m ⇒ 1.1m keeps the hull clear of the hole
        // while hugging the rim). Walk it in both directions.
        Vector3 a = portals[0], b = portals[1];
        Vector3 ab = b - a; ab.Y = 0;
        if (ab.LengthSquared() < 0.01f) ab = new Vector3(1f, 0f, 0f);
        ab = Vector3.Normalize(ab);
        Vector3 side = Vector3.Normalize(Vector3.Cross(ab, Vector3.UnitY));
        Vector3 mid = (a + b) * 0.5f;
        Vector3 start = mid + side * 1.1f - ab * 2.5f;
        Vector3 end = mid + side * 1.1f + ab * 2.5f;
        Goto(game, driver, start);
        Goto(game, driver, end);
        Goto(game, driver, start);
        DumpSlantedBrushes(game, portals, "after-walk");
    }

    private static void LogEye(GameSession game, string tag)
    {
        var eye = game.Context.Camera.Position;
        Console.WriteLine($"[Repro] eye[{tag}]=({eye.X:F2},{eye.Y:F2},{eye.Z:F2})");
    }

    // Dumps every carve-produced brush near the portals whose planes are not
    // axis-aligned — the fingerprint of the invisible "edge bump".
    private static void DumpSlantedBrushes(GameSession game, List<Vector3> portals, string tag)
    {
        if (game.Context.WorldQuery is not SourceBrushWorld world) { Console.WriteLine("[Repro] no brush world"); return; }
        int dumped = 0, total = 0;
        foreach (var brush in world.Brushes)
        {
            bool near = false;
            Vector3 sn = default;
            bool slanted = false;
            foreach (var p in brush.Planes)
            {
                var a = Vector3.Abs(p.Normal);
                if ((a.X > 0.05f && a.Y > 0.05f) || (a.X > 0.05f && a.Z > 0.05f) || (a.Y > 0.05f && a.Z > 0.05f))
                {
                    slanted = true;
                    sn = p.Normal;
                }
                foreach (var pos in portals)
                    if (MathF.Abs(Vector3.Dot(p.Normal, pos) - p.Distance) < 2.5f) near = true;
            }
            if (!slanted || !near) continue;
            total++;
            if (dumped < 6)
            {
                dumped++;
                Console.WriteLine($"[Repro] slanted-brush entity={brush.Entity} planes={brush.Planes.Length}");
                foreach (var p in brush.Planes)
                    Console.WriteLine($"[Repro]   plane n=({p.Normal.X:F3},{p.Normal.Y:F3},{p.Normal.Z:F3}) d={p.Distance:F3}");
            }
        }
        Console.WriteLine($"[Repro] slanted-brushes near portals ({tag}): {total}");
    }

    // Turn-toward + walk-forward controller. Crossings stream via [PortalX].
    private static void Goto(GameSession game, Driver driver, Vector3 target, int maxTicks = 240)
    {
        var eye = game.Context.Camera.Position;
        int tick = 0;
        while (tick < maxTicks)
        {
            eye = game.Context.Camera.Position;
            Vector2 toTarget = new(target.X - eye.X, target.Z - eye.Z);
            if (toTarget.LengthSquared() < 0.04f) break;

            var rot = game.Context.Camera.Rotation;
            Vector3 fwd = Vector3.Transform(Vector3.UnitZ, rot);
            float currentYaw = MathF.Atan2(fwd.X, fwd.Z);
            float desiredYaw = MathF.Atan2(toTarget.X, toTarget.Y);
            float delta = MathF.IEEERemainder(desiredYaw - currentYaw, MathF.PI * 2f);
            driver.Look = new Vector2(Math.Clamp(delta * 0.6f, -0.4f, 0.4f), 0f);
            driver.Forward = true;
            driver.Move = new Vector2(0f, 1f);
            driver.Apply(game);
            tick++;
        }

        Console.WriteLine($"[Repro] goto({target.X:F1},{target.Z:F1}) ticks={tick} eye=({eye.X:F2},{eye.Y:F2},{eye.Z:F2})");
    }
}
