using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Builds a finite, deepest-first render plan for scene-authored portal pairs.
// Portal surfaces request screen-space base texture sampling from the renderer.
public sealed class PortalViews : IDisposable
{
    private sealed record Node(Node? Parent, PortalPassage Passage, SceneRenderView View,
        List<(uint Id, PortalFrame Frame)> Surfaces, List<SceneObject> SurfaceObjects,
        int RecursionLevel, string FallbackTarget, bool Terminal);
    private readonly GameContext context;
    private readonly PortalNetwork network;
    private readonly int lastPlacedPortalIndex;
    private readonly List<uint> ghostCloneIds = [];
    private readonly List<Node> nodes = [];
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
    private readonly Dictionary<uint, string> fallbackByPortal = new();
    private readonly List<(List<SceneObject> List, (int Index, SceneObject Obj)[] Slots)> fringeOrderBaselines = [];

    private readonly List<string> targetNames = [];
    private const float PortalTextureScale = 0.75f; // Unity RecursivePortalCamera.cs:60
    private int width, height;
    private bool disposed;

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
        if (passages.Count > maxViews) throw new InvalidDataException("Portal view budget exceeded.");
        long total = passages.Count;
        int actualDepth = 1;
        long row = passages.Count;
        while (passages.Count > 0 && actualDepth < depth && row <= maxViews / passages.Count &&
            total + row * passages.Count <= maxViews)
        { row *= passages.Count; total += row; actualDepth++; }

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
        int slot = 0;
        foreach (var passage in passages)
        {
            AllocateIds(passage.Entry.Id);
            if (!portalSlots.ContainsKey(passage.Entry.Id))
                portalSlots[passage.Entry.Id] = passage.Entry.Id is 90_002 or 12 ? 1 : slot++ == 0 ? 0 : 1;
        }
        foreach (var side in unpaired)
        {
            AllocateIds(side.Id);
            if (!portalSlots.ContainsKey(side.Id))
                portalSlots[side.Id] = side.Id is 90_002 or 12 ? 1 : 0;
        }

        foreach (var passage in passages)
        {
            string fallback = "luo.portal.fallback." + passage.Entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            fallbackByPortal[passage.Entry.Id] = fallback;
            targetNames.Add(fallback);
            context.Rendering.Targets.Add(new(fallback, width, height));
        }

        string BuildView(Node? parent, PortalPassage passage, string path, int remaining, int recursionLevel)
        {
            string target = "luo.portal." + path;
            string fallback = fallbackByPortal[passage.Entry.Id];
            bool terminal = remaining <= 1;
            var view = new SceneRenderView
            {
                Target = target, Camera = new CameraState(), MatchMainViewportAspect = true,
                SnapshotTarget = terminal ? fallback : null
            };
            SceneLighting.Apply(worldObjects, view.Features);
            var frames = new List<(uint, PortalFrame)>();
            var surfaceObjects = new List<SceneObject>();
            var node = new Node(parent, passage, view, frames, surfaceObjects, recursionLevel, fallback, terminal);
            nodes.Add(node);
            var objects = new List<SceneObject>(worldObjects);
            foreach (var child in passages)
            {
                // Match Unity RecursivePortalCamera: never render the exit portal's own surface in its own view.
                if (child.Entry.Id == passage.Exit.Id) continue;
                string? texture = remaining > 1
                    ? BuildView(node, child, path + "." + child.Entry.Id, remaining - 1, recursionLevel + 1)
                    : fallbackByPortal[child.Entry.Id];
                var surface = MakeSurface(child.Entry, texture);
                objects.Add(surface); frames.Add((surface.Id, child.Entry.Frame));
                surfaceObjects.Add(surface);
                view.Features.UnlitObjects.Add(surface.Id);
                view.Features.NonShadowCasters.Add(surface.Id);
            }
            view.Level = CopyLevel(context.Level, objects);
            Vector3 n = passage.Exit.Frame.Normal;
            view.ClipPlane = new(n, -Vector3.Dot(n, passage.Exit.Frame.Position) - .0015f);
            targetNames.Add(target);
            context.Rendering.Targets.Add(new(target, width, height));
            // Children are submitted first so their textures are ready for this view.
            context.Rendering.Views.Add(view);
            return target;
        }

        foreach (var passage in passages)
        {
            string target = BuildView(null, passage, passage.Entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), actualDepth, 0);
            // Unity Player.prefab: Outline children inactive; portalWhite/portalBlack (portal 2) + RecursivePortalMask only.
            var fringe = MakePortalFringe(passage.Entry, fringeIds[passage.Entry.Id], portalSlots.GetValueOrDefault(passage.Entry.Id));
            mainFringes.Add(fringe);
            mainFringeFrames.Add((fringe.Id, passage.Entry.Frame));
            context.Level.Objects.Add(fringe);
            context.Rendering.Main.UnlitObjects.Add(fringe.Id);
            context.Rendering.Main.NonShadowCasters.Add(fringe.Id);
            var surface = MakeSurface(passage.Entry, target);
            mainSurfaces.Add(surface); mainFrames.Add((surface.Id, passage.Entry.Frame));
            context.Level.Objects.Add(surface);
            context.Rendering.Main.UnlitObjects.Add(surface.Id);
            context.Rendering.Main.NonShadowCasters.Add(surface.Id);
        }
        foreach (var side in unpaired)
        {
            var fringe = MakePortalFringe(side, fringeIds[side.Id], portalSlots.GetValueOrDefault(side.Id));
            mainFringes.Add(fringe);
            mainFringeFrames.Add((fringe.Id, side.Frame));
            context.Level.Objects.Add(fringe);
            context.Rendering.Main.UnlitObjects.Add(fringe.Id);
            context.Rendering.Main.NonShadowCasters.Add(fringe.Id);
            var surface = MakeSurface(side, null);
            mainSurfaces.Add(surface); mainFrames.Add((surface.Id, side.Frame));
            context.Level.Objects.Add(surface);
            context.Rendering.Main.UnlitObjects.Add(surface.Id);
            context.Rendering.Main.NonShadowCasters.Add(surface.Id);
        }
        foreach (uint marker in markers) context.Rendering.Main.HiddenObjects.Add(marker);
        AttachFringesToPortalViews();
        RecordFringeOrderBaselines();
        // A freshly placed portal must show its VFX at 0.01 immediately, not at the
        // authored 1.25 scale (PortalViews rebuilds on every placement).
        Update(context.Camera, aperturesReady: true, vfxScales);
    }

    private void RecordFringeOrderBaselines()
    {
        var lists = new List<List<SceneObject>> { context.Level.Objects };
        foreach (var node in nodes)
            if (node.View.Level is not null) lists.Add(node.View.Level.Objects);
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
        foreach (var node in nodes)
        {
            if (node.View.Level is null) continue;
            foreach (var fringe in mainFringes)
            {
                if (!node.View.Level.Objects.Contains(fringe))
                    node.View.Level.Objects.Add(fringe);
                node.View.Features.UnlitObjects.Add(fringe.Id);
                node.View.Features.NonShadowCasters.Add(fringe.Id);
            }
        }
    }

    private static Vector4 PortalSurfaceTint(string? texture) =>
        texture != null ? Vector4.One : new(.035f, .038f, .042f, 1f);

    // Unity Player.prefab: portalWhite + PortalWrite / portalBlack + PortalBlack (portal 2.fbx + Noise4).
    // Unity: portal index 0 / left click → portalWhite+PortalWrite; index 1 / right click → portalBlack.
    private static bool IsWhitePortalFringe(uint portalId) => portalId is 90_001 or 11;
    private static bool IsBlackPortalFringe(uint portalId) => portalId is 90_002 or 12;

    // portal.fbx bounds extents (1, 2): half-width 1, half-height 2.
    private static Vector3 PortalMeshScale(PortalFrame frame, float pad) =>
        new(frame.HalfSize.X * pad, frame.HalfSize.Y * .5f * pad, 1f);

    // portal 2.fbx (YZ disk): Player.prefab portalWhite and portalBlack are the same +90°Y.
    // White stores q and -q, (y,w)=(-0.707,-0.707), which is the same rotation as black (0.707,0.707).
    private static Quaternion PortalFringeMeshFix(uint portalId) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI * .5f);

    // portal 2 mesh is YZ: half-height 2, half-width 1. After +90°Y, Z maps to portal right.
    // Unity vfx child uniform 1.25 under the portal root; Luo bakes aperture size into object scale.
    private static Vector3 PortalFringeMeshScale(PortalFrame frame, float vfxScale) =>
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
        foreach (uint id in ghostCloneIds)
        {
            context.Level.Objects.RemoveAll(o => o.Id == id);
            context.Rendering.Main.HiddenObjects.Remove(id);
            foreach (var node in nodes) node.View.Level?.Objects.RemoveAll(o => o.Id == id);
        }
        ghostCloneIds.Clear();
        if (transport is null || entityToBody.Count == 0) return;
        var clones = transport.BuildGhostClones(context.Physics, network, context.Level.Objects, entityToBody);
        foreach (var clone in clones)
        {
            context.Level.Objects.Add(clone.Visual);
            context.Rendering.Main.HiddenObjects.Add(clone.Id);
            foreach (var node in nodes) node.View.Level?.Objects.Add(clone.Visual);
            ghostCloneIds.Add(clone.Id);
        }
    }

    public void Update(CameraState camera, bool aperturesReady = true,
        IReadOnlyDictionary<uint, float>? vfxScales = null)
    {
        if (disposed) return;
        SyncTargetResolution();
        SyncMainPortalVisuals(vfxScales);
        var post = context.Rendering.PostProcess;
        // Nodes are created in parent-first order, independently of submission order.
        foreach (var node in nodes)
        {
            var source = node.Parent?.View.Camera ?? camera;
            var dest = node.View.Camera;
            dest.Position = node.Passage.Link.MapPoint(source.Position);
            dest.Rotation = node.Passage.Link.MapRotation(source.Rotation);
            dest.VerticalFov = source.VerticalFov;
            dest.Near = MathF.Max(source.Near, PortalNearClipUnity);
            dest.Far = source.Far;
            dest.OrthographicSize = source.OrthographicSize;
            node.View.PostProcess = post;
            // Match Unity RecursivePortalCamera.cs:1072-1083 exit clip plane + camera clearance + frustum epsilon.
            Vector3 clipNormal = node.Passage.Exit.Frame.Normal;
            float planeW = Vector3.Dot(clipNormal, node.Passage.Exit.Frame.Position) - ExitClipOffsetUnity;
            float camDist = Vector3.Dot(clipNormal, dest.Position) - planeW;
            if (camDist > -ClipCameraClearanceUnity + FrustumEpsilonUnity)
                planeW += camDist + ClipCameraClearanceUnity;
            node.View.ClipPlane = new(clipNormal, -planeW);
            node.View.Enabled = ShouldUpdatePortalView(node.Passage.Entry.Frame, source, node.RecursionLevel);
            SetVisibility(node.View.Features, node.Surfaces, dest.Position, aperturesReady);
            // Unity RenderPortalView disables portal surfaces only; portalWhite/portalBlack stay enabled while placed.
            for (int fi = 0; fi < mainFringes.Count; fi++)
                node.View.Features.HiddenObjects.Remove(mainFringes[fi].Id);
        }
        foreach (var node in nodes)
        {
            if (node.Parent is null) continue;
            bool childVisible = node.View.Enabled && (node.Parent.View.Enabled || node.RecursionLevel == 0);
            foreach (var obj in node.Parent.SurfaceObjects)
            {
                if (obj.Name != "Portal surface " + node.Passage.Entry.Id) continue;
                string texture = childVisible ? node.View.Target : node.FallbackTarget;
                obj.Material.BaseTexture = texture;
            }
        }
        SetMainApertureVisibility(context.Rendering.Main, camera.Position, aperturesReady);
        // Unity Portal.cs:374-382: vfx (portalWhite/portalBlack) stays visible from scale 0.01 -> 1.25;
        // only the aperture Renderer is gated on otherPlaced && vfx > 1.2.
        SetVisibility(context.Rendering.Main, mainFringeFrames, camera.Position, aperturesReady: true);
        ApplyCoincidentMainVisuals();
    }

    private void SetMainApertureVisibility(SceneRenderFeatures features, Vector3 cameraPosition, bool aperturesReady)
    {
        for (int i = 0; i < mainFrames.Count; i++)
        {
            var (id, frame) = mainFrames[i];
            uint portalId = ExtractPortalId(mainSurfaces[i].Name);
            bool isAuthored = portalId is 11 or 12;
            bool paired = mainSurfaces[i].Properties.ContainsKey("baseTextureProjection");
            bool ready = isAuthored || (paired && aperturesReady);
            if (ready && frame.SignedDistance(cameraPosition) > -PortalNearClipUnity)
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
            float scale = ResolvePortalVfxScale(portalId, vfxScales);
            // Unity RecursivePortalMask on portal root: full aperture when Renderer enables; only vfx child scales.
            mainSurfaces[i].Scale = PortalMeshScale(frame, 1f);
            if (i < mainFringes.Count)
            {
                mainFringes[i].Scale = PortalFringeMeshScale(frame, scale);
                mainFringes[i].Position = frame.Position + frame.Normal * .008f;
                mainFringes[i].Rotation = Quaternion.Normalize(frame.Rotation * PortalFringeMeshFix(portalId));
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
    private void ApplyCoincidentMainVisuals()
    {
        bool fullyCoincident = false;
        bool overlapping = false;
        int front = lastPlacedPortalIndex is 0 or 1 ? lastPlacedPortalIndex : 1;
        if (mainFrames.Count >= 2)
        {
            PortalFrame frame0 = mainFrames[0].Frame;
            PortalFrame frame1 = mainFrames[1].Frame;
            fullyCoincident = AreAperturesCoincident(frame0, frame1);
            overlapping = fullyCoincident || ArePortalAperturesOverlappingOnSamePlane(frame0, frame1);
        }

        // Unity SetCoincidentOverlapVisualsSuppressed: suppress the older portal's outline + VFX
        // renderers only when fully coincident; restore their authored enabled state otherwise.
        // Unity disables the Renderer itself, so the suppression applies to the main camera AND
        // every recursive portal view (the same scene objects), not just the main pass.
        for (int i = 0; i < mainFringes.Count && i < 2; i++)
        {
            bool suppressed = fullyCoincident && i != front;
            uint id = mainFringes[i].Id;
            if (suppressed) context.Rendering.Main.HiddenObjects.Add(id);
            else context.Rendering.Main.HiddenObjects.Remove(id);
            foreach (var node in nodes)
            {
                if (node.View.Level is null) continue;
                if (suppressed) node.View.Features.HiddenObjects.Add(id);
                else node.View.Features.HiddenObjects.Remove(id);
            }
        }

        // Unity RecursivePortalCamera.RenderPortalView (:1004-1007): when apertures are
        // coincident, both portal surfaces are disabled while rendering offscreen views.
        foreach (var node in nodes)
            foreach (var surface in mainSurfaces)
            {
                if (fullyCoincident) node.View.Features.HiddenObjects.Add(surface.Id);
                else node.View.Features.HiddenObjects.Remove(surface.Id);
            }

        // Unity SetPortalEffectRenderOrder: while overlapping, give the later-placed portal's
        // effect a stable tie-break so the two alpha-cutout effects cannot swap draw order.
        if (overlapping && mainFringes.Count >= 2)
        {
            int older = 1 - front;
            foreach (var baseline in fringeOrderBaselines)
                EnsureFringeDrawOrder(baseline.List, mainFringes[older], mainFringes[front]);
        }
        else RestoreFringeOrder();

        // Unity GetMostRecentlyPlacedPortalColor: RecursivePortalPair.prefab portals[0] =
        // 9210734398064362102 (portalWhite, portalColour = white), portals[1] =
        // 9210734397624516433 (portalBlack, portalColour = black). Applied only where
        // stencil=12 (partial overlap) or as NaN fallback; fallback is (0, 0.58431375, 1, 1).
        Vector4 overlapColor = lastPlacedPortalIndex switch
        {
            0 => Vector4.One,
            1 => new Vector4(0f, 0f, 0f, 1f),
            _ => new Vector4(0f, 0.58431375f, 1f, 1f),
        };
        uint flags = fullyCoincident ? (1u | ((uint)front << 1)) : 0u;
        context.Level.PortalOverlapColor = overlapColor;
        context.Level.PortalOverlapFlags = flags;
        foreach (var node in nodes)
        {
            if (node.View.Level is null) continue;
            node.View.Level.PortalOverlapColor = overlapColor;
            node.View.Level.PortalOverlapFlags = flags;
        }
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
    private static bool ShouldUpdatePortalView(PortalFrame portal, CameraState viewCamera, int recursionLevel)
    {
        float halfHeight = portal.HalfSize.Y;
        if (recursionLevel == 0 &&
            (portal.Position - viewCamera.Position).LengthSquared() < halfHeight * halfHeight)
            return true;
        if (recursionLevel == 0 && portal.SignedDistance(viewCamera.Position) <= 0f)
            return false;

        var polygon = new List<Vector3>(8)
        {
            portal.ToWorld(new Vector3(-portal.HalfSize.X, -portal.HalfSize.Y, 0)),
            portal.ToWorld(new Vector3(-portal.HalfSize.X, portal.HalfSize.Y, 0)),
            portal.ToWorld(new Vector3(portal.HalfSize.X, portal.HalfSize.Y, 0)),
            portal.ToWorld(new Vector3(portal.HalfSize.X, -portal.HalfSize.Y, 0))
        };
        var planes = BuildFrustumPlanes(viewCamera, 16f / 9f);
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
        foreach (var node in nodes)
        {
            context.Rendering.Views.Remove(node.View);
            context.Rendering.Targets.RemoveAll(t => t.Name == node.View.Target);
        }
        foreach (string fallback in fallbackByPortal.Values)
            context.Rendering.Targets.RemoveAll(t => t.Name == fallback);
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
