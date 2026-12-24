using System.Globalization;
using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Unity RecursivePortalCamera: one reciprocal pair → 2×recursionDepth RTs; main apertures sample d0.
public sealed class PortalViews : IDisposable
{
    private readonly GameContext context;
    private readonly PortalNetwork network;
    private int lastPlacedPortalIndex;
    private readonly List<uint> ghostCloneIds = [];
    private string ghostCloneSignature = "";
    private readonly List<SceneObject> mainSurfaces = [];
    private readonly List<SceneObject> mainFringes = [];
    private readonly List<(uint Id, PortalFrame Frame)> mainFringeFrames = [];
    private readonly List<(uint Id, PortalFrame Frame)> mainFrames = [];
    private readonly uint[] markers;
    private readonly SceneObject[] worldObjects;
    private readonly Dictionary<uint, uint> surfaceIds = new();
    private readonly Dictionary<uint, uint> fringeIds = new();
    private const string PortalFringeNoise = "Content/Meshes/PortalNoise4.png";
    private const float PortalWhiteIntensity = 6.31f; // Unity PortalWrite.mat:111 _Intensity
    private readonly Dictionary<uint, int> portalSlots = new();
    private readonly List<(List<SceneObject> List, (int Index, SceneObject Obj)[] Slots)> fringeOrderBaselines = [];

    private readonly List<string> targetNames = [];
    private const float PortalTextureScale = 0.75f; // Unity RecursivePortalCamera.cs:60
    private int width, height;
    private bool disposed;
    private UnityGunPortalRenderer? unityGunRts;
    private readonly List<UnityGunPortalRenderer> levelReciprocalCameras = [];
    private readonly bool weaponGunPipeline;
    internal const float FrustumEpsilon = 0.0001905f;

    private static bool IsReciprocalRtTarget(string target) =>
        target.StartsWith("luo.portal.gun.", StringComparison.Ordinal) ||
        target.StartsWith("luo.portal.level.", StringComparison.Ordinal);

    public PortalViews(GameContext context, PortalNetwork network, int depth = 2,
        int width = 0, int height = 0, int maxViews = 24,
        IReadOnlyList<PortalSide>? unpairedSides = null, int lastPlacedPortalIndex = -1,
        IReadOnlyDictionary<uint, float>? vfxScales = null)
    {
        if (width <= 0 || height <= 0)
            (width, height) = ComputeScaledResolution(context);
        if (depth < 1 || depth > 10 || width < 1 || height < 1 || maxViews < 1)
            throw new ArgumentOutOfRangeException(nameof(depth));
        this.context = context; this.network = network; this.lastPlacedPortalIndex = lastPlacedPortalIndex;
        this.width = width; this.height = height;
        var passages = network.Passages;
        var unpaired = unpairedSides ?? Array.Empty<PortalSide>();
        markers = passages.Select(p => p.Entry.Id).ToArray();
        worldObjects = context.Level.Objects.Where(o => !markers.Contains(o.Id)).ToArray();
        if (passages.Count == 0 && unpaired.Count == 0) return;

        weaponGunPipeline = network.TryGetWeaponReciprocalPassages(out var bluePassage, out var orangePassage);
        var gunPassages = weaponGunPipeline
            ? new[] { bluePassage, orangePassage }
            : Array.Empty<PortalPassage>();
        var levelOnly = passages.Where(p => !PortalNetwork.IsWeaponPortal(p.Entry.Id)).ToList();
        var levelPairs = PortalNetwork.EnumerateReciprocalPairs(levelOnly);

        const int reciprocalRtViewBudget = 4;
        int reciprocalPairCount = (weaponGunPipeline ? 1 : 0) + levelPairs.Count;
        if (reciprocalPairCount * reciprocalRtViewBudget > maxViews)
            throw new InvalidDataException("Portal view budget exceeded.");

        var used = context.Level.Objects.Select(o => o.Id).ToHashSet();
        uint next = uint.MaxValue;
        void AllocateIds(uint portalId)
        {
            if (surfaceIds.ContainsKey(portalId)) return;
            while (used.Contains(next) && next > 0) next--;
            if (next == 0) throw new InvalidDataException("No portal surface IDs available.");
            surfaceIds.Add(portalId, next);
            used.Add(next--);
            while (used.Contains(next) && next > 0) next--;
            if (next == 0) throw new InvalidDataException("No portal fringe IDs available.");
            fringeIds.Add(portalId, next);
            used.Add(next--);
        }
        int levelSlot = 0;
        foreach (var passage in passages)
        {
            AllocateIds(passage.Entry.Id);
            if (portalSlots.ContainsKey(passage.Entry.Id)) continue;
            if (passage.Entry.Id == PortalNetwork.WeaponBlueId) portalSlots[passage.Entry.Id] = 0;
            else if (passage.Entry.Id == PortalNetwork.WeaponOrangeId) portalSlots[passage.Entry.Id] = 1;
            else portalSlots[passage.Entry.Id] = levelSlot++ == 0 ? 0 : 1;
        }
        foreach (var side in unpaired)
        {
            AllocateIds(side.Id);
            if (!portalSlots.ContainsKey(side.Id))
                portalSlots[side.Id] = side.Id is PortalNetwork.WeaponOrangeId or 12 ? 1 : 0;
        }

        if (weaponGunPipeline)
        {
            unityGunRts = new UnityGunPortalRenderer(context, network, worldObjects, surfaceIds, fringeIds,
                portalSlots, targetNames, mainSurfaces, mainFringes, mainFrames, mainFringeFrames, width, height, depth);
            unityGunRts.Build(gunPassages);
        }

        for (int pi = 0; pi < levelPairs.Count; pi++)
        {
            var (slot0, slot1) = levelPairs[pi];
            var levelCam = new UnityGunPortalRenderer(context, network, worldObjects, surfaceIds, fringeIds,
                portalSlots, targetNames, mainSurfaces, mainFringes, mainFrames, mainFringeFrames, width, height, depth,
                rtNamespace: "level." + pi.ToString(CultureInfo.InvariantCulture),
                entryIdSlot0: slot0.Entry.Id, entryIdSlot1: slot1.Entry.Id,
                rtSurfaceIdBase: 0xB000_0000u + (uint)pi * 0x10_000u);
            levelCam.Build([slot0, slot1]);
            levelReciprocalCameras.Add(levelCam);
        }

        BuildUnpairedMainSides(unpaired, vfxScales);

        foreach (uint marker in markers) context.Rendering.Main.HiddenObjects.Add(marker);
        AttachFringesToPortalViews();
        RecordFringeOrderBaselines();
        Update(context.Camera, aperturesReady: true, vfxScales);
    }

    /// <summary>
    /// Unity moves existing portal roots; it does not tear down recursive camera RTs per click.
    /// Re-place with unchanged pair/unpaired topology only patches frames and passage links.
    /// </summary>
    public bool TrySyncPlacement(PortalNetwork net, IReadOnlyList<PortalSide> unpairedSides, int lastPlacedIndex,
        IReadOnlyDictionary<uint, float>? vfxScales)
    {
        if (disposed) return false;
        var sidesById = new Dictionary<uint, PortalSide>();
        foreach (var passage in net.Passages)
        {
            sidesById[passage.Entry.Id] = passage.Entry;
            sidesById[passage.Exit.Id] = passage.Exit;
        }
        foreach (var side in unpairedSides)
            sidesById[side.Id] = side;
        if (sidesById.Count == 0) return false;

        lastPlacedPortalIndex = lastPlacedIndex;
        bool patchedAny = false;
        for (int i = 0; i < mainFrames.Count; i++)
        {
            uint portalId = ExtractPortalId(mainSurfaces[i].Name);
            if (!sidesById.TryGetValue(portalId, out var side)) continue;
            mainFrames[i] = (mainFrames[i].Id, side.Frame);
            ApplyApertureTransform(mainSurfaces[i], side.Frame);
            patchedAny = true;
        }
        for (int i = 0; i < mainFringeFrames.Count; i++)
        {
            uint portalId = ExtractPortalId(mainFringes[i].Name);
            if (!sidesById.TryGetValue(portalId, out var side)) continue;
            mainFringeFrames[i] = (mainFringeFrames[i].Id, side.Frame);
            patchedAny = true;
        }

        if (!patchedAny) return false;
        unityGunRts?.SyncFrames(vfxScales);
        foreach (var levelCam in levelReciprocalCameras)
            levelCam.SyncFrames(vfxScales);
        return true;
    }

    private void BuildUnpairedMainSides(IReadOnlyList<PortalSide> unpaired, IReadOnlyDictionary<uint, float>? vfxScales)
    {
        foreach (var side in unpaired)
        {
            var fringe = MakePortalFringe(side, fringeIds[side.Id], portalSlots.GetValueOrDefault(side.Id));
            mainFringes.Add(fringe);
            mainFringeFrames.Add((fringe.Id, side.Frame));
            context.Level.Objects.Add(fringe);
            context.Rendering.Main.UnlitObjects.Add(fringe.Id);
            context.Rendering.Main.NonShadowCasters.Add(fringe.Id);
            var surface = MakeSurface(side, null);
            mainSurfaces.Add(surface);
            mainFrames.Add((surface.Id, side.Frame));
            context.Level.Objects.Add(surface);
            context.Rendering.Main.UnlitObjects.Add(surface.Id);
            context.Rendering.Main.NonShadowCasters.Add(surface.Id);
        }
        SyncMainPortalVisuals(vfxScales);
    }

    private static void ApplyApertureTransform(SceneObject surface, PortalFrame frame)
    {
        surface.Position = frame.Position + frame.Normal * .001f;
        surface.Rotation = frame.Rotation;
        surface.Scale = PortalMeshScale(frame, 1f);
    }

    private void RecordFringeOrderBaselines()
    {
        var lists = new List<List<SceneObject>> { context.Level.Objects };
        foreach (var view in context.Rendering.Views)
            if (IsReciprocalRtTarget(view.Target) && view.Level is not null)
                lists.Add(view.Level.Objects);
        foreach (var list in lists)
        {
            var slots = new List<(int, SceneObject)>();
            for (int i = 0; i < list.Count; i++)
                if (mainFringes.Contains(list[i])) slots.Add((i, list[i]));
            if (slots.Count > 0) fringeOrderBaselines.Add((list, slots.ToArray()));
        }
    }

    // Portal cameras render the world at the exit. The other portal's portal 2 fringe
    // must be in that view so looking through white shows black VFX and vice versa.
    private void AttachFringesToPortalViews()
    {
        void Attach(SceneRenderView view)
        {
            if (view.Level is null) return;
            foreach (var fringe in mainFringes)
            {
                if (!view.Level.Objects.Contains(fringe))
                    view.Level.Objects.Add(fringe);
                view.Features.UnlitObjects.Add(fringe.Id);
                view.Features.NonShadowCasters.Add(fringe.Id);
            }
        }
        foreach (var view in context.Rendering.Views)
        {
            if (IsReciprocalRtTarget(view.Target))
                Attach(view);
        }
    }

    private static Vector4 PortalSurfaceTint(string? texture) =>
        texture != null ? Vector4.One : new(.035f, .038f, .042f, 1f);

    // Unity Player.prefab: portalWhite + PortalWrite / portalBlack + PortalBlack (portal 2.fbx + Noise4).
    // Unity: portal index 0 / left click → portalWhite+PortalWrite; index 1 / right click → portalBlack.
    private static bool IsWhitePortalFringe(uint portalId) => portalId is 90_001 or 11;
    private static bool IsBlackPortalFringe(uint portalId) => portalId is 90_002 or 12;

    // portal.fbx bounds extents (1, 2): half-width 1, half-height 2.
    internal static Vector3 PortalMeshScale(PortalFrame frame, float pad) =>
        new(frame.HalfSize.X * pad, frame.HalfSize.Y * .5f * pad, 1f);

    // portal 2.fbx (YZ disk): Player.prefab portalWhite and portalBlack are the same +90°Y.
    // White stores q and -q, (y,w)=(-0.707,-0.707), which is the same rotation as black (0.707,0.707).
    internal static Quaternion PortalFringeMeshFix(uint portalId) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * .5f);

    // portal 2 mesh is YZ: half-height 2, half-width 1. After +90°Y, Z maps to portal right.
    // Unity vfx child uniform 1.25 under the portal root; Luo bakes aperture size into object scale.
    internal static Vector3 PortalFringeMeshScale(PortalFrame frame, float vfxScale) =>
        // Mesh X is the 1 cm shell. Do not scale it by the aperture width, or the
        // back cap sinks behind the restored ellipse and the inner ring disappears.
        new(.15f, frame.HalfSize.Y * .5f * vfxScale, frame.HalfSize.X * vfxScale);

    private static float ResolvePortalVfxScale(uint portalId, IReadOnlyDictionary<uint, float>? vfxScales) =>
        vfxScales is not null && vfxScales.TryGetValue(portalId, out float scale) ? scale : 1.25f;

    private SceneObject MakeSurface(PortalSide side, string? texture)
    {
        var frame = side.Frame;
        var surface = new SceneObject
        {
            Id = surfaceIds[side.Id], Name = "Portal surface " + side.Id,
            // Unity RecursivePortalPair: aperture mesh local z = -0.001.
            Position = frame.Position + frame.Normal * .001f, Rotation = frame.Rotation,
            Scale = PortalMeshScale(frame, 1f),
            Mesh = "Content/Meshes/portal.obj", Visible = true,
            Material = new LitMaterial
            {
                BaseColor = PortalSurfaceTint(texture),
                BaseTexture = texture ?? "", DoubleSided = true,
                Smoothness = texture != null ? .15f : .35f
            }
        };
        if (texture != null) surface.Properties["baseTextureProjection"] = "screen";
        if (texture != null && PortalNetwork.IsWeaponPortal(side.Id))
            surface.Properties["portalCompositeBatch"] = "0";
        surface.Properties["portalSlot"] = portalSlots.GetValueOrDefault(side.Id).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return surface;
    }

    private static SceneObject MakePortalFringe(PortalSide side, uint id, int slot)
    {
        var frame = side.Frame;
        bool white = IsWhitePortalFringe(side.Id);
        bool black = IsBlackPortalFringe(side.Id);
        if (!white && !black) white = true;
        string label = white ? "portalWhite" : "portalBlack";
        var fringe = new SceneObject
        {
            Id = id, Name = label + " " + side.Id,
            // Portal.forward = -hit.normal; vfx local z=-0.005 → +0.005 outward along hit.normal from portal root.
            Position = frame.Position + frame.Normal * .008f,
            Rotation = Quaternion.Normalize(frame.Rotation * PortalFringeMeshFix(side.Id)),
            Scale = PortalFringeMeshScale(frame, 1.25f),
            Mesh = "Content/Meshes/portal-fringe.obj", Visible = true,
            Material = new LitMaterial
            {
                BaseColor = Vector4.One, // PortalWrite/PortalBlack.mat _BaseColor
                BaseTexture = PortalFringeNoise,
                Emission = white ? new(PortalWhiteIntensity) : Vector3.Zero, // PortalWrite.mat _Intensity
                AlphaClip = true,
                AlphaCutoff = .01f, // ShaderGraph AlphaClipThreshold (mats still carry _Cutoff 0.5 unused)
                Smoothness = 1f, // _Scale
                Metallic = black ? 1.6f : 0f, // PortalBlack.graph alpha Power exponent (via fringe shader)
                Transparent = true,
                DoubleSided = true
            }
        };
        fringe.Properties["portalFringe"] = "1";
        fringe.Properties["portalSlot"] = slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return fringe;
    }

    private static LevelData CopyLevel(LevelData source, List<SceneObject> objects) => new()
    {
        Id = source.Id, Name = source.Name, SpawnPosition = source.SpawnPosition,
        SpawnRotation = source.SpawnRotation, Ambient = source.Ambient,
        LightDirection = source.LightDirection, LightColor = source.LightColor,
        LightIntensity = source.LightIntensity, ClearColor = source.ClearColor,
        PortalOverlapColor = source.PortalOverlapColor, PortalOverlapFlags = source.PortalOverlapFlags,
        Objects = objects
    };

    private const float PortalNearClipUnity = 0.01905f;
    private const float ExitClipOffsetUnity = 0.0381f;
    private const float ClipCameraClearanceUnity = 0.01905f;
    private const float FrustumEpsilonUnity = 0.0001905f; // Unity RecursivePortalCamera.cs:22

    private static (int Width, int Height) ComputeScaledResolution(GameContext context)
    {
        if (context.Presentation is { Width: > 0, Height: > 0 } host)
            return (Math.Max(64, (int)MathF.Round(host.Width * PortalTextureScale)),
                    Math.Max(64, (int)MathF.Round(host.Height * PortalTextureScale)));
        return (960, 540);
    }

    private void SyncTargetResolution()
    {
        var (w, h) = ComputeScaledResolution(context);
        if (w == width && h == height) return;
        width = w; height = h;
        for (int i = 0; i < context.Rendering.Targets.Count; i++)
        {
            var t = context.Rendering.Targets[i];
            if (targetNames.Contains(t.Name))
                context.Rendering.Targets[i] = new(t.Name, width, height);
        }
    }

    private static void SetVisibility(SceneRenderFeatures features, List<(uint Id, PortalFrame Frame)> surfaces,
        Vector3 cameraPosition, bool aperturesReady = true)
    {
        foreach (var (id, frame) in surfaces)
        {
            // Keep aperture visible down to -PortalNearClipUnity so walking through never hides the quad before teleport commits.
            if (aperturesReady && frame.SignedDistance(cameraPosition) > -PortalNearClipUnity) features.HiddenObjects.Remove(id);
            else features.HiddenObjects.Add(id);
        }
    }

    /// <summary>
    /// Mirrors Unity's "Invisable" ghost layer: clones of dynamic bodies straddling a portal
    /// are hidden from the main camera and rendered only in portal views.
    /// </summary>
    public void SyncGhostClones(PortalObjectTransport? transport,
        IReadOnlyDictionary<uint, uint> entityToBody)
    {
        if (transport is null || entityToBody.Count == 0)
        {
            if (ghostCloneIds.Count == 0 && ghostCloneSignature.Length == 0) return;
            ClearGhostClones();
            ghostCloneSignature = "";
            return;
        }
        var clones = transport.BuildGhostClones(context.Physics, network, context.Level.Objects, entityToBody);
        string signature = BuildGhostCloneSignature(clones);
        if (signature == ghostCloneSignature)
        {
            // Unity PortalableObject.UpdateVisualClone: pose follows every frame.
            foreach (var clone in clones)
            {
                var live = context.Level.Objects.Find(o => o.Id == clone.Id);
                if (live is null) continue;
                live.Position = clone.Visual.Position;
                live.Rotation = clone.Visual.Rotation;
                live.Scale = clone.Visual.Scale;
                live.Material = clone.Visual.Material;
                live.Mesh = clone.Visual.Mesh;
            }
            return;
        }
        ClearGhostClones();
        ghostCloneSignature = signature;
        foreach (var clone in clones)
        {
            context.Level.Objects.Add(clone.Visual);
            context.Rendering.Main.HiddenObjects.Add(clone.Id);
            AddCloneToOffscreenViews(clone.Visual);
            ghostCloneIds.Add(clone.Id);
        }
    }

    private void ClearGhostClones()
    {
        foreach (uint id in ghostCloneIds)
        {
            context.Level.Objects.RemoveAll(o => o.Id == id);
            context.Rendering.Main.HiddenObjects.Remove(id);
            RemoveCloneFromOffscreenViews(id);
        }
        ghostCloneIds.Clear();
    }

    private void AddCloneToOffscreenViews(SceneObject clone)
    {
        foreach (var view in context.Rendering.Views)
        {
            if (IsReciprocalRtTarget(view.Target))
                view.Level?.Objects.Add(clone);
        }
    }

    private void RemoveCloneFromOffscreenViews(uint id)
    {
        foreach (var view in context.Rendering.Views)
        {
            if (IsReciprocalRtTarget(view.Target))
                view.Level?.Objects.RemoveAll(o => o.Id == id);
        }
    }

    private static string BuildGhostCloneSignature(IReadOnlyList<PortalObjectTransport.GhostClone> clones)
    {
        if (clones.Count == 0) return "";
        var parts = new string[clones.Count];
        for (int i = 0; i < clones.Count; i++)
        {
            var v = clones[i].Visual;
            parts[i] = $"{clones[i].Id}:{v.Position.X:F3},{v.Position.Y:F3},{v.Position.Z:F3}:" +
                       $"{v.Rotation.X:F4},{v.Rotation.Y:F4},{v.Rotation.Z:F4},{v.Rotation.W:F4}";
        }
        Array.Sort(parts, StringComparer.Ordinal);
        return string.Join("|", parts);
    }

    public void Update(CameraState camera, bool aperturesReady = true,
        IReadOnlyDictionary<uint, float>? vfxScales = null,
        long gunBluePlacementSequence = 0, long gunOrangePlacementSequence = 0)
    {
        if (disposed) return;
        SyncTargetResolution();
        if (unityGunRts is { } gun)
        {
            gun.SyncFrames(vfxScales);
            gun.Update(camera, WeaponGunRtsEnabled(), FrustumAspect());
        }
        foreach (var levelCam in levelReciprocalCameras)
        {
            levelCam.SyncFrames(vfxScales);
            levelCam.Update(camera, renderRts: true, FrustumAspect());
        }
        SyncMainPortalVisuals(vfxScales);
        SetMainApertureVisibility(context.Rendering.Main, camera.Position, aperturesReady);
        SetVisibility(context.Rendering.Main, mainFringeFrames, camera.Position, aperturesReady: true);
        ApplyCoincidentMainVisuals(gunBluePlacementSequence, gunOrangePlacementSequence);
        SyncOffscreenMainApertureHides();
        SyncOffscreenWorldCulls();
        ReorderOffscreenPortalViews();
    }

    private void SyncOffscreenMainApertureHides()
    {
        if (mainSurfaces.Count == 0) return;
        var ids = mainSurfaces.Select(static s => s.Id).ToArray();
        unityGunRts?.SyncOffscreenMainApertureHides(ids);
        foreach (var levelCam in levelReciprocalCameras)
            levelCam.SyncOffscreenMainApertureHides(ids);
    }

    /// <summary>Unity portal camera culling mask: no player / scene-character proxies in recursive RTs.</summary>
    private void SyncOffscreenWorldCulls()
    {
        foreach (var view in context.Rendering.Views)
        {
            if (!IsReciprocalRtTarget(view.Target)) continue;
            foreach (var obj in context.Level.Objects)
            {
                if (obj.Properties.ContainsKey("portalOffscreenCull"))
                    view.Features.HiddenObjects.Add(obj.Id);
            }
        }
    }

    /// <summary>Unity RecursivePortalCamera: deepest RT layers submitted before shallower ones.</summary>
    private void ReorderOffscreenPortalViews()
    {
        var views = context.Rendering.Views;
        if (views.Count < 2) return;
        var reciprocal = new List<SceneRenderView>();
        foreach (var view in views)
        {
            if (IsReciprocalRtTarget(view.Target))
                reciprocal.Add(view);
        }
        if (reciprocal.Count < 2) return;
        foreach (var view in reciprocal) views.Remove(view);
        var gun = reciprocal;
        gun.Sort(static (a, b) =>
        {
            static bool TryParse(string target, out int slot, out int depth)
            {
                slot = depth = 0;
                if (!IsReciprocalRtTarget(target))
                    return false;
                int dot = target.LastIndexOf('.');
                if (dot < 0 || dot + 2 >= target.Length || target[dot + 1] != 'd') return false;
                int sep = target.LastIndexOf('.', dot - 1);
                if (sep < 0 || sep + 1 >= dot) return false;
                return int.TryParse(target.AsSpan(sep + 1, dot - sep - 1),
                           System.Globalization.NumberStyles.None,
                           System.Globalization.CultureInfo.InvariantCulture, out slot)
                       && int.TryParse(target.AsSpan(dot + 2),
                           System.Globalization.NumberStyles.None,
                           System.Globalization.CultureInfo.InvariantCulture, out depth);
            }
            TryParse(a.Target, out int sa, out int da);
            TryParse(b.Target, out int sb, out int db);
            if (da != db) return db.CompareTo(da);
            return sa.CompareTo(sb);
        });
        int at = 0;
        foreach (var view in gun) views.Insert(at++, view);
    }

    private void SetMainApertureVisibility(SceneRenderFeatures features, Vector3 cameraPosition, bool aperturesReady)
    {
        for (int i = 0; i < mainFrames.Count; i++)
        {
            var (id, frame) = mainFrames[i];
            uint portalId = ExtractPortalId(mainSurfaces[i].Name);
            bool weaponGun = PortalNetwork.IsWeaponPortal(portalId);
            bool isAuthored = portalId is 11 or 12;
            // Unity Portal.cs:375-377 Renderer.enabled = otherPlaced && both vfx > 1.2f
            bool rendererEnabled = isAuthored ||
                (mainSurfaces[i].Properties.ContainsKey("baseTextureProjection") &&
                 (!weaponGun || (weaponGunPipeline && aperturesReady)));
            if (rendererEnabled && frame.SignedDistance(cameraPosition) > -PortalNearClipUnity)
                features.HiddenObjects.Remove(id);
            else
                features.HiddenObjects.Add(id);
        }
    }

    private void SyncMainPortalVisuals(IReadOnlyDictionary<uint, float>? vfxScales)
    {
        for (int i = 0; i < mainFrames.Count; i++)
        {
            uint portalId = ExtractPortalId(mainSurfaces[i].Name);
            var frame = mainFrames[i].Frame;
            mainSurfaces[i].Scale = PortalMeshScale(frame, 1f);
            float scale = ResolvePortalVfxScale(portalId, vfxScales);
            foreach (var fringe in mainFringes)
            {
                if (ExtractPortalId(fringe.Name) != portalId) continue;
                fringe.Scale = PortalFringeMeshScale(frame, scale);
                fringe.Position = frame.Position + frame.Normal * .008f;
                fringe.Rotation = Quaternion.Normalize(frame.Rotation * PortalFringeMeshFix(portalId));
                break;
            }
        }
    }

    private static uint ExtractPortalId(string name)
    {
        int space = name.LastIndexOf(' ');
        return space >= 0 && uint.TryParse(name[(space + 1)..], out uint id) ? id : 0;
    }

    // Unity RecursivePortalCamera.UpdateCoincidentPortalVisuals (:796-835),
    // Portal.SetCoincidentOverlapVisualsSuppressed (:433) / SetPortalEffectRenderOrder (:468),
    // PortalApertureRendererFeature.cs:189-205 (_OverlapColor + coincident composite mask).
    private void ForEachOffscreenView(Action<SceneRenderView> action)
    {
        foreach (var view in context.Rendering.Views)
        {
            if (IsReciprocalRtTarget(view.Target))
                action(view);
        }
    }

    private bool TryGetWeaponGunFrames(out PortalFrame blueFrame, out PortalFrame orangeFrame,
        out SceneObject? blueFringe, out SceneObject? orangeFringe)
    {
        blueFrame = orangeFrame = default;
        blueFringe = orangeFringe = null;
        if (!weaponGunPipeline) return false;
        for (int i = 0; i < mainSurfaces.Count; i++)
        {
            uint id = ExtractPortalId(mainSurfaces[i].Name);
            if (id == PortalNetwork.WeaponBlueId) blueFrame = mainFrames[i].Frame;
            else if (id == PortalNetwork.WeaponOrangeId) orangeFrame = mainFrames[i].Frame;
        }
        for (int i = 0; i < mainFringes.Count; i++)
        {
            uint id = ExtractPortalId(mainFringes[i].Name);
            if (id == PortalNetwork.WeaponBlueId) blueFringe = mainFringes[i];
            else if (id == PortalNetwork.WeaponOrangeId) orangeFringe = mainFringes[i];
        }
        return blueFringe is not null && orangeFringe is not null;
    }

    private void ApplyCoincidentMainVisuals(long bluePlacementSequence, long orangePlacementSequence)
    {
        bool fullyCoincident = false;
        bool overlapping = false;
        int front = GetCoincidentFrontPortalIndex(bluePlacementSequence, orangePlacementSequence);
        int laterPlaced = GetMostRecentlyPlacedPortalIndex(bluePlacementSequence, orangePlacementSequence);
        SceneObject? gunFringeA = null, gunFringeB = null;
        if (weaponGunPipeline && TryGetWeaponGunFrames(out var blueFrame, out var orangeFrame,
                out var blueFringe, out var orangeFringe))
        {
            fullyCoincident = AreAperturesCoincident(blueFrame, orangeFrame);
            overlapping = fullyCoincident ||
                ArePortalAperturesOverlappingOnSamePlane(blueFrame, orangeFrame);
            gunFringeA = blueFringe;
            gunFringeB = orangeFringe;
            front = GetCoincidentFrontPortalIndex(bluePlacementSequence, orangePlacementSequence);
            laterPlaced = fullyCoincident
                ? front
                : GetMostRecentlyPlacedPortalIndex(bluePlacementSequence, orangePlacementSequence);
        }

        if (gunFringeA is not null && gunFringeB is not null)
        {
            var frontFringe = front == 0 ? gunFringeA : gunFringeB;
            var backFringe = front == 0 ? gunFringeB : gunFringeA;
            bool suppressBack = fullyCoincident;
            uint backId = backFringe.Id;
            if (suppressBack) context.Rendering.Main.HiddenObjects.Add(backId);
            else context.Rendering.Main.HiddenObjects.Remove(backId);
            ForEachOffscreenView(view =>
            {
                if (view.Level is null) return;
                if (suppressBack) view.Features.HiddenObjects.Add(backId);
                else view.Features.HiddenObjects.Remove(backId);
            });
        }

        if (overlapping && gunFringeA is not null && gunFringeB is not null)
        {
            var laterFringe = laterPlaced == 0 ? gunFringeA : gunFringeB;
            var earlierFringe = laterPlaced == 0 ? gunFringeB : gunFringeA;
            foreach (var baseline in fringeOrderBaselines)
                EnsureFringeDrawOrder(baseline.List, earlierFringe, laterFringe);
        }
        else RestoreFringeOrder();

        // Unity Player.prefab: Portal 1 portalColour black, Portal 2 white (HasUsableColor a>0.01).
        Vector4 overlapColor = laterPlaced switch
        {
            0 => new Vector4(0f, 0f, 0f, 1f),
            1 => Vector4.One,
            _ => new Vector4(0f, 0.58431375f, 1f, 1f),
        };
        uint flags = fullyCoincident ? (1u | ((uint)front << 1)) : 0u;
        context.Level.PortalOverlapColor = overlapColor;
        context.Level.PortalOverlapFlags = flags;
        ForEachOffscreenView(view =>
        {
            if (view.Level is null) return;
            view.Level.PortalOverlapColor = overlapColor;
            view.Level.PortalOverlapFlags = flags;
        });
        unityGunRts?.ApplyOffscreenCoincident(fullyCoincident);
        foreach (var levelCam in levelReciprocalCameras)
            levelCam.ApplyOffscreenCoincident(fullyCoincident);
    }

    // Unity RecursivePortalCamera.GetCoincidentFrontPortalIndex (:603-617)
    private static int GetCoincidentFrontPortalIndex(long sequence0, long sequence1)
    {
        if (sequence0 != sequence1) return sequence0 > sequence1 ? 0 : 1;
        return 1;
    }

    // Unity RecursivePortalCamera.GetMostRecentlyPlacedPortalIndex → portals[].PlacementSequence
    private static int GetMostRecentlyPlacedPortalIndex(long sequence0, long sequence1)
    {
        if (sequence0 == sequence1) return 1;
        return sequence0 > sequence1 ? 0 : 1;
    }

    private void RestoreFringeOrder()
    {
        foreach (var (list, slots) in fringeOrderBaselines)
        {
            // Only reorder the slots currently occupied by fringes; ghost clones may have
            // shifted absolute indices since construction.
            var positions = new List<int>();
            for (int i = 0; i < list.Count; i++)
                if (mainFringes.Contains(list[i])) positions.Add(i);
            if (positions.Count != slots.Length) continue;
            for (int i = 0; i < positions.Count; i++)
                list[positions[i]] = slots[i].Obj;
        }
    }

    private static void EnsureFringeDrawOrder(List<SceneObject> objects, SceneObject earlier, SceneObject later)
    {
        int earlierIndex = objects.IndexOf(earlier);
        int laterIndex = objects.IndexOf(later);
        if (earlierIndex >= 0 && laterIndex >= 0 && earlierIndex > laterIndex)
        {
            objects[laterIndex] = earlier;
            objects[earlierIndex] = later;
        }
    }

    private static bool AreAperturesCoincident(PortalFrame a, PortalFrame b)
    {
        const float toleranceSquared = 0.001f * 0.001f;
        Span<Vector3> cornersA = stackalloc Vector3[4];
        Span<Vector3> cornersB = stackalloc Vector3[4];
        FillCorners(a, cornersA);
        FillCorners(b, cornersB);
        int matched = 0;
        for (int i = 0; i < 4; i++)
        {
            for (int j = 0; j < 4; j++)
            {
                int bit = 1 << j;
                if ((matched & bit) != 0) continue;
                if ((cornersA[i] - cornersB[j]).LengthSquared() <= toleranceSquared)
                {
                    matched |= bit;
                    break;
                }
            }
        }
        return matched == 0xF;
    }

    // Unity RecursivePortalCamera.ArePortalAperturesOverlappingOnSamePlane (:499-568).
    private static bool ArePortalAperturesOverlappingOnSamePlane(PortalFrame a, PortalFrame b)
    {
        Vector3 n0 = Vector3.Normalize(a.Normal);
        Vector3 n1 = Vector3.Normalize(b.Normal);
        if (MathF.Abs(Vector3.Dot(n0, n1)) < 0.999f)
            return false;

        Span<Vector3> corners0 = stackalloc Vector3[4];
        Span<Vector3> corners1 = stackalloc Vector3[4];
        FillCorners(a, corners0);
        FillCorners(b, corners1);

        const float coplanarTolerance = 0.01f;
        for (int i = 0; i < 4; i++)
        {
            float planeDistance = MathF.Abs(Vector3.Dot(n0, corners1[i] - corners0[0]));
            if (planeDistance > coplanarTolerance)
                return false;
        }

        const float minimumOverlap = 0.0001f;
        Vector3 right0 = Vector3.Transform(Vector3.UnitX, a.Rotation);
        Vector3 up0 = Vector3.Transform(Vector3.UnitY, a.Rotation);
        Vector3 right1 = Vector3.Transform(Vector3.UnitX, b.Rotation);
        Vector3 up1 = Vector3.Transform(Vector3.UnitY, b.Rotation);
        return HasProjectedApertureOverlap(corners0, corners1, right0, minimumOverlap) &&
               HasProjectedApertureOverlap(corners0, corners1, up0, minimumOverlap) &&
               HasProjectedApertureOverlap(corners0, corners1, right1, minimumOverlap) &&
               HasProjectedApertureOverlap(corners0, corners1, up1, minimumOverlap);
    }

    private static bool HasProjectedApertureOverlap(
        ReadOnlySpan<Vector3> corners0, ReadOnlySpan<Vector3> corners1, Vector3 axis, float minimumOverlap)
    {
        axis = Vector3.Normalize(axis);
        Vector3 origin = corners0[0];
        float min0 = 0f, max0 = 0f;
        float min1 = Vector3.Dot(corners1[0] - origin, axis);
        float max1 = min1;
        for (int i = 1; i < 4; i++)
        {
            float p0 = Vector3.Dot(corners0[i] - origin, axis);
            float p1 = Vector3.Dot(corners1[i] - origin, axis);
            if (p0 < min0) min0 = p0;
            if (p0 > max0) max0 = p0;
            if (p1 < min1) min1 = p1;
            if (p1 > max1) max1 = p1;
        }
        return max0 > min1 + minimumOverlap && max1 > min0 + minimumOverlap;
    }

    private static void FillCorners(PortalFrame frame, Span<Vector3> corners)
    {
        float hx = frame.HalfSize.X, hy = frame.HalfSize.Y;
        corners[0] = frame.ToWorld(new Vector3(-hx, -hy, 0));
        corners[1] = frame.ToWorld(new Vector3(-hx, hy, 0));
        corners[2] = frame.ToWorld(new Vector3(hx, hy, 0));
        corners[3] = frame.ToWorld(new Vector3(hx, -hy, 0));
    }

    // Unity RecursivePortalCamera.ShouldUpdatePortalView
    internal static uint PortalIdFromName(string name) => ExtractPortalId(name);

    internal static void ApplyFringeVisual(SceneObject fringe, PortalFrame frame, uint portalId,
        IReadOnlyDictionary<uint, float>? vfxScales)
    {
        float scale = vfxScales is not null && vfxScales.TryGetValue(portalId, out float s) ? s : 1.25f;
        fringe.Scale = PortalFringeMeshScale(frame, scale);
        fringe.Position = frame.Position + frame.Normal * .008f;
        fringe.Rotation = Quaternion.Normalize(frame.Rotation * PortalFringeMeshFix(portalId));
    }

    internal static bool FrustumVisible(PortalFrame portal, CameraState viewCamera, int recursionLevel, float aspect) =>
        ShouldUpdatePortalViewCore(portal, viewCamera, recursionLevel, aspect);

    private static bool ShouldUpdatePortalViewCore(PortalFrame portal, CameraState viewCamera, int recursionLevel, float aspect)
    {
        float halfHeight = portal.HalfSize.Y;
        if (recursionLevel == 0 &&
            (portal.Position - viewCamera.Position).LengthSquared() < halfHeight * halfHeight)
            return true;
        // Unity RecursivePortalCamera.ShouldUpdatePortalView (:1401-1406) — visible face only at root.
        if (recursionLevel == 0 &&
            Vector3.Dot(portal.Normal, viewCamera.Position - portal.Position) <= 0f)
            return false;

        var polygon = new List<Vector3>(8)
        {
            portal.ToWorld(new Vector3(-portal.HalfSize.X, -portal.HalfSize.Y, 0)),
            portal.ToWorld(new Vector3(-portal.HalfSize.X, portal.HalfSize.Y, 0)),
            portal.ToWorld(new Vector3(portal.HalfSize.X, portal.HalfSize.Y, 0)),
            portal.ToWorld(new Vector3(portal.HalfSize.X, -portal.HalfSize.Y, 0))
        };
        var planes = BuildFrustumPlanes(viewCamera, aspect);
        var scratch = new List<Vector3>(8);
        for (int planeIndex = 0; planeIndex < planes.Length; planeIndex++)
        {
            // Recursive cameras use an oblique near plane; skip the near plane at nested levels.
            if (recursionLevel > 0 && planeIndex == 4) continue;
            if (!ClipPolygonToPlane(polygon, scratch, planes[planeIndex], FrustumEpsilonUnity))
                return false;
            (polygon, scratch) = (scratch, polygon);
        }
        return polygon.Count >= 3;
    }

    private float FrustumAspect()
    {
        if (context.Presentation is { Width: > 0, Height: > 0 } host)
            return host.Width / (float)host.Height;
        return 16f / 9f;
    }

    private bool WeaponGunRtsEnabled() => network.WeaponGunPairReady();

    private static (Vector3 Normal, float Distance)[] BuildFrustumPlanes(CameraState camera, float aspect)
    {
        Quaternion q = Quaternion.Normalize(camera.Rotation);
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, q);
        Vector3 up = Vector3.Transform(Vector3.UnitY, q);
        Vector3 right = Vector3.Transform(Vector3.UnitX, q);
        float tan = MathF.Tan(camera.VerticalFov * (MathF.PI / 360f));
        float near = MathF.Max(camera.Near, 1e-4f), far = camera.Far;
        Vector3 nearCenter = camera.Position + forward * near;
        Vector3 farCenter = camera.Position + forward * far;
        float nearH = near * tan, nearW = nearH * aspect;
        Vector3 ntl = nearCenter + up * nearH - right * nearW;
        Vector3 ntr = nearCenter + up * nearH + right * nearW;
        Vector3 nbl = nearCenter - up * nearH - right * nearW;
        Vector3 nbr = nearCenter - up * nearH + right * nearW;
        return
        [
            InwardPlane(camera.Position, ntl, nbl),
            InwardPlane(camera.Position, nbr, ntr),
            InwardPlane(camera.Position, nbl, nbr),
            InwardPlane(camera.Position, ntr, ntl),
            (forward, -Vector3.Dot(forward, nearCenter)),
            (-forward, Vector3.Dot(forward, farCenter))
        ];
    }

    private static (Vector3 Normal, float Distance) InwardPlane(Vector3 origin, Vector3 a, Vector3 b)
    {
        Vector3 n = Vector3.Cross(a - origin, b - origin);
        if (n.LengthSquared() < 1e-12f) n = Vector3.UnitY;
        n = Vector3.Normalize(n);
        return (n, -Vector3.Dot(n, origin));
    }

    private static bool ClipPolygonToPlane(List<Vector3> input, List<Vector3> output,
        (Vector3 Normal, float Distance) plane, float epsilon)
    {
        output.Clear();
        if (input.Count == 0) return false;
        Vector3 previous = input[^1];
        float previousDistance = Vector3.Dot(plane.Normal, previous) + plane.Distance + epsilon;
        bool previousInside = previousDistance >= 0f;
        for (int i = 0; i < input.Count; i++)
        {
            Vector3 current = input[i];
            float currentDistance = Vector3.Dot(plane.Normal, current) + plane.Distance + epsilon;
            bool currentInside = currentDistance >= 0f;
            if (currentInside != previousInside)
            {
                float denominator = previousDistance - currentDistance;
                if (MathF.Abs(denominator) > 0.000001f)
                    output.Add(previous + (current - previous) * (previousDistance / denominator));
            }
            if (currentInside) output.Add(current);
            previous = current;
            previousDistance = currentDistance;
            previousInside = currentInside;
        }
        return output.Count >= 3;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        unityGunRts?.Dispose();
        unityGunRts = null;
        foreach (var levelCam in levelReciprocalCameras)
            levelCam.Dispose();
        levelReciprocalCameras.Clear();
        foreach (var fringe in mainFringes)
        {
            context.Level.Objects.Remove(fringe);
            context.Rendering.Main.UnlitObjects.Remove(fringe.Id);
            context.Rendering.Main.NonShadowCasters.Remove(fringe.Id);
            context.Rendering.Main.HiddenObjects.Remove(fringe.Id);
        }
        foreach (var surface in mainSurfaces)
        {
            context.Level.Objects.Remove(surface);
            context.Rendering.Main.UnlitObjects.Remove(surface.Id);
            context.Rendering.Main.NonShadowCasters.Remove(surface.Id);
            context.Rendering.Main.HiddenObjects.Remove(surface.Id);
        }
        foreach (uint marker in markers) context.Rendering.Main.HiddenObjects.Remove(marker);
        foreach (uint id in ghostCloneIds)
        {
            context.Level.Objects.RemoveAll(o => o.Id == id);
            context.Rendering.Main.HiddenObjects.Remove(id);
        }
        ghostCloneIds.Clear();
    }
}
