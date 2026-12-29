using System.Numerics;
using Luo.Engine;
using Luo.Physics;
using Luo.Audio;

namespace Luo.Runtime;

// The host calls this class from one simulation thread.
public sealed class GameSession : IDisposable
{
    private readonly ProjectFile project;
    private readonly Func<IGameModule> moduleFactory;
    private readonly ISaveStore saves;
    private readonly Action<string> log;
    private readonly IDisplayControl? display;
    private readonly IGameHostServices hostServices;
    private IPhysicsWorld? physics;
    private IAudioSystem? audio;
    private IGameModule? module;
    private float? fixedInterval;
    private double scaledTimeSeconds;
    private uint[]? appliedLayerMasks;
    private GameContext? context;
    private string? pendingLevel;
    public GameContext Context => context ?? throw new InvalidOperationException("No active level.");
    public bool ExitRequested { get; private set; }
    public ProjectFile Project => project;
    public GameSession(ProjectFile project, string? initialLevel = null, ISaveStore? saves = null, Action<string>? log = null)
        : this(project, initialLevel, saves, log, null, null) { }
    public GameSession(ProjectFile project, string? initialLevel, ISaveStore? saves, Action<string>? log, IDisplayControl? display)
        : this(project, initialLevel, saves, log, display, DesktopGameHostServices.Instance) { }
    public GameSession(ProjectFile project, string? initialLevel, ISaveStore? saves, Action<string>? log, IDisplayControl? display, IGameHostServices? hostServices)
    {
        this.project = project;
        this.saves = saves ?? new SaveStore(project.Data.ProjectId);
        this.log = log ?? Console.WriteLine;
        this.display = display;
        this.hostServices = hostServices ?? DesktopGameHostServices.Instance;
        availableLevelIds = project.Data.Levels.Keys.ToHashSet(StringComparer.Ordinal);
        moduleFactory = project.LoadModule();
        Load(initialLevel ?? project.Data.EntryLevel);
    }
    private string? loadError;
    private readonly IReadOnlySet<string> availableLevelIds;

    private void Load(string id)
    {
        LevelData level = project.ReadLevel(id);
        var next = moduleFactory();
        int? requiredRate = next.RequiredTickRate;
        if (requiredRate is int rate && (rate < 1 || rate > 1000 || rate != project.Data.TickRate))
            throw new InvalidDataException($"Game module requires a valid fixed tick rate of {rate} Hz; project specifies {project.Data.TickRate} Hz.");
        float? nextInterval = requiredRate is int hz ? (float)(1.0 / hz) : null;
        var world = hostServices.CreatePhysicsWorld();
        IAudioSystem? levelAudio = null;
        GameContext? ctx = null;
        bool initializing = false, committed = false, requestedExit = false;
        string? requestedLevel = null;
        uint[] layerMasks;
        try
        {
            layerMasks = (uint[])project.Data.LayerTags.CollisionMasks.Clone();
            world.SetLayerCollisionMatrix(layerMasks);
            var bodies = new Dictionary<uint, uint>();
            foreach (var obj in level.Objects)
                if (obj.Collider is { Kind: not ShapeKind.None } collider)
                    bodies.Add(obj.Id, world.AddBody(collider, obj.Position, obj.Rotation, obj.Scale, obj.Id));
            levelAudio = hostServices.CreateAudio(project.Root);
            ctx = new GameContext
            {
                Physics = world, Audio = levelAudio, Display = display, Level = level, LayerTags = project.Data.LayerTags,
                AvailableLevelIds = availableLevelIds,
                Bodies = bodies, Saves = saves, Log = log,
                RequestLevel = levelId =>
                {
                    if (!committed) requestedLevel = levelId;
                    else if (ReferenceEquals(context, ctx)) pendingLevel = levelId;
                },
                RequestExit = () =>
                {
                    if (!committed) requestedExit = true;
                    else if (ReferenceEquals(context, ctx)) ExitRequested = true;
                }
            };
            initializing = true;
            next.Initialize(ctx);
        }
        catch
        {
            if (initializing && next != null && ctx != null)
            {
                try { next.Shutdown(ctx); }
                catch (Exception cleanup) { log("Failed level shutdown: " + cleanup); }
            }
            try { levelAudio?.Dispose(); } finally { world.Dispose(); }
            throw;
        }

        try { ReleaseLevel(); }
        catch (Exception cleanup) { log("Previous level shutdown: " + cleanup); }
        physics = world; audio = levelAudio; module = next; context = ctx; fixedInterval = nextInterval;
        appliedLayerMasks = layerMasks;
        committed = true;
        pendingLevel = requestedLevel;
        if (requestedExit) ExitRequested = true;
        log("Loaded level " + id);
    }

    public bool ApplyPendingLevel()
    {
        if (pendingLevel == null) return false;
        string id = pendingLevel; pendingLevel = null;
        try { Load(id); return true; }
        catch (Exception ex) when (context != null)
        {
            string error = "Unable to load level " + id + ": " + ex.Message;
            log(ex.ToString());
            try
            {
                if (module?.LevelLoadFailed(context, id, error) == true) { loadError = null; return false; }
            }
            catch (Exception recovery)
            {
                log("Level load recovery: " + recovery);
            }
            loadError = error;
            return false;
        }
    }

    public string? TakeLoadError()
    {
        string? error = loadError;
        loadError = null;
        return error;
    }

    public void PausedInput(InputState input)
    {
        if (Context.Paused && !ExitRequested) module!.PausedInput(Context, input);
    }

    public void FixedUpdate(InputState input, float dt)
    {
        if (Context.Paused || ExitRequested) return;
        if (fixedInterval is float required && dt != required)
            throw new ArgumentOutOfRangeException(nameof(dt), dt, $"Game module requires a fixed timestep of {required:R} seconds.");
        module!.FixedUpdate(Context, input, dt);
        if (Context.Paused || ExitRequested) return;
        // Apply changes made by the module before the next native simulation step.
        var masks = Context.LayerTags.CollisionMasks;
        if (!appliedLayerMasks.AsSpan().SequenceEqual(masks))
        {
            physics!.SetLayerCollisionMatrix(masks);
            appliedLayerMasks = (uint[])masks.Clone();
        }
        physics!.Step(dt);
        // Keep dynamic and kinematic scene transforms in sync with collider origins.
        foreach (var obj in Context.Level.Objects)
        {
            if (obj.Collider is not { Motion: not MotionKind.Static } col ||
                !Context.Bodies.TryGetValue(obj.Id, out uint body)) continue;
            var pose = physics.GetPose(body);
            obj.Rotation = pose.Rotation;
            obj.Position = pose.Position - Vector3.Transform(col.Center * obj.Scale, pose.Rotation);
        }
    }
    public void Update(float dt)
    {
        if (!Context.Paused && !ExitRequested && float.IsFinite(dt) && dt > 0)
            scaledTimeSeconds += dt;
        Context.Rendering.TimeSeconds = (float)scaledTimeSeconds;
        module!.Update(Context, dt);
        Context.Rendering.TimeSeconds = (float)scaledTimeSeconds;
        var camera = Context.Camera;
        audio!.SetListener(camera.Position, Vector3.Transform(Vector3.UnitX, camera.Rotation));
        audio.Update();
    }
    public void Command(string command) => module!.Command(Context, command);
    private void ReleaseLevel()
    {
        var oldModule = module; var oldContext = context;
        var oldAudio = audio; var oldPhysics = physics;
        module = null; context = null; audio = null; physics = null; fixedInterval = null;
        appliedLayerMasks = null;
        try { if (oldModule != null && oldContext != null) oldModule.Shutdown(oldContext); }
        finally { try { oldAudio?.Dispose(); } finally { oldPhysics?.Dispose(); } }
    }
    public void Dispose() => ReleaseLevel();
}
