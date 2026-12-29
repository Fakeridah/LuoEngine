using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Luo.Engine;

public enum ShapeKind { None, Box, Sphere, Capsule, Mesh }
public enum MotionKind { Static, Kinematic, Dynamic }

public sealed class ProjectData
{
    public int FormatVersion { get; set; } = 1;
    public string ProjectId { get; set; } = "";
    public string Name { get; set; } = "";
    public string ModuleType { get; set; } = "";
    public string EntryLevel { get; set; } = "";
    public Dictionary<string, string> Levels { get; set; } = new();
    public int TickRate { get; set; } = 128;
    // Desktop screen-pixel conversion before game sensitivity is applied.
    public Vector2 MouseRadiansPerPixel { get; set; } = new(.0022f);
    public Vector2 MouseLookFromPixels(Vector2 pixels) => pixels * MouseRadiansPerPixel;
    public LayerTagSettings LayerTags { get; set; } = new();
}
public sealed class LevelData
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    // Unity RecursivePortalCamera component default, overridable by scene serialization.
    public int PortalRecursionDepth { get; set; } = 2;
    // Unity PortalPlacement.raycastMask from Player.prefab; scenes may override it.
    public uint PortalRaycastMask { get; set; } = 401u;
    public Vector3 SpawnPosition { get; set; }
    public Quaternion SpawnRotation { get; set; } = Quaternion.Identity;
    public Vector3 Ambient { get; set; } = new(.22f);
    public Vector3 LightDirection { get; set; } = new(.3f, -1f, .4f);
    public Vector3 LightColor { get; set; } = Vector3.One;
    public float LightIntensity { get; set; } = 1f;
    public Vector4 ClearColor { get; set; } = new(.07f, .10f, .14f, 1f);
    // Unity PortalApertureRendererFeature.cs:29-31,202-205: _OverlapColor from the
    // most recently placed portal's accent colour (fallback blue), applied where stencil=12.
    public Vector4 PortalOverlapColor { get; set; } = new(0f, 0.58431375f, 1f, 1f);
    // bit0 = fullyCoincident (front portal composites the whole aperture),
    // bits1-2 = coincident front portal slot (0/1).
    public uint PortalOverlapFlags { get; set; }
    // Texture paths relative to the content root and their imported filtering levels.
    public Dictionary<string, int> TextureAnisotropy { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, SceneTextureFilter> TextureFilters { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<SceneObject> Objects { get; set; } = new();
}
public sealed class SceneObject
{
    public uint Id { get; set; }
    public string Name { get; set; } = "";
    // Null is accepted for older level files. ProjectFile resolves it from the
    // collider layer, or to Unity's Default layer when the object has no collider.
    public int? Layer { get; set; }
    public string Tag { get; set; } = "Untagged";
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public Vector3 Scale { get; set; } = Vector3.One;
    // Built-in mesh names are cube, cylinder, sphere, plane. Other values refer to project assets.
    public string Mesh { get; set; } = "";
    /// <summary>Optional procedural mesh spec when <see cref="Mesh"/> is <c>proc:&lt;generator&gt;</c>.</summary>
    public ProcMeshSpec? Proc { get; set; }
    public LitMaterial Material { get; set; } = new();
    public ColliderSpec? Collider { get; set; }
    public bool Visible { get; set; } = true;
    public string Role { get; set; } = "";
    public Dictionary<string, string> Properties { get; set; } = new();
}
public sealed class LitMaterial
{
    public Vector4 BaseColor { get; set; } = Vector4.One;
    public float Metallic { get; set; }
    public float Smoothness { get; set; } = .5f;
    public Vector3 Emission { get; set; }
    public float AlphaCutoff { get; set; } = .5f;
    public float NormalStrength { get; set; } = 1;
    public float OcclusionStrength { get; set; } = 1;
    public string BaseTexture { get; set; } = "";
    public string NormalTexture { get; set; } = "";
    public string MetalSmoothTexture { get; set; } = "";
    public string OcclusionTexture { get; set; } = "";
    public string EmissionTexture { get; set; } = "";
    public bool Transparent { get; set; }
    public bool AlphaClip { get; set; }
    public bool DoubleSided { get; set; }
}
public sealed class ColliderSpec
{
    public ShapeKind Kind { get; set; }
    public MotionKind Motion { get; set; }
    public Vector3 Center { get; set; }
    public Vector3 HalfExtents { get; set; } = new(.5f);
    public float Radius { get; set; } = .5f;
    // Full capsule height including its hemispheres, local Y axis.
    public float Height { get; set; } = 2f;
    public uint Layer { get; set; }
    public bool Sensor { get; set; }
    public float Friction { get; set; } = .5f;
    public float Restitution { get; set; }
    public float Mass { get; set; } = 1f;
    // Local-space triangle mesh, used for static Mesh colliders.
    public Vector3[]? MeshVertices { get; set; }
    public uint[]? MeshIndices { get; set; }
}
public readonly record struct PhysicsHit(
    uint Body,
    uint Entity,
    float Fraction,
    float Penetration,
    Vector3 Normal,
    Vector3 Point);
public readonly record struct BodyPose(Vector3 Position, Quaternion Rotation);
// Solid hull queries. Both the Jolt world and the Source brush world implement
// this, so portal hull checks use whichever collision source D33 assigns.
public interface IHullQuery
{
    IReadOnlyList<PhysicsHit> SweepBoxAll(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false);
    IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false);
    PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false);
}
public interface IPhysicsWorld : IHullQuery, IDisposable
{
    // Entries are symmetric 32-bit layer masks. Apply on the simulation thread between steps.
    void SetLayerCollisionMatrix(IReadOnlyList<uint> masks);
    uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity);
    void Remove(uint body);
    void SetPose(uint body, Vector3 position, Quaternion rotation);
    BodyPose GetPose(uint body);
    void SetVelocity(uint body, Vector3 velocity);
    Vector3 GetVelocity(uint body);
    void SetAngularVelocity(uint body, Vector3 velocity);
    Vector3 GetAngularVelocity(uint body);
    void SetGravity(Vector3 gravity);
    void Step(float dt);
    PhysicsHit? SweepBox(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement,
        uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false);
}
public sealed class CameraState
{
    // Main-view cuts invalidate temporal history on the next render.
    public long TemporalHistoryRevision { get; private set; }
    public void RequestTemporalHistoryReset() => TemporalHistoryRevision = checked(TemporalHistoryRevision + 1);
    public Vector3 Position { get; set; }
    // Local +Z is forward, +Y is up.
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public float VerticalFov { get; set; } = 74f;
    public float? OrthographicSize { get; set; }
    public float Near { get; set; } = .01f;
    public float Far { get; set; } = 1000f;
}
public sealed class InputState
{
    public Vector2 Move { get; set; }
    // Mouse delta expressed as radians for yaw and pitch.
    public Vector2 Look { get; set; }
    public bool JumpPressed { get; set; }
    public bool JumpHeld { get; set; }
    public bool Crouch { get; set; }
    public bool Sprint { get; set; }
    /// <summary>Mouse / gamepad fire edges (desktop host sets <c>MouseLeft</c> / <c>MouseRight</c> in <see cref="Pressed"/> too).</summary>
    public bool PrimaryFirePressed { get; set; }
    public bool SecondaryFirePressed { get; set; }
    public bool PrimaryFireHeld { get; set; }
    public bool SecondaryFireHeld { get; set; }
    public bool AlternateFireHeld { get; set; }
    // Raw per-direction move buttons. Source/KZTimer prestrafe needs A and D
    // separately: holding W+A+D cancels Move.X to 0 but both strafe keys are down.
    public bool MoveLeftHeld { get; set; }
    public bool MoveRightHeld { get; set; }
    public bool MoveForwardHeld { get; set; }
    public bool MoveBackHeld { get; set; }
    public IReadOnlySet<string> Pressed { get; set; } = new HashSet<string>();
    // Null means that the host does not provide held-key snapshots.
    public IReadOnlySet<string>? Held { get; set; }
    // Vertical mouse wheel in Unity mouseScrollDelta units (one notch ~= 1).
    public float WheelScrollDelta { get; set; }
}
public sealed record UiButton(string Text, Action Action);
public sealed class GameOverlay
{
    public bool Visible { get; set; }
    public string Title { get; set; } = "";
    public List<string> Lines { get; } = new();
    public List<UiButton> Buttons { get; } = new();
    public void Clear() { Visible = false; Title = ""; Lines.Clear(); Buttons.Clear(); }
}
public interface ISaveStore
{
    T? Read<T>(string key);
    void Write<T>(string key, T value);
}
public sealed class GameContext
{
    public required IPhysicsWorld Physics { get; init; }
    // World-space solid query used by gameplay tools (e.g. paint raycast).
    // The game module points it at the Source brush world so world queries do
    // not fall back to Jolt; null keeps the host physics world.
    public IHullQuery? WorldQuery { get; set; }
    public LayerTagSettings LayerTags { get; init; } = new();
    public IAudioSystem Audio { get; init; } = SilentAudioSystem.Instance;
    public IDisplayControl? Display { get; init; }
    public ScreenPresentation? Presentation { get; set; }
    public SceneRenderPlan Rendering { get; } = new();
    public FrameCaptureQueue FrameCaptures { get; } = new();
    public required LevelData Level { get; init; }
    public IReadOnlySet<string> AvailableLevelIds { get; init; } = new HashSet<string>(StringComparer.Ordinal);
    public required IReadOnlyDictionary<uint, uint> Bodies { get; init; }
    public required ISaveStore Saves { get; init; }
    public CameraState Camera { get; } = new();
    public GameOverlay Overlay { get; } = new();
    public List<string> HudLines { get; } = new();
    public bool Paused { get; set; }
    /// <summary>Gameplay weapon ring menu (releases mouse capture in desktop host).</summary>
    public bool WeaponRingMenuOpen { get; set; }
    /// <summary>Primary/secondary fire edges sampled at display-frame start (Unity Update), before fixed-step TakeInput clears pressed.</summary>
    public InputState RenderFrameWeaponInput { get; set; } = new();
    public required Action<string> RequestLevel { get; init; }
    public required Action RequestExit { get; init; }
    public Action<string> Log { get; init; } = Console.WriteLine;
}
public interface IGameModule
{
    // Null permits the project to choose its own simulation frequency.
    int? RequiredTickRate => null;
    void Initialize(GameContext context);
    // Return true when the game presents recovery for a failed level transition.
    bool LevelLoadFailed(GameContext context, string levelId, string error) => false;
    // Input edges while paused. The default handler ignores them.
    void PausedInput(GameContext context, InputState input) { }
    void FixedUpdate(GameContext context, InputState input, float dt);
    void Update(GameContext context, float dt);
    void Command(GameContext context, string command);
    void Shutdown(GameContext context);
}
/// <summary>Platform services injected by desktop or web hosts (W1).</summary>
public interface IGameHostServices
{
    IPhysicsWorld CreatePhysicsWorld();
    IAudioSystem CreateAudio(string contentRoot);
}

public static class LuoJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        IncludeFields = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    public static T Read<T>(string file) =>
        JsonSerializer.Deserialize<T>(File.ReadAllText(file), Options)
        ?? throw new InvalidDataException("Empty JSON: " + file);
}
