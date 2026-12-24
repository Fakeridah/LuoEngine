using System.Numerics;
using System.Globalization;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Optional scene characters use their real scene collider for all physics queries.
// The visible parts follow the collider's scene transform in every render view.
public sealed class SceneCharacterVisuals : IDisposable
{
    private sealed record Part(SceneObject Object, Vector3 Offset, Vector3 Size);
    private sealed record Character(SceneObject Root, List<Part> Parts, Vector3 Start, float Travel, float Period);
    private readonly LevelData level;
    private readonly List<Character> characters = [];
    private bool disposed;
    private bool playersVisible = true;
    private double elapsed;

    public SceneCharacterVisuals(LevelData level, bool showPlayers = true)
    {
        this.level = level;
        playersVisible = showPlayers;
        var roots = level.Objects.Where(o => o.Role == "player" &&
            o.Properties.GetValueOrDefault("characterVisual") == "primitive").ToArray();
        var used = level.Objects.Select(o => o.Id).ToHashSet();
        uint next = uint.MaxValue;
        uint AllocateId()
        {
            while (next > 0 && used.Contains(next)) next--;
            if (next == 0) throw new InvalidDataException("No character part IDs available.");
            uint id = next--; used.Add(id); return id;
        }
        foreach (var root in roots)
        {
            if (root.Visible || root.Collider is not { Kind: ShapeKind.Capsule, Sensor: false } collider ||
                collider.Radius <= 0 || collider.Height < collider.Radius * 2)
                throw new InvalidDataException("A primitive character needs a hidden solid capsule: " + root.Id);
            Vector3 scale = Vector3.Abs(root.Scale);
            float r = collider.Radius * MathF.Max(scale.X, scale.Z), h = collider.Height * scale.Y;
            var parts = new List<Part>();
            var shell = new Vector4(.09f, .48f, .58f, 1);
            var joint = new Vector4(.055f, .10f, .14f, 1);
            var accent = new Vector4(1, .48f, .07f, 1);
            void Add(string name, string mesh, Vector3 offset, Vector3 size, Vector4 color)
            {
                var obj = new SceneObject { Id = AllocateId(), Name = root.Name + " " + name, Mesh = mesh,
                    Visible = playersVisible, Material = new LitMaterial { BaseColor = color, Smoothness = .35f } };
                // Unity RecursivePortalCamera prefab culling mask excludes Player from portal RTs.
                obj.Properties["portalOffscreenCull"] = "1";
                parts.Add(new(obj, offset, size));
            }
            Add("head", "sphere", new(0, .36f * h, 0), new(1.45f * r, .22f * h, 1.45f * r), shell);
            Add("visor", "cube", new(0, .37f * h, .65f * r), new(1.08f * r, .065f * h, .22f * r), accent);
            Add("torso", "cube", new(0, .06f * h, 0), new(1.35f * r, .32f * h, 1.1f * r), shell);
            for (int side = -1; side <= 1; side += 2)
            {
                Add("arm " + side, "cube", new(side * .82f * r, .04f * h, 0),
                    new(.38f * r, .30f * h, .7f * r), joint);
                Add("leg " + side, "cube", new(side * .35f * r, -.29f * h, 0),
                    new(.55f * r, .35f * h, .75f * r), joint);
            }
            float Setting(string key, float fallback)
            {
                if (!root.Properties.TryGetValue(key, out string? text)) return fallback;
                if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
                    !float.IsFinite(value) || value <= 0)
                    throw new InvalidDataException("Invalid character motion setting: " + key);
                return value;
            }
            float travel = Setting("characterTravel", 0), period = Setting("characterPeriodSeconds", 2);
            if (travel > 0 && collider.Motion != MotionKind.Kinematic)
                throw new InvalidDataException("A moving character needs a kinematic capsule: " + root.Id);
            characters.Add(new(root, parts, root.Position, travel, period));
        }
        foreach (var character in characters)
            foreach (var part in character.Parts) level.Objects.Add(part.Object);
        Update();
    }

    // Match GokzQuiet by changing render visibility while keeping colliders active.
    public void SetPlayersVisible(bool visible)
    {
        if (disposed || playersVisible == visible) return;
        playersVisible = visible;
        foreach (var character in characters)
            foreach (var part in character.Parts) part.Object.Visible = visible;
    }

    // Optional local-X travel is driven on the simulation clock and moves the real collider.
    public void Step(GameContext context, float dt)
    {
        if (disposed || !float.IsFinite(dt) || dt <= 0) return;
        elapsed += dt;
        foreach (var character in characters)
        {
            if (character.Travel <= 0) continue;
            var root = character.Root;
            if (!context.Bodies.TryGetValue(root.Id, out uint body))
                throw new InvalidOperationException("Character collider is missing: " + root.Id);
            float distance = character.Travel * (float)(.5 - .5 * Math.Cos(Math.Tau * elapsed / character.Period));
            root.Position = character.Start + Vector3.Transform(Vector3.UnitX * distance, root.Rotation);
            Vector3 center = root.Position + Vector3.Transform(root.Collider!.Center * root.Scale, root.Rotation);
            context.Physics.SetPose(body, center, root.Rotation);
        }
        Update();
    }

    public void Update()
    {
        if (disposed) return;
        foreach (var character in characters)
        {
            var root = character.Root;
            Vector3 center = root.Position + Vector3.Transform(root.Collider!.Center * root.Scale, root.Rotation);
            foreach (var part in character.Parts)
            {
                part.Object.Position = center + Vector3.Transform(part.Offset, root.Rotation);
                part.Object.Rotation = root.Rotation;
                part.Object.Scale = part.Size;
            }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var character in characters)
            foreach (var part in character.Parts) level.Objects.Remove(part.Object);
    }
}
