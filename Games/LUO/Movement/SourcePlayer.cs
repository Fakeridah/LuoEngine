using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game.Movement;

public enum MovementMode { Vanilla, SimpleKz, KzTimer }
public enum WaterLevel { None, Feet, Waist, Eyes }

public readonly record struct MovementSample(
    long Tick, Vector3 Feet, Vector3 Velocity, bool Grounded, bool Crouched,
    float DuckAmount, float HorizontalSpeedHu, bool PerfectJump, uint GroundBody);

// The player owns its pose and velocity. Physics supplies synchronous hull queries.
public sealed class SourcePlayer
{
    public const float HuPerUnit = 52.4934383202f;
    public const float UnitPerHu = 1f / HuPerUnit;
    public const int TicksPerSecond = 128;
    public const float TickInterval = 1f / TicksPerSecond;
    public const float Radius = 16f * UnitPerHu;
    public const float StandingHeight = 72f * UnitPerHu;
    public const float CrouchingHeight = 54f * UnitPerHu;
    private const float StepHeight = 18f * UnitPerHu;
    private const float StepTraceDistance = StepHeight + .03125f * UnitPerHu;
    private const float Skin = .001f;
    private const float UnityDefaultContactOffset = .01f;
    private const float WalkableNormal = .7f;
    private static readonly Quaternion NoRotation = Quaternion.Identity;
    private readonly IPhysicsWorld physics;
    private readonly LayerTagSettings? layerTags;
    private readonly int playerLayer;
    // Unity's Physics.DefaultRaycastLayers excludes Ignore Raycast (layer 2).
    private const uint DefaultRaycastLayers = uint.MaxValue & ~(1u << 2);
    private uint SolidMask => DefaultRaycastLayers & (layerTags?.CollisionMasks[playerLayer] ?? uint.MaxValue);
    private PortalNetwork portals;
    private uint recentExitPortalId;
    private uint portalEnvironmentId;
    private Vector3 portalEyeOffsetWorld;
    public PortalNetwork Portals => portals;
    public Vector3 PortalEyeOffsetWorld => portalEyeOffsetWorld;
    public Vector3 RenderEyePosition => EyePosition + portalEyeOffsetWorld;
    // Unity PortablePlayer.PortalEnvironment (m_hPortalEnvironment) used by TryGetPortalViewPose fallback.
    public uint RecentPortalEnvironmentId => portalEnvironmentId;
    public void ReplacePortals(PortalNetwork network, bool resetTraversal = true)
    {
        portals = network ?? throw new ArgumentNullException(nameof(network));
        portals.LayerTags = layerTags;
        if (resetTraversal)
        {
            recentExitPortalId = 0;
            portalEnvironmentId = 0;
        }
    }
    public void AdvancePortalEyeOffset(float dt)
    {
        if (dt <= 0f) return;
        if (portalEyeOffsetWorld.LengthSquared() <= 1e-10f) { portalEyeOffsetWorld = Vector3.Zero; return; }
        // Unity PlayerAiming.cs:186 — Source ExponentialDecay(0.2f, frametime).
        portalEyeOffsetWorld *= MathF.Exp(-0.69314718f / 0.2f * dt);
    }
    // D33: portal hull checks use the same Source brush world as movement when
    // it exists; tests without an entity->body map keep the Jolt query world.
    private IHullQuery HullQuery => brushWorld is not null ? brushWorld : physics;
    public event Action<PortalPassage>? PortalTraversed;
    private bool oldJump, oldDuck, oldGokzDuck, oldGokzJump, ducking, effectiveDuck;
    private bool jumpAwaitingLanding;
    public bool LandedAfterJump { get; private set; }
    private bool previousGokzCommandStartedCrouched;
    private Vector3 previousGokzCommandVelocity;
    private long stuckCommand, stuckOffsetIndex;
    private float lastStuckCheckTime = -.05f;
    private bool groundStateInitialized;
    private static readonly Vector3[] StuckOffsetsHu = CreateStuckOffsets();
    private float duckSpeed = 8f, lastDuckTime = float.NegativeInfinity;
    private Vector3 lastFullDuckSpeedPosition;
    public float DuckSpeed => duckSpeed;
    public bool EffectiveDuckButton => effectiveDuck;
    private long lastLanding = -1, lastJumpInput = -1000;
    private Vector3 landingVelocity;
    private float landingPre = 1, pre = 1, simpleBonus, simpleTurnRate;
    private int simpleTicks;
    private bool simpleLeft;
    private float movementTime;
    private float stamina;
    public float Stamina => stamina;
    private float StaminaSpeedScale
    {
        get
        {
            float scale = Math.Clamp(1f - stamina / 100f, 0f, 1f);
            return scale * scale;
        }
    }
    private float PlayerMaxSpeed => 250f * UnitPerHu * pre * StaminaSpeedScale;
    private readonly KzTimerPrestrafe kzPrestrafe = new();
    public float PrestrafeMultiplier => pre;
    private BodyPose previousGroundPose;
    private bool haveGroundPose;
    private Vector3 groundVelocity;
    private int gravitySign = 1;
    private float yaw, pitch, viewRoll;
    private float GravityRoll => gravitySign < 0 ? -MathF.PI : 0f;
    private bool noclip;
    // RidahSimpleCameraController.CameraState — world position + Unity euler degrees (PlayerAiming / cam eulerAngles).
    private Vector3 noclipCameraWorld;
    private float noclipPitchDeg;
    private float noclipYawDeg;
    private float noclipRollDeg;
    private float noclipBoost = 3.5f;
    // Unity disables PlayerAiming/SurfCharacter in noclip; body view stays frozen until exit.
    private float noclipSavedYaw;
    private float noclipSavedPitch;
    private float noclipSavedViewRoll;
    private Vector3 noclipSavedPortalEyeOffset;
    public Vector3 NoclipCameraWorld => noclipCameraWorld;
    public Quaternion NoclipCameraRotation =>
        FromUnityEulerDegrees(noclipPitchDeg, noclipYawDeg, noclipRollDeg);
    private readonly Dictionary<uint, SceneObject> waterVolumes;
    private readonly HashSet<uint> ladders;
    private readonly Dictionary<uint, SourceSurfaceData> surfaces;
    private SourceSurfaceData groundSurface = SourceSurfaceData.Default;
    private float lastGroundSpeedFactor = 1f;
    private readonly HashSet<uint> nonBrushEntities;
    private readonly SourceBrushWorld? brushWorld;
    // Bodies that can move (Dynamic/Kinematic) when the brush world is active.
    // Static ground poses come from scene data, so CarryGround never asks Jolt
    // for a static body.
    private readonly HashSet<uint> movingBodies = [];
    internal SourceBrushWorld? SolidWorld => brushWorld;
    private readonly Dictionary<uint, MeshShellRecovery.Shell> meshShells;
    private Vector3 ladderNormal, waterJumpVelocity;
    private long ladderEntered;
    private bool hasWalkMovedSinceLastJump;
    private float waterJumpRemaining;
    private bool waterIsSlime;
    public WaterLevel Water { get; private set; }
    public bool OnLadder { get; private set; }
    public Vector3 LadderNormal => OnLadder ? ladderNormal : Vector3.Zero;
    public bool AntiBhop { get; set; }
    // SurfCharacter samples these gates before constructing the movement command.
    public bool JumpEnabled { get; set; } = true;
    public bool CrouchingEnabled { get; set; } = true;
    public bool MoveEnabled { get; set; } = true;

    // PlayerAction.Freeze writes all three flags.
    public void SetFrozen(bool frozen)
    {
        MoveEnabled = !frozen;
        CrouchingEnabled = !frozen;
        JumpEnabled = !frozen;
    }

    public SourcePlayer(IPhysicsWorld physics, Vector3 feet, Quaternion rotation,
        MovementMode mode = MovementMode.SimpleKz, IEnumerable<SceneObject>? environment = null,
        PlayerCameraSettings? cameraSettings = null, LayerTagSettings? layerTags = null, int playerLayer = 0,
        IReadOnlyDictionary<uint, uint>? entityBodies = null)
    {
        if ((uint)playerLayer >= LayerTagSettings.LayerCount) throw new ArgumentOutOfRangeException(nameof(playerLayer));
        if (layerTags != null) layerTags.GetCollision(playerLayer, 0);
        this.physics = physics;
        this.layerTags = layerTags;
        this.playerLayer = playerLayer;
        CameraSettings = (cameraSettings ?? PlayerCameraSettings.Default).Validate();
        Mode = mode;
        var objects = environment?.ToArray() ?? Array.Empty<SceneObject>();
        portals = new PortalNetwork(objects, layerTags: layerTags);
        waterVolumes = objects.Where(o => o.Role == "water" && o.Collider?.Sensor == true).ToDictionary(o => o.Id);
        surfaces = objects.Where(o => o.Collider is { Sensor: false }).ToDictionary(o => o.Id, SourceSurfaceData.Resolve);
        ladders = objects.Where(o => o.Collider is { Sensor: false } &&
            (o.Role == "ladder" || surfaces[o.Id].Climbable)).Select(o => o.Id).ToHashSet();
        nonBrushEntities = objects.Where(o => o.Collider?.Motion == MotionKind.Dynamic || o.Role is "player" or "enemy")
            .Select(o => o.Id).ToHashSet();
        // D33: all solid collision (static world and moving bodies) uses Source
        // brush trace/overlap, not Jolt hull queries. Build the brush world only
        // when the entity->body map is available; it comes from GameContext.Bodies
        // in the real game. Tests without the map keep the legacy Jolt path so
        // existing contracts stay valid.
        if (entityBodies is not null)
        {
            brushWorld = SourceBrushWorld.Create(objects, (uint)playerLayer, layerTags, entityBodies);
            brushWorld.RefreshDynamic(physics);
            foreach (var obj in objects)
                if (obj.Collider is { Motion: not MotionKind.Static, Sensor: false } &&
                    entityBodies.TryGetValue(obj.Id, out uint moving))
                    movingBodies.Add(moving);
        }
        else
            brushWorld = null;
        meshShells = MeshShellRecovery.Create(objects);
        Reset(feet, rotation);
    }

    public PlayerCameraSettings CameraSettings { get; }
    public MovementMode Mode { get; private set; }
    public Vector3 Feet { get; private set; }
    public Vector3 Velocity { get; private set; }
    public bool Grounded { get; private set; }
    public bool Crouched { get; private set; }
    public float DuckAmount { get; private set; }
    public bool PerfectJump { get; private set; }
    // Applied world yaw change for this fixed step, in degrees.
    public float ViewYawDeltaDegrees { get; private set; }
    public bool LastJumpWasPerfect { get; private set; }
    public int JumpCount { get; private set; }
    public float LastTakeoffSpeedHu { get; private set; }
    public bool LastJumpWasDuck { get; private set; }
    public long Tick { get; private set; }
    public uint GroundBody { get; private set; }
    public bool Noclip => noclip;
    public int GravitySign => gravitySign;
    public Vector3 Up => Vector3.UnitY * gravitySign;
    public float Height => Crouched ? CrouchingHeight : StandingHeight;
    public float HorizontalSpeedHu => ProjectHorizontal(Velocity).Length() * HuPerUnit;
    public Quaternion BodyRotation => Quaternion.CreateFromYawPitchRoll(yaw, 0, gravitySign < 0 ? MathF.PI : 0f);
    public Quaternion ViewRotation => Quaternion.CreateFromYawPitchRoll(
        yaw, -pitch * gravitySign, GravityRoll);
    // The LUO camera rolls toward the new gravity orientation over fixed steps.
    public Quaternion CameraRotation => Quaternion.CreateFromYawPitchRoll(yaw, -pitch * gravitySign, viewRoll);
    public float EyeDuckAmount => DuckAmount * DuckAmount * (3 - 2 * DuckAmount);
    public Vector3 EyePosition => Feet + Up * ((64f - 18f * EyeDuckAmount) * UnitPerHu);
    public MovementSample Sample => new(Tick, Feet, Velocity, Grounded, Crouched,
        DuckAmount, HorizontalSpeedHu, PerfectJump, GroundBody);

    public void Reset(Vector3 feet, Quaternion rotation)
    {
        Feet = feet;
        Velocity = Vector3.Zero;
        SetViewRotation(rotation);
        Grounded = false;
        Crouched = false;
        DuckAmount = 0;
        GroundBody = 0;
        haveGroundPose = false;
        groundVelocity = Vector3.Zero;
        groundSurface = SourceSurfaceData.Default; lastGroundSpeedFactor = 1f;
        oldJump = oldDuck = oldGokzDuck = oldGokzJump = ducking = effectiveDuck = false;
        previousGokzCommandStartedCrouched = false;
        previousGokzCommandVelocity = Vector3.Zero;
        stuckCommand = stuckOffsetIndex = 0;
        lastStuckCheckTime = -.05f;
        groundStateInitialized = false;
        duckSpeed = 8f; lastDuckTime = float.NegativeInfinity; lastFullDuckSpeedPosition = feet;
        lastLanding = -1;
        lastJumpInput = -1000;
        movementTime = stamina = 0;
        ResetPrestrafe();
        PerfectJump = false;
        LastJumpWasPerfect = false;
        JumpCount = 0; LastTakeoffSpeedHu = 0; LastJumpWasDuck = false;
        jumpAwaitingLanding = false; LandedAfterJump = false;
        Water = WaterLevel.None; OnLadder = false; waterJumpRemaining = 0;
        ladderNormal = waterJumpVelocity = Vector3.Zero; ladderEntered = 0;
        hasWalkMovedSinceLastJump = false;
    }

    public void SetMode(MovementMode mode)
    {
        if (mode == Mode) return;
        Mode = mode;
        stamina = 0;
        duckSpeed = 8f; lastDuckTime = float.NegativeInfinity; lastFullDuckSpeedPosition = Feet;
        ResetPrestrafe();
    }

    private void ResetPrestrafe()
    {
        pre = landingPre = 1f;
        simpleBonus = simpleTurnRate = 0;
        simpleTicks = 0;
        kzPrestrafe.Reset(movementTime);
        simpleLeft = false;
        landingVelocity = Vector3.Zero;
    }

    public void SetViewRotation(Quaternion rotation)
    {
        var forward = Vector3.Transform(Vector3.UnitZ, rotation);
        yaw = MathF.Atan2(forward.X, forward.Z);
        pitch = MathF.Asin(Math.Clamp(forward.Y * gravitySign, -1f, 1f));
        viewRoll = GravityRoll;
        ViewYawDeltaDegrees = 0;
    }

    public void SetGravity(int sign)
    {
        sign = sign < 0 ? -1 : 1;
        if (sign == gravitySign) return;
        OnLadder = false; waterJumpRemaining = 0; Water = WaterLevel.None;
        // Preserve the collision box center when changing gravity direction.
        Feet += Up * Height;
        gravitySign = sign;
        // The source leaves the world-space view pitch unchanged on a gravity flip.
        pitch = -pitch;
        Grounded = false;
        GroundBody = 0;
        haveGroundPose = false;
        groundStateInitialized = false;
    }

    public bool IsClear(Vector3 feet, int sign, bool crouched = false, bool stuckRecovery = false)
    {
        float height = crouched ? CrouchingHeight : StandingHeight;
        var up = Vector3.UnitY * (sign < 0 ? -1 : 1);
        Vector3 center = feet + up * (height * .5f);
        return Portals.Any
            ? Portals.IsHullClear(HullQuery, center, Half(height), Skin, SolidMask, Up, Half(CrouchingHeight), stuckRecovery)
            : !Overlap(center, Half(height)).Any(h => h.Penetration > Skin);
    }

    // GOKZ's TryDepenetrateHull uses up to four penetration corrections of at most 32 HU.
    // This is used when a level anchor lies inside its own solid marker.
    public bool TryRecoverPosition(Vector3 feet, int sign, bool crouched, out Vector3 recovered)
    {
        recovered = feet;
        if (!float.IsFinite(feet.LengthSquared())) return false;
        Vector3 up = Vector3.UnitY * (sign < 0 ? -1 : 1);
        float height = crouched ? CrouchingHeight : StandingHeight;
        for (int i = 0; i < 4; i++)
        {
            if (IsClear(recovered, sign, crouched)) return true;
            var hits = Overlap(recovered + up * (height * .5f), Half(height));
            Vector3 push = Vector3.Zero;
            foreach (var hit in hits)
                if (hit.Penetration > Skin && float.IsFinite(hit.Normal.LengthSquared()) && hit.Normal.LengthSquared() > 1e-8f)
                    push += Vector3.Normalize(hit.Normal) * (hit.Penetration + Skin);
            if (push.LengthSquared() < 1e-10f) return false;
            float limit = 32f * UnitPerHu;
            if (push.Length() > limit) push = Vector3.Normalize(push) * limit;
            recovered += push;
        }
        return IsClear(recovered, sign, crouched);
    }

    private void RecoverAfterMove()
    {
        // SourceMovementCore.Move separates the committed hull after slide/step.
        // A failed bounded correction leaves the movement result unchanged.
        if (MoveEnabled && TryRecoverPosition(Feet, GravitySign, Crouched, out var recovered))
            Feet = recovered;
    }

    public void RestorePose(Vector3 feet, Quaternion rotation, Vector3 velocity,
        int sign = 1, bool crouched = false, float duckAmount = 0, Vector3 savedLadderNormal = default)
    {
        SetGravity(sign);
        Reset(feet, rotation);
        Crouched = crouched;
        DuckAmount = Math.Clamp(duckAmount, 0, 1);
        ducking = DuckAmount > 0 && DuckAmount < 1;
        Velocity = velocity;
        noclip = false;
        if (float.IsFinite(savedLadderNormal.LengthSquared()) && savedLadderNormal.LengthSquared() > .5f)
        {
            Vector3 normal = Vector3.Normalize(savedLadderNormal);
            var hit = Trace(Center(Feet, Height), Half(Height), -normal * (2f * UnitPerHu));
            if (hit is { } h && ladders.Contains(h.Entity))
            { OnLadder = true; ladderNormal = normal; ladderEntered = Tick; }
        }
    }
    public void SetNoclip(bool enabled)
    {
        if (noclip == enabled) return;
        noclip = enabled;
        if (enabled)
        {
            noclipSavedYaw = yaw;
            noclipSavedPitch = pitch;
            noclipSavedViewRoll = viewRoll;
            noclipSavedPortalEyeOffset = portalEyeOffsetWorld;
            // Unity: enter noclip captures free-camera state from cam; PlayerAiming view is untouched.
            noclipCameraWorld = RenderEyePosition;
            ToUnityEulerDegrees(CameraRotation, out noclipPitchDeg, out noclipYawDeg, out _);
            noclipRollDeg = gravitySign < 0 ? -180f : 0f;
            noclipBoost = 3.5f;
            OnLadder = false;
            waterJumpRemaining = 0;
            Water = WaterLevel.None;
            jumpAwaitingLanding = false;
            LandedAfterJump = false;
            Velocity = Vector3.Zero;
            Grounded = false;
            GroundBody = 0;
            haveGroundPose = false;
            groundStateInitialized = false;
            return;
        }
        // Unity: leave noclip resets the fly rig; collision pose + PlayerAiming view from before noclip.
        yaw = noclipSavedYaw;
        pitch = noclipSavedPitch;
        viewRoll = noclipSavedViewRoll;
        portalEyeOffsetWorld = noclipSavedPortalEyeOffset;
        ViewYawDeltaDegrees = 0;
    }

    public void SetVelocity(Vector3 velocity) => Velocity = velocity;

    private static Vector3 FiniteComponents(Vector3 value) => new(
        float.IsFinite(value.X) ? value.X : 0,
        float.IsFinite(value.Y) ? value.Y : 0,
        float.IsFinite(value.Z) ? value.Z : 0);

    private Vector3 CheckVelocity(Vector3 velocity)
    {
        // CGameMovement::CheckVelocity bounds each axis by the mode's sv_maxvelocity.
        float limit = (Mode == MovementMode.KzTimer ? 2000f : 3500f) * UnitPerHu;
        return Vector3.Clamp(FiniteComponents(velocity), new Vector3(-limit), new Vector3(limit));
    }

    private static Vector3[] CreateStuckOffsets()
    {
        var offsets = new List<Vector3>(54);
        float[] small = [-.125f, 0, .125f], vertical = [0, 1, 6], horizontal = [-2, 0, 2];
        foreach (float z in small) offsets.Add(new(0, 0, z));
        foreach (float y in small) offsets.Add(new(0, y, 0));
        foreach (float x in small) offsets.Add(new(x, 0, 0));
        foreach (float x in new[] { small[0], small[2] })
        foreach (float y in new[] { small[0], small[2] })
        foreach (float z in new[] { small[0], small[2] }) offsets.Add(new(x, y, z));
        foreach (float z in vertical) offsets.Add(new(0, 0, z));
        foreach (float y in horizontal) offsets.Add(new(0, y, 0));
        foreach (float x in horizontal) offsets.Add(new(x, 0, 0));
        foreach (float z in vertical)
        foreach (float x in horizontal)
        foreach (float y in horizontal) offsets.Add(new(x, y, z));
        offsets.Add(Vector3.Zero); // The source table has one zero-initialized final slot.
        return offsets.ToArray();
    }

    private bool IsShellCandidateClear(Vector3 feet)
    {
        if (Portals.Any) return IsClear(feet, GravitySign, Crouched);
        return !Overlap(Center(feet, Height), Half(Height))
            .Any(h => h.Penetration > MeshShellRecovery.ContactTolerance);
    }

    private bool IsStuckCommandBlocked()
    {
        if (!MoveEnabled || (stuckOffsetIndex == 0 && stuckCommand % 128 != 0)) return false;
        // Probe non-convex shell back faces ahead of ordinary solid recovery.
        if (meshShells.Count != 0)
        {
            Vector3 half = new(Radius, Height * .5f, Radius);
            var overlaps = Overlap(Center(Feet, Height), Half(Height));
            if (MeshShellRecovery.TryRecover(brushWorld is null ? physics : null, meshShells, overlaps, Feet, Up, half,
                IsShellCandidateClear, out var shellRecovered))
            {
                Feet = shellRecovered;
                stuckOffsetIndex = 0;
                return false;
            }
        }
        if (IsClear(Feet, GravitySign, Crouched, stuckRecovery: true))
        {
            stuckOffsetIndex = 0;
            return false;
        }
        if (movementTime - lastStuckCheckTime < .05f) return true;
        lastStuckCheckTime = movementTime;
        if (TryRecoverPosition(Feet, GravitySign, Crouched, out var recovered))
        {
            Feet = recovered; stuckOffsetIndex = 0; return false;
        }
        // Source stores offsets as X, forward, up. The adapter uses X, Y-up, Z.
        Vector3 offset = StuckOffsetsHu[(int)(stuckOffsetIndex++ % StuckOffsetsHu.Length)];
        Vector3 candidate = Feet + (Vector3.UnitX * offset.X + Vector3.UnitZ * offset.Y + Up * offset.Z) * UnitPerHu;
        if (!IsClear(candidate, GravitySign, Crouched, stuckRecovery: true)) return true;
        Feet = candidate; stuckOffsetIndex = 0;
        return false;
    }

    public void ApplyViewLook(Vector2 look, float lookScale)
    {
        if (look.LengthSquared() < 1e-12f) return;
        if (!float.IsFinite(lookScale) || lookScale <= 0) return;
        float horizontalLookScale = CameraSettings.LockView ? 0 : lookScale * CameraSettings.HorizontalSensitivity;
        float verticalLookScale = CameraSettings.LockView ? 0 : lookScale * CameraSettings.VerticalSensitivity;
        float previousYaw = yaw;
        yaw = MathF.IEEERemainder(yaw + look.X * horizontalLookScale * gravitySign, MathF.Tau);
        ViewYawDeltaDegrees = MathF.IEEERemainder(yaw - previousYaw, MathF.Tau) * (180f / MathF.PI);
        if (ViewYawDeltaDegrees <= -180f) ViewYawDeltaDegrees = 180f;
        pitch = CameraSettings.ClampPitch(pitch - look.Y * verticalLookScale, gravitySign);
    }

    public void ApplyNoclipViewLook(Vector2 look, float lookScale)
    {
        if (look.LengthSquared() < 1e-12f) return;
        if (!float.IsFinite(lookScale) || lookScale <= 0) return;
        if (CameraSettings.LockView) return;
        const float rad2Deg = 180f / MathF.PI;
        float horizontal = lookScale * CameraSettings.HorizontalSensitivity * rad2Deg;
        float vertical = lookScale * CameraSettings.VerticalSensitivity * rad2Deg;
        float gravityInputSign = gravitySign;
        noclipYawDeg = MathF.IEEERemainder(
            noclipYawDeg + look.X * horizontal * gravityInputSign, 360f);
        // Do not write ViewYawDeltaDegrees from noclip — body yaw is frozen until exit (Unity PlayerAiming disabled).
        // RidahSimpleCameraController: pitch += (MouseY * (invertY?1:-1)) * sensitivity * reverseGravity.
        noclipPitchDeg += look.Y * vertical * gravityInputSign;
        noclipPitchDeg = Math.Clamp(noclipPitchDeg, CameraSettings.MinYRotation, CameraSettings.MaxYRotation);
    }

    private static Quaternion FromUnityEulerDegrees(float eulerX, float eulerY, float eulerZ)
    {
        const float deg2Rad = MathF.PI / 180f;
        return Quaternion.CreateFromYawPitchRoll(eulerY * deg2Rad, eulerX * deg2Rad, eulerZ * deg2Rad);
    }

    private static void ToUnityEulerDegrees(Quaternion q, out float eulerX, out float eulerY, out float eulerZ)
    {
        const float rad2Deg = 180f / MathF.PI;
        float sinr_cosp = 2f * (q.W * q.Z + q.X * q.Y);
        float cosr_cosp = 1f - 2f * (q.Y * q.Y + q.Z * q.Z);
        eulerZ = MathF.Atan2(sinr_cosp, cosr_cosp) * rad2Deg;
        float sinp = 2f * (q.W * q.X - q.Y * q.Z);
        eulerX = MathF.Abs(sinp) >= 1f ? MathF.CopySign(90f, sinp) : MathF.Asin(sinp) * rad2Deg;
        float siny_cosp = 2f * (q.W * q.Y + q.Z * q.X);
        float cosy_cosp = 1f - 2f * (q.X * q.X + q.Y * q.Y);
        eulerY = MathF.Atan2(siny_cosp, cosy_cosp) * rad2Deg;
    }

    private static Vector3 NoclipRotateLocalTranslation(Vector3 local, float pitchDeg, float yawDeg) =>
        Vector3.Transform(local, FromUnityEulerDegrees(pitchDeg, yawDeg, 0f));

    public void Step(InputState input, float dt, float lookScale = 1f)
    {
        if (!float.IsFinite(dt) || dt <= 0 || dt > .05f)
            throw new ArgumentOutOfRangeException(nameof(dt));
        if (!float.IsFinite(lookScale) || lookScale <= 0)
            throw new ArgumentOutOfRangeException(nameof(lookScale));
        // Moving bodies are refreshed from the last Jolt pose snapshot before
        // any trace or overlap in this step.
        brushWorld?.RefreshDynamic(physics);
        Feet = FiniteComponents(Feet);
        Velocity = FiniteComponents(Velocity);
        Tick++;
        LandedAfterJump = false;
        movementTime += dt;
        PerfectJump = false;
        if (!noclip)
        {
            viewRoll += (GravityRoll - viewRoll) * Math.Clamp(dt * 5f, 0f, 1f);
            ApplyViewLook(input.Look, lookScale);
        }
        // SurfCharacter queues wheel-up as a jump press, without holding Jump.
        bool jumpDown = JumpEnabled && (input.JumpPressed || input.JumpHeld || input.Pressed.Contains("WheelUp"));
        if (jumpDown) lastJumpInput = Tick;

        var move = input.Move;
        if (move.LengthSquared() > 1) move = Vector2.Normalize(move);
        var forward = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw));
        var right = Vector3.Cross(Up, forward);
        var wish = forward * move.Y + right * move.X;

        if (noclip)
        {
            ApplyNoclipViewLook(input.Look, lookScale);
            // RidahSimpleCameraController: NewInputTranslationDirection + Movement + CameraState.Translate.
            float gravityInputSign = gravitySign;
            bool keyHeld(string key) => input.Held?.Contains(key) == true;
            float localVertical = (keyHeld("E") ? 1f : 0f) - (keyHeld("Q") ? 1f : 0f);
            Vector3 translation = new(move.X, localVertical, move.Y);
            translation.X *= gravityInputSign;
            translation.Y *= gravityInputSign;
            translation *= dt;
            if (input.Sprint) translation *= 5f;
            noclipBoost += input.WheelScrollDelta * 0.2f;
            translation *= MathF.Pow(2f, noclipBoost);
            noclipCameraWorld += NoclipRotateLocalTranslation(translation, noclipPitchDeg, noclipYawDeg);
            oldJump = input.JumpHeld;
            oldDuck = input.Crouch;
            oldGokzDuck = CrouchingEnabled && input.Crouch;
            oldGokzJump = jumpDown;
            return;
        }

        // Vanilla uses the Source stamina penalty. Both KZ modes set its costs to zero.
        stamina = MathF.Max(0, stamina - 60f * dt);
        stuckCommand++;
        RefreshWater();
        CarryGround(dt);
        bool wasGrounded = Grounded;
        // The Source adapter initializes ground state once, then GOKZ hooks and
        // CheckStuck see the previous command's ground state.
        if (!groundStateInitialized)
        {
            Grounded = FindGround(Grounded, out uint initialGround);
            GroundBody = Grounded ? initialGround : 0;
            groundStateInitialized = true;
            // Initial ground classification is not a landing command.
            wasGrounded = Grounded;
        }
        bool rawButtons = input.MoveLeftHeld || input.MoveRightHeld || input.MoveForwardHeld || input.MoveBackHeld;
        bool leftHeld = rawButtons ? input.MoveLeftHeld : move.X < 0;
        bool rightHeld = rawButtons ? input.MoveRightHeld : move.X > 0;
        bool forwardHeld = rawButtons ? input.MoveForwardHeld : move.Y > 0;
        bool backHeld = rawButtons ? input.MoveBackHeld : move.Y < 0;
        UpdatePrestrafe(leftHeld, rightHeld, forwardHeld, backHeld);
        bool duck = CrouchingEnabled && input.Crouch;
        // GOKZ suppresses a newly pressed duck and jump on the same ground command.
        if (Mode != MovementMode.Vanilla && Grounded && jumpDown && !oldGokzJump && duck && !oldGokzDuck)
            duck = false;
        // FixWaterBoost reads the post-plugin duck edge before Source processes ducking.
        if (Mode != MovementMode.Vanilla && Water >= WaterLevel.Waist && duck && !oldGokzDuck &&
            !Grounded && !Crouched)
        {
            Vector3 boosted = Feet + Up * (9f * UnitPerHu);
            if (IsClear(boosted, GravitySign, true)) Feet = boosted;
        }
        bool commandStartedCrouched = Crouched;
        // FixDisplacementStuck compares the previous command's starting hull
        // with the current hull, before Source processes the next duck transition.
        if (Mode != MovementMode.Vanilla && previousGokzCommandStartedCrouched && !Crouched &&
            !IsClear(Feet, GravitySign))
        {
            Velocity = previousGokzCommandVelocity;
            ducking = true;
        }
        previousGokzCommandStartedCrouched = commandStartedCrouched;
        previousGokzCommandVelocity = Velocity;
        oldGokzDuck = duck;
        oldGokzJump = jumpDown;
        if (IsStuckCommandBlocked())
        {
            oldJump = jumpDown; oldDuck = duck;
            AdvancePortalEyeOffset(dt);
            return;
        }
        Grounded = FindGround(Grounded, out uint ground);
        GroundBody = Grounded ? ground : 0;
        if (Grounded && !wasGrounded) Land();
        UpdateDuck(duck, dt);

        if (TryLadder(input, jumpDown, out Vector3 climb))
        {
            Vector3 ladderPreviousFeet = Feet;
            var moveResult = MoveEnabled
                ? Slide(Feet, climb, dt)
                : new SlideResult(Feet, climb, false);
            Feet = moveResult.Position; Velocity = moveResult.Velocity;
            RecoverAfterMove();
            Grounded = false; GroundBody = 0; haveGroundPose = false;
            if (MoveEnabled)
            {
                portalEnvironmentId = Portals.Any
                    ? Portals.FindPlayerPortalEnvironment(ladderPreviousFeet, Feet, Half(Height), Up, portalEnvironmentId)
                    : 0;
                TraversePortals(ladderPreviousFeet, dt);
            }
            AdvancePortalEyeOffset(dt);
            RefreshWater();
            oldJump = jumpDown; oldDuck = duck;
            return;
        }
        if (waterJumpRemaining > 0 || Water >= WaterLevel.Waist)
        {
            Vector3 waterPreviousFeet = Feet;
            Swim(input, jumpDown, dt);
            if (MoveEnabled)
            {
                portalEnvironmentId = Portals.Any
                    ? Portals.FindPlayerPortalEnvironment(waterPreviousFeet, Feet, Half(Height), Up, portalEnvironmentId)
                    : 0;
                TraversePortals(waterPreviousFeet, dt);
                RememberGround();
                RefreshWater();
            }
            AdvancePortalEyeOffset(dt);
            oldJump = jumpDown; oldDuck = duck;
            return;
        }

        Vector3 velocity = Velocity;
        float vertical = Vector3.Dot(velocity, Up);
        if (Grounded && vertical < 0) vertical = 0;
        velocity = ProjectHorizontal(velocity) + Up * vertical;
        float gravity = 800f * UnitPerHu;
        if (!Grounded) velocity -= Up * (gravity * dt * .5f);

        bool jump = (jumpDown) && !oldJump && Grounded && !AntiBhop;
        if (jump)
        {
            hasWalkMovedSinceLastJump = false;
            // GOKZ IsHitPerfJump: _landedThisTick = _landingTick == _movementTick-1.
            // Landing is recorded within the tick (Land() sets lastLanding=Tick),
            // so a jump in the SAME tick is NOT a perf. Require the landing to
            // be exactly the previous tick (==1), not <=1.
            bool perf = lastLanding >= 0 && (Mode == MovementMode.SimpleKz
                ? Tick - lastLanding == 1 || (Tick - lastLanding <= 3 && Tick - lastLanding >= 1 && Tick - lastJumpInput <= 3)
                : Tick - lastLanding == 1);
            var horizontal = ProjectHorizontal(velocity);
            if (perf && Mode == MovementMode.SimpleKz)
            {
                float speedHu = ProjectHorizontal(landingVelocity).Length() * HuPerUnit;
                float takeoff = speedHu > 250f ? MathF.Min(speedHu, (.2f * speedHu + 200f) * landingPre) : speedHu;
                var direction = ProjectHorizontal(landingVelocity);
                if (direction.LengthSquared() <= 1e-6f)
                    direction = horizontal;
                if (direction.LengthSquared() > 1e-10f)
                    horizontal = Vector3.Normalize(direction) * (takeoff * UnitPerHu);
                if (Tick - lastLanding > 1 || takeoff > 250f)
                    pre = landingPre;
            }
            else if (perf && Mode == MovementMode.KzTimer && horizontal.Length() * HuPerUnit > 380f)
                horizontal = Vector3.Normalize(horizontal) * (380f * UnitPerHu);

            PerfectJump = perf && Mode != MovementMode.Vanilla;
            LastJumpWasPerfect = PerfectJump;
            JumpCount++;
            jumpAwaitingLanding = true;
            LastJumpWasDuck = Crouched || duck || DuckAmount > 0;
            LastTakeoffSpeedHu = horizontal.Length() * HuPerUnit;
            float jumpVertical = Crouched ? 301.993377f * UnitPerHu :
                Vector3.Dot(velocity, Up) + 301.993377f * UnitPerHu;
            float jumpImpulseHu = MathF.Abs((jumpVertical - Vector3.Dot(velocity, Up)) * HuPerUnit);
            jumpVertical *= Math.Clamp(1f - stamina / 100f, 0f, 1f) * groundSurface.JumpFactor;
            velocity = horizontal + Up * jumpVertical + groundVelocity;
            if (Mode == MovementMode.SimpleKz && perf && Tick - lastLanding <= 1)
                NerfRealPerfOrigin(velocity);
            // Source's jump branch calls FinishGravity immediately.
            velocity -= Up * (gravity * dt * .5f);
            if (Mode == MovementMode.Vanilla)
                stamina = Math.Clamp(stamina + .08f * jumpImpulseHu, 0f, 80f);
            Grounded = false;
            GroundBody = 0;
            haveGroundPose = false;
        }

        if (Grounded)
        {
            hasWalkMovedSinceLastJump = true;
            var horizontal = ProjectHorizontal(velocity);
            float speed = horizontal.Length();
            if (speed >= .1f / HuPerUnit)
            {
                float friction = (Mode == MovementMode.KzTimer ? 5f : 5.2f) * groundSurface.Friction;
                float drop = MathF.Max(speed, 80f * UnitPerHu) * friction * dt;
                horizontal *= MathF.Max(0, speed - drop) / speed;
            }
            horizontal = CheckVelocity(horizontal);
            float max = PlayerMaxSpeed * lastGroundSpeedFactor;
            float duckScale = 1f - .66f * DuckAmount;
            max *= duckScale;
            bool duckButtonDown = effectiveDuck || ducking || Crouched;
            bool walking = input.Sprint && !duckButtonDown;
            if (walking && speed * HuPerUnit < PlayerMaxSpeed * HuPerUnit * .52f + 25f) max *= .52f;
            float commandCrop = duckButtonDown ? duckScale : 1f;
            float wishSpeed = MathF.Min(wish.Length() * 450f * UnitPerHu, max / MathF.Max(.000001f, commandCrop)) * commandCrop;
            float movementScale = duckButtonDown ? .34f : walking ? .52f : 1f;
            horizontal = Accelerate(horizontal, wish, wishSpeed, (Mode == MovementMode.Vanilla ? 5.5f : 6.5f) * groundSurface.Friction,
                MathF.Max(250f * UnitPerHu, wishSpeed) * movementScale, walking, dt);
            if (horizontal.Length() > max) horizontal = Vector3.Normalize(horizontal) * max;
            velocity = horizontal;
        }
        else
        {
            velocity = CheckVelocity(velocity);
            float duckScale = 1f - .66f * DuckAmount;
            float commandCrop = effectiveDuck || ducking || Crouched ? duckScale : 1f;
            float maxWish = PlayerMaxSpeed * duckScale * lastGroundSpeedFactor;
            float wishSpeed = MathF.Min(wish.Length() * 450f * UnitPerHu, maxWish / MathF.Max(.000001f, commandCrop)) *
                commandCrop / MathF.Max(1, Mode == MovementMode.KzTimer ? kzPrestrafe.StoredMultiplier : pre);
            if (wish.LengthSquared() > 1e-8f)
            {
                var dir = Vector3.Normalize(wish);
                float add = MathF.Min(wishSpeed, 30f * UnitPerHu) - Vector3.Dot(velocity, dir);
                if (add > 0)
                {
                    float accel = (Mode == MovementMode.Vanilla ? 12f : 100f) * wishSpeed * dt * groundSurface.Friction;
                    velocity += dir * MathF.Min(add, accel);
                }
            }
        }

        var ordinary = MoveEnabled ? Slide(Feet, velocity, dt) : new SlideResult(Feet, velocity, false);
        var result = ordinary;
        if (Grounded && ordinary.Blocked && ProjectHorizontal(velocity).LengthSquared() > 1e-8f)
            result = TryStep(Feet, velocity, dt, ordinary);
        Vector3 previousFeet = Feet;
        Feet = result.Position;
        RecoverAfterMove();
        velocity = result.Velocity;
        bool priorGround = Grounded;
        Velocity = velocity;
        Grounded = FindGround(priorGround, out ground);
        GroundBody = Grounded ? ground : 0;
        if (Grounded)
        {
            if (!priorGround) Land();
            Velocity = ProjectHorizontal(Velocity);
        }
        else
        {
            Velocity -= Up * (gravity * dt * .5f);
            haveGroundPose = false;
        }
        Velocity = CheckVelocity(Velocity);
        if (MoveEnabled)
        {
            portalEnvironmentId = Portals.Any
                ? Portals.FindPlayerPortalEnvironment(previousFeet, Feet, Half(Height), Up, portalEnvironmentId)
                : 0;
            TraversePortals(previousFeet, dt);
        }
        // Unity SurfCharacter.FixedUpdate decays after PortalablePlayer applies
        // the pending teleport eye offset, so the first rendered portal frame
        // must include this command's decay as well.
        AdvancePortalEyeOffset(dt);
        RememberGround();
        RefreshWater();
        oldJump = jumpDown;
        oldDuck = duck;
    }

    // Scene water is sampled at the Source feet, waist and eye positions.
    // A volume must be a sensor with Role "water".
    private void RefreshWater()
    {
        Water = WaterLevel.None; waterIsSlime = false;
        if (waterVolumes.Count == 0) return;
        const float pointRadius = .0001f;
        // D33: water volumes are non-solid colliders, so their overlap test uses
        // the same Source brush world (sensor list) instead of Jolt sensors.
        HashSet<uint> At(Vector3 point) =>
            (brushWorld is not null
                ? brushWorld.OverlapSensors(point, new Vector3(pointRadius), uint.MaxValue, 0)
                : physics.OverlapBox(point, new Vector3(pointRadius), Quaternion.Identity, sensors: true))
            .Where(h => waterVolumes.ContainsKey(h.Entity))
            .Select(h => h.Entity).ToHashSet();
        var feet = At(Feet + Up * UnitPerHu);
        if (feet.Count == 0) return;
        Water = WaterLevel.Feet;
        var waist = At(Feet + Up * (Height * .5f));
        waist.IntersectWith(feet);
        var active = feet;
        if (waist.Count != 0)
        {
            Water = WaterLevel.Waist; active = waist;
            var eyes = At(EyePosition);
            eyes.IntersectWith(waist);
            if (eyes.Count != 0) { Water = WaterLevel.Eyes; active = eyes; }
        }
        waterIsSlime = waterVolumes[active.Min()].Properties.GetValueOrDefault("waterType") == "slime";
    }

    // Source checks behind a falling player after the ordinary ladder probe fails.
    private bool TryCatchLadderEdge(bool wasOnLadder, out PhysicsHit hit)
    {
        hit = default;
        if (!hasWalkMovedSinceLastJump || wasOnLadder || Grounded) return false;
        float verticalHu = Vector3.Dot(Velocity, Up) * HuPerUnit;
        if (verticalHu > 0 || verticalHu <= -50f) return false;
        Vector3 lateral = ProjectHorizontal(Velocity);
        if (MathF.Abs(lateral.X) <= 1e-6f || MathF.Abs(lateral.Z) <= 1e-6f ||
            Velocity.LengthSquared() < 1e-6f) return false;
        Vector3 start = Center(Feet, Height) - Up * (6f * UnitPerHu);
        Vector3 end = Center(Feet, Height) - Vector3.Normalize(Velocity) * (24f * UnitPerHu);
        var candidate = Trace(start, Half(Height), end - start);
        if (candidate is not { } h || !ladders.Contains(h.Entity) ||
            MathF.Abs(Vector3.Dot(h.Normal, Up) - 1f) < 1e-6f || !float.IsFinite(h.Point.LengthSquared())) return false;
        Feet = h.Point + h.Normal * (Radius + Skin) - Up * (Height * .5f);
        Velocity = Vector3.Zero;
        hit = h;
        return true;
    }

    // Ladder acquisition uses a 2-HU hull probe against solid surfaces.
    private bool TryLadder(InputState input, bool jumpDown, out Vector3 velocity)
    {
        velocity = Vector3.Zero;
        if (ladders.Count == 0) return false;
        bool wasOnLadder = OnLadder;
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, ViewRotation);
        Vector3 right = Vector3.Transform(Vector3.UnitX, ViewRotation);
        Vector3 wish = forward * input.Move.Y + right * input.Move.X;
        if (!wasOnLadder && wish.LengthSquared() < 1e-8f) return false;
        Vector3 probe = wasOnLadder ? -ladderNormal : Vector3.Normalize(wish);
        var hit = Trace(Center(Feet, Height), Half(Height), probe * (2f * UnitPerHu));
        PhysicsHit h;
        if (hit is { } ordinary && ladders.Contains(ordinary.Entity) && Vector3.Dot(ordinary.Normal, Up) < .999999f)
            h = ordinary;
        else if (!TryCatchLadderEdge(wasOnLadder, out h))
        { OnLadder = false; return false; }

        ladderNormal = Vector3.Normalize(h.Normal);
        if (!wasOnLadder) ladderEntered = Tick;
        bool jumping = jumpDown;
        if (jumping && (Tick - ladderEntered) * TickInterval >= .2f)
        {
            OnLadder = false; Grounded = false; GroundBody = 0; haveGroundPose = false;
            Velocity = ladderNormal * (270f * UnitPerHu);
            return false;
        }

        if (jumping) velocity = Velocity;
        else
        {
            Vector3 desired = wish * (200f * UnitPerHu * (CrouchingEnabled && input.Crouch || input.Sprint ? .34f : 1f));
            Vector3 perp = Vector3.Cross(Up, ladderNormal);
            if (perp.LengthSquared() < 1e-8f) perp = Vector3.UnitX;
            else perp = Vector3.Normalize(perp);
            Vector3 ladderUp = Vector3.Normalize(Vector3.Cross(ladderNormal, perp));
            float normal = Vector3.Dot(desired, ladderNormal);
            Vector3 lateral = desired - ladderNormal * normal;
            float alongUp = Vector3.Dot(lateral, ladderUp), across = Vector3.Dot(lateral, perp);
            var angle = perp * across + ladderNormal * normal;
            if (angle.LengthSquared() > 1e-8f && Vector3.Dot(Vector3.Normalize(angle), ladderNormal) < -.707f)
                lateral = ladderUp * alongUp + perp * (.2f * across);
            velocity = (lateral - ladderUp * normal) * (Mode == MovementMode.Vanilla ? .78f : 1f);
            if (Grounded && normal > 0) velocity += ladderNormal * (200f * UnitPerHu);
        }
        OnLadder = true;
        return true;
    }

    private void TryWaterJump(ref Vector3 velocity)
    {
        if (Water != WaterLevel.Waist || Vector3.Dot(velocity, Up) < -180f * UnitPerHu) return;
        Vector3 flat = ProjectHorizontal(velocity);
        Vector3 forward = ProjectHorizontal(Vector3.Transform(Vector3.UnitZ, ViewRotation));
        if (flat.LengthSquared() < 1e-8f || forward.LengthSquared() < 1e-8f) return;
        forward = Vector3.Normalize(forward);
        if (Vector3.Dot(Vector3.Normalize(flat), forward) < 0) return;
        Vector3 delta = forward * (24f * UnitPerHu);
        var waistHit = Trace(Feet + Up * (Height * .5f), Half(Height), delta);
        if (waistHit is not { } h) return;
        Vector3 eyeStart = EyePosition + Up * (8f * UnitPerHu);
        if (Trace(eyeStart, Half(Height), delta) != null) return;
        var landing = Trace(eyeStart + delta, Half(Height), -Up * (1024f * UnitPerHu));
        if (landing is not { } land || Vector3.Dot(land.Normal, Up) < WalkableNormal) return;
        waterJumpRemaining = 2f;
        waterJumpVelocity = -50f * UnitPerHu * h.Normal;
        velocity = waterJumpVelocity + Up * (256f * UnitPerHu);
        Grounded = false; GroundBody = 0;
    }

    private void Swim(InputState input, bool jumpDown, float dt)
    {
        Vector3 velocity = Velocity;
        bool activeJump = waterJumpRemaining > 0;
        if (activeJump)
        {
            waterJumpRemaining = MathF.Max(0, waterJumpRemaining - dt);
            velocity = waterJumpVelocity + Up * Vector3.Dot(velocity, Up);
            if (Water == WaterLevel.None) waterJumpRemaining = 0;
        }
        else
        {
            TryWaterJump(ref velocity);
            if (jumpDown)
            {
                float impulse = waterIsSlime ? 80f : 100f;
                velocity = ProjectHorizontal(velocity) + Up * (impulse * UnitPerHu);
                Grounded = false; GroundBody = 0;
            }
            float speed = velocity.Length();
            if (speed < .1f / HuPerUnit) velocity = Vector3.Zero;
            else
            {
                float friction = (Mode == MovementMode.KzTimer ? 5f : 5.2f) * groundSurface.Friction;
                float newSpeed = MathF.Max(0, speed - dt * speed * friction);
                velocity = newSpeed < .1f / HuPerUnit ? Vector3.Zero : velocity * (newSpeed / speed);
            }
            velocity = CheckVelocity(velocity);
            float max = PlayerMaxSpeed * lastGroundSpeedFactor;
            bool duckButtonDown = effectiveDuck || ducking || Crouched;
            float commandCrop = duckButtonDown ? 1f - .66f * DuckAmount : 1f;
            max *= commandCrop;
            if (!duckButtonDown && input.Sprint &&
                ProjectHorizontal(velocity).Length() * HuPerUnit < PlayerMaxSpeed * HuPerUnit * .52f + 25f)
                max *= .52f;
            Vector3 forward = Vector3.Transform(Vector3.UnitZ, ViewRotation);
            Vector3 right = Vector3.Transform(Vector3.UnitX, ViewRotation);
            Vector2 move = input.Move;
            if (move.LengthSquared() > 1) move = Vector2.Normalize(move);
            Vector2 command = move * (450f * UnitPerHu * commandCrop);
            float commandSpeed = command.Length();
            if (commandSpeed > max) command *= max / commandSpeed;
            Vector3 wish = forward * command.Y + right * command.X;
            if (jumpDown) wish += Up * (320f * UnitPerHu);
            else if (MathF.Abs(command.X) < .0001f && MathF.Abs(command.Y) < .0001f) wish -= Up * (60f * UnitPerHu);
            else wish += Up * Math.Clamp(command.Y * Vector3.Dot(forward, Up) * 2f, 0, 320f * UnitPerHu);
            float wishLength = MathF.Min(wish.Length(), max) * .8f;
            if (wish.LengthSquared() > 1e-8f && wishLength >= .1f / HuPerUnit && wishLength > velocity.Length())
                velocity += Vector3.Normalize(wish) * MathF.Min(10f * wishLength * dt * groundSurface.Friction, wishLength - velocity.Length());
        }
        var result = MoveEnabled
            ? Slide(Feet, velocity, dt)
            : new SlideResult(Feet, velocity, false);
        Feet = result.Position; Velocity = result.Velocity;
        RecoverAfterMove();
        bool prior = Grounded;
        if (!activeJump)
        {
            Grounded = FindGround(prior, out uint ground);
            GroundBody = Grounded ? ground : 0;
            if (Grounded)
            {
                if (!prior) Land();
                Velocity = ProjectHorizontal(Velocity);
            }
        }
        Velocity = CheckVelocity(Velocity);
        RememberGround(); RefreshWater();
    }
    private void Land()
    {
        if (Mode == MovementMode.Vanilla)
        {
            float fallSpeedHu = MathF.Max(0f, -Vector3.Dot(Velocity, Up) * HuPerUnit);
            stamina = Math.Clamp(stamina + .05f * fallSpeedHu, 0f, 80f);
        }
        if (Mode != MovementMode.Vanilla)
        {
            float distance = (Mode == MovementMode.KzTimer ? 2000f : 3500f) * UnitPerHu;
            if (Trace(Center(Feet, CrouchingHeight), Half(CrouchingHeight), -Up * distance, brushOnly: true) is { } slope)
                Velocity = GokzSlopeFix.Apply(Velocity, slope.Normal, Up);
        }
        if (jumpAwaitingLanding)
        {
            LandedAfterJump = true;
            jumpAwaitingLanding = false;
        }
        lastLanding = Tick;
        landingVelocity = ProjectHorizontal(Velocity);
        landingPre = pre;
    }

    private Vector3 ProjectHorizontal(Vector3 v) => v - Up * Vector3.Dot(v, Up);

    private static Vector3 Accelerate(Vector3 velocity, Vector3 wish, float speed,
        float acceleration, float scale, bool walking, float dt)
    {
        if (wish.LengthSquared() < 1e-8f || speed <= 0) return velocity;
        var dir = Vector3.Normalize(wish);
        float projection = Vector3.Dot(velocity, dir);
        float add = speed - projection;
        if (add <= 0) return velocity;
        // CCSGameMovement::Accelerate attenuates walking within 5 HU/s of its goal.
        float goal = scale;
        float tolerance = 5f * UnitPerHu;
        float factor = walking ? Math.Clamp(1f - MathF.Max(0, MathF.Max(0, projection) - (goal - tolerance)) / tolerance, 0, 1) : 1f;
        return velocity + dir * MathF.Min(add, acceleration * scale * factor * dt);
    }

    private void UpdatePrestrafe(bool leftHeld, bool rightHeld, bool forwardHeld, bool backHeld)
    {
        if (Mode == MovementMode.Vanilla) { pre = 1; return; }
        float speed = ProjectHorizontal(Velocity).Length();
        float yawDegrees = ViewYawDeltaDegrees;
        if (Mode == MovementMode.SimpleKz)
        {
            simpleTicks++;
            if (speed < 1e-6f) { simpleBonus = simpleTurnRate = 0; pre = 1; return; }
            float baseSpeed = MathF.Min(250f * UnitPerHu, speed / MathF.Max(1f, pre));
            float bonus = simpleBonus;
            bool validButtons = (forwardHeld ^ backHeld) || (leftHeld ^ rightHeld);
            if (!Grounded) bonus -= .2824f * UnitPerHu;
            else if (MathF.Abs(yawDegrees) > .0001f && validButtons)
            {
                bool left = yawDegrees < 0;
                if (left != simpleLeft)
                {
                    simpleBonus = simpleTurnRate = 0;
                    pre = 1;
                    bonus = 0;
                }
                simpleLeft = left;
                float rate = MathF.Min(.703125f, MathF.Abs(yawDegrees));
                int gap = simpleTicks;
                if (gap <= 3) rate /= Math.Max(1, gap);
                simpleTurnRate = MathF.Max(rate, simpleTurnRate - .015625f * (gap <= 3 ? gap : 1));
                bonus += .35f * UnitPerHu * Math.Clamp(simpleTurnRate / .703125f, 0, 1) *
                    (baseSpeed / (250f * UnitPerHu)) * (gap <= 3 ? gap : 1);
                simpleTicks = 0;
            }
            else if (simpleTicks > 3) simpleTurnRate = MathF.Max(0, simpleTurnRate - .015625f);
            float maxBonus = 26.54321f * UnitPerHu * Math.Clamp(baseSpeed / (250f * UnitPerHu), 0, 1) *
                MathF.Min(1, simpleTurnRate / .703125f);
            simpleBonus = Math.Clamp(bonus, 0, maxBonus);
            pre = 1 + simpleBonus / MathF.Max(baseSpeed, 1e-6f);
            return;
        }
        // KZTimer samples the velocity before friction and clamps view pitch to
        // 70 degrees for its forward-direction test.
        float viewPitch = Math.Clamp(pitch, -70f * MathF.PI / 180f, 70f * MathF.PI / 180f);
        Vector3 view = new Vector3(MathF.Sin(yaw), 0, MathF.Cos(yaw)) * MathF.Cos(viewPitch)
            + Up * MathF.Sin(viewPitch);
        bool movingForward = Velocity.LengthSquared() >= 1e-6f &&
            Vector3.Dot(Vector3.Normalize(Velocity), view) > 0;
        pre = kzPrestrafe.Update(Grounded, MathF.Abs(yawDegrees) > .0001f, yawDegrees < 0,
            leftHeld, rightHeld, speed * HuPerUnit, movingForward, movementTime);
    }

    private void UpdateDuck(bool pressed, float dt)
    {
        // CCSGameMovement::CheckParameters and the GOKZ mode-specific slowdown rules.
        if (Mode == MovementMode.SimpleKz)
        {
            if (!ducking && duckSpeed < 8f) duckSpeed = 8f;
            else if (duckSpeed < 6.0234375f) duckSpeed = 6.0234375f;
        }
        else if (Mode == MovementMode.KzTimer && oldDuck && !pressed) duckSpeed = 8f;
        if (pressed != oldDuck) duckSpeed = MathF.Max(0, duckSpeed - 2f);
        float betweenDucks = Mode == MovementMode.Vanilla ? .4f : 0;
        bool effective = pressed && duckSpeed >= 1.5f &&
            (Crouched || movementTime >= lastDuckTime + betweenDucks);
        effectiveDuck = effective;

        duckSpeed = MathF.Min(8, duckSpeed + 3f * dt);
        if (duckSpeed >= 8) lastFullDuckSpeedPosition = Feet;
        else if ((DuckAmount <= 0 || DuckAmount >= 1) &&
            ProjectHorizontal(Feet - lastFullDuckSpeedPosition).LengthSquared() > MathF.Pow(64f * UnitPerHu, 2))
            duckSpeed = MathF.Min(8, duckSpeed + 6f * dt);

        if ((!effective && DuckAmount > 0) || (effective && DuckAmount < 1)) ducking = true;
        if (effective && ducking)
        {
            DuckAmount = MathF.Min(1, DuckAmount + duckSpeed * .8f * dt);
            if (DuckAmount >= 1 || !Grounded)
            {
                if (!Crouched && !Grounded && !OnLadder) Feet += Up * (9f * UnitPerHu);
                DuckAmount = 1; ducking = false; Crouched = true;
                lastDuckTime = movementTime;
                FixPlayerCrouchStuck();
            }
        }
        if (!effective && ducking)
        {
            bool justLandedDucked = Mode != MovementMode.Vanilla && lastLanding == Tick - 1 &&
                Crouched && DuckAmount >= 1;
            Vector3 standFeet = !Grounded && !OnLadder ? Feet - Up * (9f * UnitPerHu) : Feet;
            bool clear = !justLandedDucked && CanOccupy(standFeet, StandingHeight);
            if (clear && !Grounded && !OnLadder)
                clear = Trace(Center(Feet, StandingHeight), Half(StandingHeight), standFeet - Feet) == null;
            if (!clear)
            {
                DuckAmount = 1; Crouched = true; ducking = false;
                return;
            }
            Crouched = false;
            DuckAmount = MathF.Max(0, DuckAmount - MathF.Max(1.5f, duckSpeed) * dt);
            if (DuckAmount <= 0 || (!Grounded && !OnLadder))
            {
                if (!Grounded && !OnLadder) Feet = standFeet;
                DuckAmount = 0; ducking = false; Crouched = false;
            }
        }
    }

    private void FixPlayerCrouchStuck()
    {
        Vector3 original = Feet;
        if (CanOccupy(original, CrouchingHeight)) return;
        for (int i = 1; i <= 36; i++)
            if (CanOccupy(original + Up * (i * UnitPerHu), CrouchingHeight))
            {
                Feet = original + Up * (i * UnitPerHu);
                return;
            }
        Feet = original;
    }

    private Vector3 Half(float height) => new(
        Radius - Skin, height * .5f - Skin, Radius - Skin);
    private Vector3 Center(Vector3 feet, float height) => feet + Up * (height * .5f);
    private bool CanOccupy(Vector3 feet, float height) =>
        Portals.Any
            ? Portals.IsHullClear(HullQuery, Center(feet, height), Half(height), Skin, SolidMask, Up, Half(CrouchingHeight))
            : !Overlap(Center(feet, height), Half(height)).Any(h => h.Penetration > Skin);

    // D33: every solid query (static world, dynamic/kinematic bodies and
    // irregular mesh/sphere/capsule geometry) uses Source brush planes when the
    // brush world is available. Overlap follows CM_TestBoxInBrush: the hull
    // overlaps when it is not wholly in front of any side plane, and the
    // penetration is the distance back to the limiting plane. The hull's Skin
    // shrink keeps a resting hull clear of the floor plane.
    private IReadOnlyList<PhysicsHit> Overlap(Vector3 center, Vector3 half, bool staticOnly = false) =>
        brushWorld is not null
            ? brushWorld.OverlapBox(center, half, SolidMask, 0, staticOnly)
            : physics.OverlapBox(center, half, NoRotation, SolidMask);

    // Non-solid volume queries (water, trigger zones, interact rays). The real
    // game path answers these from the Source sensor brushes; tests without an
    // entity->body map keep the Jolt sensor query.
    internal IReadOnlyList<PhysicsHit> OverlapSensors(Vector3 center, Vector3 half) =>
        brushWorld is not null
            ? brushWorld.OverlapSensors(center, half, uint.MaxValue, 0)
            : physics.OverlapBox(center, half, NoRotation, sensors: true);

    internal PhysicsHit? RaycastSensors(Vector3 origin, Vector3 displacement) =>
        brushWorld is not null
            ? brushWorld.RaycastSensors(origin, displacement, uint.MaxValue, 0)
            : physics.Raycast(origin, displacement, sensors: true);

    private PhysicsHit? Trace(Vector3 center, Vector3 half, Vector3 delta, bool brushOnly = false,
        bool standableOnly = false, uint ignoreBody = 0)
    {
        if (delta.LengthSquared() < 1e-12f) return null;
        PhysicsHit? nearest = null;
        // D33: Source brush trace replaces the Jolt hull sweep for every covered
        // solid (static, dynamic/kinematic and irregular shapes). Jolt is only
        // queried when a test or caller has no entity->body map (legacy path).
        bool usesBrushes = brushWorld is not null;
        IEnumerable<PhysicsHit> candidates = usesBrushes
            ? brushWorld!.SweepBoxAll(center, half, delta, SolidMask, ignoreBody, staticOnly: brushOnly)
            : physics.SweepBoxAll(center, half, NoRotation, delta, mask: SolidMask, ignore: ignoreBody);
        foreach (var raw in candidates)
        {
            var hit = raw;
            // Source brush hits already carry the exact brush plane normal; the
            // Jolt convex-sweep normal recovery below must not rewrite them.
            if (!usesBrushes && hit.Fraction > 1e-5f && hit.Penetration <= Skin * 2)
            {
                // Convex sweep separating axes can deviate from the contacted face.
                // Confirm a nearby face on the same body before using its plane.
                float upDot = MathF.Abs(Vector3.Dot(hit.Normal, Up));
                if (upDot > .001f && upDot < .999f)
                {
                    var face = physics.Raycast(hit.Point + hit.Normal * .05f, -hit.Normal * .1f, SolidMask);
                    if (face is { } surface && surface.Body == hit.Body &&
                        Vector3.DistanceSquared(surface.Point, hit.Point) <= .01f * .01f &&
                        Vector3.Dot(surface.Normal, hit.Normal) >= .95f)
                    {
                        Vector3 at = center + delta * hit.Fraction;
                        float separation = Vector3.Dot(at - surface.Point, surface.Normal) -
                            Vector3.Dot(Vector3.Abs(surface.Normal), half);
                        // Keep edge contacts on their sweep plane when the face does not support the hull.
                        if (MathF.Abs(separation) <= Skin * 4)
                            hit = hit with { Normal = surface.Normal };
                    }
                }
            }
            if (!usesBrushes && brushOnly && nonBrushEntities.Contains(hit.Entity)) continue;
            if (hit.Fraction <= 1e-5f)
            {
                if (!usesBrushes && hit.Penetration <= Skin * 2)
                {
                    // Recover the contact plane when a shallow cast reports the opposite cast direction.
                    foreach (var contact in Overlap(center, half + new Vector3(Skin * 2)))
                    {
                        if (contact.Body != hit.Body) continue;
                        hit = hit with { Normal = contact.Normal };
                        break;
                    }
                }
                // A hull can initially overlap a surface behind a portal. Permit motion out of a contact.
                if (Vector3.Dot(delta, hit.Normal) >= -1e-7f) continue;
            }
            if (Portals.Any && Portals.CanIgnoreSurface(hit, center, half, delta, Up, Half(CrouchingHeight))) continue;
            if (standableOnly && Vector3.Dot(hit.Normal, Up) < WalkableNormal) continue;
            if (nearest is not { } n || hit.Fraction < n.Fraction ||
                (hit.Fraction == n.Fraction && hit.Body < n.Body)) nearest = hit;
        }
        // Unity Portal.cs:287 s_remotePreSimulationEnabled = false: player movement does not pre-simulate remote hulls.
        return nearest;
    }
    // SimpleKZ traces the active hull down two HU on an immediate perf jump.
    private void NerfRealPerfOrigin(Vector3 processingVelocity)
    {
        if (Vector3.Dot(processingVelocity, Up) < 1e-6f) return;
        float distance = 2f * UnitPerHu;
        if (Trace(Center(Feet, Height), Half(Height), -Up * distance) is { } hit)
            Feet -= Up * MathF.Max(0, hit.Fraction * distance - Skin);
    }

    private bool FindGround(bool wasGrounded, out uint body)
    {
        body = 0;
        groundSurface = SourceSurfaceData.Default;
        if (Vector3.Dot(Velocity, Up) > 140f * UnitPerHu) return false;
        float distance = 2f * UnitPerHu + Skin + (wasGrounded ? StepHeight : 0);
        Vector3 center = Center(Feet, Height);
        Vector3 half = Half(Height);
        Vector3 delta = -Up * distance;
        var full = Trace(center, half, delta);
        PhysicsHit? ground = full is { } first && Vector3.Dot(first.Normal, Up) >= WalkableNormal
            ? first : null;
        if (ground is null && full is not null)
        {
            // The Unity port checks all full-hull hits for a standable plane.
            var standable = Trace(center, half, delta, standableOnly: true);
            if (standable is { } s) ground = s with { Fraction = full.Value.Fraction };
        }
        if (ground is null)
        {
            // Source TracePlayerBBoxForGround retries the four horizontal quadrants in order.
            Vector3 quadrant = new(half.X * .5f, half.Y, half.Z * .5f);
            for (int i = 0; i < 4; i++)
            {
                float x = (i == 0 || i == 2) ? -quadrant.X : quadrant.X;
                float z = (i == 0 || i == 3) ? -quadrant.Z : quadrant.Z;
                var candidate = Trace(center + new Vector3(x, 0, z), quadrant, delta, standableOnly: true);
                if (candidate is not { } q || Vector3.Dot(q.Normal, Up) < WalkableNormal) continue;
                // Source retains the full-hull trace fraction and end position on a quadrant match.
                ground = full is { } original ? q with { Fraction = original.Fraction } : q;
                break;
            }
        }
        if (ground is not { } h) return false;
        Feet -= Up * MathF.Max(0, h.Fraction * distance - Skin);
        body = h.Body;
        groundSurface = surfaces.GetValueOrDefault(h.Entity, SourceSurfaceData.Default);
        lastGroundSpeedFactor = groundSurface.MaxSpeedFactor;
        return true;
    }

    private readonly record struct SlideResult(Vector3 Position, Vector3 Velocity, bool Blocked);

    private static Vector3 NormalizePlane(Vector3 normal)
    {
        float lengthSquared = normal.LengthSquared();
        return float.IsFinite(lengthSquared) && lengthSquared > 1e-10f
            ? normal / MathF.Sqrt(lengthSquared) : Vector3.Zero;
    }

    private static Vector3 ClipVelocity(Vector3 velocity, Vector3 normal)
    {
        // Source calculates and corrects the clip in Hammer units. The sign of
        // the residual depends on rounding, so preserve its scalar operation order.
        Vector3 input = velocity / UnitPerHu;
        float backoff = input.X * normal.X + input.Y * normal.Y + input.Z * normal.Z;
        Vector3 clipped = new(input.X - normal.X * backoff, input.Y - normal.Y * backoff,
            input.Z - normal.Z * backoff);
        float adjust = clipped.X * normal.X + clipped.Y * normal.Y + clipped.Z * normal.Z;
        if (adjust < 0)
        {
            adjust = MathF.Min(adjust, -.03125f);
            clipped = new(clipped.X - normal.X * adjust, clipped.Y - normal.Y * adjust,
                clipped.Z - normal.Z * adjust);
        }
        return clipped * UnitPerHu;
    }

    private const float SourcePlaneEpsilon = 1.1920929e-7f;

    private static bool ClosePlane(Vector3 a, Vector3 b)
    {
        Vector3 d = Vector3.Abs(a - b);
        return d.X <= SourcePlaneEpsilon && d.Y <= SourcePlaneEpsilon && d.Z <= SourcePlaneEpsilon;
    }

    private bool HullStuckAt(Vector3 feet)
    {
        Vector3 center = Center(feet, Height), half = Half(Height);
        return Portals.Any
            ? !Portals.IsHullClear(HullQuery, center, half, Skin, SolidMask, Up, Half(CrouchingHeight), stuckRecovery: true)
            : Overlap(center, half).Any(h => h.Penetration > Skin);
    }

    private bool ValidMovementTrace(Vector3 start, Vector3 end, float fraction, PhysicsHit hit)
    {
        if (hit.Penetration > Skin * 2 || HullStuckAt(start)) return false;
        Vector3 normal = NormalizePlane(hit.Normal);
        float vertical = Vector3.Dot(normal, Up);
        bool axialSide = MathF.Abs(vertical) <= SourcePlaneEpsilon &&
            (MathF.Abs(MathF.Abs(normal.X) - 1) <= SourcePlaneEpsilon ||
             MathF.Abs(MathF.Abs(normal.Z) - 1) <= SourcePlaneEpsilon);
        if (fraction <= SourcePlaneEpsilon && !axialSide && vertical < WalkableNormal) return false;
        return !HullStuckAt(end);
    }

    private static void AdjustRampOffset(ref Vector3 mins, ref Vector3 maxs, float amount, Vector3 axis)
    {
        if (amount > 0) mins -= axis * (amount * .25f);
        else if (amount < 0) maxs -= axis * (amount * .25f);
    }

    private bool TryFindRampPlane(Vector3 feet, Vector3 velocity, float time, int bump, out Vector3 plane)
    {
        plane = Vector3.Zero;
        float range = bump * 2 * .03125f * UnitPerHu;
        float[] offsets = [-range, 0, range];
        Vector3 center = Center(feet, Height), half = Half(Height), sum = Vector3.Zero;
        int count = 0;
        for (int x = 0; x < 3; x++)
        for (int z = 0; z < 3; z++)
        for (int y = 0; y < 3; y++)
        {
            Vector3 offset = Vector3.UnitX * offsets[x] + Vector3.UnitZ * offsets[z] + Up * offsets[y];
            Vector3 mins = offset * .5f, maxs = offset * .5f;
            AdjustRampOffset(ref mins, ref maxs, offset.X, Vector3.UnitX);
            AdjustRampOffset(ref mins, ref maxs, offset.Z, Vector3.UnitZ);
            AdjustRampOffset(ref mins, ref maxs, Vector3.Dot(offset, Up), Up);
            Vector3 shift = (maxs - mins) * .5f;
            Vector3 queryHalf = Vector3.Max(new Vector3(.0001f), half + (maxs + mins) * .5f);
            Vector3 from = center + offset + shift;
            Vector3 delta = center + velocity * time - offset + shift - from;
            if (delta.Length() <= Skin) continue;
            if (Trace(from, queryHalf, delta) is not { } hit ||
                hit.Fraction <= 0 || hit.Fraction >= 1 || hit.Penetration > Skin * 2 ||
                HullStuckAt(feet)) continue;
            Vector3 n = NormalizePlane(hit.Normal);
            sum += n;
            count++;
        }
        if (count == 0 || ClosePlane(sum, Vector3.Zero)) return false;
        plane = NormalizePlane(sum);
        return true;
    }

    private SlideResult Slide(Vector3 start, Vector3 velocity, float dt, uint ignoreBody = 0)
    {
        Vector3 position = start, primal = velocity, original = velocity;
        var planes = new List<Vector3>(5);
        bool blocked = false;
        float remaining = dt, allFraction = 0;
        const float planeEpsilon = SourcePlaneEpsilon;
        bool stuckOnRamp = false, hasValidPlane = false;
        Vector3 validPlane = Vector3.Zero, lastTracePlane = Vector3.Zero;
        // The moving-platform path keeps its existing body exclusion semantics.
        bool recoverRamp = Mode != MovementMode.Vanilla && ignoreBody == 0 && !Portals.Any;
        // GOKZ momsufix permits eight bumps and resets the planes after progress.
        for (int bump = 0; bump < 8 && remaining > 1e-6f && velocity.LengthSquared() > 1e-10f; bump++)
        {
            if (recoverRamp && stuckOnRamp)
            {
                if (!hasValidPlane)
                {
                    if (!ClosePlane(lastTracePlane, Vector3.Zero) && !ClosePlane(lastTracePlane, validPlane))
                    {
                        validPlane = lastTracePlane;
                        hasValidPlane = true;
                    }
                    else
                    {
                        for (int i = planes.Count - 1; i >= 0; i--)
                        {
                            Vector3 n = planes[i];
                            if (ClosePlane(n, Vector3.Zero) || ClosePlane(n, validPlane) ||
                                Vector3.Abs(n).X > 1 || Vector3.Abs(n).Y > 1 || Vector3.Abs(n).Z > 1) continue;
                            validPlane = n;
                            hasValidPlane = true;
                            break;
                        }
                    }
                }
                if (hasValidPlane)
                {
                    velocity = ClipVelocity(velocity, validPlane);
                    original = velocity;
                    position += validPlane * (.03125f * UnitPerHu);
                }
                else
                {
                    float verticalHu = Vector3.Dot(velocity, Up) / UnitPerHu;
                    if ((verticalHu < -6.25f || verticalHu > 0) &&
                        TryFindRampPlane(position, velocity, remaining, bump, out validPlane))
                    {
                        hasValidPlane = true;
                        continue;
                    }
                    stuckOnRamp = false;
                    continue;
                }
            }
            Vector3 delta = velocity * remaining;
            var hit = Trace(Center(position, Height), Half(Height), delta, ignoreBody: ignoreBody);
            if (hit is not { } h)
            {
                if (recoverRamp && (bump == 0 || Grounded) && HullStuckAt(position + delta))
                {
                    hasValidPlane = false;
                    if (bump == 0)
                    {
                        lastTracePlane = Vector3.Zero;
                        stuckOnRamp = true;
                        continue;
                    }
                    velocity = Vector3.Zero;
                    break;
                }
                position += delta;
                allFraction += 1;
                break;
            }
            float fraction = MathF.Max(0, Math.Clamp(h.Fraction, 0, 1) -
                Skin / MathF.Max(delta.Length(), Skin));
            if (recoverRamp && bump > 0 && !Grounded &&
                !ValidMovementTrace(position, position + delta * fraction, fraction, h))
            {
                lastTracePlane = NormalizePlane(h.Normal);
                hasValidPlane = false;
                stuckOnRamp = true;
                continue;
            }
            blocked = true;
            if (fraction > 0)
            {
                position += delta * fraction;
                original = velocity;
                planes.Clear();
                hasValidPlane = false;
                stuckOnRamp = false;
            }
            allFraction += fraction;
            remaining *= 1 - fraction;
            if (planes.Count >= 5) { velocity = Vector3.Zero; break; }
            Vector3 normal = NormalizePlane(h.Normal);
            // GOKZ flattens almost vertical wall normals before clipping.
            if (MathF.Abs(Vector3.Dot(normal, Up)) < .0001f)
                normal = NormalizePlane(ProjectHorizontal(normal));
            planes.Add(normal);
            if (planes.Count == 1 && Grounded)
            {
                // The default bounce is zero for the KZTimer movement profile.
                velocity = ClipVelocity(original, normal);
                original = velocity;
                continue;
            }
            bool valid = false;
            for (int i = 0; i < planes.Count; i++)
            {
                velocity = ClipVelocity(original, planes[i]);
                valid = true;
                for (int j = 0; j < planes.Count; j++)
                    if (j != i && Vector3.Dot(velocity, planes[j]) < 0) { valid = false; break; }
                if (valid) break;
            }
            if (!valid)
            {
                if (planes.Count != 2) { velocity = Vector3.Zero; break; }
                Vector3 a = planes[0], b = planes[1];
                Vector3 diff = Vector3.Abs(a - b);
                if (diff.X <= planeEpsilon && diff.Y <= planeEpsilon && diff.Z <= planeEpsilon)
                {
                    velocity = ProjectHorizontal(original + a * (2 * UnitPerHu)) +
                        Up * Vector3.Dot(velocity, Up);
                    break;
                }
                Vector3 crease = Vector3.Cross(a, b);
                if (crease.LengthSquared() <= 1e-8f) { velocity = Vector3.Zero; break; }
                crease = Vector3.Normalize(crease);
                velocity = crease * Vector3.Dot(crease, velocity);
            }
            if (Vector3.Dot(velocity, primal) <= 0) { velocity = Vector3.Zero; break; }
        }
        if (allFraction <= 0) velocity = Vector3.Zero;
        return new(position, velocity, blocked);
    }

    private bool TraversePortals(Vector3 previousFeet, float dt)
    {
        if (!Portals.Any) return false;
        Vector3 half = Half(Height);
        Vector3 previousCenter = Center(previousFeet, Height);
        Vector3 currentCenter = Center(Feet, Height);
        if (!Portals.TryCrossPlayer(previousCenter, currentCenter, half, Up, ref recentExitPortalId,
                out var passage, out float crossingFraction) || passage == null)
            return false;

        var link = passage.Link;
        Vector3 transformedOldEye = link.MapPoint(EyePosition);

        // Unity performs one portal transition after the movement command has
        // finished. It maps the completed pose and does not simulate the
        // remaining fraction of the command in the destination world.
        Vector3 standingHalf = new(Radius, StandingHeight * .5f, Radius);
        Vector3 duckHalf = new(Radius, CrouchingHeight * .5f, Radius);
        bool forceDuck = !Crouched &&
            PortalNetwork.ShouldForcePortalCrouch(passage, Up, standingHalf, duckHalf);
        Vector3 exitHalf = forceDuck ? duckHalf : half;
        bool exitCrouched = Crouched || forceDuck;
        Vector3 mappedCenter = link.MapPoint(currentCenter);
        Vector3 transformedFeet = mappedCenter - Up * exitHalf.Y;
        if (!TryRecoverPortalExit(passage.Exit.Frame, passage.Exit.SurfaceId,
                ref transformedFeet, exitHalf, exitCrouched))
        {
            Vector3 rollback = FindSafePortalEntryRollbackPosition(passage.Entry.Frame, previousFeet, half);
            Vector3 blockedVelocity = Velocity;
            Vector3 entryNormal = passage.Entry.Frame.Normal;
            if (entryNormal.LengthSquared() > 1e-6f)
            {
                entryNormal = Vector3.Normalize(entryNormal);
                float inward = Vector3.Dot(blockedVelocity, entryNormal);
                if (inward < 0f) blockedVelocity -= entryNormal * inward;
                // Unity also removes inward BaseVelocity on a blocked exit.
                // Here the ground carry velocity is the local equivalent.
                inward = Vector3.Dot(groundVelocity, entryNormal);
                if (inward < 0f) groundVelocity -= entryNormal * inward;
            }
            Feet = rollback;
            Velocity = blockedVelocity;
            return true;
        }

        // Unity evaluates the minimum exit speed at the plain mapped center,
        // before any collision recovery adjusts the final landing pose.
        Vector3 postPortalGravity = Grounded
            ? Vector3.Zero
            : -Up * (800f * UnitPerHu) * dt * (1f - crossingFraction);
        Vector3 mappedVelocity = link.MapDirection(Velocity - postPortalGravity) +
            postPortalGravity * 1.008f;
        Vector3 exitForward = passage.Exit.Frame.Normal;
        if (exitForward.LengthSquared() > 1e-6f)
        {
            exitForward = Vector3.Normalize(exitForward);
            float minimumExitSpeed = PortalNetwork.GetSourceMinimumPortalableExitSpeed(
                passage.Exit.Frame, mappedCenter, half, 800f * UnitPerHu);
            float forwardSpeed = Vector3.Dot(mappedVelocity, exitForward);
            if (forwardSpeed < minimumExitSpeed)
                mappedVelocity += exitForward * (minimumExitSpeed - forwardSpeed);
        }

        var mappedView = link.MapRotation(CameraRotation);
        // Unity PortablePlayer maps view pose without changing gravitySign.
        var forward = Vector3.Transform(Vector3.UnitZ, mappedView);
        var right = Vector3.Transform(Vector3.UnitX, mappedView);
        yaw = MathF.Atan2(forward.X, forward.Z);
        pitch = MathF.Asin(Math.Clamp(forward.Y * gravitySign, -1f, 1f));
        var unrolled = Quaternion.CreateFromYawPitchRoll(yaw, -pitch * gravitySign, 0f);
        var unrolledRight = Vector3.Transform(Vector3.UnitX, unrolled);
        var unrolledUp = Vector3.Transform(Vector3.UnitY, unrolled);
        float rawRoll = MathF.Atan2(Vector3.Dot(right, unrolledUp), Vector3.Dot(right, unrolledRight));
        float rollDelta = MathF.IEEERemainder(rawRoll - GravityRoll, MathF.PI * 2f);
        viewRoll = GravityRoll + rollDelta;

        if (forceDuck)
        {
            Crouched = true;
            DuckAmount = 1f;
            ducking = false;
        }

        Feet = transformedFeet;
        Velocity = CheckVelocity(mappedVelocity);
        // Unity rotates both BaseVelocity and trigger base velocity with the
        // portal. Ground carry is the local BaseVelocity equivalent.
        groundVelocity = link.MapDirection(groundVelocity);
        Vector3 newEye = Feet + Up * ((64f - 18f * EyeDuckAmount) * UnitPerHu);
        portalEyeOffsetWorld = transformedOldEye - newEye;
        recentExitPortalId = passage.Exit.Id;
        portalEnvironmentId = passage.Exit.Id;
        Grounded = false;
        GroundBody = 0;
        haveGroundPose = false;
        Grounded = FindGround(false, out uint exitGround);
        GroundBody = Grounded ? exitGround : 0;
        PortalTraversed?.Invoke(passage);
        return true;
    }

    // Unity GokzKzTimerMovement.cs:4434-4538 TryRecoverPortalExit. Its fitted
    // candidate gets an explicit exit-wall penetration check first; subsequent
    // stuck-recovery checks ignore linked portal-host contacts by design.
    private bool TryRecoverPortalExit(PortalFrame exitFrame, uint exitSurfaceId,
        ref Vector3 feet, Vector3 half, bool crouched)
    {
        Vector3 normal = exitFrame.Normal;
        if (normal.LengthSquared() < 1e-6f) return IsClear(feet, gravitySign, crouched, stuckRecovery: true);
        normal = Vector3.Normalize(normal);

        // Unity first fits the mapped hull into the exit aperture before checking
        // collision. Keep the mapped depth; only correct the in-plane offset.
        // NOTE: there is deliberately NO "room side" gate here. A floor exit's
        // mapped pose starts BELOW the exit plane (the pair mapping flips the
        // plane axis — the pop-out springboard); Unity GokzKzTimerMovement.cs
        // 4462-4477 accepts it as long as nothing is penetrated and lets the
        // minimum exit velocity carry the hull up through the hole.
        Vector3 center = feet + Up * half.Y;
        bool fitsAperture = PortalNetwork.TryClampHullCenterIntoOpening(
            exitFrame, center, half, out Vector3 fittedCenter);
        if (fitsAperture)
        {
            Vector3 fittedFeet = feet + (fittedCenter - center);
            // Unity checks the fitted pose against the exit wall collider
            // before its stuck-recovery query ignores portal-wall contacts.
            float penetrationTolerance = MathF.Max(Skin, UnityDefaultContactOffset) + Skin;
            bool penetratesExitWall = Portals.IsPortalHostPenetrating(
                HullQuery, exitSurfaceId, fittedFeet + Up * half.Y, half,
                penetrationTolerance, SolidMask);
            if (!penetratesExitWall && IsClear(fittedFeet, gravitySign, crouched, stuckRecovery: true))
            {
                feet = fittedFeet;
                return true;
            }
        }

        // Unity tests the unmodified mapped pose after a failed or blocked
        // aperture fit. A rejected clamp candidate is not retained.
        if (IsClear(feet, gravitySign, crouched, stuckRecovery: true))
            return true;

        // First remove lateral offset onto the exit portal's centerline (CPortalGameMovement).
        center = feet + Up * half.Y;
        Vector3 fromPortal = center - exitFrame.Position;
        Vector3 lateralOffset = fromPortal - Vector3.Dot(fromPortal, normal) * normal;
        Vector3 centeredFeet = feet - lateralOffset;
        if (IsClear(centeredFeet, gravitySign, crouched, stuckRecovery: true))
        {
            feet = centeredFeet;
            return true;
        }

        // Search outward along exit normal in 1-HU steps up to 100 HU while keeping center on room side.
        for (int distanceHu = 1; distanceHu <= 100; distanceHu++)
        {
            Vector3 candidate = centeredFeet + normal * (distanceHu * UnitPerHu);
            Vector3 candidateCenter = candidate + Up * half.Y;
            if (Vector3.Dot(candidateCenter - exitFrame.Position, normal) < 0f)
                continue;
            if (IsClear(candidate, gravitySign, crouched, stuckRecovery: true))
            {
                feet = candidate;
                return true;
            }
        }
        return false;
    }

    // Unity GokzKzTimerMovement.cs:4540-4585 FindSafePortalEntryRollbackPosition.
    private Vector3 FindSafePortalEntryRollbackPosition(PortalFrame entryFrame, Vector3 sourceFeet, Vector3 half)
    {
        Vector3 normal = entryFrame.Normal;
        if (normal.LengthSquared() < 1e-6f) return sourceFeet;
        normal = Vector3.Normalize(normal);

        Vector3 center = sourceFeet + Up * half.Y;
        float centerDistance = Vector3.Dot(center - entryFrame.Position, normal);
        float hullExtentAlongNormal = Vector3.Dot(Vector3.Abs(normal), half);
        float requiredBackoff = MathF.Max(0f, hullExtentAlongNormal + Skin - centerDistance);
        int firstDistanceHu = (int)MathF.Ceiling(requiredBackoff / UnitPerHu);

        for (int distanceHu = firstDistanceHu; distanceHu <= firstDistanceHu + 100; distanceHu++)
        {
            Vector3 candidate = sourceFeet + normal * (distanceHu * UnitPerHu);
            // Unity GokzKzTimerMovement.cs:4570-4579 uses stuck-recovery semantics here too.
            if (IsClear(candidate, gravitySign, Crouched, stuckRecovery: true))
                return candidate;
        }
        return sourceFeet;
    }

    private SlideResult TryStep(Vector3 start, Vector3 velocity, float dt, SlideResult ordinary)
    {
        var upHit = Trace(Center(start, Height), Half(Height), Up * StepTraceDistance);
        // Unity GokzKzTimerMovement.cs:978-981: a step raise blocked by a
        // linked portal's host wall is not a stair — refuse the step so
        // StepMove can never climb the hull over the aperture rim.
        if (upHit is { } upContact && Portals.Any &&
            Portals.IsPortalWallContact(upContact, Center(start, Height), Half(Height), Up * StepTraceDistance))
            return ordinary;
        if (upHit is { Penetration: > Skin * 2 }) return ordinary;
        // Source StepMove uses the available headroom when the upward trace is shortened.
        float rise = upHit is { } ceiling
            ? MathF.Max(0, Math.Clamp(ceiling.Fraction, 0, 1) * StepTraceDistance - Skin)
            : StepTraceDistance;
        if (rise <= Skin) return ordinary;
        Vector3 raised = start + Up * rise;
        var raisedMove = Slide(raised, velocity, dt);
        float downDistance = StepTraceDistance;
        var down = Trace(Center(raisedMove.Position, Height), Half(Height), -Up * downDistance);
        if (down is not { } h) return ordinary;
        // Unity GokzKzTimerMovement.cs:1036-1043: the stepped-down landing is
        // equally refused on a portal host wall.
        if (Portals.Any &&
            Portals.IsPortalWallContact(h, Center(raisedMove.Position, Height), Half(Height), -Up * downDistance))
            return ordinary;
        // A convex sweep can report an edge axis on a sloped face. Confirm the
        // face below the contact and its support of the hull before using it.
        if (brushWorld is null && Vector3.Dot(h.Normal, Up) < WalkableNormal && h.Fraction > 1e-5f && h.Penetration <= Skin * 2)
        {
            var face = physics.Raycast(h.Point + Up * .05f, -Up * .1f, SolidMask);
            if (face is { } surface && surface.Body == h.Body &&
                Vector3.Dot(surface.Normal, h.Normal) >= .95f)
            {
                Vector3 at = Center(raisedMove.Position, Height) - Up * (downDistance * h.Fraction);
                float separation = Vector3.Dot(at - surface.Point, surface.Normal) -
                    Vector3.Dot(Vector3.Abs(surface.Normal), Half(Height));
                if (MathF.Abs(separation) <= Skin * 4) h = h with { Normal = surface.Normal };
            }
        }
        if (Vector3.Dot(h.Normal, Up) < WalkableNormal) return ordinary;
        var end = raisedMove.Position - Up * Math.Clamp(h.Fraction * downDistance - Skin, 0, downDistance);
        float ordinaryDistance = ProjectHorizontal(ordinary.Position - start).LengthSquared();
        float stepDistance = ProjectHorizontal(end - start).LengthSquared();
        if (ordinaryDistance > stepDistance) return ordinary;
        return new(end, ProjectHorizontal(raisedMove.Velocity) + Up * Vector3.Dot(ordinary.Velocity, Up), true);
    }

    // A replay can advance the world while the live player remains frozen.
    public void RefreshGroundAttachment()
    {
        groundVelocity = Vector3.Zero;
        if (!Grounded || GroundBody == 0) { haveGroundPose = false; return; }
        var hit = Trace(Center(Feet, Height), Half(Height), -Up * (2f * UnitPerHu + Skin));
        if (hit is { } h && h.Body == GroundBody && Vector3.Dot(h.Normal, Up) >= WalkableNormal)
        {
            RememberGround();
            return;
        }
        Grounded = false; GroundBody = 0; haveGroundPose = false;
    }

    private void CarryGround(float dt)
    {
        groundVelocity = Vector3.Zero;
        if (!Grounded || GroundBody == 0 || !haveGroundPose) return;
        // Static ground never moves; only Dynamic/Kinematic bodies need a pose.
        if (brushWorld is not null && !movingBodies.Contains(GroundBody)) return;
        var pose = physics.GetPose(GroundBody);
        var local = Vector3.Transform(Feet - previousGroundPose.Position,
            Quaternion.Inverse(previousGroundPose.Rotation));
        var next = pose.Position + Vector3.Transform(local, pose.Rotation);
        var delta = next - Feet;
        groundVelocity = delta / dt;
        if (delta.LengthSquared() > 1e-12f)
        {
            // Carry can hit a wall or ceiling. Slide the remaining displacement
            // along other contacts while excluding the platform itself.
            Feet = Slide(Feet, groundVelocity, dt, GroundBody).Position;
        }
    }

    private void RememberGround()
    {
        if (Grounded && GroundBody != 0 && (brushWorld is null || movingBodies.Contains(GroundBody)))
        {
            previousGroundPose = physics.GetPose(GroundBody);
            haveGroundPose = true;
        }
        else haveGroundPose = false;
    }
}
