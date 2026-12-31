using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

/// <summary>Unity <c>RecursivePortalCamera</c>: 2 portals × recursionDepth RTs, deepest-first submission.</summary>
internal sealed class UnityGunPortalRenderer
{
    private const int PortalCount = 2;
    private const float PortalNearClipUnity = 0.01905f;
    private const float ExitClipOffsetUnity = 0.0381f;
    private const float ClipCameraClearanceUnity = 0.01905f;
    private const string PortalFringeNoise = "Content/Meshes/PortalNoise4.png";
    private const float PortalWhiteIntensity = 6.31f;

    private sealed record RtLayer(int PortalSlot, int Depth, SceneRenderView View, SceneObject EntrySurfaceClone);

    private readonly GameContext context;
    private readonly PortalNetwork network;
    private readonly SceneObject[] worldObjects;
    private readonly Dictionary<uint, uint> surfaceIds;
    private readonly Dictionary<uint, uint> fringeIds;
    private readonly Dictionary<uint, int> portalSlots;
    private readonly List<string> targetNames;
    private readonly Dictionary<string, int> targetDepths = new(StringComparer.Ordinal);
    private readonly List<SceneObject> mainSurfaces;
    private readonly List<SceneObject> mainFringes;
    private readonly List<SceneObject> compositeSurfaces = [];
    private readonly List<(uint Id, PortalFrame Frame)> mainFrames;
    private readonly List<(uint Id, PortalFrame Frame)> mainFringeFrames;
    private readonly List<RtLayer> layers = [];
    private readonly List<SceneRenderView> views = [];
    private readonly HashSet<uint> pairMainSurfaceIds = [];
    private readonly string rtNamespace;
    private readonly uint entryIdSlot0;
    private readonly uint entryIdSlot1;
    private readonly uint compositeBatchId;
    public uint CompositeBatchIdValue => compositeBatchId;
    private int width, height;
    private readonly int recursionDepth;
    private readonly float textureScale;
    private uint nextRtSurfaceId;
    // Projected nested aperture area in the parent target's pixels; hysteresis prevents layer popping.
    private const float PortalAreaCullEnterPixels = 64f;
    private const float PortalAreaCullExitPixels = 32f;

    public UnityGunPortalRenderer(
        GameContext context,
        PortalNetwork network,
        SceneObject[] worldObjects,
        Dictionary<uint, uint> surfaceIds,
        Dictionary<uint, uint> fringeIds,
        Dictionary<uint, int> portalSlots,
        List<string> targetNames,
        List<SceneObject> mainSurfaces,
        List<SceneObject> mainFringes,
        List<(uint Id, PortalFrame Frame)> mainFrames,
        List<(uint Id, PortalFrame Frame)> mainFringeFrames,
        int width,
        int height,
        int recursionDepth,
        string rtNamespace = "gun",
        uint entryIdSlot0 = PortalNetwork.WeaponBlueId,
        uint entryIdSlot1 = PortalNetwork.WeaponOrangeId,
        uint rtSurfaceIdBase = 0xA000_0000u,
        uint? compositeBatchId = null,
        float textureScale = PortalRecursionSettings.DefaultTextureScale)
    {
        this.context = context;
        this.network = network;
        this.worldObjects = worldObjects;
        this.surfaceIds = surfaceIds;
        this.fringeIds = fringeIds;
        this.portalSlots = portalSlots;
        this.targetNames = targetNames;
        this.mainSurfaces = mainSurfaces;
        this.mainFringes = mainFringes;
        this.mainFrames = mainFrames;
        this.mainFringeFrames = mainFringeFrames;
        this.width = width;
        this.height = height;
        this.recursionDepth = recursionDepth;
        this.textureScale = PortalRecursionSettings.NormalizeTextureScale(textureScale);
        this.rtNamespace = rtNamespace;
        this.entryIdSlot0 = entryIdSlot0;
        this.entryIdSlot1 = entryIdSlot1;
        this.compositeBatchId = compositeBatchId ?? DefaultCompositeBatchId(rtNamespace);
        nextRtSurfaceId = rtSurfaceIdBase;
    }

    public void Build(IReadOnlyList<PortalPassage> passages)
    {
        foreach (var passage in passages)
        {
            int slot = SlotForPortal(passage.Entry.Id);
            if (PortalViews.HasUnityPortalFringe(passage.Entry.Id))
            {
                var fringe = MakePortalFringe(passage.Entry, fringeIds[passage.Entry.Id], slot);
                mainFringes.Add(fringe);
                mainFringeFrames.Add((fringe.Id, passage.Entry.Frame));
                context.Level.Objects.Add(fringe);
                context.Rendering.Main.UnlitObjects.Add(fringe.Id);
                context.Rendering.Main.NonShadowCasters.Add(fringe.Id);
            }
            var surface = MakeSurface(passage.Entry, RtTarget(slot, 0), surfaceIds[passage.Entry.Id], slot);
            mainSurfaces.Add(surface);
            mainFrames.Add((surface.Id, passage.Entry.Frame));
            pairMainSurfaceIds.Add(surface.Id);
            context.Level.Objects.Add(surface);
            context.Rendering.Main.UnlitObjects.Add(surface.Id);
            context.Rendering.Main.NonShadowCasters.Add(surface.Id);
        }

        for (int slot = 0; slot < PortalCount; slot++)
        {
            AddTarget(FallbackTarget(slot), recursionDepth - 1);
            for (int d = 0; d < recursionDepth; d++)
                AddTarget(RtTarget(slot, d), d);
        }

        for (int slot = 0; slot < PortalCount; slot++)
        {
            uint entryId = EntryPortalId(slot);
            var passage = passages.FirstOrDefault(p => p.Entry.Id == entryId);
            if (passage is null) continue;
            for (int d = recursionDepth - 1; d >= 0; d--)
                BuildRtLayer(slot, d, passage);
        }
    }

    private void BuildRtLayer(int slot, int depth, PortalPassage passage)
    {
        string target = RtTarget(slot, depth);
        string childTex = depth + 1 < recursionDepth ? RtTarget(slot, depth + 1) : FallbackTarget(slot);
        var view = new SceneRenderView
        {
            Target = target,
            Camera = new CameraState(),
            MatchMainViewportAspect = true
        };
        view.Features.DisableOcclusionCulling = true;
        SceneLighting.Apply(worldObjects, view.Features);
        var objects = new List<SceneObject>(worldObjects.Length);
        foreach (var obj in worldObjects)
        {
            if (pairMainSurfaceIds.Contains(obj.Id)) continue;
            objects.Add(obj);
        }
        uint exitId = passage.Exit.Id;
        var entryClone = MakeSurface(passage.Entry, childTex, AllocateRtSurfaceId(), slot, includeCompositeBatch: false);
        objects.Add(entryClone);
        view.Features.UnlitObjects.Add(entryClone.Id);
        view.Features.NonShadowCasters.Add(entryClone.Id);
        foreach (uint hideId in pairMainSurfaceIds)
            view.Features.HiddenObjects.Add(hideId);
        view.Features.HiddenObjects.Add(surfaceIds[exitId]);
        view.Level = CopyLevel(context.Level, objects);
        context.Rendering.Views.Add(view);
        views.Add(view);
        layers.Add(new RtLayer(slot, depth, view, entryClone));
    }

    /// <summary>Unity offscreen pass: main-camera aperture meshes stay off RT worlds; only entry clones sample child RTs.</summary>
    public void SyncOffscreenMainApertureHides(IReadOnlyCollection<uint> mainApertureIds)
    {
        foreach (var layer in layers)
        {
            foreach (uint id in mainApertureIds)
                layer.View.Features.HiddenObjects.Add(id);
            layer.View.Features.HiddenObjects.Remove(layer.EntrySurfaceClone.Id);
        }
    }

    public void Update(CameraState mainCamera, bool renderRts, float frustumAspect,
        bool forceRefresh = false)
    {
        foreach (var layer in layers)
            layer.View.PostProcess = context.Rendering.PostProcess;

        if (!renderRts)
        {
            foreach (var layer in layers) layer.View.Enabled = false;
            for (int slot = 0; slot < PortalCount; slot++)
            {
                if (TryMainSurface(slot, out var mainSurface))
                    mainSurface.Material.BaseTexture = "";
            }
            return;
        }

        for (int slot = 0; slot < PortalCount; slot++)
        {
            if (!TryPassage(slot, out var passage))
            {
                foreach (var layer in layers.Where(l => l.PortalSlot == slot))
                {
                    layer.View.Enabled = false;
                    layer.View.SnapshotTarget = null;
                }
                continue;
            }
            // Unity RenderPortalView (:924-930): skip the whole chain when the entry is not visible.
            bool rootVisible = forceRefresh || PortalViews.FrustumVisible(
                passage.Entry.Frame, mainCamera, 0, frustumAspect, passage.Entry.Id);
            var poses = BuildCameraChain(slot, passage, mainCamera, frustumAspect, rootVisible);
            foreach (var layer in layers.Where(l => l.PortalSlot == slot))
            {
                layer.View.SnapshotTarget = null;
                if (!rootVisible || layer.Depth >= poses.Count)
                {
                    layer.View.Enabled = false;
                    continue;
                }
                var (pos, rot) = poses[layer.Depth];
                var cam = layer.View.Camera;
                cam.Position = pos;
                cam.Rotation = rot;
                cam.VerticalFov = mainCamera.VerticalFov;
                cam.Near = MathF.Max(mainCamera.Near, PortalNearClipUnity);
                cam.Far = mainCamera.Far;
                cam.OrthographicSize = mainCamera.OrthographicSize;
                layer.View.ClipPlane = PortalCameraMath.ComputeExitClipPlane(passage.Exit.Frame, pos);
                bool childRendered = layer.Depth + 1 < poses.Count;
                layer.EntrySurfaceClone.Material.BaseTexture = childRendered
                    ? RtTarget(slot, layer.Depth + 1)
                    : FallbackTarget(slot);
                // Unity snapshots the last valid recursion RT, which may be
                // shallower than recursionDepth when the portal leaves view.
                if (!childRendered)
                    layer.View.SnapshotTarget = FallbackTarget(slot);
                ApplySurfaceTransform(layer.EntrySurfaceClone, passage.Entry.Id, passage.Entry.Frame);
                // Unity RecursivePortalCamera: every pose in the built chain renders each
                // frame (deepest-first). Per-layer frustum gating here left child RTs stale
                // and produced a single nested frame plus brown fallback smear.
                layer.View.Enabled = true;
            }

            if (TryMainSurface(slot, out var mainSurface))
                mainSurface.Material.BaseTexture = RtTarget(slot, 0);
        }
    }

    /// <summary>Unity RenderPortalView (:1003-1006): entry surface stays on unless apertures coincide; exit stays off.</summary>
    public void ApplyOffscreenCoincident(bool fullyCoincident)
    {
        foreach (var layer in layers)
        {
            if (fullyCoincident) layer.View.Features.HiddenObjects.Add(layer.EntrySurfaceClone.Id);
            else layer.View.Features.HiddenObjects.Remove(layer.EntrySurfaceClone.Id);
        }
    }

    public bool TryGetMainOverlap(CameraState viewer, out bool fullyCoincident, out bool overlapping, out int frontSlot)
    {
        fullyCoincident = false;
        overlapping = false;
        frontSlot = 1;
        if (!TryGetMainPortalFrames(out var frame0, out var frame1)) return false;

        var visual0 = PortalViews.VisualPortalFrame(entryIdSlot0, frame0);
        var visual1 = PortalViews.VisualPortalFrame(entryIdSlot1, frame1);
        fullyCoincident = PortalViews.AreAperturesCoincident(visual0, visual1);
        overlapping = fullyCoincident ||
            PortalViews.ArePortalAperturesOverlappingOnSamePlane(visual0, visual1);
        int cameraFront = PortalViews.GetFrontPortalIndex(visual0, visual1, viewer);
        // Authored level pairs have no runtime placement sequence, so Unity's
        // GetCoincidentFrontPortalIndex uses its stable portal-1 tie-break.
        frontSlot = fullyCoincident ? 1 : cameraFront;
        return true;
    }

    public bool AreMainAperturesCoincident() =>
        TryGetMainPortalFrames(out var frame0, out var frame1) &&
        PortalViews.AreAperturesCoincident(
            PortalViews.VisualPortalFrame(entryIdSlot0, frame0),
            PortalViews.VisualPortalFrame(entryIdSlot1, frame1));

    // Unity Portal.GetOverlapMaterialColor (:400-425) via
    // RecursivePortalCamera.GetMostRecentlyPlacedPortalColor (:482-492).
    // PortalViews supplies the index chosen by GetCoincidentFrontPortalIndex.
    public Vector4 GetMainOverlapColor(int portalIndex)
    {
        uint portalId = portalIndex == 0 ? entryIdSlot0 : entryIdSlot1;
        return network.GetOverlapMaterialColor(portalId);
    }

    // The D3D11 compositor reads the per-pair fallback from this material
    // field. Screen-texture portal surfaces do not use BaseColor in their
    // regular composite pass, so each recursive view can carry its own Unity
    // GetMostRecentlyPlacedPortalColor value without sharing one frame color.
    public void SetCompositeFallbackColor(Vector4 color)
    {
        foreach (var surface in compositeSurfaces)
            surface.Material.BaseColor = color;
    }

    private bool TryGetMainPortalFrames(out PortalFrame frame0, out PortalFrame frame1)
    {
        frame0 = frame1 = default;
        bool found0 = false, found1 = false;
        for (int i = 0; i < mainSurfaces.Count && i < mainFrames.Count; i++)
        {
            uint portalId = PortalViews.PortalIdFromName(mainSurfaces[i].Name);
            if (portalId == entryIdSlot0)
            {
                frame0 = mainFrames[i].Frame;
                found0 = true;
            }
            else if (portalId == entryIdSlot1)
            {
                frame1 = mainFrames[i].Frame;
                found1 = true;
            }
        }
        return found0 && found1;
    }

    public void SyncFrames(IReadOnlyDictionary<uint, float>? vfxScales)
    {
        for (int i = 0; i < mainFrames.Count; i++)
        {
            uint portalId = PortalViews.PortalIdFromName(mainSurfaces[i].Name);
            if (portalId != entryIdSlot0 && portalId != entryIdSlot1) continue;
            if (!TrySide(portalId, out var side)) continue;
            mainFrames[i] = (mainFrames[i].Id, side.Frame);
            ApplySurfaceTransform(mainSurfaces[i], portalId, side.Frame);
            foreach (var fringe in mainFringes)
            {
                if (PortalViews.PortalIdFromName(fringe.Name) != portalId) continue;
                int fi = mainFringeFrames.FindIndex(f => f.Id == fringe.Id);
                if (fi >= 0) mainFringeFrames[fi] = (fringe.Id, side.Frame);
                PortalViews.ApplyFringeVisual(fringe, side.Frame, portalId, vfxScales);
                break;
            }
        }
        foreach (var layer in layers)
        {
            if (!TryPassage(layer.PortalSlot, out var passage)) continue;
            ApplySurfaceTransform(layer.EntrySurfaceClone, passage.Entry.Id, passage.Entry.Frame);
        }
    }

    public void SyncResolution(int w, int h)
    {
        if (w == width && h == height) return;
        width = w;
        height = h;
        for (int i = 0; i < context.Rendering.Targets.Count; i++)
        {
            var t = context.Rendering.Targets[i];
            if (targetNames.Contains(t.Name))
            {
                int depth = targetDepths.TryGetValue(t.Name, out int targetDepth) ? targetDepth : 0;
                var (targetWidth, targetHeight) = PortalViews.TargetResolution(width, height, textureScale, depth);
                context.Rendering.Targets[i] = new(t.Name, targetWidth, targetHeight);
            }
        }
    }

    public void Dispose()
    {
        foreach (var view in views)
        {
            context.Rendering.Views.Remove(view);
            context.Rendering.Targets.RemoveAll(t => t.Name == view.Target);
        }
        for (int slot = 0; slot < PortalCount; slot++)
            context.Rendering.Targets.RemoveAll(t => t.Name == FallbackTarget(slot));
        layers.Clear();
        views.Clear();
    }

    // Unity RecursivePortalCamera.RenderPortalView (:943-960): each RT camera is the
    // source pose mapped through entry→exit, then the chain continues from that virtual pose.
    private List<(Vector3 Pos, Quaternion Rot)> BuildCameraChain(
        int slot, PortalPassage passage, CameraState main, float aspect, bool rootVisible)
    {
        var list = new List<(Vector3, Quaternion)>(recursionDepth);
        if (!rootVisible) return list;
        // After each mapped pose, keep deeper views only while the nested aperture
        // survives frustum clipping and occupies enough pixels in the parent target.
        Vector3 currentPosition = main.Position;
        Quaternion currentRotation = main.Rotation;
        var link = passage.Link;
        for (int depth = 0; depth < recursionDepth; depth++)
        {
            Vector3 virtualPosition = link.MapPoint(currentPosition);
            Quaternion virtualRotation = link.MapRotation(currentRotation);
            list.Add((virtualPosition, virtualRotation));
            if (depth + 1 >= recursionDepth) break;
            var portalCam = CameraAt(virtualPosition, virtualRotation, main);
            Vector4 exitClip = PortalCameraMath.ComputeExitClipPlane(passage.Exit.Frame, virtualPosition);
            var (targetWidth, targetHeight) = PortalViews.TargetResolution(width, height, textureScale, depth);
            float minimumArea = WasLayerEnabled(slot, depth + 1)
                ? PortalAreaCullExitPixels : PortalAreaCullEnterPixels;
            if (!PortalViews.ProjectedAreaVisible(passage.Entry.Frame, portalCam, depth + 1, aspect,
                    targetWidth, targetHeight, minimumArea, passage.Entry.Id, exitClip))
                break;
            currentPosition = virtualPosition;
            currentRotation = virtualRotation;
        }
        return list;
    }

    private bool WasLayerEnabled(int slot, int depth)
    {
        foreach (var layer in layers)
            if (layer.PortalSlot == slot && layer.Depth == depth)
                return layer.View.Enabled;
        return false;
    }

    private static CameraState CameraAt(Vector3 pos, Quaternion rot, CameraState template)
    {
        var c = new CameraState();
        c.Position = pos;
        c.Rotation = rot;
        c.VerticalFov = template.VerticalFov;
        c.Near = template.Near;
        c.Far = template.Far;
        c.OrthographicSize = template.OrthographicSize;
        return c;
    }

    private bool TryPassage(int slot, out PortalPassage passage)
    {
        uint entryId = EntryPortalId(slot);
        foreach (var p in network.Passages)
        {
            if (p.Entry.Id != entryId) continue;
            passage = new PortalPassage(p.Entry, p.Exit, new PortalLink(p.Entry.Frame, p.Exit.Frame));
            return true;
        }
        passage = default!;
        return false;
    }

    private bool TrySide(uint portalId, out PortalSide side)
    {
        foreach (var p in network.Passages)
        {
            if (p.Entry.Id == portalId) { side = p.Entry; return true; }
            if (p.Exit.Id == portalId) { side = p.Exit; return true; }
        }
        side = default!;
        return false;
    }

    private bool TryMainSurface(int slot, out SceneObject surface)
    {
        uint id = EntryPortalId(slot);
        foreach (var s in mainSurfaces)
        {
            if (PortalViews.PortalIdFromName(s.Name) == id)
            {
                surface = s;
                return true;
            }
        }
        surface = null!;
        return false;
    }

    private uint EntryPortalId(int slot) => slot == 0 ? entryIdSlot0 : entryIdSlot1;

    private int SlotForPortal(uint portalId) =>
        portalSlots.GetValueOrDefault(portalId, portalId == PortalNetwork.WeaponOrangeId ? 1 : 0);

    private string RtTarget(int slot, int depth) =>
        $"luo.portal.{rtNamespace}.{slot}.d{depth.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    private string FallbackTarget(int slot) => $"luo.portal.{rtNamespace}.{slot}.fallback";

    // Native portal compositing supports four independent reciprocal-pair batches.
    private static uint DefaultCompositeBatchId(string rtNamespace)
    {
        if (rtNamespace == "gun") return 0;
        if (rtNamespace.StartsWith("level.", StringComparison.Ordinal) &&
            uint.TryParse(rtNamespace.AsSpan(6), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out uint index))
            return index + 1;
        return 1;
    }

    private uint CompositeBatchId() => compositeBatchId;

    private void AddTarget(string name, int depth)
    {
        targetNames.Add(name);
        targetDepths[name] = depth;
        var (targetWidth, targetHeight) = PortalViews.TargetResolution(width, height, textureScale, depth);
        context.Rendering.Targets.Add(new(name, targetWidth, targetHeight));
    }

    private uint AllocateRtSurfaceId() => nextRtSurfaceId++;

    private static LevelData CopyLevel(LevelData source, List<SceneObject> objects) => new()
    {
        Id = source.Id, Name = source.Name, SpawnPosition = source.SpawnPosition,
        SpawnRotation = source.SpawnRotation, Ambient = source.Ambient,
        LightDirection = source.LightDirection, LightColor = source.LightColor,
        LightIntensity = source.LightIntensity, ClearColor = source.ClearColor,
        PortalOverlapColor = source.PortalOverlapColor, PortalOverlapFlags = source.PortalOverlapFlags,
        Objects = objects
    };

    private static void ApplySurfaceTransform(SceneObject surface, uint portalId, PortalFrame frame)
    {
        surface.Position = frame.Position + frame.Normal * .001f;
        surface.Rotation = frame.Rotation;
        surface.Scale = PortalViews.PortalMeshScale(frame, 1f, portalId);
    }

    private SceneObject MakeSurface(PortalSide side, string? texture, uint id, int slot,
        bool includeCompositeBatch = true)
    {
        var frame = side.Frame;
        var surface = new SceneObject
        {
            Id = id, Name = "Portal surface " + side.Id,
            Position = frame.Position + frame.Normal * .001f,
            Rotation = frame.Rotation,
            Scale = PortalViews.PortalMeshScale(frame, 1f, side.Id),
            // portal.obj is the Unity visual rim; the recursive view must fill the full opening.
            Mesh = "Content/Meshes/portal-aperture.obj", Visible = true,
            Material = new LitMaterial
            {
                BaseColor = texture != null ? Vector4.One : new(.035f, .038f, .042f, 1f),
                BaseTexture = texture ?? "", DoubleSided = true,
                Smoothness = texture != null ? .15f : .35f
            }
        };
        if (texture != null)
        {
            surface.Properties["baseTextureProjection"] = "screen";
            if (!includeCompositeBatch)
                surface.Properties["portalRecursiveMask"] = "1";
        }
        surface.Properties["portalSlot"] = slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (texture != null && includeCompositeBatch)
            surface.Properties["portalCompositeBatch"] = CompositeBatchId().ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (includeCompositeBatch)
            compositeSurfaces.Add(surface);
        return surface;
    }

    private SceneObject MakePortalFringe(PortalSide side, uint id, int slot)
    {
        var frame = side.Frame;
        bool white = side.Id == entryIdSlot0;
        var fringe = new SceneObject
        {
            Id = id, Name = (white ? "portalWhite" : "portalBlack") + " " + side.Id,
            Position = PortalViews.PortalFringePosition(frame, side.Id),
            Rotation = Quaternion.Normalize(frame.Rotation * PortalViews.PortalFringeMeshFix(side.Id)),
            Scale = PortalViews.PortalFringeMeshScale(frame, 1.25f, side.Id),
            Mesh = "Content/Meshes/portal-fringe.obj", Visible = true,
            Material = new LitMaterial
            {
                BaseColor = Vector4.One,
                BaseTexture = PortalFringeNoise,
                Emission = white ? new(PortalWhiteIntensity) : Vector3.Zero,
                AlphaClip = true, AlphaCutoff = .01f, Smoothness = 1f,
                Metallic = white ? 0f : 1.6f,
                Transparent = true, DoubleSided = true
            }
        };
        fringe.Properties["portalFringe"] = "1";
        fringe.Properties["portalSlot"] = slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return fringe;
    }
}
