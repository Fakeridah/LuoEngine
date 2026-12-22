using System.Numerics;
using Luo.Engine;
using Luo.Runtime;
using LUO.Game;
using LUO.Game.Movement;

// D33 end-to-end: real first level loaded through GameSession, player built with
// entityBodies so SourcePlayer uses Source brush trace for static geometry.
static class E2E
{
    static void Require(bool ok, string msg)
    {
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {msg}");
        if (!ok) Environment.ExitCode = 1;
    }

    public static void Run(string projectPath)
    {
        using var session = new GameSession(ProjectFile.Open(projectPath), saves: new MemorySaves(), log: _ => { });
        void Click(string label) => session.Context.Overlay.Buttons.Single(b => b.Text == label).Action();
        Click("章节选择");
        var first = GameCatalog.Find(LuoGameModule.FirstLevel)!;
        session.Context.Overlay.Buttons.Single(b => b.Text.EndsWith("选择 " + first.Label, StringComparison.Ordinal)).Action();
        Click("开始");
        Require(session.ApplyPendingLevel() && session.Context.Level.Id == LuoGameModule.FirstLevel, "first level loaded");

        // Spawn from level data.
        Vector3 spawn = session.Context.Level.SpawnPosition;
        // This is the exact path LuoGameModule uses (entityBodies supplied).
        var player = new SourcePlayer(session.Context.Physics, spawn, session.Context.Level.SpawnRotation,
            MovementMode.KzTimer, session.Context.Level.Objects,
            layerTags: session.Context.LayerTags, playerLayer: 0,
            entityBodies: session.Context.Bodies);

        // 1. Player must rest on the floor, not fall through.
        float startY = player.Feet.Y;
        float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        for (int tick = 1; tick <= 128; tick++)
        {
            player.Step(new InputState(), SourcePlayer.TickInterval);
            session.Context.Physics.Step(SourcePlayer.TickInterval);
            minY = MathF.Min(minY, player.Feet.Y);
            maxY = MathF.Max(maxY, player.Feet.Y);
        }
        Console.WriteLine($"  spawnY={startY:F4} minY={minY:F4} maxY={maxY:F4} grounded={player.Grounded}");
        Require(player.Grounded, "player grounded after settling (brush trace)");
        Require(maxY - minY < 2f, "player did not fall through the floor");

        // 2. Player can move horizontally on the ground.
        var before = player.Feet;
        for (int tick = 0; tick < 64; tick++)
        {
            player.Step(new InputState { Move = new(0, 1) }, SourcePlayer.TickInterval);
            session.Context.Physics.Step(SourcePlayer.TickInterval);
        }
        float moved = Vector3.Distance(new(player.Feet.X, 0, player.Feet.Z), new(before.X, 0, before.Z));
        Console.WriteLine($"  move from {before} to {player.Feet}, horizontal={moved:F3}");
        Require(moved > 0.5f, "player moves on brush-traced floor");

        // 3. Wall blocking: use the axis-aligned Cube (6) wall.
        var wall = session.Context.Level.Objects.Single(o => o.Name == "Cube (6)");
        float face = wall.Position.X + MathF.Abs(wall.Scale.X) * wall.Collider!.HalfExtents.X;
        float startX = face + 2.5f;
        var floorHit = session.Context.Physics.Raycast(new(startX, 20, wall.Position.Z), new(0, -50, 0));
        Require(floorHit is { } fh && fh.Normal.Y > .7f, "floor below wall");
        Vector3 wallStart = new(startX, floorHit!.Value.Point.Y + .01f, wall.Position.Z);
        var wallRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 2);
        var wallPlayer = new SourcePlayer(session.Context.Physics, wallStart, wallRotation,
            MovementMode.KzTimer, session.Context.Level.Objects,
            layerTags: session.Context.LayerTags, playerLayer: 0,
            entityBodies: session.Context.Bodies);
        float minX = float.PositiveInfinity;
        for (int tick = 0; tick < 256; tick++)
        {
            wallPlayer.Step(new InputState { Move = new(0, 1) }, SourcePlayer.TickInterval);
            session.Context.Physics.Step(SourcePlayer.TickInterval);
            minX = MathF.Min(minX, wallPlayer.Feet.X);
        }
        Console.WriteLine($"  wall face={face:F4} minX={minX:F4} feet={wallPlayer.Feet}");
        Require(minX >= face + SourcePlayer.Radius - .03f,
            "brush trace stops player at first-level wall");
        Require(wallPlayer.Grounded, "player stays grounded against wall");

        // Portal hull checks use the same Source brush world when part of a real
        // session; run PortalLab's crossing route through that path.
        string? portalProject = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(projectPath))!, "PortalLab.luoproject");
        if (File.Exists(portalProject))
        {
            using var lab = new GameSession(ProjectFile.Open(portalProject), saves: new MemorySaves(), log: _ => { });
            bool crossed = false;
            for (int tick = 0; tick < 700 && !lab.Context.Paused; tick++)
            {
                lab.FixedUpdate(new InputState { Move = new(0, 1) }, SourcePlayer.TickInterval);
                lab.Update(SourcePlayer.TickInterval);
                crossed |= lab.Context.Camera.Position.X > 9;
            }
            Console.WriteLine($"  portal lab crossed={crossed} title={lab.Context.Overlay.Title} paused={lab.Context.Paused}");
            Require(crossed && lab.Context.Overlay.Title == "关卡完成", "portal lab route through brush portal checks");
        }
    }

    sealed class MemorySaves : ISaveStore
    {
        private readonly Dictionary<string, object?> values = new();
        public T? Read<T>(string key) => values.TryGetValue(key, out var v) && v is T t ? t : default;
        public void Write<T>(string key, T value) => values[key] = value;
    }
}
