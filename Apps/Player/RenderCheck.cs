using System.Numerics;
using System.Globalization;
using System.Reflection;
using System.Diagnostics.CodeAnalysis;
using Luo.Engine;
using Luo.Runtime;
using LUO.Game.Gameplay;

namespace LuoPlayer;

// A hidden window exercises the same renderer path as the player without showing a game window.
internal sealed class RenderCheckWindow : Win32Window, IDisposable
{
    public RenderCheckWindow() : base("LuoEngine render check", 640, 480, visible: false) { }
}
internal static class RenderCheck
{
    private const uint PortalOverlapDiagnosticFrameMarker = 0x80000000u;

    public static void Run(ProjectFile project, string? level, ISaveStore saves)
    {
        using var window = new RenderCheckWindow();
        using var game = new GameSession(project, level, saves, Console.WriteLine);
        using var renderer = new RendererBridge(window.Handle, 640, 480);
        var presentation = new ScreenPresentation
        {
            Width = 640, Height = 480,
            MeasureText = (text, size, file, bold) => renderer.MeasureText(text, size, file, bold, project.Root),
            MeasureTextSize = (text, size, file, family, bold) => renderer.MeasureTextSize(text, size, file, family, bold, project.Root)
        };
        for (int i = 0; i < 3; i++)
        {
            game.FixedUpdate(new InputState(), 1f / project.Data.TickRate);
            presentation.Reset();
            game.Context.Presentation = presentation;
            game.Update(1f / project.Data.TickRate);
            renderer.Render(game.Context, project.Root);
            if (i == 0)
            {
                renderer.Resize(800, 600);
                presentation.Width = 800; presentation.Height = 600;
            }
        }
        Console.WriteLine("Render check passed: " + game.Context.Level.Id);
    }

    public static void Capture(ProjectFile project, string? level, ISaveStore saves, string outputPng, bool weaponRing, bool shootPortals = false, bool walkPortal = false, string? portalOverlapCase = null, bool portalOverlapNoFringeSort = false, bool portalOverlapForceLatestFringeVisible = false, bool portalOverlapHideFringes = false, bool portalOverlapRenderMappedCamera = false, int? portalWalkStartFrame = null, int? portalWalkCaptureStartFrame = null, int? portalWalkCaptureEndFrame = null, bool shootLaser = false, bool portalNearCap = false, bool portalUnityPose = false, bool portalFaceToFacePose = false, int? portalMappedSlot = null)
    {
        if (portalOverlapCase is not null)
            Environment.SetEnvironmentVariable("LUO_PORTAL_OVERLAP_DIAGNOSTICS", "1");
        (int firstSlot, int secondSlot, bool partialOverlap, bool fringeOnlyOverlap) = portalOverlapCase switch
        {
            "partial-black-last" => (0, 1, true, false),
            "partial-white-last" => (1, 0, true, false),
            "partial-fringe-black-last" => (0, 1, true, true),
            "partial-fringe-white-last" => (1, 0, true, true),
            "coincident-black-last" => (0, 1, false, false),
            "coincident-white-last" => (1, 0, false, false),
            null => (-1, -1, false, false),
            _ => throw new ArgumentException("Unknown --portal-overlap case: " + portalOverlapCase)
        };
        if (portalNearCap && portalOverlapCase is null)
            throw new ArgumentException("--portal-near-cap requires --portal-overlap to place a portal pair.");
        using var window = new RenderCheckWindow();
        const int width = 1280, height = 720;
        using var game = new GameSession(project, level, saves, Console.WriteLine);
        using var renderer = new RendererBridge(window.Handle, width, height);
        var presentation = new ScreenPresentation
        {
            Width = width, Height = height,
            MeasureText = (text, size, file, bold) => renderer.MeasureText(text, size, file, bold, project.Root),
            MeasureTextSize = (text, size, file, family, bold) => renderer.MeasureTextSize(text, size, file, family, bold, project.Root)
        };
        float dt = 1f / project.Data.TickRate;
        int frameCount = walkPortal ? 256 : portalOverlapCase is not null || portalUnityPose || portalFaceToFacePose ? 128 : 256;
        for (int i = 0; i < frameCount; i++)
        {
            var pressed = new HashSet<string>(StringComparer.Ordinal);
            if (portalOverlapCase is not null && i == 0) pressed.Add("F3");
            if (weaponRing && i == 8) pressed.Add("Tab");
            if (shootLaser && i == 8) pressed.Add("D3");
            var look = Vector2.Zero;
            bool primary = false, secondary = false;
            if (shootPortals)
            {
                if (i == 10) look = new Vector2(-0.45f, 0.45f);
                else if (i == 20) primary = true;
                else if (i == 30) look = new Vector2(0.90f, 0f);
                else if (i == 40) secondary = true;
                else if (i == 50) look = new Vector2(-0.45f, 0f);
            }
            else if (shootLaser)
                primary = i >= 30;
            var frameInput = new InputState
            {
                Pressed = pressed,
                Look = look,
                Move = walkPortal && (portalWalkStartFrame is null || i >= portalWalkStartFrame.Value) ? new Vector2(0f, 1f) : Vector2.Zero,
                MoveForwardHeld = walkPortal && (portalWalkStartFrame is null || i >= portalWalkStartFrame.Value),
                PrimaryFirePressed = primary,
                PrimaryFireHeld = primary,
                SecondaryFirePressed = secondary,
                SecondaryFireHeld = secondary
            };
            if (portalOverlapCase is not null)
                ResetPortalOverlapCapturePose(game);
            game.FixedUpdate(frameInput, dt);
            if (portalUnityPose || portalFaceToFacePose)
            {
                ResetUnityFacingCapturePose(game);
                if (i == 0)
                {
                    if (portalFaceToFacePose)
                        PlaceUnityFaceToFacePortalFixture(game);
                    else
                        PlaceUnityLivePortalFixture(game);
                }
            }
            if (portalOverlapCase is not null && (i == 10 || i == 40))
                PlacePortalOverlapFixture(game, i == 10 ? firstSlot : secondSlot, partialOverlap, fringeOnlyOverlap,
                    i == 10 ? 0 : 1);
            presentation.Reset();
            presentation.Width = width;
            presentation.Height = height;
            game.Context.Presentation = presentation;
            game.Context.RenderFrameWeaponInput = frameInput;
            if (weaponRing && game.Context.WeaponRingMenuOpen)
                presentation.PointerMove?.Invoke(new Vector2(.52f, .26f));
            game.Update(dt);
            if (portalUnityPose || portalFaceToFacePose)
            {
                game.Context.Camera.VerticalFov = 73.73979f;
                game.Context.Camera.Near = 0.19f;
                game.Context.Camera.Far = 1000f;
            }
            if (portalUnityPose || portalFaceToFacePose)
                ApplyPortalCaptureCameraPose(game, portalFaceToFacePose);
            else if (portalOverlapCase is not null)
                ApplyUnityOverlapCaptureCameraPose(game);
            if ((portalUnityPose || portalFaceToFacePose) && i == frameCount - 1)
            {
                // Reuse the native portal-pass diagnostics for the exact
                // Unity-facing pose capture. The high bit is diagnostic-only.
                game.Context.Level.PortalOverlapFlags |= PortalOverlapDiagnosticFrameMarker;
                LogUnityFacingCapturePose(game);
                LogPortalOverlapDiagnostics(game);
            }
            if (portalNearCap && i == frameCount - 1)
            {
                string latestName = secondSlot == 0 ? "portalWhite 90001" : "portalBlack 90002";
                var portal = game.Context.Level.Objects.FirstOrDefault(obj => obj.Name == latestName)
                    ?? throw new InvalidOperationException($"Portal near-cap capture could not find {latestName}.");
                Vector3 normal = Vector3.Normalize(Vector3.Transform(Vector3.UnitZ, portal.Rotation));
                game.Context.Camera.Position = portal.Position;
                game.Context.Camera.Rotation = Quaternion.Normalize(portal.Rotation *
                    Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI));
                Console.WriteLine($"PortalNearCapCapture slot={secondSlot} position={Format(portal.Position)} normal={Format(normal)} camera={Format(game.Context.Camera.Position)}");
            }
            if (portalOverlapCase is not null)
            {
                // Capture the portal compositor independently of unrelated GPU VFX assets.
                game.Context.Rendering.GpuParticleSteps.Clear();
                game.Context.Rendering.GpuParticleDraws.Clear();
                game.Context.Rendering.Main.ParticleBatches.Clear();
                foreach (var authoredPortal in game.Context.Level.Objects.Where(static obj => obj.Name is "Portal surface 11" or "Portal surface 12"))
                {
                    // Keep this deterministic pair fixture isolated in every recursive view too;
                    // Main.HiddenObjects alone only removed the authored portal from the main pass.
                    authoredPortal.Visible = false;
                    game.Context.Rendering.Main.HiddenObjects.Add(authoredPortal.Id);
                }
                foreach (var view in game.Context.Rendering.Views)
                    if (view.Level is { } viewLevel)
                        foreach (var authoredPortal in viewLevel.Objects.Where(static obj => obj.Name is "Portal surface 11" or "Portal surface 12"))
                        {
                            authoredPortal.Visible = false;
                            view.Features.HiddenObjects.Add(authoredPortal.Id);
                        }
            }
            else if (walkPortal)
            {
                // Keep the crossing render probe focused on portal frames and camera transfer.
                game.Context.Rendering.GpuParticleSteps.Clear();
                game.Context.Rendering.GpuParticleDraws.Clear();
                game.Context.Rendering.Main.ParticleBatches.Clear();
            }
            if (portalOverlapNoFringeSort)
            {
                foreach (var obj in game.Context.Level.Objects)
                {
                    obj.Properties.Remove("portalFringeRenderAfterPartner");
                    obj.Properties.Remove("portalFringeRenderBeforePartner");
                }
            }
            if (portalOverlapForceLatestFringeVisible && portalOverlapCase is not null)
            {
                string latestName = secondSlot == 0 ? "portalWhite 90001" : "portalBlack 90002";
                var latestFringe = game.Context.Level.Objects.FirstOrDefault(obj => obj.Name == latestName);
                if (latestFringe is not null)
                    game.Context.Rendering.Main.HiddenObjects.Remove(latestFringe.Id);
            }
            if (portalOverlapHideFringes && portalOverlapCase is not null)
                foreach (var fringe in game.Context.Level.Objects.Where(static obj => obj.Name is "portalWhite 90001" or "portalBlack 90002"))
                    game.Context.Rendering.Main.HiddenObjects.Add(fringe.Id);
            if (portalOverlapCase is not null && (i == 10 || i == 40))
                LogPortalOverlapShot(game, i, i == 10 ? firstSlot : secondSlot);
            if (shootPortals && (i == 20 || i == 40))
                LogPortalOverlapShot(game, i, i == 20 ? 0 : 1);
            if (shootPortals && i == 40)
                LogPortalOverlapDiagnostics(game);
            if (walkPortal && (i % 20 == 0 || i == 255))
                Console.WriteLine($"PortalWalkCapture frame={i} camera={Format(game.Context.Camera.Position)}");
            if (walkPortal && portalWalkCaptureStartFrame is int captureStart &&
                portalWalkCaptureEndFrame is int captureEnd && i >= captureStart && i <= captureEnd)
            {
                string capturePath = Path.GetFullPath(outputPng);
                string framePath = Path.Combine(Path.GetDirectoryName(capturePath)!,
                    $"{Path.GetFileNameWithoutExtension(capturePath)}_frame_{i:D3}{Path.GetExtension(capturePath)}");
                game.Context.FrameCaptures.Request(frame =>
                {
                    using var stream = File.Create(framePath);
                    frame.WritePng(stream);
                });
                Console.WriteLine($"PortalWalkFrame frame={i} camera={Format(game.Context.Camera.Position)} path={framePath}");
            }
            if (portalOverlapCase is not null && i == frameCount - 1)
            {
                LogPortalOverlapDiagnostics(game);
                // High bit is ignored by native portal pair flags; this marks only the final capture frame for native diagnostics.
                game.Context.Level.PortalOverlapFlags |= PortalOverlapDiagnosticFrameMarker;
            }
            renderer.Render(game.Context, project.Root);
        }
        if (portalOverlapRenderMappedCamera)
        {
            int mappedSlot = portalMappedSlot ?? (portalFaceToFacePose ? 1 : secondSlot >= 0 ? secondSlot : 0);
            var mappedView = game.Context.Rendering.Views.First(view => view.Target == $"luo.portal.gun.{mappedSlot}.d0");
            var originalObjects = game.Context.Level.Objects;
            game.Context.Level.Objects = mappedView.Level?.Objects ?? throw new InvalidOperationException("Mapped portal view has no level.");
            game.Context.Camera.Position = mappedView.Camera.Position;
            game.Context.Camera.Rotation = mappedView.Camera.Rotation;
            game.Context.Camera.VerticalFov = mappedView.Camera.VerticalFov;
            game.Context.Camera.Near = mappedView.Camera.Near;
            game.Context.Camera.Far = mappedView.Camera.Far;
            game.Context.Camera.OrthographicSize = mappedView.Camera.OrthographicSize;
            game.Context.Rendering.MainClipPlane = mappedView.ClipPlane;
            CopyRenderFeatures(mappedView.Features, game.Context.Rendering.Main);
            game.Context.Rendering.Views.Clear();
            string mappedPath = Path.GetFullPath(outputPng);
            Directory.CreateDirectory(Path.GetDirectoryName(mappedPath)!);
            game.Context.FrameCaptures.Request(frame =>
            {
                using var stream = File.Create(mappedPath);
                frame.WritePng(stream);
            });
            renderer.Render(game.Context, project.Root);
            game.Context.Level.Objects = originalObjects;
            Console.WriteLine("Mapped portal view capture saved: " + mappedPath);
            return;
        }
        string path = Path.GetFullPath(outputPng);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        game.Context.FrameCaptures.Request(frame =>
        {
            using var stream = File.Create(path);
            frame.WritePng(stream);
        });
        renderer.Render(game.Context, project.Root);
        Console.WriteLine("Capture saved: " + path + " level=" + game.Context.Level.Id +
                          " ring=" + game.Context.WeaponRingMenuOpen +
                          " cam=" + game.Context.Camera.Position);
    }

    private static readonly BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly BindingFlags StaticMethods = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    // Captured from the currently running Unity hierarchy. The main camera
    // returns to its zero local pose after portal rendering; use its sampled
    // world pose directly so the capture never rebuilds it from stale angles.
    private static readonly Vector3 UnityCurrentPlayerParentPosition =
        new(-4.23061f, 0f, 0.48611f);
    private static readonly Quaternion UnityCurrentPlayerParentRotation = Quaternion.Identity;
    private static readonly Vector3 UnityCurrentPlayerLocalPosition =
        new(-26.9984f, 0.501519f, 15.98748f);
    private static readonly Quaternion UnityCurrentPlayerLocalRotation =
        new(0f, 0.97830534f, 0f, 0.207168236f);
    private static readonly Vector3 UnityCurrentPlayerFeet = UnityCurrentPlayerParentPosition +
        Vector3.Transform(UnityCurrentPlayerLocalPosition, UnityCurrentPlayerParentRotation);
    private static readonly Quaternion UnityCurrentPlayerRotation = Quaternion.Normalize(
        UnityCurrentPlayerParentRotation * UnityCurrentPlayerLocalRotation);
    private static readonly Vector3 UnityCurrentCameraPosition =
        new(-31.22907f, 1.720719f, 16.47359f);
    private static readonly Quaternion UnityCurrentCameraRotation =
        new(-0.010002f, 0.977165f, 0.047231f, 0.206927f);
    private static readonly Vector3 UnityOverlapCameraPosition =
        new(-33.359f, 3.422768f, 16.02578f);
    private static readonly Quaternion UnityOverlapViewRotation =
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI * 0.5f);
    // The face-to-face fixture is on opposing X-facing walls. Put the capture
    // camera between them, on Portal 1's visible side, looking directly at it.
    private static readonly Vector3 UnityFaceToFaceCameraPosition =
        new(-32.5f, 1.5668f, 16.3364582f);
    private static readonly Quaternion UnityFaceToFaceCameraRotation =
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI * 0.5f);

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(LUO.Game.LuoGameModule))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields | DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicMethods, typeof(LUO.Game.Weapons.PlayerPortalPlacement))]
    private static LUO.Game.Weapons.PlayerPortalPlacement GetPortalPlacement(GameSession game)
    {
        object module = typeof(GameSession).GetField("module", PrivateInstance)?.GetValue(game)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active game module.");
        var loadout = (LUO.Game.Weapons.WeaponLoadout)(typeof(LUO.Game.LuoGameModule).GetField("weaponLoadout", PrivateInstance)?.GetValue(module)
            ?? throw new InvalidOperationException("RenderCheck cannot find the weapon loadout."));
        return loadout.PortalPlacement;
    }

    private static long PlacementSequence(LUO.Game.Weapons.PlayerPortalPlacement placement, int slot) =>
        placement.GetPlacementSequence(slot);

    private static (Vector3 Position, Quaternion Rotation) UnityCurrentMainCameraPose()
        => (UnityCurrentCameraPosition, UnityCurrentCameraRotation);

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields | DynamicallyAccessedMemberTypes.NonPublicMethods,
        typeof(LUO.Game.LuoGameModule))]
    private static void ResetPortalOverlapCapturePose(GameSession game)
    {
        object module = typeof(GameSession).GetField("module", PrivateInstance)?.GetValue(game)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active game module.");
        var player = (LUO.Game.Movement.SourcePlayer)(typeof(LUO.Game.LuoGameModule)
            .GetField("player", PrivateInstance)?.GetValue(module)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active player."));
        // Match the user-supplied head-on overlap captures: the camera is
        // 1.218278 m above the reset feet and looks toward the +X wall face.
        player.Reset(new Vector3(-33.359f, 2.20449f, 16.02578f), UnityOverlapViewRotation);
        game.Context.Camera.VerticalFov = 73.73979f;
        game.Context.Camera.Near = 0.19f;
        game.Context.Camera.Far = 1000f;
    }

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(LUO.Game.LuoGameModule))]
    private static void ResetUnityFacingCapturePose(GameSession game)
    {
        object module = typeof(GameSession).GetField("module", PrivateInstance)?.GetValue(game)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active game module.");
        var player = (LUO.Game.Movement.SourcePlayer)(typeof(LUO.Game.LuoGameModule)
            .GetField("player", PrivateInstance)?.GetValue(module)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active player."));
        // Reconstructed from the live Unity player transform and camera rig.
        player.Reset(UnityCurrentPlayerFeet, UnityCurrentPlayerRotation);
        game.Context.Camera.VerticalFov = 73.73979f;
        game.Context.Camera.Near = 0.19f;
        game.Context.Camera.Far = 1000f;
    }

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(LUO.Game.LuoGameModule))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(LUO.Game.Gameplay.PortalViews))]
    private static void ApplyPortalCaptureCameraPose(GameSession game, bool faceToFace)
    {
        (game.Context.Camera.Position, game.Context.Camera.Rotation) = faceToFace
            ? (UnityFaceToFaceCameraPosition, UnityFaceToFaceCameraRotation)
            : UnityCurrentMainCameraPose();
        game.Context.Camera.VerticalFov = 73.73979f;
        game.Context.Camera.Near = 0.19f;
        game.Context.Camera.Far = 1000f;

        object module = typeof(GameSession).GetField("module", PrivateInstance)?.GetValue(game)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active game module.");
        var placement = GetPortalPlacement(game);
        var views = typeof(LUO.Game.LuoGameModule).GetField("portalViews", PrivateInstance)?.GetValue(module)
            as LUO.Game.Gameplay.PortalViews;
        views?.Update(game.Context.Camera, placement.ArePortalRenderersReady, null,
            placement.GetPlacementSequence(0), placement.GetPlacementSequence(1), 0);
    }

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(LUO.Game.LuoGameModule))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicMethods, typeof(LUO.Game.Gameplay.PortalViews))]
    private static void ApplyUnityOverlapCaptureCameraPose(GameSession game)
    {
        game.Context.Camera.Position = UnityOverlapCameraPosition;
        game.Context.Camera.Rotation = UnityOverlapViewRotation;
        game.Context.Camera.VerticalFov = 73.73979f;
        game.Context.Camera.Near = 0.19f;
        game.Context.Camera.Far = 1000f;

        object module = typeof(GameSession).GetField("module", PrivateInstance)?.GetValue(game)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active game module.");
        var placement = GetPortalPlacement(game);
        var views = typeof(LUO.Game.LuoGameModule).GetField("portalViews", PrivateInstance)?.GetValue(module)
            as LUO.Game.Gameplay.PortalViews;
        views?.Update(game.Context.Camera, placement.ArePortalRenderersReady, null,
            placement.GetPlacementSequence(0), placement.GetPlacementSequence(1), 0);
    }

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields | DynamicallyAccessedMemberTypes.NonPublicMethods,
        typeof(LUO.Game.LuoGameModule))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicFields, "LUO.Game.Weapons.PortalDimensions", "LUO.Game")]
    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields | DynamicallyAccessedMemberTypes.PublicProperties |
        DynamicallyAccessedMemberTypes.PublicMethods,
        typeof(LUO.Game.Weapons.PlayerPortalPlacement))]
    private static void PlaceUnityLivePortalFixture(GameSession game)
    {
        var placement = GetPortalPlacement(game);
        SceneObject Host(string name) => game.Context.Level.Objects.FirstOrDefault(obj => obj.Name == name)
            ?? throw new InvalidOperationException($"Unity live portal capture cannot find {name}.");
        void SetField(string fieldName, object? value)
        {
            FieldInfo field = typeof(LUO.Game.Weapons.PlayerPortalPlacement).GetField(fieldName, PrivateInstance)
                ?? throw new InvalidOperationException($"RenderCheck cannot find portal placement field {fieldName}.");
            field.SetValue(placement, value);
        }
        static Quaternion FrameRotationFromUnityTransform(Quaternion transformRotation) =>
            Quaternion.Normalize(transformRotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI));
        Type dimensionsType = typeof(LUO.Game.Weapons.PlayerPortalPlacement).Assembly
            .GetType("LUO.Game.Weapons.PortalDimensions")
            ?? throw new InvalidOperationException("RenderCheck cannot find portal dimensions.");
        Vector2 halfSize = (Vector2)(dimensionsType.GetField("HalfSize", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?.GetValue(null) ?? throw new InvalidOperationException("RenderCheck cannot read portal dimensions."));

        SceneObject floor = Host("Cube");
        SceneObject wall = Host("Cube (6)");
        var white = new PortalFrame(
            new Vector3(-26.15035f, 0.501f, -0.387397766f),
            FrameRotationFromUnityTransform(new Quaternion(0.103069715f, 0.6995547f, -0.699554563f, 0.103069723f)),
            halfSize);
        var black = new PortalFrame(
            new Vector3(-28.951f, 1.5668f, 16.29474f),
            FrameRotationFromUnityTransform(new Quaternion(0f, 0.7071068f, 0f, 0.7071068f)),
            halfSize);

        // Current Unity runtime arrangement: Portal1 is the rolled floor
        // aperture on Cube; Portal2 is the upright wall aperture on Cube (6).
        SetField("blue", (PortalFrame?)white);
        SetField("orange", (PortalFrame?)black);
        SetField("blueSurface", floor.Id);
        SetField("orangeSurface", wall.Id);
        SetField("blueVfxScale", 1.25f);
        SetField("orangeVfxScale", 1.25f);
        SetField("nextPlacementSequence", 81L);
        SetField("bluePlacementSequence", 80L);
        SetField("orangePlacementSequence", 50L);
        SetField("bluePlaceEnabled", true);
        SetField("orangePlaceEnabled", true);

        void SetAttachment(string prefix, PortalFrame frame, SceneObject host)
        {
            Quaternion inverseHost = Quaternion.Conjugate(Quaternion.Normalize(host.Rotation));
            Vector3 unrotated = Vector3.Transform(frame.Position - host.Position, inverseHost);
            Vector3 localPosition = new(
                MathF.Abs(host.Scale.X) > 1e-8f ? unrotated.X / host.Scale.X : 0f,
                MathF.Abs(host.Scale.Y) > 1e-8f ? unrotated.Y / host.Scale.Y : 0f,
                MathF.Abs(host.Scale.Z) > 1e-8f ? unrotated.Z / host.Scale.Z : 0f);
            SetField(prefix + "AttachmentLocalPosition", localPosition);
            SetField(prefix + "AttachmentLocalRotation", Quaternion.Normalize(inverseHost * frame.Rotation));
        }
        SetAttachment("blue", white, floor);
        SetAttachment("orange", black, wall);

        object module = typeof(GameSession).GetField("module", PrivateInstance)?.GetValue(game)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active game module.");
        MethodInfo sync = typeof(LUO.Game.LuoGameModule).GetMethod("SyncGunPortalsAfterPlace", PrivateInstance)
            ?? throw new InvalidOperationException("RenderCheck cannot find SyncGunPortalsAfterPlace.");
        sync.Invoke(module, [game.Context]);
        string frames = string.Join(" | ", placement.BuildPassages().Select(passage =>
            $"{passage.Entry.Id}->{passage.Exit.Id} pos={Format(passage.Entry.Frame.Position)} rot={Format(passage.Entry.Frame.Rotation)} normal={Format(passage.Entry.Frame.Normal)}"));
        var camera = UnityCurrentMainCameraPose();
        Console.WriteLine($"Unity live portal layout: player={Format(UnityCurrentPlayerFeet)} camera={Format(camera.Position)} view={Format(camera.Rotation)} frames=[{frames}]");
    }

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields | DynamicallyAccessedMemberTypes.NonPublicMethods,
        typeof(LUO.Game.LuoGameModule))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicMethods,
        typeof(LUO.Game.Weapons.PlayerPortalPlacement))]
    private static void PlaceUnityFaceToFacePortalFixture(GameSession game)
    {
        var placement = GetPortalPlacement(game);
        var world = game.Context.WorldQuery ?? game.Context.Physics;
        void Place(int slot, string hostName, Vector3 position, Vector3 outward, Quaternion placementViewRotation)
        {
            var host = game.Context.Level.Objects.FirstOrDefault(obj => obj.Name == hostName)
                ?? throw new InvalidOperationException($"Unity face-to-face capture cannot find {hostName}.");
            Vector3 hitPoint = position - outward * 0.001f;
            var hit = new PhysicsHit(0, host.Id, 0f, 0f, outward, hitPoint);
            placement.ResetVfxScale(slot);
            if (!placement.TryPlace(world, slot, hit, placementViewRotation, game.Context.Level.Objects, out string? error))
                throw new InvalidOperationException($"Unity face-to-face portal placement failed for slot {slot}: {error}");
            placement.SetPortalPlaced(slot, true);
        }

        // Unity facing-pair transforms are upright: slot 0 is Y=-90° on +X,
        // slot 1 is Y=+90° on -X. Feed the equivalent placement view axes so
        // PortalFrameMath reproduces those stored transforms instead of using
        // the player's current view direction at capture time.
        Place(0, "Cube (8)", new Vector3(-34.859f, 1.5668f, 16.3364582f), Vector3.UnitX,
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI * 0.5f));
        Place(1, "Cube (6)", new Vector3(-28.951f, 1.5668f, 16.2947369f), -Vector3.UnitX,
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * 0.5f));

        object module = typeof(GameSession).GetField("module", PrivateInstance)?.GetValue(game)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active game module.");
        MethodInfo sync = typeof(LUO.Game.LuoGameModule).GetMethod("SyncGunPortalsAfterPlace", PrivateInstance)
            ?? throw new InvalidOperationException("RenderCheck cannot find SyncGunPortalsAfterPlace.");
        sync.Invoke(module, [game.Context]);
        string frames = string.Join(" | ", placement.BuildPassages().Select(passage =>
            $"{passage.Entry.Id}->{passage.Exit.Id} pos={Format(passage.Entry.Frame.Position)} rot={Format(passage.Entry.Frame.Rotation)} normal={Format(passage.Entry.Frame.Normal)}"));
        Console.WriteLine($"Face-to-face portal fixture placed on Cube (8)/Cube (6): camera={Format(UnityFaceToFaceCameraPosition)} view={Format(UnityFaceToFaceCameraRotation)} frames=[{frames}]");
    }

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicMethods,
        "LUO.Game.Gameplay.PortalCameraMath", "LUO.Game")]
    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The opt-in portal capture keeps PortalCameraMath through DynamicDependency.")]
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "The opt-in portal capture keeps PortalCameraMath through DynamicDependency.")]
    private static void LogUnityFacingCapturePose(GameSession game)
    {
        var placement = GetPortalPlacement(game);
        var passages = placement.BuildPassages();
        string frames = string.Join(" | ", passages.Select(passage =>
            $"{passage.Entry.Id}->{passage.Exit.Id} pos={Format(passage.Entry.Frame.Position)} rot={Format(passage.Entry.Frame.Rotation)} normal={Format(passage.Entry.Frame.Normal)} half={Format(passage.Entry.Frame.HalfSize)}"));
        Type mathType = typeof(LUO.Game.LuoGameModule).Assembly.GetType("LUO.Game.Gameplay.PortalCameraMath")
            ?? throw new InvalidOperationException("RenderCheck cannot find portal camera math.");
        MethodInfo buildViewProjection = mathType.GetMethod("BuildViewProjection", BindingFlags.Static | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("RenderCheck cannot find portal view-projection builder.");
        float aspect = game.Context.Presentation is { Width: > 0, Height: > 0 } presentation
            ? presentation.Width / (float)presentation.Height
            : 16f / 9f;
        string views = string.Join(" | ", game.Context.Rendering.Views
            .Where(static view => view.Enabled && view.Target.StartsWith("luo.portal.gun.", StringComparison.Ordinal))
            .Select(view =>
            {
                var viewProjection = (Matrix4x4)(buildViewProjection.Invoke(null,
                    [view.Camera, aspect, view.ClipPlane])
                    ?? throw new InvalidOperationException("RenderCheck got no portal view-projection matrix."));
                Matrix4x4 viewMatrix = Matrix4x4.CreateTranslation(-view.Camera.Position) *
                    Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(Quaternion.Normalize(view.Camera.Rotation)));
                Matrix4x4.Invert(viewMatrix, out Matrix4x4 inverseView);
                Matrix4x4 projection = inverseView * viewProjection;
                Vector4 cameraClipPlane = PortalObliqueClip.WorldPlaneToCamera(viewMatrix, view.ClipPlane);
                Vector3[] probes =
                [
                    new(-28.951f, 1.5668f, 16.2947369f),
                    new(-28.951f, 2.0668f, 16.2947369f),
                    new(-28.951f, 1.5668f, 16.5447369f),
                    new(-28.951f, 1.0668f, 16.2947369f)
                ];
                string projected = string.Join(";", probes.Select(point =>
                {
                    Vector4 clip = Vector4.Transform(new Vector4(point, 1f), viewProjection);
                    return $"{Format(point)}=>({clip.X / clip.W:R},{clip.Y / clip.W:R},{clip.Z / clip.W:R})";
                }));
                return $"{view.Target} pos={Format(view.Camera.Position)} rot={Format(view.Camera.Rotation)} clip={Format(view.ClipPlane)} cameraClip={Format(cameraClipPlane)} projection={FormatMatrix(projection)} vp={FormatMatrix(viewProjection)} probes=[{projected}]";
            }));
        string mappedPoseChecks = string.Join(" | ", passages.Select(passage =>
        {
            Quaternion halfTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
            Quaternion unityEntryToExit = Quaternion.Normalize(passage.Exit.Frame.UnityMappingRotation * halfTurn *
                Quaternion.Conjugate(passage.Entry.Frame.UnityMappingRotation));
            Vector3 expectedPosition = passage.Exit.Frame.Position +
                Vector3.Transform(game.Context.Camera.Position - passage.Entry.Frame.Position, unityEntryToExit);
            Quaternion expectedRotation = Quaternion.Normalize(unityEntryToExit * game.Context.Camera.Rotation);
            int slot = passage.Entry.Id == PortalNetwork.WeaponOrangeId ? 1 : 0;
            var actual = game.Context.Rendering.Views.FirstOrDefault(view =>
                view.Enabled && view.Target == $"luo.portal.gun.{slot}.d0");
            return $"{passage.Entry.Id}->{passage.Exit.Id} unityMapped=({Format(expectedPosition)},{Format(expectedRotation)}) engineRT=({(actual is null ? "missing" : Format(actual.Camera.Position) + "," + Format(actual.Camera.Rotation))})";
        }));
        string surfaces = string.Join(" | ", game.Context.Level.Objects
            .Where(static obj => obj.Name.StartsWith("Portal surface ", StringComparison.Ordinal))
            .Select(obj => $"{obj.Name} id={obj.Id} texture='{obj.Material.BaseTexture}' screen={obj.Properties.GetValueOrDefault("baseTextureProjection", "")} batch={obj.Properties.GetValueOrDefault("portalCompositeBatch", "")} hidden={game.Context.Rendering.Main.HiddenObjects.Contains(obj.Id)}"));
        Console.WriteLine($"Unity live capture camera pos={Format(game.Context.Camera.Position)} rot={Format(game.Context.Camera.Rotation)} fov={game.Context.Camera.VerticalFov:R} near={game.Context.Camera.Near:R} far={game.Context.Camera.Far:R} frames=[{frames}] mappedPoseChecks=[{mappedPoseChecks}] surfaces=[{surfaces}] views=[{views}]");
    }

    private static string FormatMatrix(Matrix4x4 m) =>
        $"[{m.M11:R},{m.M12:R},{m.M13:R},{m.M14:R};{m.M21:R},{m.M22:R},{m.M23:R},{m.M24:R};{m.M31:R},{m.M32:R},{m.M33:R},{m.M34:R};{m.M41:R},{m.M42:R},{m.M43:R},{m.M44:R}]";

    private static string Format(Vector2 value) => string.Create(CultureInfo.InvariantCulture,
        $"<{value.X:R},{value.Y:R}>");

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields, typeof(LUO.Game.LuoGameModule))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties | DynamicallyAccessedMemberTypes.PublicMethods,
        typeof(LUO.Game.Weapons.PlayerPortalPlacement))]
    private static void PlacePortalOverlapFixture(GameSession game, int slot, bool partialOverlap, bool fringeOnlyOverlap, int placementOrder)
    {
        var wall = game.Context.Level.Objects.FirstOrDefault(static obj => obj.Name == "Cube (8)")
            ?? throw new InvalidOperationException("Portal overlap capture requires Unity's Cube (8) wall in luo.first-level.");
        var placement = GetPortalPlacement(game);
        // Match the user's supplied head-on overlap captures on Cube (8)'s +X face.
        // Slot/order changes swap which color occupies each of these positions.
        Vector3 firstPortalCenter = new(-34.859f, 3.422768f, 15.62578f);
        Vector3 secondPortalCenter = new(-34.859f, 3.422768f,
            partialOverlap && !fringeOnlyOverlap ? 16.42578f : 16.79041f);
        Vector3 unityPortalCenter = !partialOverlap
            ? firstPortalCenter
            : placementOrder == 0 ? firstPortalCenter : secondPortalCenter;
        Vector3 wallAxis = Vector3.Normalize(Vector3.Transform(Vector3.UnitX, wall.Rotation));
        Vector3 normal = Vector3.Dot(game.Context.Camera.Position - unityPortalCenter, wallAxis) >= 0f
            ? wallAxis
            : -wallAxis;
        // Unity PortalPlacement uses -hit.normal for transform.forward. This
        // hit normal points toward the camera, and the 1 mm placement offset
        // lands the aperture at the supplied Unity world position.
        Vector3 hitPoint = unityPortalCenter - normal * 0.001f;
        var hit = new PhysicsHit(0, wall.Id, 0f, 0f, normal, hitPoint);
        Quaternion view = game.Context.Camera.Rotation;

        placement.ResetVfxScale(slot);
        if (!placement.TryPlace(game.Context.WorldQuery ?? game.Context.Physics, slot, hit, view,
                game.Context.Level.Objects, out string? error))
            throw new InvalidOperationException($"Unity-position portal fixture failed for slot {slot}: {error}");
        placement.SetPortalPlaced(slot, true);
        object module = typeof(GameSession).GetField("module", PrivateInstance)?.GetValue(game)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active game module.");
        MethodInfo sync = typeof(LUO.Game.LuoGameModule).GetMethod("SyncGunPortalsAfterPlace", PrivateInstance)
            ?? throw new InvalidOperationException("RenderCheck cannot find SyncGunPortalsAfterPlace.");
        sync.Invoke(module, [game.Context]);
        Console.WriteLine($"PortalOverlapCapture placed slot={slot} order={placementOrder} position={Format(hitPoint)} normal={Format(normal)} partial={partialOverlap} fringeOnly={fringeOnlyOverlap}");
    }

    private static void LogPortalOverlapShot(GameSession game, int frame, int slot)
    {
        var placement = GetPortalPlacement(game);
        string prefix = slot == 0 ? "Blue/white" : "Orange/black";
        bool placed = slot == 0 ? placement.BluePlaced : placement.OrangePlaced;
        uint surface = slot == 0 ? placement.BlueSurfaceId : placement.OrangeSurfaceId;
        Console.WriteLine($"PortalOverlapCapture shot frame={frame} slot={slot} color={prefix} placed={placed} surface={surface} sequence={PlacementSequence(placement, slot)}");
    }

    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicFields | DynamicallyAccessedMemberTypes.NonPublicMethods, typeof(LUO.Game.LuoGameModule))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicMethods, typeof(LUO.Game.Gameplay.PortalViews))]
    private static void LogPortalOverlapDiagnostics(GameSession game)
    {
        object module = typeof(GameSession).GetField("module", PrivateInstance)?.GetValue(game)
            ?? throw new InvalidOperationException("RenderCheck cannot find the active game module.");
        object? views = typeof(LUO.Game.LuoGameModule).GetField("portalViews", PrivateInstance)?.GetValue(module);
        if (views is null)
        {
            Console.WriteLine($"PortalOverlapCapture diagnostics: portalViews=null flags=0x{game.Context.Level.PortalOverlapFlags:X8} overlapColor={Format(game.Context.Level.PortalOverlapColor)}");
            return;
        }

        MethodInfo tryFrames = views.GetType().GetMethod("TryGetWeaponGunFrames", PrivateInstance)
            ?? throw new InvalidOperationException("RenderCheck cannot find TryGetWeaponGunFrames.");
        Type frameType = tryFrames.GetParameters()[0].ParameterType.GetElementType()!;
        object?[] frameArgs = [Activator.CreateInstance(frameType), Activator.CreateInstance(frameType), null, null];
        bool framesReady = (bool)(tryFrames.Invoke(views, frameArgs) ?? false);
        var placement = GetPortalPlacement(game);
        long blueSequence = PlacementSequence(placement, 0), orangeSequence = PlacementSequence(placement, 1);
        int latestPlaced = blueSequence == orangeSequence ? 1 : blueSequence > orangeSequence ? 0 : 1;
        if (!framesReady)
        {
            Console.WriteLine($"PortalOverlapCapture diagnostics: TryGetWeaponGunFrames=false blueSeq={blueSequence} orangeSeq={orangeSequence} latestPlaced={latestPlaced} flags=0x{game.Context.Level.PortalOverlapFlags:X8} overlapColor={Format(game.Context.Level.PortalOverlapColor)}");
            return;
        }

        object blue = frameArgs[0]!, orange = frameArgs[1]!;
        Type viewsType = views.GetType();
        object VisualFrame(uint id, object frame) => viewsType.GetMethod("VisualPortalFrame", StaticMethods)!.Invoke(null, [id, frame])!;
        object visualBlue = VisualFrame(90_001, blue), visualOrange = VisualFrame(90_002, orange);
        bool fullyCoincident = (bool)viewsType.GetMethod("AreAperturesCoincident", StaticMethods)!
            .Invoke(null, [visualBlue, visualOrange])!;
        bool overlapping = fullyCoincident || (bool)viewsType.GetMethod("ArePortalAperturesOverlappingOnSamePlane", StaticMethods)!
            .Invoke(null, [visualBlue, visualOrange])!;
        int cameraFront = (int)viewsType.GetMethod("GetFrontPortalIndex", StaticMethods)!
            .Invoke(null, [visualBlue, visualOrange, game.Context.Camera])!;
        int front = fullyCoincident ? latestPlaced : cameraFront;
        var objects = game.Context.Level.Objects.ToList();
        int blueFringeIndex = frameArgs[2] is SceneObject blueFringe ? objects.IndexOf(blueFringe) : -1;
        int orangeFringeIndex = frameArgs[3] is SceneObject orangeFringe ? objects.IndexOf(orangeFringe) : -1;
        bool blueHidden = frameArgs[2] is SceneObject blueHiddenFringe && game.Context.Rendering.Main.HiddenObjects.Contains(blueHiddenFringe.Id);
        bool orangeHidden = frameArgs[3] is SceneObject orangeHiddenFringe && game.Context.Rendering.Main.HiddenObjects.Contains(orangeHiddenFringe.Id);
        string blueIdOwners = frameArgs[2] is SceneObject blueOwner ? string.Join("|", objects.Where(obj => obj.Id == blueOwner.Id).Select(static obj => obj.Name)) : "missing";
        string orangeIdOwners = frameArgs[3] is SceneObject orangeOwner ? string.Join("|", objects.Where(obj => obj.Id == orangeOwner.Id).Select(static obj => obj.Name)) : "missing";
        string blueAfter = frameArgs[2] is SceneObject b && b.Properties.TryGetValue("portalFringeRenderAfterPartner", out string? bp) ? bp : "0";
        string orangeAfter = frameArgs[3] is SceneObject o && o.Properties.TryGetValue("portalFringeRenderAfterPartner", out string? op) ? op : "0";
        int renderViews = game.Context.Rendering.Views.Count;
        int enabledViews = game.Context.Rendering.Views.Count(static view => view.Enabled);
        int occlusionDisabledViews = game.Context.Rendering.Views.Count(static view => view.Features.DisableOcclusionCulling);
        int renderTargets = game.Context.Rendering.Targets.Count;
        string viewStates = string.Join(",", game.Context.Rendering.Views
            .Where(static view => view.Target.StartsWith("luo.portal.gun.", StringComparison.Ordinal))
            .Select(static view => $"{view.Target}:{view.Enabled}@{Format(view.Camera.Position)}/{Format(view.Camera.Rotation)} clip={Format(view.ClipPlane)}"));
        string viewPortalObjects = string.Join(";", game.Context.Rendering.Views
            .Where(static view => view.Target.StartsWith("luo.portal.gun.", StringComparison.Ordinal) && view.Level is not null)
            .Select(static view => $"{view.Target}[{string.Join(",", view.Level!.Objects.Where(static obj => obj.Name.StartsWith("Portal surface ", StringComparison.Ordinal)).Select(obj => $"{obj.Name}#{obj.Id}:{obj.Visible && !view.Features.HiddenObjects.Contains(obj.Id)}->{obj.Material?.BaseTexture}"))}]"));
        string portalTextures = string.Join(",", objects.Where(static obj => obj.Material?.BaseTexture?.StartsWith("luo.portal.", StringComparison.Ordinal) == true)
            .Select(static obj => $"{obj.Name}#{obj.Id}:mesh={obj.Mesh}:pos={Format(obj.Position)}:rot={Format(obj.Rotation)}:scale={Format(obj.Scale)}:color={Format(obj.Material!.BaseColor)}->{obj.Material.BaseTexture}"));
        bool apertureReady = placement.ArePortalRenderersReady;
        string mainOverlays = string.Join(",", game.Context.Rendering.Main.Overlays.Select(static overlay =>
            $"{overlay.Object.Name}:mesh={overlay.Object.Mesh}:visible={overlay.Object.Visible}:pos={Format(overlay.Object.Position)}:scale={Format(overlay.Object.Scale)}"));
        Console.WriteLine($"PortalOverlapCapture mainViewModelOverlays={game.Context.Rendering.Main.Overlays.Count} [{mainOverlays}]");
        string blueInfo = frameArgs[2] is SceneObject bInfo ? $"{bInfo.Name}#{bInfo.Id}:visible={bInfo.Visible}" : "missing";
        string orangeInfo = frameArgs[3] is SceneObject oInfo ? $"{oInfo.Name}#{oInfo.Id}:visible={oInfo.Visible}" : "missing";
        Console.WriteLine($"PortalOverlapCapture diagnostics: TryGetWeaponGunFrames=true overlapping={overlapping} fullyCoincident={fullyCoincident} latestPlaced={latestPlaced} front={front} blueSeq={blueSequence} orangeSeq={orangeSequence} apertureReady={apertureReady} PortalOverlapFlags=0x{game.Context.Level.PortalOverlapFlags:X8} _OverlapColor={Format(game.Context.Level.PortalOverlapColor)} fringeDrawList=blue@{blueFringeIndex}({blueInfo},after={blueAfter},hidden={blueHidden},ids={blueIdOwners}),orange@{orangeFringeIndex}({orangeInfo},after={orangeAfter},hidden={orangeHidden},ids={orangeIdOwners}) renderViews={renderViews} enabledViews={enabledViews} occlusionDisabledViews={occlusionDisabledViews} renderTargets={renderTargets} viewTargets=[{viewStates}] viewPortalObjects=[{viewPortalObjects}] portalTextures=[{portalTextures}]");
    }

    private static string Format(Vector4 value) => string.Create(CultureInfo.InvariantCulture,
        $"({value.X:R},{value.Y:R},{value.Z:R},{value.W:R})");

    private static string Format(Vector3 value) => string.Create(CultureInfo.InvariantCulture,
        $"({value.X:R},{value.Y:R},{value.Z:R})");

    private static string Format(Quaternion value) => string.Create(CultureInfo.InvariantCulture,
        $"({value.X:R},{value.Y:R},{value.Z:R},{value.W:R})");

    private static void CopyRenderFeatures(SceneRenderFeatures source, SceneRenderFeatures destination)
    {
        destination.Clear();
        destination.DisableOcclusionCulling = source.DisableOcclusionCulling;
        destination.AmbientProbe = source.AmbientProbe;
        destination.CameraBackground = source.CameraBackground;
        foreach (var pair in source.SurfaceEffects) destination.SurfaceEffects[pair.Key] = pair.Value;
        destination.ScreenSprites.AddRange(source.ScreenSprites);
        destination.ScreenTexts.AddRange(source.ScreenTexts);
        destination.HiddenObjects.UnionWith(source.HiddenObjects);
        destination.UnlitObjects.UnionWith(source.UnlitObjects);
        destination.NonShadowCasters.UnionWith(source.NonShadowCasters);
        destination.Decals.AddRange(source.Decals);
        destination.Overlays.AddRange(source.Overlays);
        destination.ParticleBatches.AddRange(source.ParticleBatches);
        destination.DebugLines.AddRange(source.DebugLines);
    }
}
