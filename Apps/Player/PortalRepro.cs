using System.Numerics;
using Luo.Engine;
using Luo.Runtime;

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

    public static int Run(ProjectFile project, string? level)
    {
        using var window = new RenderCheckWindow();
        using var game = new GameSession(project, level, new Program.MemorySaves(), Console.WriteLine);
        var driver = new Driver(game, 1f / project.Data.TickRate);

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
            return 1;
        }
        Console.WriteLine($"[Repro] portals: {portals[0]:F2} {portals[1]:F2}");
        LogEye(game, "after-place");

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

        Console.WriteLine("[Repro] done");
        return 0;
    }

    private static void LogEye(GameSession game, string tag)
    {
        var eye = game.Context.Camera.Position;
        Console.WriteLine($"[Repro] eye[{tag}]=({eye.X:F2},{eye.Y:F2},{eye.Z:F2})");
    }

    // Turn-toward + walk-forward controller. Crossings stream via [PortalX].
    private static void Goto(GameSession game, Driver driver, Vector3 target)
    {
        var eye = game.Context.Camera.Position;
        int tick = 0;
        while (tick < 240)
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
