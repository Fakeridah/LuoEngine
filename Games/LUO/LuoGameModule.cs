using System.Numerics;
using System.Text.Json;
using Luo.Engine;
using LUO.Game.Movement;
using LUO.Game.Gameplay;
using LUO.Game.Weapons;

namespace LUO.Game;

public sealed partial class LuoGameModule : IGameModule
{
    public int? RequiredTickRate => SourcePlayer.TicksPerSecond;
    public const string MenuLevel = "luo.main-menu";
    public const string PortalLabLevel = "luo.portal-lab";
    public const string FirstLevel = "luo.first-level";
    private const string ProgressKey = "luo.progress.v1", SettingsKey = "luo.settings.v1";
    private const int MaxReplayFrames = 128 * 300;
    private enum Screen { Play, Main, About, Confirm, Catalog, Detail, EntrySettings, Technical, RunTools, Pause, Checkpoints, Analysis, Records, ConfirmRecords, Race, Atlas, AtlasCategories, AtlasDetail, LevelRecords, LevelRecordDetail, Paint, Replay, Settings, AudioSettings, Results, Bindings, BindingKey, BindingsImport, SettingsImport, ProgressImport, AtlasImport, ReplayImport, GokzProfileImport, CatalogBrowser, AtlasRelated, Error }
    private static string? resumeIntent, chapterReturnIntent;
    private double resultSeconds;
    private CatalogEntry? resultNext;
    private static (string LevelId, LevelSessionOptions Options)? entryIntent;
    private LevelSessionOptions activeSession = new("start");
    private CatalogEntry? entrySettingsTarget;
    private GameSettings settings = new();
    private int scenePortalRecursionDepth = PortalRecursionSettings.DefaultDepth;
    private SceneGraphicsDefaults graphicsDefaults;
    private GameProgress progress = new();
    private SourcePlayer? player;
    private WeaponLoadout? weaponLoadout;
    private PortalNetwork? weaponPortals;
    private PortalViews? portalViews;
    private int weaponPortalPassageCount = -1;
    private int weaponPortalUnpairedCount = -1;
    private readonly HashSet<uint> gunPortalCarveHosts = [];
    private readonly Dictionary<uint, float> portalVfxScaleScratch = new(2);
    private PortalObjectTransport? portalObjectTransport;
    private SceneCharacterVisuals? characterVisuals;
    private CatalogEntry? current;
    private Screen screen, settingsReturn;
    private Action? cancelConfirmation;
    private string listParent = "", query = "", notice = "";
    private int page, replayIndex;
    private double elapsed;
    private float noticeTime, checkpointLockout;
    private bool executingGokzCommand, noticeIsGokzCommand;
    private sealed class PendingTeleport(SceneObject source, float remaining)
    {
        public SceneObject Source = source;
        public float Remaining = remaining;
    }
    private readonly List<PendingTeleport> pendingTeleports = [];
    private bool finished, replayTruncated, finishedBeforeReplay;
    private bool colliderDebug = true;
    private readonly List<(Vector3 A, Vector3 B)> colliderDebugEdges = [];
    private HashSet<uint> inside = [];
    private readonly List<PlayerLocation> manualCheckpoints = [];
    private int manualIndex = -1;
    private PlayerLocation? savedLocation;
    private LevelProgress labProgress = new();
    private ReplayData? playback;
    private readonly List<PlayerLocation> recording = [];
    private readonly SaveRecovery saveRecovery = new();
    private readonly Dictionary<string, uint> sounds = new();
    private readonly HashSet<string> failedSounds = [];

    public RunClock Run { get; } = new();
    public JumpStatistics JumpStats { get; } = new();
    public MeasureTool Measure { get; } = new();
    public RunRecordBook Records { get; private set; } = new();
    public RaceSession Race { get; } = new();
    public MovementDiagnostics Diagnostics { get; } = new();
    public HomeMenuPresentation HomeMenu { get; } = new();
    public SourcePlayer? Player => player;
    public PlayerLocation? SavedLocation => savedLocation;
    public double Elapsed => elapsed;
    public bool Finished => finished;
    public GameProgress Progress => progress;
    public GameSettings Settings => settings;
    public event Action<GameEvent>? Event;

    private readonly PlayerFeatureSettings playerFeatures;

    public LuoGameModule() : this(PlayerFeatureSettings.FirstLevel) { }

    public LuoGameModule(PlayerFeatureSettings features)
    {
        playerFeatures = features.Validate();
        Paint.Configure(playerFeatures);
        Race.Started += () => Emit("race-start", "");
        Race.RacerFinished += result => Emit("racer-finished", $"{result.Racer} {result.Placement} {result.Seconds:F3}");
        Race.Ended += () => Emit("race-end", "");
    }

    public void Initialize(GameContext context)
    {
        scenePortalRecursionDepth = PortalRecursionSettings.NormalizeDepth(context.Level.PortalRecursionDepth);
        weaponLoadout?.Dispose(); weaponLoadout = null;
        audioVoices.Clear(); pausedAudioVoices.Clear(); pendingAudioPauses.Clear(); audioPauseWarnings.Clear();
        Browser = new(context.AvailableLevelIds.Contains(PortalLabLevel), context.AvailableLevelIds.Contains(FirstLevel));
        HomeMenu.Reset(false);
        saveRecovery.Reset();
        Paint.Clear(); paintCommandHeld = false; Subtitles.Stop(); ResetDialogue(context);
        portalViews?.Dispose(); portalViews = null;
        characterVisuals?.Dispose(); characterVisuals = null;
        progress = Read(context, ProgressKey, new GameProgress());
        settings = Read(context, SettingsKey, new GameSettings());
        Atlas = new(Read(context, AtlasKey, new AtlasStateData()));
        if (progress.Version != 1 || progress.Levels == null || progress.CompletedIds == null)
            progress = new();
        if (settings.Version != 1 || !Enum.IsDefined(settings.Mode)) settings = new();
        settings.MsaaSamples = MsaaPolicy.Normalize(settings.MsaaSamples);
        settings.QualityLevel = SceneGraphicsSettings.NormalizeQualityLevel(settings.QualityLevel);
        if (settings.AntialiasingMode is { } aa && !Enum.IsDefined(aa)) settings.AntialiasingMode = null;
        if (settings.ShadowQuality is < 0 or > 2) settings.ShadowQuality = null;
        settings.RenderScalePercent = Math.Clamp(settings.RenderScalePercent, 50, 100);
        if (settings.PortalRecursionDepthOverride is { } portalRecursionDepth)
            settings.PortalRecursionDepthOverride = PortalRecursionSettings.NormalizeDepth(portalRecursionDepth);
        settings.PortalTextureScale = PortalRecursionSettings.NormalizeTextureScale(settings.PortalTextureScale);
        settings.UpscalingMode = SceneGraphicsSettings.NormalizeUpscalingMode(settings.UpscalingMode);
        settings.Sensitivity = LookSensitivity.Normalize(settings.Sensitivity);
        settings.SpeedFontSize = SpeedFontPolicy.Normalize(settings.SpeedFontSize);
        settings.MasterVolume = AudioLevels.Normalize(settings.MasterVolume);
        settings.MusicVolume = AudioLevels.Normalize(settings.MusicVolume);
        settings.UiVolume = AudioLevels.Normalize(settings.UiVolume);
        settings.EffectsVolume = AudioLevels.Normalize(settings.EffectsVolume);
        settings.ShortcutKeys = ShortcutBindings.Normalize(settings.ShortcutKeys);
        settings.ControlKeys = PlayerControlBindings.Normalize(settings.ControlKeys, settings.ShortcutKeys);
        if (!PaintTool.ValidColor(settings.PaintColor)) settings.PaintColor = "red";
        if (!Enum.IsDefined(settings.PaintSize)) settings.PaintSize = PaintSize.Medium;
        if (settings.PaintDiameterHu is { } diameter && !PaintTool.ValidDiameter(diameter)) settings.PaintDiameterHu = null;
        if (!float.IsFinite(settings.DiagnosticToleranceHu) || settings.DiagnosticToleranceHu < 0) settings.DiagnosticToleranceHu = 8;
        globalSettings = settings.Copy(); Tips.Reset(); hudKeys = default;
        _ = GameCatalog.Entries.Count;
        InitializeDisplay(context);
        AudioLevels.Apply(context.Audio, settings);
        elapsed = 0; finished = false; replayTruncated = false; cancelConfirmation = null; settingsDraft = null; Run.Reset(); Run.RestoreCourse(0, 0);
        checkpointMenuVisible = true; checkpointMenuPaused = false; CheckpointPanel = null;
        atlasHistory.Clear(); catalogAtlasReturn = null; ResetLibraryMenu();
        jumpHudRemaining = 0;
        JumpStats.Cancel(clearLast: true); Measure.Clear(); Records = new(); Race.Reset(); Diagnostics.Reset(Vector3.Zero);
        recording.Clear(); inside.Clear(); manualCheckpoints.Clear(); manualIndex = -1; savedLocation = null; labProgress = new();
        playback = null; ResetManualReplay(); notice = ""; noticeTime = checkpointLockout = 0;
        noticeIsGokzCommand = executingGokzCommand = false; pendingTeleports.Clear();
        hudCommandFeedback = ""; hudCommandFeedbackRemaining = 0;
        context.HudLines.Clear();
        context.Overlay.Clear();
        SceneLighting.Apply(context.Level, context.Rendering);
        context.Rendering.ShadowResolution = SceneGraphicsSettings.OriginalDefaultShadowResolution;
        graphicsDefaults = SceneGraphicsDefaults.Capture(context.Rendering);
        SceneGraphicsSettings.Apply(context.Rendering, graphicsDefaults, settings);
        context.Rendering.Samples = MsaaPolicy.RenderSamples(settings, null);
        var requestedOptions = entryIntent is { } intent && intent.LevelId == context.Level.Id ? intent.Options : null;
        entryIntent = null;
        activeSession = new("start");
        entrySettingsTarget = null; entrySettingsReturnToBrowser = false; entrySettingsReturnToPause = false;
        var returnChapter = context.Level.Id == MenuLevel ? chapterReturnIntent : null;
        chapterReturnIntent = null; resultSeconds = 0; resultNext = null;
        if (context.Level.Id == MenuLevel)
        {
            player = null; weaponLoadout = null; current = null; screen = Screen.Main;
            context.Camera.Position = new Vector3(0, 1.5f, -4);
            context.Camera.Rotation = Quaternion.Identity;
            ShowMain(context);
            if (returnChapter != null)
            {
                OpenCatalogBrowser(context);
                if (Browser.OpenAt(returnChapter, English)) ShowCatalogBrowser(context);
            }
            return;
        }
        bool portalLab = context.Level.Id == PortalLabLevel;
        if (portalLab) checkpointMenuVisible = false;
        current = GameCatalog.Find(context.Level.Id);
        if (!GameCatalog.CanEnter(current, progress))
            throw new InvalidDataException("关卡未发布、未导出或前置条件未完成：" + context.Level.Id);

        activeSession = LevelSessionPolicy.Normalize(current!, requestedOptions);
        LoadSceneProfile(context, current!.Id);
        context.Rendering.Samples = MsaaPolicy.RenderSamples(settings, current);
        Records = new(current.Id, Read(context, "luo.runrecords.v1." + current.Id, new RunRecordData()), playerFeatures.MaximumRecords);
        var spawn = SessionSpawn(context.Level);
        player = new SourcePlayer(context.Physics, spawn.Position, spawn.Rotation, settings.Mode, context.Level.Objects,
            layerTags: context.LayerTags, playerLayer: PlayerLayer(context), entityBodies: context.Bodies);
        // D33: world-space gameplay queries (paint raycast) use the same Source
        // brush world as the player, not the Jolt world.
        context.WorldQuery = player.SolidWorld;
        if (!TrySessionSpawn(context.Level, player, out var clearSpawn))
            throw new InvalidDataException("关卡起点被占用：" + current.Id);
        if (clearSpawn.Position != spawn.Position || clearSpawn.Rotation != spawn.Rotation)
            player.RestorePose(clearSpawn.Position, clearSpawn.Rotation, Vector3.Zero);
        // The pinned player's aiming component supplies its initial world view.
        if (context.Level.Id == FirstLevel)
            player.SetViewRotation(player.CameraSettings.InitialViewRotation);
        weaponLoadout = WeaponLoadout.CreateForLevel(context.Level.Id, context.Rendering, () => SyncGunPortalsAfterPlace(context),
            () => weaponPortals?.Passages ?? Array.Empty<PortalPassage>(), msg => Notify(context, msg), context.Log);
        if (weaponLoadout != null)
        {
            RefreshDynamicPortals(context);
            weaponLoadout.Prepare();
            Notify(context, "武器：Tab 环菜单选枪 · 传送枪左右键放门");
        }
        player.PortalTraversed += passage =>
        {
            // The render eye follows the portal-mapped pose continuously; resetting TAA here
            // can introduce a one-frame cut during traversal.
            JumpStats.Cancel(player?.JumpCount ?? 0);
            Run.Teleported();
            Emit("portal-traversal", $"{passage.Entry.Id}->{passage.Exit.Id}");
        };
        // LuoGameServices starts the run after registering and restoring the level spawn.
        Run.Start(0);
        RememberLocation();
        bool resume = resumeIntent == context.Level.Id;
        resumeIntent = null;
        var record = CurrentProgress();
        bool savedAnchor = resume && progress.ResumeEligible && progress.LastLevelId == current.Id && current.SaveCheckpoints;
        if (savedAnchor && !string.IsNullOrWhiteSpace(record.CheckpointId))
        {
            if (RestoreLevelAnchor(context, record))
            {
                record.CheckpointUses++;
                if (!portalLab) Save(context, ProgressKey, progress);
            }
            else
            {
                ClearCheckpoint(record);
                if (!portalLab) Save(context, ProgressKey, progress);
                Notify(context, "检查点已失效，已回到起点。");
            }
        }
        // LuoGameServices marks a start only when autosave is enabled, including
        // a continued start. A fresh start clears the single saved level anchor.
        if (!portalLab && LevelSessionPolicy.AutoSave(activeSession, settings))
        {
            if (!savedAnchor)
            {
                ClearCurrentCheckpoint();
                ClearCheckpoint(record);
            }
            record.Attempts++;
            record.LastPlayedUtcTicks = DateTime.UtcNow.Ticks;
            progress.LastLevelId = current.Id;
            progress.ResumeEligible = true;
            Save(context, ProgressKey, progress);
        }
        Diagnostics.Reset(player.Feet);
        screen = Screen.Play;
        SetPaused(context, false);
        characterVisuals = new(context.Level, settings.ShowPlayers);
        UpdateCamera(context);
        if (playerFeatures.RecordOnStart) StartManualRecording(context, notify: false);
        if (portalViews == null && player.Portals.Any)
            portalViews = new PortalViews(context, player.Portals,
                depth: PortalRecursionSettings.ResolveDepth(settings.PortalRecursionDepthOverride,
                    context.Level.PortalRecursionDepth),
                textureScale: settings.PortalTextureScale);
        UpdateHud(context);
        if (saveRecovery.Warnings.Count > 0) Notify(context, "存档需要检查，详情见日志。");
        Emit("level-start", context.Level.Id);
    }

    private void HandleScreenshotInput(GameContext context, InputState input)
    {
        if (player == null || !ShortcutBindings.Pressed(input.Pressed, settings.ShortcutKeys, ShortcutAction.Screenshot)) return;
        GameScreenshotCapture.Request(context.FrameCaptures, GameScreenshotCapture.DefaultDirectory, DateTime.Now,
            path => Notify(context, "截图已保存 " + path),
            error =>
            {
                context.Log("Screenshot failed: " + error.Message);
                Notify(context, "截图失败，请查看日志。");
            });
    }

    public void PausedInput(GameContext context, InputState input)
    {
        ToggleColliderDebug(context, input.Pressed);
        if (context.Paused) HandleScreenshotInput(context, input);
        if (context.Paused && screen == Screen.Pause &&
            PlayerControlBindings.Pressed(input.Pressed, settings.ControlKeys, PlayerControlAction.Pause))
            Resume(context);
    }

    /// <summary>Unity PlacePortal aftermath: rebuild network, sync views/carve — not full level portal init.</summary>
    private void SyncGunPortalsAfterPlace(GameContext context)
    {
        if (weaponLoadout?.PortalPlacement.LastPlaceReplacedExisting == true)
            portalObjectTransport?.Reset();
        SyncWeaponPortalNetwork(context);
    }

    private void RefreshDynamicPortals(GameContext context) =>
        SyncWeaponPortalNetwork(context, rebuildLevelNetwork: true);

    /// <summary>Unity PlacePortal + SyncPairCarve: mutate runtime net, sync views/carve only.</summary>
    private void SyncWeaponPortalNetwork(GameContext context, bool rebuildLevelNetwork = false)
    {
        if (player == null || weaponLoadout == null) return;
        var placement = weaponLoadout.PortalPlacement;
        var extra = placement.BuildPassages();
        var unpaired = placement.GetUnpairedSides();
        if (rebuildLevelNetwork || weaponPortals == null)
            weaponPortals = new PortalNetwork(context.Level.Objects, extra);
        else
            weaponPortals.ReplaceWeaponPassages(extra);

        var net = weaponPortals;
        bool topologyChanged = weaponPortalPassageCount != extra.Count || weaponPortalUnpairedCount != unpaired.Count;
        player.ReplacePortals(net, resetTraversal: topologyChanged);

        bool needViews = net.Any || unpaired.Count > 0;
        weaponPortalPassageCount = extra.Count;
        weaponPortalUnpairedCount = unpaired.Count;

        portalObjectTransport ??= new PortalObjectTransport();
        if (topologyChanged)
            portalObjectTransport.Reset();

        RefreshPortalPresentation(context, net, unpaired, needViews, topologyChanged);
        ApplyPortalCarveForNetwork(context, net, scopeHosts: rebuildLevelNetwork ? null : BuildGunPortalCarveScope(placement));
    }

    private HashSet<uint> BuildGunPortalCarveScope(PlayerPortalPlacement placement)
    {
        var scope = new HashSet<uint>(gunPortalCarveHosts);
        if (placement.BluePlaced && placement.BlueSurfaceId != 0) scope.Add(placement.BlueSurfaceId);
        if (placement.OrangePlaced && placement.OrangeSurfaceId != 0) scope.Add(placement.OrangeSurfaceId);
        gunPortalCarveHosts.Clear();
        gunPortalCarveHosts.UnionWith(scope);
        return scope;
    }

    private void RefreshPortalPresentation(GameContext context, PortalNetwork net,
        IReadOnlyList<PortalSide> unpaired, bool needViews, bool topologyChanged)
    {
        if (!needViews)
        {
            portalViews?.Dispose();
            portalViews = null;
            return;
        }

        if (portalViews == null)
        {
            portalViews = new PortalViews(context, net,
                depth: PortalRecursionSettings.ResolveDepth(settings.PortalRecursionDepthOverride,
                    context.Level.PortalRecursionDepth),
                unpairedSides: unpaired,
                lastPlacedPortalIndex: weaponLoadout!.PortalPlacement.LastPlacedPortalIndex,
                vfxScales: BuildVfxScales(), textureScale: settings.PortalTextureScale);
            return;
        }

        if (topologyChanged)
        {
            portalViews.Dispose();
            portalViews = new PortalViews(context, net,
                depth: PortalRecursionSettings.ResolveDepth(settings.PortalRecursionDepthOverride,
                    context.Level.PortalRecursionDepth),
                unpairedSides: unpaired,
                lastPlacedPortalIndex: weaponLoadout!.PortalPlacement.LastPlacedPortalIndex,
                vfxScales: BuildVfxScales(), textureScale: settings.PortalTextureScale);
            return;
        }

        portalViews.TrySyncPlacement(net, unpaired, weaponLoadout!.PortalPlacement.LastPlacedPortalIndex,
            BuildVfxScales());
    }

    private void ApplyPortalCarveForNetwork(GameContext context, PortalNetwork net, IReadOnlySet<uint>? scopeHosts = null)
    {
        var carvedHosts = player?.SolidWorld?.ApplyPortalCarves(net.Passages, context.Level.Objects, scopeHosts)
            ?? (IReadOnlyList<PortalCarvedHost>)[];
        net.AttachCarvedHosts(carvedHosts);
    }

    public void FixedUpdate(GameContext context, InputState input, float dt)
    {
        ToggleColliderDebug(context, input.Pressed);
        if (context.Paused || screen != Screen.Play || player == null || finished) return;
        HandleScreenshotInput(context, input);
        if (PlayerControlBindings.Pressed(input.Pressed, settings.ControlKeys, PlayerControlAction.Pause))
        {
            ShowPause(context);
            return;
        }
        input = PlayerControlBindings.Resolve(input, input.Held, settings.ControlKeys);
        if (playback == null) HandleCheckpointMenuInput(context, input.Pressed);
        bool dialogueConsumed = playback == null && HandleDialogueInput(context, input.Pressed);
        if (Run.State == RunState.Paused && playback == null)
        {
            hudKeys = default;
            return;
        }
        characterVisuals?.Step(context, dt);
        if (playback != null)
        {
            if (replayIndex < playback.Frames.Count)
            {
                if (replayIndex == 0) context.Camera.RequestTemporalHistoryReset();
                var replayFrame = playback.Frames[replayIndex++];
                player.RestorePose(replayFrame.Feet, replayFrame.Rotation, replayFrame.Velocity,
                    replayFrame.GravitySign, replayFrame.Crouched, replayFrame.DuckAmount,
                    replayFrame.OnLadder ? replayFrame.LadderNormal : Vector3.Zero);
                UpdateCamera(context);
            }
            else StopReplay(context);
            return;
        }
        AdvanceZoneTeleports(context, dt);
        if (ShortcutBindings.Pressed(input.Pressed, settings.ShortcutKeys, ShortcutAction.FreeView)) { ToggleNoclip(); Notify(context, player.Noclip ? "自由视角" : "恢复碰撞"); }
        // Unity disables SurfCharacter while noclip is active; Q is fly down/up instead of GravityShift.
        if (!player.Noclip && ShortcutBindings.Pressed(input.Pressed, settings.ShortcutKeys, ShortcutAction.Gravity))
        { ToggleGravity(context); Notify(context, "重力方向已切换"); }
        if (ShortcutBindings.Pressed(input.Pressed, settings.ShortcutKeys, ShortcutAction.CreateCheckpoint)) MakeCheckpoint(context);
        if (ShortcutBindings.Pressed(input.Pressed, settings.ShortcutKeys, ShortcutAction.LoadCheckpoint)) LoadCheckpoint(context);
        if (ShortcutBindings.Pressed(input.Pressed, settings.ShortcutKeys, ShortcutAction.SaveLocation)) SaveLocation(context);
        if (ShortcutBindings.Pressed(input.Pressed, settings.ShortcutKeys, ShortcutAction.LoadLocation)) LoadLocation(context);
        if (!dialogueConsumed && ShortcutBindings.Pressed(input.Pressed, settings.ShortcutKeys, ShortcutAction.Interact)) Interact(context);
        player.AntiBhop = InZone(context, "anti-bhop");
        weaponLoadout?.FixedUpdate(context, player, input, dt);
        bool wasGrounded = player.Grounded;
        Vector3 positionBefore = player.Feet, velocityBefore = player.Velocity;
        float lookScale = LookSensitivity.Scale(settings.Sensitivity);
        player.Step(input, dt, lookScale);
        if (player.Portals.Any)
        {
            IHullQuery solid = player.SolidWorld is { } sbw ? sbw : context.Physics;
            portalObjectTransport?.Step(context.Physics, player.Portals, context.Level.Objects,
                context.Bodies, solid, dt);
        }
        if (player.LandedAfterJump) PlayCue(context, "Audio/landing.wav", AudioBus.Effects);
        // GOKZ displays the effective duck input after the movement step.
        var inputHudKeys = HudKeys.From(input, settings.ControlKeys);
        hudKeys = inputHudKeys with
        {
            Crouch = player.Noclip ? input.Crouch : player.EffectiveDuckButton,
            Jump = inputHudKeys.Jump && (player.Noclip || player.JumpEnabled)
        };
        elapsed += dt;
        Run.Tick(dt);
        Race.Tick(dt);
        var violation = Diagnostics.Sample(player.Feet, player.Mode, settings.DiagnosticsEnabled, settings.DiagnosticToleranceHu);
        if (violation is { } v)
        {
            if (settings.InvalidateOnViolation) Run.Invalidate();
            Emit("movement-violation", $"{v.MovedHu:F3} HU > {v.ThresholdHu:F3} HU");
        }
        bool jumpStatsAllowed = !InZone(context, "anti-jumpstats");
        var observation = JumpStats.Observe(new JumpFrame(player.JumpCount, positionBefore, player.Feet,
            velocityBefore, player.Velocity, player.Up, wasGrounded, player.Grounded,
            player.LastTakeoffSpeedHu, player.PerfectJump, player.LastJumpWasDuck,
            player.ViewYawDeltaDegrees, dt, player.Mode),
            ShowMovementData && jumpStatsAllowed && !player.Noclip);
        if (observation.Started) Emit("jump-start", player.JumpCount.ToString());
        if (observation.Completed is { } jump)
        {
            jumpHudRemaining = JumpHudReport.VisibleSeconds;
            Emit("jump-complete", FormatJump(jump));
        }
        if (recording.Count < MaxReplayFrames || manualRecording)
        {
            var recordingFrame = Capture();
            if (recording.Count < MaxReplayFrames) recording.Add(recordingFrame);
            else replayTruncated = true;
            if (manualRecording && manualReplay != null)
            {
                manualReplay.Frames.Add(recordingFrame);
                if (manualReplay.Frames.Count >= MaxReplayFrames)
                {
                    manualRecording = false;
                    Notify(context, "回放录制已达到五分钟上限。");
                }
            }
        }
        else replayTruncated = true;
        if (!player.Noclip) CheckTriggers(context);
        else UpdateDialogueZones(context, [], []);
        if (player.Feet.LengthSquared() > 10000 * 10000)
        {
            if (!TrySessionSpawn(context.Level, player, out var spawn))
            { RestartSession(context); return; }
            player.Reset(spawn.Position, spawn.Rotation);
            context.Camera.RequestTemporalHistoryReset();
            inside.Clear(); pendingTeleports.Clear();
            JumpStats.Cancel(player.JumpCount);
            Notify(context, "已返回起点");
        }
        UpdateCameraPose(context);
        if (screen == Screen.Play && playback == null && Paint.Tick(context, dt, ShortcutBindings.Pressed(input.Pressed, settings.ShortcutKeys, ShortcutAction.Paint),
            paintCommandHeld || input.Held?.Contains(ShortcutBindings.KeyFor(settings.ShortcutKeys, ShortcutAction.Paint)) == true,
            settings.PaintColor, PaintTool.DiameterHu(settings.PaintSize, settings.PaintDiameterHu))) Emit("paint-placed", "");
        UpdateHud(context);
    }

    public void Update(GameContext context, float dt)
    {
        // Per-frame submissions: without clearing, every historical particle batch stays
        // in the list and is re-submitted to the renderer each frame (never culled).
        context.Rendering.Main.ParticleBatches.Clear();
        weaponLoadout?.Particles.Update();
        TrackFrameRate(dt);
        UpdateDisplayPreview(context, dt);
        if (screen == Screen.Main && float.IsFinite(dt) && dt >= 0) HomeMenu.Tick(dt);
        if (float.IsFinite(dt) && dt > 0) jumpHudRemaining = MathF.Max(0, jumpHudRemaining - dt);
        if (float.IsFinite(dt) && dt > 0) checkpointLockout = MathF.Max(0, checkpointLockout - dt);
        if (context.Paused)
        {
            paintCommandHeld = false; Paint.StopHolding();
            if (pendingAudioPauses.Count != 0) PauseAudioVoices(context);
        }
        else
        {
            if (pausedAudioVoices.Count != 0) ResumeAudioVoices(context);
            if (settings.ShowSubtitles) Subtitles.Advance(MathF.Max(0, dt));
        }
        if (!context.Paused && screen == Screen.Play) Dialogue.Tick(dt);
        if (float.IsFinite(dt) && dt > 0 && hudCommandFeedbackRemaining > 0)
            hudCommandFeedbackRemaining = MathF.Max(0, hudCommandFeedbackRemaining - dt);
        if (noticeTime > 0)
        {
            noticeTime = MathF.Max(0, noticeTime - MathF.Max(0, dt));
            if (noticeTime == 0) notice = "";
        }
        if (player != null && Tips.Tick(MathF.Max(0, dt), ShowSessionTips) is { } tip) Publish(context, tip);
        bool portalFramesRefreshed = false;
        if (player != null && !context.Paused && screen == Screen.Play && float.IsFinite(dt) && dt > 0)
        {
            float renderLookScale = LookSensitivity.Scale(settings.Sensitivity);
            var renderWeapon = context.RenderFrameWeaponInput;
            if (player.Noclip)
            {
                // RidahSimpleCameraController.Movement runs in Update (per frame), not SurfCharacter fixed.
                if (renderWeapon.Look.LengthSquared() > 0)
                    player.ApplyNoclipViewLook(renderWeapon.Look, renderLookScale);
            }
            else
            {
                player.AdvancePortalEyeOffset(dt);
                if (renderWeapon.Look.LengthSquared() > 0)
                    player.ApplyViewLook(renderWeapon.Look, renderLookScale);
            }
            UpdateCameraPose(context);
            if (weaponLoadout is { } loadout)
            {
                loadout.Update(context, player, dt,
                    () => RefreshWeaponPortalFrames(context));
                portalFramesRefreshed = true;
            }
        }
        UpdateCamera(context, portalFramesRefreshed);
        if (player != null && !context.Paused && screen == Screen.Play)
            weaponLoadout?.PresentViewModel(context);
        UpdateHud(context);
        PresentScreen(context);
        if ((screen is Screen.Play or Screen.Pause) && weaponLoadout is { ActiveKind: WeaponKind.PortalGun })
            PortalWeaponCrosshair.Draw(context, weaponLoadout.PortalPlacement);
        weaponLoadout?.PresentRing(context);
    }

    public void Command(GameContext context, string command)
    {
        string name = command.TrimStart().Split(new[] { ' ', '\t', '\r', '\n' }, 2)[0]
            .ToLowerInvariant().TrimStart('/');
        if (displayPreview != null && name != "pause")
        {
            CancelDisplayPreview(context);
            if (displayPreview != null) return;
        }
        bool previous = executingGokzCommand;
        executingGokzCommand |= name is "gokz" or "start" or "stop" or "resume" or "cp" or "checkpoint" or
            "tp" or "teleport" or "prev" or "startpos" or "returnstart" or "mode" or "replay" or
            "saveloc" or "loadloc" or "measure1" or "measure2" or "measure" or "speed" or "sm_speed" or
            "options" or "sm_options" or "jso" or "sm_jso" or "hide" or "sm_hide" or "paint" or "sm_paint" or "sm_paintoptions" or
            "+paint" or "-paint";
        try { ExecuteCommand(context, command); }
        finally { executingGokzCommand = previous; }
    }

    private void ExecuteCommand(GameContext context, string command)
    {
        char[] separators = [' ', '\t', '\r', '\n'];
        string[] args = command.Trim().Split(separators, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (args.Length == 0) return;
        string verb = args[0].ToLowerInvariant().TrimStart('/');
        if (verb == "gokz")
        {
            string[] sub = args.Length > 1
                ? args[1].Split(separators, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
            if (sub.Length == 0) { Notify(context, "GOKZ 命令需要子命令。"); return; }
            string name = sub[0].ToLowerInvariant().TrimStart('/');
            string value = sub.Length > 1 ? sub[1] : "";
            if (HandleQuietCommand(context, name) || HandleHudCommand(context, name, value) || HandlePaintCommand(context, name, value)) return;
            if (HandleGokzCheckpointCommand(context, name + (value.Length > 0 ? " " + value : ""))) return;
            if (name is "mode" or "replay" or "saveloc" or "loadloc" or "measure1" or "measure2" or "measure")
            {
                if (name == "replay" && value.Length == 0) Notify(context, "回放命令使用 start、stop 或 save。");
                else Command(context, name + (value.Length > 0 ? " " + value : ""));
                return;
            }
            Notify(context, "未知 GOKZ 命令 " + name);
            return;
        }
        if (verb is "start" or "stop" or "resume" or "cp" or "checkpoint" or "tp" or "teleport" or
            "prev" or "startpos" or "returnstart")
            if (HandleGokzCheckpointCommand(context, verb)) return;
        if (HandleAudioCommand(context, verb, args.Length > 1 ? args[1] : "")) return;
        if (HandleDiagnosticsCommand(context, verb, args.Length > 1 ? args[1] : "")) return;
        if (HandleQuietCommand(context, verb)) return;
        if (HandleHudCommand(context, verb, args.Length > 1 ? args[1] : "")) return;
        if (HandlePaintCommand(context, verb, args.Length > 1 ? args[1] : "")) return;
        if (verb == "bindings")
        {
            if (screen == Screen.Play) ShowPause(context);
            if (screen != Screen.Settings) ShowSettings(context);
            ShowBindings(context); return;
        }
        if (verb == "pause")
        {
            if (screen == Screen.Bindings && DismissSecondaryMenuChoice()) return;
            if (LibraryOpen && DismissLibraryMenuChoice()) return;
            if (screen == Screen.Atlas && libraryReading) { ActivateLibraryMenuAction(context, SecondaryMenuAction.LibraryBack); return; }
            if (screen is Screen.EntrySettings or Screen.Settings && DismissSecondaryMenuChoice()) return;
            if (screen == Screen.Play && player != null) ShowPause(context);
            else if (screen == Screen.Pause) Resume(context);
            else if (screen == Screen.Settings) ReturnFromSettings(context);
            else if (screen is Screen.AudioSettings or Screen.SettingsImport or Screen.GokzProfileImport) RenderSettings(context);
            else if (screen == Screen.Bindings) RenderSettings(context);
            else if (screen is Screen.BindingKey or Screen.BindingsImport) ShowBindings(context);
            else if (screen == Screen.Confirm) CancelConfirmation();
            else if (screen == Screen.Error) ReturnFromLoadError(context);
            else if (screen == Screen.About) ShowMain(context);
            else if (screen == Screen.Replay) ReturnFromReplayTools(context);
            else if (screen == Screen.ReplayImport) ShowReplayTools(context);
            else if (screen is Screen.Checkpoints or Screen.Analysis or Screen.Records or Screen.Race or Screen.Paint or Screen.Technical or Screen.RunTools) ShowPause(context);
            else if (screen == Screen.ConfirmRecords) ShowRecords(context);
            else if (screen == Screen.ProgressImport) ShowLevelRecords(context, levelRecordPage);
            else if (screen == Screen.AtlasImport) ShowAtlas(context, atlasPage);
            else if (screen == Screen.AtlasRelated && atlasRelatedSource is { } atlasSource) ShowAtlasDetail(context, atlasSource, false);
            else if (screen == Screen.AtlasDetail) BackFromAtlasDetail(context);
            else if (screen == Screen.AtlasCategories) ShowAtlas(context, atlasPage);
            else if (screen == Screen.LevelRecordDetail) ShowLevelRecords(context, levelRecordPage);
            else if (screen is Screen.Atlas or Screen.LevelRecords) CloseLibrary(context);
            else if (screen == Screen.EntrySettings && entrySettingsTarget is { } target) ReturnFromEntrySettings(context, target);
            else if (screen == Screen.CatalogBrowser) CloseCatalogBrowser(context);
            else if (screen == Screen.Detail) ShowList(context, listParent, page, query);
            else if (screen == Screen.Catalog) BackFromList(context);
            return;
        }
        if (verb == "import-gokz-profile") { BeginGokzProfileImport(context, args.Length > 1 ? args[1] : null); return; }
        if (verb == "import-settings") { BeginUnitySettingsImport(context, args.Length > 1 ? args[1] : null); return; }
        if (verb == "import-bindings") { BeginUnityBindingsImport(context, args.Length > 1 ? args[1] : null); return; }
        if (verb == "import-replay") { BeginUnityReplayImport(context, args.Length > 1 ? args[1] : null); return; }
        if (verb == "import-progress") { BeginUnityProgressImport(context, args.Length > 1 ? args[1] : null); return; }
        if (verb == "import-atlas") { BeginUnityAtlasImport(context, args.Length > 1 ? args[1] : null); return; }
        if (verb == "menu") { Request(context, MenuLevel); return; }
        if (verb == "continue") { Continue(context); return; }
        if (verb == "restart" && current != null) { RestartSession(context); return; }
        if (verb == "next") { Next(context); return; }
        if (verb is "atlas" or "atlas-search") { OpenAtlas(context, args.Length > 1 ? args[1] : ""); return; }
        if (verb == "level-records") { OpenLevelRecords(context); return; }
        if (verb == "search")
        {
            if (screen == Screen.CatalogBrowser) SearchCatalog(context, args.Length > 1 ? args[1] : "");
            else if (screen == Screen.Atlas) SearchLibraryMenu(context, args.Length > 1 ? args[1] : "");
            else ShowList(context, "", 0, args.Length > 1 ? args[1] : "");
            return;
        }
        if (verb == "mode")
        {
            MovementMode? requested = (args.Length > 1 ? args[1] : "").Trim().ToLowerInvariant() switch
            {
                "vanilla" or "vnl" => MovementMode.Vanilla,
                "simplekz" or "skz" => MovementMode.SimpleKz,
                "kztimer" or "kzt" => MovementMode.KzTimer,
                _ => null
            };
            if (requested is not { } mode) { Notify(context, "模式可选 vanilla、simplekz 或 kztimer。"); return; }
            var previousMode = settings.Mode;
            settings.Mode = mode; player?.SetMode(mode); SaveSettings(context);
            if (settingsDraft != null && settingsDraft.Mode == previousMode) settingsDraft.Mode = mode;
            Notify(context, $"运动模式已切换为 {mode}。");
            return;
        }
        if (verb == "runresume" && Run.Resume()) { checkpointMenuPaused = false; Resume(context); return; }
        if (screen == Screen.Play && player != null && playback == null)
        {
            if (verb == "runstart") { StartRun(context, int.TryParse(args.Length > 1 ? args[1] : "", out int course) ? course : 0); return; }
            if (verb == "runstop") { Run.Stop(); checkpointMenuPaused = false; return; }
            if (verb == "runreset") { ResetRun(); return; }
            if (verb == "runpause" && Run.Pause(InZone(context, "anti-pause"))) { ShowPause(context); return; }
        }
        if (verb == "replay")
        {
            if (args.Length == 1) StartReplay(context);
            else if (args[1].Equals("tools", StringComparison.OrdinalIgnoreCase))
            {
                if (screen is Screen.Pause or Screen.Results) ShowReplayTools(context);
            }
            else HandleManualReplay(context, args[1]);
            return;
        }
        if (verb == "runtools")
        {
            if (screen == Screen.Pause) ShowRunTools(context);
            return;
        }
        if (verb == "stopreplay") { StopReplay(context); return; }
        if (screen != Screen.Play || player == null) return;
        switch (verb)
        {
            case "checkpoint": MakeCheckpoint(context); break;
            case "loadcheckpoint": LoadCheckpoint(context); break;
            case "loadlevelcheckpoint": LoadLevelCheckpoint(context); break;
            case "prevcheckpoint": NavigateCheckpoint(context, -1); break;
            case "nextcheckpoint": NavigateCheckpoint(context, 1); break;
            case "saveloc": SaveLocation(context); break;
            case "loadloc": LoadLocation(context); break;
            case "noclip": ToggleNoclip(); break;
            case "gravity": ToggleGravity(context); break;
            case "measure1": Measure.SetFirst(player.Feet); Notify(context, "测距起点已记录。"); break;
            case "measure2": Measure.SetSecond(player.Feet); Notify(context, $"测距 {Measure.DistanceHu:F2} HU"); break;
            case "measure": Notify(context, Measure.HasFirstPoint ? $"测距 {Measure.DistanceHu:F2} HU" : "尚未记录测距点。"); break;
            case "measureclear": Measure.Clear(); Notify(context, "测距已清除。"); break;
            case "jumpstats": Notify(context, JumpStats.Last is { } last ? FormatJump(last) : "尚无跳跃统计。"); break;
            case "records": ShowRecords(context); break;
            case "race": ShowRace(context); break;
            case "race-start": Race.Begin(); break;
            case "race-finish": Race.Finish(RaceSession.LocalRacer); break;
            case "race-stop": Race.End(); break;
            case "interact": Interact(context); break;
        }
    }

    public void Shutdown(GameContext context)
    {
        ShutdownDisplay(context);
        Paint.Clear(); paintCommandHeld = false; Subtitles.Stop(); ResetDialogue(context);
        portalViews?.Dispose(); portalViews = null;
        characterVisuals?.Dispose(); characterVisuals = null;
        weaponLoadout?.Dispose(); weaponLoadout = null;
        foreach (uint sound in sounds.Values) context.Audio.Unload(sound);
        sounds.Clear(); failedSounds.Clear();
        audioVoices.Clear(); pausedAudioVoices.Clear(); pendingAudioPauses.Clear(); audioPauseWarnings.Clear();
        context.Overlay.Clear();
        context.HudLines.Clear();
        inside.Clear(); recording.Clear(); pendingTeleports.Clear();
        playback = null; ResetManualReplay(); player = null; cancelConfirmation = null; settingsDraft = null;
    }

    private T Read<T>(GameContext context, string key, T fallback) where T : class =>
        saveRecovery.Read(context.Saves, key, fallback, context.Log);

    private bool Save<T>(GameContext context, string key, T value) where T : class
    {
        try { saveRecovery.Write(context.Saves, key, value, context.Log); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            context.Log("写入 " + key + " 失败：" + e.Message);
            Notify(context, "保存失败，请查看日志。");
            return false;
        }
    }

    private void Emit(string kind, string detail) => Event?.Invoke(new GameEvent(kind, detail, player?.Tick ?? 0));
    private void Notify(GameContext context, string text)
    {
        notice = Text(text); noticeIsGokzCommand = executingGokzCommand;
        noticeTime = noticeIsGokzCommand ? 4 : 3;
        if (noticeIsGokzCommand) SetHudCommandFeedback(notice);
        context.Log(text); Emit("message", text);
    }

    private PlayerLocation Capture() => new()
    {
        Feet = player!.Feet, Rotation = player.ViewRotation, Velocity = player.Velocity,
        GravitySign = player.GravitySign, Crouched = player.Crouched, DuckAmount = player.DuckAmount,
        OnLadder = player.OnLadder, LadderNormal = player.LadderNormal,
        RunCourse = Run.Course, RunCheckpoint = Run.Checkpoint
    };

    private bool Restore(GameContext context, PlayerLocation location, bool preserveVelocity, bool gokzTeleport = false)
    {
        if (player == null || !float.IsFinite(location.Feet.LengthSquared()) ||
            !float.IsFinite(location.Rotation.LengthSquared()) || location.Rotation.LengthSquared() < .5f ||
            !float.IsFinite(location.Velocity.LengthSquared()) ||
            !player.IsClear(location.Feet, location.GravitySign, location.Crouched)) return false;
        var previousView = player.ViewRotation;
        player.RestorePose(location.Feet, Quaternion.Normalize(location.Rotation),
            preserveVelocity ? location.Velocity : Vector3.Zero, location.GravitySign,
            location.Crouched, location.DuckAmount, location.OnLadder ? location.LadderNormal : Vector3.Zero);
        if (gokzTeleport && !playerFeatures.TeleportAngleFixEnabled) player.SetViewRotation(previousView);
        context.Camera.RequestTemporalHistoryReset();
        JumpStats.Cancel(player.JumpCount);
        inside.Clear();
        return true;
    }

    private void MakeCheckpoint(GameContext context)
    {
        if (!CanMakeCheckpoint(context)) return;
        var checkpoint = Capture();
        checkpoint.Velocity = Vector3.Zero;
        checkpoint.RunCheckpoint = manualCheckpoints.Count + 1;
        manualCheckpoints.Add(checkpoint); manualIndex = manualCheckpoints.Count - 1;
        Run.RestoreCourse(checkpoint.RunCourse, checkpoint.RunCheckpoint);
        Notify(context, $"检查点 #{manualIndex + 1} 已建立。");
    }

    private PlayerLocation AnchorLocation(SceneObject anchor)
    {
        var location = Capture();
        location.Feet = anchor.Position; location.Rotation = anchor.Rotation;
        location.Velocity = Vector3.Zero;
        return location;
    }

    private bool RestoreLevelAnchor(GameContext context, LevelProgress record)
    {
        if (string.IsNullOrWhiteSpace(record.CheckpointId)) return false;
        var anchor = context.Level.Objects.FirstOrDefault(o => o.Role == "checkpoint" &&
            o.Properties.GetValueOrDefault("checkpointId", o.Id.ToString()) == record.CheckpointId);
        if (anchor == null || player == null) return false;
        var location = AnchorLocation(anchor);
        if (!player.TryRecoverPosition(location.Feet, location.GravitySign, location.Crouched, out var recovered)) return false;
        location.Feet = recovered;
        if (!Restore(context, location, false)) return false;
        RememberLocation();
        return true;
    }

    private LevelProgress CurrentProgress() => current?.Id == PortalLabLevel ? labProgress :
        progress.Level(current?.Id ?? throw new InvalidOperationException("No active level."));

    private static void ClearCheckpoint(LevelProgress record)
    {
        record.Checkpoint = null; record.CheckpointId = "";
        record.CheckpointSeconds = 0; record.CheckpointJumps = 0;
    }

    private void ClearCurrentCheckpoint()
    {
        if (!string.IsNullOrWhiteSpace(progress.LastLevelId) && progress.Levels.TryGetValue(progress.LastLevelId, out var previous)) ClearCheckpoint(previous);
    }

    private void LoadLevelCheckpoint(GameContext context)
    {
        if (player == null || current == null) return;
        var record = CurrentProgress();
        if (progress.LastLevelId == current.Id && progress.ResumeEligible && RestoreLevelAnchor(context, record))
        {
            record.CheckpointUses++;
            Save(context, ProgressKey, progress);
            Notify(context, "已读取检查点。");
            return;
        }
        if (!TrySessionSpawn(context.Level, player, out var spawn))
        { Notify(context, "起点被占用。"); return; }
        player.RestorePose(spawn.Position, spawn.Rotation, Vector3.Zero, player.GravitySign);
        RememberLocation();
        context.Camera.RequestTemporalHistoryReset();
        JumpStats.Cancel(player.JumpCount); inside.Clear();
        Notify(context, "没有有效检查点，已回到关卡起点。");
    }

    private void LoadCheckpoint(GameContext context, int? index = null)
    {
        if (player == null || current == null) return;
        int target = index ?? (Run.Checkpoint > 0
            ? Math.Min(Run.Checkpoint, manualCheckpoints.Count) - 1 : manualCheckpoints.Count - 1);
        if (target < 0 || target >= manualCheckpoints.Count)
        {
            if (!index.HasValue) Notify(context, "没有可用的跑图检查点。");
            return;
        }
        var checkpoint = manualCheckpoints[target];
        if (!Restore(context, checkpoint, false, gokzTeleport: true)) { Notify(context, "检查点被占用。"); return; }
        manualIndex = target;
        Run.RestoreCourse(checkpoint.RunCourse, checkpoint.RunCheckpoint);
        Run.Teleported();
        Notify(context, "检查点已读取。");
    }
    private void RememberLocation()
    {
        if (player == null) return;
        savedLocation = Capture();
        // GOKZ saves the movement transform, which carries body yaw.
        savedLocation.Rotation = player.BodyRotation;
    }

    private void SaveLocation(GameContext context)
    {
        if (player == null || current == null) return;
        RememberLocation();
        Notify(context, "位置和速度已保存。");
    }

    private void LoadLocation(GameContext context)
    {
        if (current == null) return;
        var location = savedLocation;
        if (location != null && Restore(context, location, true, gokzTeleport: true))
        {
            Run.RestoreCourse(location.RunCourse, location.RunCheckpoint); Run.Teleported();
            SyncCheckpointIndex();
            Notify(context, "位置和速度已恢复。");
        }
        else Notify(context, "没有可用的保存位置。");
    }

    private bool ApplyPlayerControlAction(GameContext context, SceneObject obj)
    {
        if (player == null) return false;
        string action = obj.Properties.GetValueOrDefault("action", "");
        if (action is not ("lock-jump" or "freeze")) return false;
        if (!bool.TryParse(obj.Properties.GetValueOrDefault("value", "true"), out bool value))
        {
            context.Log("Invalid player action value: " + obj.Name);
            return false;
        }
        if (action == "lock-jump") player.JumpEnabled = !value;
        else player.SetFrozen(value);
        Emit("player-control", action + "=" + value);
        return true;
    }

    private void CheckTriggers(GameContext context)
    {
        var p = player!;
        var half = new Vector3(SourcePlayer.Radius, p.Height * .5f, SourcePlayer.Radius);
        var hits = p.OverlapSensors(p.Feet + p.Up * half.Y, half);
        var now = hits.Select(h => h.Entity).ToHashSet();
        var entered = now.Except(inside).ToHashSet();
        var exited = inside.Except(now).ToHashSet();
        inside = now;
        UpdateDialogueZones(context, now, entered);
        foreach (var obj in context.Level.Objects)
            if (exited.Contains(obj.Id) && obj.Role.Length != 0) Emit("zone-exit", obj.Name);
        foreach (var obj in context.Level.Objects)
        {
            if (!entered.Contains(obj.Id) || obj.Collider?.Sensor != true) continue;
            if (obj.Role.Length != 0) Emit("zone-enter", obj.Name);
            int.TryParse(obj.Properties.GetValueOrDefault("course"), out int course);
            int.TryParse(obj.Properties.GetValueOrDefault("checkpoint"), out int checkpoint);
            // GokzRuntime.HandleZone assigns the zone's course before handling its type.
            // A generic teleport has no course unless explicitly authored as a GOKZ zone.
            if (obj.Role is "run-start" or "run-checkpoint" or "run-stop" or "run-reset" or "run-end" or
                "anti-bhop" or "anti-checkpoint" or "anti-pause" or "anti-jumpstats" or "bhop-reset" ||
                (obj.Role == "teleport" && obj.Properties.ContainsKey("course")))
                Run.EnterZone(course);
            switch (obj.Role)
            {
                case "checkpoint":
                    if (current?.SaveCheckpoints == true && LevelSessionPolicy.AutoSave(activeSession, settings))
                    {
                        var record = progress.Level(current.Id);
                        string id = obj.Properties.GetValueOrDefault("checkpointId", obj.Id.ToString());
                        if (record.CheckpointId != id || progress.LastLevelId != current.Id || !progress.ResumeEligible)
                        {
                            ClearCurrentCheckpoint();
                            progress.LastLevelId = current.Id; progress.ResumeEligible = true;
                            record.CheckpointId = id;
                            // The level anchor is a transform. GOKZ also saves the entering pose separately.
                            savedLocation = Capture();
                            record.Checkpoint = AnchorLocation(obj);
                            // Unity persists the anchor ID only. Old timing fields remain readable for compatibility.
                            record.CheckpointSeconds = 0; record.CheckpointJumps = 0;
                            if (Save(context, ProgressKey, progress)) Notify(context, "检查点已保存。");
                            if (settings.CheckpointSounds)
                                PlayCue(context, "Audio/notification.wav", AudioBus.Effects, settings.CheckpointVolume);
                            Emit("checkpoint", id);
                        }
                    }
                    break;
                case "run-start":
                    if (obj.Properties.GetValueOrDefault("autoStart") != "false") StartRun(context, course);
                    break;
                case "run-checkpoint": ReachRunCheckpoint(context, checkpoint); break;
                case "run-stop": Run.Stop(); break;
                case "run-reset": ResetRun(); break;
                case "run-end":
                    if (Run.Finish()) { FinishRun(context); Complete(context); return; }
                    break;
                case "bhop-reset": p.SetVelocity(p.Velocity - p.Up * Vector3.Dot(p.Velocity, p.Up)); break;
                case "finish": Complete(context); return;
                case "player-action": ApplyPlayerControlAction(context, obj); break;
                case "gravity": ToggleGravity(context); Emit("gravity", obj.Name); break;
                case "teleport":
                    checkpointLockout = .15f;
                    if (BeginZoneTeleport(context, obj)) return;
                    break;
            }
        }
    }

    private bool InZone(GameContext context, string role) =>
        context.Level.Objects.Any(o => o.Role == role && inside.Contains(o.Id));

    private void FinishRun(GameContext context)
    {
        if (current == null) return;
        string key = $"luo.runbest.{current.Id}.{Run.Course}.{settings.Mode}";
        var best = Records.PersonalBest(Run.Course, validOnly: true, settings.Mode);
        if (!Records.SuppressLegacyImport)
        {
            var legacy = Read<RunRecord>(context, key, null!);
            if (legacy != null && legacy.Course == Run.Course && legacy.Mode == settings.Mode &&
                double.IsFinite(legacy.Seconds) && legacy.Seconds >= 0 && legacy.Teleports >= 0 &&
                (best == null || legacy.Seconds < best.Seconds))
            {
                legacy.LevelId = current.Id; legacy.Valid = true;
                Records.Add(legacy); best = legacy;
            }
        }
        var result = new RunRecord
        {
            LevelId = current.Id, TimestampUtc = DateTime.UtcNow.ToString("O"),
            Seconds = Run.Seconds, Course = Run.Course, Teleports = Run.Teleports,
            Valid = Run.Valid, Mode = settings.Mode
        };
        int rank = Records.Add(result);
        if (result.Valid && (best == null || result.Seconds < best.Seconds))
            Save(context, key, result);
        Save(context, "luo.runrecords.v1." + current.Id, Records.Snapshot());
        Emit("record-added", $"{Run.Course} rank={rank} {Run.Seconds:F3} {Run.Valid}");
        if (playerFeatures.AutoFinishLocalRuntime) Race.Finish(RaceSession.LocalRacer);
        if ((playerFeatures.SlayOnEnd || settings.SlayOnEnd) && player != null)
        {
            player.MoveEnabled = false;
            player.SetVelocity(Vector3.Zero);
        }
        Emit("run-finish", $"{Run.Course} {Run.Seconds:F3} {Run.Valid}");
    }

    private static bool IsBhopTeleport(SceneObject source)
    {
        if (source.Role != "teleport") return false;
        string type = source.Properties.GetValueOrDefault("teleportType", "Normal");
        return type.Equals("MultiBhop", StringComparison.OrdinalIgnoreCase) ||
            type.Equals("SingleBhop", StringComparison.OrdinalIgnoreCase) ||
            type.Equals("SequentialBhop", StringComparison.OrdinalIgnoreCase);
    }

    private bool BeginZoneTeleport(GameContext context, SceneObject source)
    {
        if (float.TryParse(source.Properties.GetValueOrDefault("teleportDelay"),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float delay)
            && float.IsFinite(delay) && delay > 0)
        {
            pendingTeleports.Add(new(source, delay));
            return false;
        }
        return Teleport(context, source);
    }

    private void AdvanceZoneTeleports(GameContext context, float dt)
    {
        for (int i = 0; i < pendingTeleports.Count;)
        {
            var pending = pendingTeleports[i];
            pending.Remaining -= dt;
            if (pending.Remaining > 0.000001f) { i++; continue; }
            pendingTeleports.RemoveAt(i);
            Teleport(context, pending.Source);
        }
    }

    private bool Teleport(GameContext context, SceneObject source)
    {
        if (player == null || !source.Properties.TryGetValue("targetId", out string? targetId) ||
            !uint.TryParse(targetId, out uint id)) return false;
        var target = context.Level.Objects.FirstOrDefault(o => o.Id == id);
        if (target == null) return false;
        static bool Flag(SceneObject obj, string name, bool fallback) =>
            bool.TryParse(obj.Properties.GetValueOrDefault(name), out bool value) ? value : fallback;
        // Relative destinations use the target position as an offset in the player's body frame.
        Vector3 position = Flag(source, "relativeDestination", false)
            ? player.Feet + Vector3.Transform(target.Position, player.BodyRotation) : target.Position;
        if (!player.IsClear(position, player.GravitySign, player.Crouched)) return false;
        bool gokzZone = source.Properties.ContainsKey("teleportType");
        var previousView = player.ViewRotation;
        Quaternion rotation = Flag(source, "useDestinationAngles", true) ? target.Rotation :
            (gokzZone ? player.BodyRotation : previousView);
        bool resetVelocity = Flag(source, "resetVelocity", !Flag(source, "keepVelocity", false));
        player.RestorePose(position, rotation, resetVelocity ? Vector3.Zero : player.Velocity,
            player.GravitySign, player.Crouched, player.DuckAmount);
        if (gokzZone && !playerFeatures.TeleportAngleFixEnabled) player.SetViewRotation(previousView);
        context.Camera.RequestTemporalHistoryReset();
        JumpStats.Cancel(player.JumpCount);
        Run.Teleported();
        Emit("teleport", target.Name);
        return true;
    }

    private void Interact(GameContext context)
    {
        if (player == null) return;
        var ray = Vector3.Transform(Vector3.UnitZ, player.ViewRotation) * 2f;
        var hit = player.RaycastSensors(player.EyePosition, ray);
        if (hit is not { } h) return;
        var obj = context.Level.Objects.FirstOrDefault(o => o.Id == h.Entity && o.Role == "interact");
        if (obj == null) return;
        switch (obj.Properties.GetValueOrDefault("action"))
        {
            case "finish": Complete(context); break;
            case "lock-jump":
            case "freeze": ApplyPlayerControlAction(context, obj); break;
            case "gravity": ToggleGravity(context); break;
            case "teleport": Teleport(context, obj); break;
            default: Emit("interact", obj.Name); break;
        }
    }

    private void Complete(GameContext context)
    {
        if (finished || current == null || playback != null) return;
        finished = true; SetPaused(context, true); manualRecording = false;
        var record = CurrentProgress();
        double finishSeconds = Run.Seconds;
        resultSeconds = finishSeconds;
        Run.Stop();
        bool best = current.SaveCompletion && current.RecordBestTime &&
            (!record.BestSeconds.HasValue || finishSeconds < record.BestSeconds.Value);
        if (current.SaveCompletion)
        {
            ClearCurrentCheckpoint();
            ClearCheckpoint(record);
            record.Completed = true;
            record.LastSeconds = finishSeconds; record.LastPlayedUtcTicks = DateTime.UtcNow.Ticks;
            if (best) record.BestSeconds = finishSeconds;
            progress.CompletedIds.Add(current.Id);
            MarkParents(current);
            progress.LastLevelId = current.Id;
            progress.ResumeEligible = true;
            Save(context, ProgressKey, progress);
        }
        if (best && !replayTruncated && recording.Count > 0)
            Save(context, "luo.replay." + current.Id, new ReplayData { LevelId = current.Id, Frames = new(recording) });
        PlayCue(context, "Audio/notification.wav", AudioBus.Effects);
        Emit("level-finish", current.Id);
        resultNext = NextLevel();
        ShowResults(context, record);
    }

    private void ShowResults(GameContext context, LevelProgress record)
    {
        if (current == null) return;
        SetPaused(context, true);
        screen = Screen.Results;
        var overlay = context.Overlay; overlay.Clear(); overlay.Visible = true; overlay.Title = Text("关卡完成");
        Line(context, CatalogLabel(current));
        Line(context, "时间 " + FormatTime(resultSeconds));
        if (record.BestSeconds.HasValue) Line(context, "最佳 " + FormatTime(record.BestSeconds.Value));
        Line(context, $"尝试 {record.Attempts} · 检查点读取 {record.CheckpointUses}");
        Button(context, "重新开始", () => RestartSession(context));
        if (record.BestSeconds.HasValue) Button(context, "查看最佳回放", () => StartReplay(context));
        Button(context, "回放工具", () => ShowReplayTools(context));
        var next = resultNext;
        if (next != null) Button(context,  "下一关  " + CatalogLabel(next), () => Request(context, next.Id));
        Button(context, "章节目录", () => ReturnToChapters(context));
        Button(context, "主菜单", () => Request(context, MenuLevel));
    }

    private void MarkParents(CatalogEntry entry)
    {
        var parent = GameCatalog.Find(entry.ParentId);
        while (parent != null)
        {
            var children = GameCatalog.Children(parent.Id).Where(x => x.Status == 0).ToArray();
            if (children.Length == 0 || !children.All(x => progress.IsContentComplete(x.Id))) break;
            progress.CompletedIds.Add(parent.Id);
            parent = GameCatalog.Find(parent.ParentId);
        }
    }

    private CatalogEntry? NextLevel()
    {
        var levels = GameCatalog.Children("")
            .SelectMany(c => GameCatalog.Children(c.Id))
            .SelectMany(c => GameCatalog.Children(c.Id)).ToList();
        int index = levels.FindIndex(x => x.Id == current?.Id);
        return index < 0 ? null : levels.Skip(index + 1).FirstOrDefault(x => GameCatalog.CanEnter(x, progress));
    }

    private void Next(GameContext context)
    {
        var next = NextLevel();
        Request(context, next?.Id ?? MenuLevel);
    }

    private static int PlayerLayer(GameContext context)
    {
        if (context.Level.Id == FirstLevel) return FirstLevelPlayerSpawn.Default.MovementLayer;
        int layer = context.LayerTags.NameToLayer("Player");
        return layer >= 0 ? layer : 0;
    }

    private void StartReplay(GameContext context)
    {
        if (current == null) return;
        StartReplay(context, Read<ReplayData>(context, "luo.replay." + current.Id, null!));
    }

    private void StartReplay(GameContext context, ReplayData? data)
    {
        if (player == null || current == null || playback != null) return;
        if (!ReplayValidation.IsValid(data, current.Id, MaxReplayFrames))
        { Notify(context, "没有可用的回放。"); return; }
        finishedBeforeReplay = finished; pausedBeforeReplay = context.Paused;
        liveBeforeReplay = player;
        player = new SourcePlayer(context.Physics, player.Feet, player.ViewRotation, player.Mode, context.Level.Objects,
            layerTags: context.LayerTags, playerLayer: PlayerLayer(context), entityBodies: context.Bodies);
        context.WorldQuery = player.SolidWorld;
        playback = data; replayIndex = 0; manualRecording = false;
        screen = Screen.Play; finished = false; SetPaused(context, false); context.Overlay.Clear();
        Emit("replay-start", current.Id);
    }

    private void StopReplay(GameContext context)
    {
        if (playback == null) return;
        bool stayPaused = pausedBeforeReplay || context.Paused;
        playback = null;
        player = liveBeforeReplay; liveBeforeReplay = null;
        context.WorldQuery = player?.SolidWorld;
        bool restored = player != null && (player.Noclip || player.IsClear(player.Feet, player.GravitySign, player.Crouched));
        if (restored)
        {
            player!.RefreshGroundAttachment();
            context.Camera.RequestTemporalHistoryReset();
        }
        finished = finishedBeforeReplay;
        if (!restored)
        {
            ShowPause(context);
            Notify(context, "回放前的位置已被占用，请读取检查点或重新开始。");
        }
        else if (finished && current != null) ShowResults(context, CurrentProgress());
        else if (stayPaused) ShowPause(context);
        else Resume(context);
        Emit("replay-stop", current?.Id ?? "");
    }

    private void PlayCue(GameContext context, string path, AudioBus bus, float volume = 1)
    {
        volume = AudioLevels.Normalize(volume);
        if (volume <= 0 || failedSounds.Contains(path) || AudioLevels.Volume(settings, bus) <= 0) return;
        try
        {
            if (!sounds.TryGetValue(path, out uint sound))
            {
                sound = context.Audio.Load(path);
                if (sound == 0) return;
                sounds[path] = sound;
            }
            uint voice = context.Audio.Play(sound, volume: volume, bus: bus);
            TrackAudioVoice(context, voice, bus);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or DllNotFoundException or EntryPointNotFoundException)
        {
            failedSounds.Add(path);
            context.Log("音频不可用 " + path + "：" + e.Message);
        }
    }

    private void Button(GameContext context, string text, Action action) =>
        context.Overlay.Buttons.Add(new UiButton(Text(text), () =>
        {
            PlayCue(context, "Audio/ui.wav", AudioBus.Ui);
            action();
        }));
    private bool English => (screen is Screen.Settings or Screen.AudioSettings or Screen.Bindings or Screen.BindingKey or Screen.BindingsImport or Screen.SettingsImport) && settingsDraft != null
        ? settingsDraft.AtlasEnglish : settings.AtlasEnglish;
    private string Text(string text) => GameText.Localize(text, English);
    private string CatalogLabel(CatalogEntry entry)
    {
        string name = English && !string.IsNullOrWhiteSpace(entry.NameEn) ? entry.NameEn :
            !string.IsNullOrWhiteSpace(entry.NameZh) ? entry.NameZh : entry.NameEn;
        return entry.Number + "  " + name;
    }
    private void Line(GameContext context, string text) => context.Overlay.Lines.Add(Text(text));
    private void HudLine(GameContext context, string text) => context.HudLines.Add(Text(text));
    private void BeginOverlay(GameContext context, string title)
    {
        SetPaused(context, true);
        context.Overlay.Clear(); context.Overlay.Visible = true; context.Overlay.Title = Text(title);
    }

    private void Request(GameContext context, string id, bool resume = false, LevelSessionOptions? options = null)
    {
        resumeIntent = resume ? id : null;
        chapterReturnIntent = null;
        entryIntent = options == null ? null : (id, options);
        context.RequestLevel(id);
    }

    private void Continue(GameContext context)
    {
        var entry = GameCatalog.Find(progress.LastLevelId);
        if (GameCatalog.CanEnter(entry, progress))
            Request(context, entry!.Id, true);
        else Notify(context, "没有可继续的关卡。");
    }

    private void ShowMain(GameContext context)
    {
        screen = Screen.Main; BeginOverlay(context, "LUO");
        HomeMenu.Open(GameCatalog.CanEnter(GameCatalog.Find(progress.LastLevelId), progress),
            settings.ReduceMotion, settings.HighContrast);
        if (saveRecovery.Warnings.Count > 0) Line(context, "存档需要检查，详情见日志。");
        var labels = MenuArtwork.HomeLabels(English);
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            if (HomeMenu.CanActivate(index)) Button(context, labels[index], () => ActivateHomeMenu(context, index));
            else Line(context, "暂无进行中的关卡");
        }
    }

    // Screen-menu hosts use the same actions as the fallback overlay.
    public bool ActivateHomeMenu(GameContext context, int index)
    {
        if (screen != Screen.Main || !HomeMenu.CanActivate(index)) return false;
        HomeMenu.Select(index);
        switch (index)
        {
            case 0: Continue(context); break;
            case 1: OpenCatalogBrowser(context); break;
            case 2: OpenAtlas(context); break;
            case 3: OpenLevelRecords(context); break;
            case 4: ShowSettings(context); break;
            case 5: ShowAbout(context); break;
            case 6: ConfirmQuit(context, ShowMain); break;
            default: return false;
        }
        return true;
    }

    private void ShowAbout(GameContext context)
    {
        screen = Screen.About; BeginOverlay(context, "关于游戏");
        Line(context, "LUO");
        context.Overlay.Lines.AddRange(AboutBody.Split('\n'));
        Button(context, "返回", () => ShowMain(context));
    }

    private void ConfirmAction(GameContext context, string title, string message, Action confirm,
        Action<GameContext> cancel)
    {
        if (screen != Screen.Confirm)
            confirmationBackground = new(screen, context.Overlay.Title, context.Overlay.Visible,
                context.Overlay.Lines.ToArray(), context.Overlay.Buttons.ToArray());
        confirmationFocus = 0;
        screen = Screen.Confirm; BeginOverlay(context, title);
        Line(context, message);
        cancelConfirmation = () => { cancelConfirmation = null; confirmationBackground = null; cancel(context); };
        Button(context, "确认", () => { cancelConfirmation = null; confirmationBackground = null; confirm(); });
        Button(context, "取消", CancelConfirmation);
    }

    private void CancelConfirmation() => cancelConfirmation?.Invoke();

    private void ConfirmQuit(GameContext context, Action<GameContext> cancel) =>
        ConfirmAction(context, "退出游戏", "退出游戏？未保存的设置将不会应用。", context.RequestExit, cancel);

    private void ShowList(GameContext context, string parent, int requestedPage, string search)
    {
        screen = Screen.Catalog; listParent = parent; query = search;
        var items = (string.IsNullOrWhiteSpace(search) ? GameCatalog.Children(parent) : GameCatalog.Search(search))
            .OrderBy(x => x.SortOrder).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
        const int pageSize = 10;
        int pages = Math.Max(1, (items.Length + pageSize - 1) / pageSize);
        page = Math.Clamp(requestedPage, 0, pages - 1);
        BeginOverlay(context, string.IsNullOrWhiteSpace(search) ? "章节目录" : "搜索  " + search);
        Line(context, $"第 {page + 1}/{pages} 页  ·  {items.Length} 项");
        foreach (var item in items.Skip(page * pageSize).Take(pageSize))
        {
            string suffix = item.Kind == "level" && !GameCatalog.CanEnter(item, progress) ? "  ·  未开放" : "";
            if (item.Kind == "level" && Atlas.Get(item.Id)?.Favorite == true) suffix += " · 已收藏";
            Button(context, CatalogLabel(item) + suffix, () =>
            {
                if (item.Kind == "level") ShowDetail(context, item);
                else ShowList(context, item.Id, 0, "");
            });
        }
        if (page > 0) Button(context, "上一页", () => ShowList(context, parent, page - 1, search));
        if (page + 1 < pages) Button(context, "下一页", () => ShowList(context, parent, page + 1, search));
        Button(context, "返回", () => BackFromList(context));
    }

    private void BackFromList(GameContext context)
    {
        if (!string.IsNullOrWhiteSpace(query)) { ShowList(context, "", 0, ""); return; }
        var parent = GameCatalog.Find(listParent);
        if (parent != null) ShowList(context, parent.ParentId, 0, "");
        else if (player == null) ShowMain(context);
        else if (finished) Request(context, MenuLevel);
        else ShowPause(context);
    }

    private void ShowDetail(GameContext context, CatalogEntry entry)
    {
        entrySettingsReturnToBrowser = false; entrySettingsReturnToPause = false;
        screen = Screen.Detail; BeginOverlay(context, CatalogLabel(entry));
        AddLevelInfo(context, entry);
        Button(context, Atlas.Get(entry.Id)?.Favorite == true ? "取消收藏" : "收藏", () =>
        {
            ChangeAtlasState(context, () => Atlas.ToggleFavorite(entry.Id));
            ShowDetail(context, entry);
        });
        if (GameCatalog.CanEnter(entry, progress))
        {
            Button(context, "进入设置", () => ShowEntrySettings(context, entry, LevelSessionPolicy.Normalize(entry, null)));
            Button(context, "开始", () => Request(context, entry.Id));
        }
        else Line(context, entry.Playable ? "前置条件未满足或尚未发布。" : "此条目尚无独立场景。");
        Button(context, "返回", () => ShowList(context, listParent, page, query));
    }

    private void ToggleNoclip()
    {
        if (player == null) return;
        player.SetNoclip(!player.Noclip);
        JumpStats.Cancel(player.JumpCount);
    }

    private void ToggleGravity(GameContext context)
    {
        if (player == null) return;
        player.SetGravity(-player.GravitySign);
        context.Camera.RequestTemporalHistoryReset();
        JumpStats.Cancel(player.JumpCount);
    }

    private static string FormatJump(JumpResult jump) =>
        $"{jump.Kind} {jump.DistanceHu:F2} HU · {jump.Tier} · {jump.Airtime:F3}s";

    private void ShowRace(GameContext context)
    {
        if (player == null) return;
        screen = Screen.Race; BeginOverlay(context, "本地竞速");
        Line(context, $"{(Race.Active ? "进行中" : "已停止")} · {FormatTime(Race.Seconds)}");
        foreach (var finish in Race.Finishes.OrderBy(f => f.Placement))
            Line(context, $"#{finish.Placement} · {finish.Racer} · {FormatTime(finish.Seconds)}");
        if (Race.Active)
        {
            if (!Race.Finishes.Any(f => f.Racer == RaceSession.LocalRacer))
                Button(context, "结束本地参赛", () => { Race.Finish(RaceSession.LocalRacer); ShowRace(context); });
            Button(context, "结束竞速", () => { Race.End(); ShowRace(context); });
        }
        else Button(context, "开始竞速并继续", () => { Race.Begin(); Resume(context); });
        Button(context, "返回", () => ShowPause(context));
    }

    private void ShowRecords(GameContext context, int requestedPage = 0)
    {
        if (current == null) return;
        screen = Screen.Records; BeginOverlay(context, "跑图成绩");
        const int pageSize = 10;
        int pages = Math.Max(1, (Records.Records.Count + pageSize - 1) / pageSize);
        int selectedPage = Math.Clamp(requestedPage, 0, pages - 1);
        Line(context, $"第 {selectedPage + 1}/{pages} 页 · {Records.Records.Count} 项");
        foreach (var record in Records.Records.Skip(selectedPage * pageSize).Take(pageSize))
            Line(context, $"课程 {record.Course} · #{Records.Rank(record)} · {FormatTime(record.Seconds)} · {record.Mode} · {(record.Valid ? "有效" : "无效")} · 传送 {record.Teleports}");
        if (selectedPage > 0) Button(context, "上一页", () => ShowRecords(context, selectedPage - 1));
        if (selectedPage + 1 < pages) Button(context, "下一页", () => ShowRecords(context, selectedPage + 1));
        if (Records.Records.Count > 0) Button(context, "清空本关成绩", () => ConfirmClearRecords(context));
        Button(context, "返回", () => ShowPause(context));
    }

    private void ConfirmClearRecords(GameContext context)
    {
        if (current == null) return;
        screen = Screen.ConfirmRecords; BeginOverlay(context, "清空本关成绩");
        Line(context, "清空后无法恢复本关的跑图成绩。");
        Button(context, "确认清空", () =>
        {
            var previous = Records.Snapshot();
            Records.Clear();
            if (!Save(context, "luo.runrecords.v1." + current.Id, Records.Snapshot()))
                Records = new(current.Id, previous, playerFeatures.MaximumRecords);
            ShowRecords(context);
        });
        Button(context, "取消", () => ShowRecords(context));
    }

    private void ShowAnalysis(GameContext context)
    {
        if (player == null) return;
        screen = Screen.Analysis; BeginOverlay(context, "跳跃统计与测距");
        if (JumpStats.Last is { } last)
        {
            Line(context, FormatJump(last));
            Line(context, $"起跳 {last.TakeoffSpeedHu:F1} · 最高 {last.MaxSpeedHu:F1} · 落地 {last.LandingSpeedHu:F1} HU/s");
            Line(context, $"转向 {last.Strafes} · 同步 {last.SyncPercent:F1}%");
            if (ShowStrafeData)
            {
                foreach (var strafe in last.StrafeStats.Take(8))
                    Line(context, $"{(strafe.Direction < 0 ? "左" : "右")} {strafe.Ticks} tick · +{strafe.GainHu:F2} / -{strafe.LossHu:F2} HU/s · {strafe.SyncPercent:F1}%");
                if (last.StrafeStats.Count > 8) Line(context, $"另有 {last.StrafeStats.Count - 8} 次转向");
            }
        }
        else Line(context, "尚无已完成的跳跃。");
        Line(context, Measure.HasFirstPoint ? $"测距 {Measure.DistanceHu:F2} HU" : "尚未记录测距起点。");
        Button(context, "当前位置设为起点并继续", () =>
        { Measure.SetFirst(player.Feet); Resume(context); Notify(context, "测距起点已记录。"); });
        Button(context, "当前位置设为终点并继续", () =>
        { Measure.SetSecond(player.Feet); Resume(context); Notify(context, $"测距 {Measure.DistanceHu:F2} HU"); });
        Button(context, "清除测距", () => { Measure.Clear(); ShowAnalysis(context); });
        Button(context, "返回", () => ShowPause(context));
    }

    private void ShowPause(GameContext context)
    {
        paintCommandHeld = false; Paint.StopHolding();
        Run.Pause(InZone(context, "anti-pause"));
        screen = Screen.Pause; BeginOverlay(context, "已暂停");
        Button(context, "继续", () => Resume(context));
        Button(context, "重新开始", () => ConfirmAction(context, "重新开始", "重新开始当前关卡？",
            () => RestartSession(context), ShowPause));
        if ((current?.CheckpointIds.Length ?? 0) > 0)
            Button(context, "读取检查点", () => { LoadLevelCheckpoint(context); Resume(context); });
        Button(context, "章节信息", () => ShowTechnical(context));
        Button(context, "关卡设置", () => OpenPausedLevelSettings(context));
        Button(context, "跑图检查点", () => ShowCheckpoints(context));
        Button(context, "跳跃统计与测距", () => ShowAnalysis(context));
        Button(context, "跑图成绩", () => ShowRecords(context));
        Button(context, "本地竞速", () => ShowRace(context));
        Button(context, "回放", () => ShowReplayTools(context));
        Button(context, "涂鸦", () => ShowPaint(context));
        Button(context, "图鉴", () => OpenAtlas(context));
        Button(context, "关卡记录", () => OpenLevelRecords(context));
        if (playback != null) Button(context, "结束回放", () => StopReplay(context));
        Button(context, "游戏设置", () => ShowSettings(context));
        Button(context, "章节目录", () => ConfirmAction(context, "返回章节", "返回章节目录？", () => ReturnToChapters(context), ShowPause));
        Button(context, "主菜单", () => ConfirmAction(context, "返回主菜单", "返回主菜单？",
            () => Request(context, MenuLevel), ShowPause));
        Button(context, "退出", () => ConfirmQuit(context, ShowPause));
    }

    private void ShowCheckpoints(GameContext context)
    {
        screen = Screen.Checkpoints; BeginOverlay(context, "跑图检查点");
        Line(context, $"已建立 {manualCheckpoints.Count} 个");
        Button(context, "建立检查点", () => { MakeCheckpoint(context); ShowCheckpoints(context); });
        if (manualIndex >= 0)
        {
            Line(context, $"当前 CP #{manualIndex + 1}");
            Button(context, "读取当前检查点", () => { Resume(context); LoadCheckpoint(context); });
            if (manualIndex > 0) Button(context, "上一个检查点", () => { Resume(context); LoadCheckpoint(context, manualIndex - 1); });
            if (manualIndex + 1 < manualCheckpoints.Count)
                Button(context, "下一个检查点", () => { Resume(context); LoadCheckpoint(context, manualIndex + 1); });
        }
        Button(context, "返回", () => ShowPause(context));
    }

    private void Resume(GameContext context)
    {
        if (finished && playback == null) return;
        if (!checkpointMenuPaused && Run.State == RunState.Paused) Run.Resume();
        screen = Screen.Play; SetPaused(context, false); context.Overlay.Clear();
    }

    private void ToggleColliderDebug(GameContext context, IReadOnlySet<string>? pressed)
    {
        if (pressed == null || !pressed.Contains("F3") || player == null || screen != Screen.Play) return;
        if (Enum.GetValues<ShortcutAction>().Any(action => ShortcutBindings.KeyFor(settings.ShortcutKeys, action) == "F3"))
            return;
        colliderDebug = !colliderDebug;
        Notify(context, colliderDebug ? "碰撞轮廓开" : "碰撞轮廓关");
    }

    private void PublishColliderDebug(GameContext context)
    {
        context.Rendering.Main.DebugLines.Clear();
        if (!colliderDebug || player?.SolidWorld is not { } world) return;
        colliderDebugEdges.Clear();
        world.CollectBrushEdges(colliderDebugEdges);
        foreach (var (a, b) in colliderDebugEdges)
            context.Rendering.Main.DebugLines.Add(new SceneDebugLine(a, b));
    }

    private void UpdateCameraPose(GameContext context)
    {
        if (player == null) return;
        Vector3 eye;
        Quaternion rot = player.Noclip ? player.NoclipCameraRotation : player.CameraRotation;
        if (player.Noclip)
        {
            eye = player.NoclipCameraWorld;
        }
        else
        {
            eye = player.RenderEyePosition;
            player.Portals.TryGetMainCameraViewPose(eye, player.Feet, rot, out eye, out rot,
                player.RecentPortalEnvironmentId);
        }
        context.Camera.Position = eye;
        context.Camera.Rotation = rot;
        var camera = player.CameraSettings;
        context.Camera.VerticalFov = camera.VerticalFov;
        // Unity keeps the gameplay camera's prefab near clip (0.01 UU).
        // RecursivePortalCamera alone raises its RT cameras to 0.01905 UU.
        context.Camera.Near = camera.Near;
        context.Camera.Far = camera.Far;
        characterVisuals?.Update();
    }

    private void UpdateCamera(GameContext context, bool portalFramesRefreshed = false)
    {
        PublishColliderDebug(context);
        if (player == null) return;
        // Unity Portal.UpdateAttachmentPose runs before the render-time camera
        // portal mapping. Refresh passages first so a moving portal host cannot
        // leave the main camera one frame on the stale portal plane.
        if (!portalFramesRefreshed)
            RefreshWeaponPortalFrames(context);
        UpdateCameraPose(context);
        uint portalEnvironmentId = player.RecentPortalEnvironmentId;
        bool aperturesReady = weaponLoadout?.PortalPlacement is { } pp
            ? pp.ArePortalRenderersReady
            : true;
        // Unity FindPortalableObjectOccupancy: any active pair, not gun-only.
        if (player.Portals.Any)
            portalViews?.SyncGhostClones(portalObjectTransport, context.Bodies);
        else portalViews?.SyncGhostClones(null, context.Bodies);
        long blueSeq = 0, orangeSeq = 0;
        if (weaponLoadout?.PortalPlacement is { } place)
        {
            blueSeq = place.GetPlacementSequence(0);
            orangeSeq = place.GetPlacementSequence(1);
        }
        portalViews?.Update(context.Camera, aperturesReady, BuildVfxScales(), blueSeq, orangeSeq,
            portalEnvironmentId);
    }

    // Unity Portal.UpdateAttachmentPose — passages must follow moving gun hosts every frame, not only on re-place.
    private void RefreshWeaponPortalFrames(GameContext context)
    {
        if (weaponLoadout?.PortalPlacement is not { } placement || weaponPortals is null) return;
        if (!placement.BluePlaced && !placement.OrangePlaced) return;
        weaponPortals.ReplaceWeaponPassages(placement.BuildPassages());
        portalViews?.TrySyncPlacement(weaponPortals, placement.GetUnpairedSides(), placement.LastPlacedPortalIndex,
            BuildVfxScales());
        // Unity Portal.SyncPairCarve — paired gun openings only; scoped hosts restore solid while solo portal.
        ApplyPortalCarveForNetwork(context, weaponPortals, BuildGunPortalCarveScope(placement));
    }

    private IReadOnlyDictionary<uint, float>? BuildVfxScales()
    {
        if (weaponLoadout?.PortalPlacement is not { } placement) return null;
        portalVfxScaleScratch[PlayerPortalPlacement.BluePortalId] =
            placement.VfxScale(PlayerPortalPlacement.BluePortalId);
        portalVfxScaleScratch[PlayerPortalPlacement.OrangePortalId] =
            placement.VfxScale(PlayerPortalPlacement.OrangePortalId);
        return portalVfxScaleScratch;
    }

    private void UpdateHud(GameContext context)
    {
        context.HudLines.Clear(); supplementalHud.Clear(); CheckpointPanel = null;
        if (player == null || screen != Screen.Play || context.Paused) return;
        UpdateCheckpointPanel(context);
        // Keep navigation metadata available to text-only hosts without adding
        // it to the original in-game HUD.
        if (current != null) HudLine(context, CatalogLabel(current));
        if (fpsDisplay > 0) SupplementalHudLine(context, $"FPS {fpsDisplay:0}", false);
        if (current?.Id == PortalLabLevel) SupplementalHudLine(context, "穿过墙面开口，转身可返回");
        if (colliderDebug) SupplementalHudLine(context, "F3 碰撞轮廓 · 绿线为当前实体碰撞（含传送门开洞）", false);
        if (settings.ShowCenterPanel && current != null && LevelSessionPolicy.Timer(current, activeSession, settings))
        {
            var timer = HudTimerSettings.FirstLevel;
            string text = PlayerHud.FormatHudTimer(Run.State, (float)Run.Seconds, timer.PreciseTimer, timer.ShowStoppedTimer);
            if (text.Length > 0) HudLine(context, text);
        }
        if (Run.State != RunState.Stopped)
            HudLine(context, $"跑图 {Run.Course}  {Run.State}  CP {Run.Checkpoint}");
        if (current != null && LevelSessionPolicy.Speed(current, activeSession, settings))
        {
            var style = PlayerHud.SpeedStyle(player.Grounded, player.Water, player.Velocity, player.Up, player.LastJumpWasPerfect, settings.ShowDeadStrafe);
            string indicator = style == SpeedIndicator.DeadStrafe ? " · DEADSTRAFE" : style == SpeedIndicator.Perfect ? " · PERF" : "";
            HudLine(context, $"{player.HorizontalSpeedHu:F1} HU/s" + indicator);
        }
        if (settings.ShowCenterPanel && settings.ShowKeys) HudLine(context, hudKeys.ToString());
        if (player.Crouched) HudLine(context, "DUCK");
        if (Race.Active) SupplementalHudLine(context, "竞速 " + FormatTime(Race.Seconds));
        if (settings.DiagnosticsEnabled) SupplementalHudLine(context, $"诊断 {Diagnostics.Violations}");
        if (ShowMovementData && playback == null && jumpHudRemaining > 0 && JumpStats.Last is { } last)
            foreach (string line in JumpHudReport.Lines(last, ShowStrafeData)) HudLine(context, line);
        if (settings.ShowControls)
        {
            string Key(ShortcutAction action) => ShortcutBindings.KeyFor(settings.ShortcutKeys, action);
            string pause = PlayerControlBindings.KeyFor(settings.ControlKeys, PlayerControlAction.Pause);
            if (pause == "Escape") pause = "Esc";
            SupplementalHudLine(context, English
                ? $"{pause} Pause · {Key(ShortcutAction.Gravity)} Gravity · {Key(ShortcutAction.FreeView)} Free View · {Key(ShortcutAction.CreateCheckpoint)}/{Key(ShortcutAction.LoadCheckpoint)} Checkpoints · {Key(ShortcutAction.SaveLocation)}/{Key(ShortcutAction.LoadLocation)} Save/Load Position"
                : $"{pause} 暂停 · {Key(ShortcutAction.Gravity)} 重力 · {Key(ShortcutAction.FreeView)} 自由视角 · {Key(ShortcutAction.CreateCheckpoint)}/{Key(ShortcutAction.LoadCheckpoint)} 检查点 · {Key(ShortcutAction.SaveLocation)}/{Key(ShortcutAction.LoadLocation)} 存读位置");
        }
        if (settings.ShowSubtitles && Subtitles.Current.Length > 0) SupplementalHudLine(context, Subtitles.Current, false);
        if (Dialogue.Active) context.HudLines.Add(Dialogue.VisibleText);
        if (noticeTime > 0 && !noticeIsGokzCommand)
            SupplementalHudLine(context, notice, false);
        if (settings.ShowCenterPanel && hudCommandFeedbackRemaining > 0)
            HudLine(context, hudCommandFeedback);
        if (playback != null) SupplementalHudLine(context, "回放");
    }

    public static string FormatTime(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return $"{(int)time.TotalMinutes:00}:{time.Seconds:00}.{time.Milliseconds:000}";
    }
}
