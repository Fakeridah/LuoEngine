using System.Numerics;
using Luo.Engine;

namespace LUO.Game.Gameplay;

// Builds a finite, deepest-first render plan for scene-authored portal pairs.
// Portal surfaces request screen-space base texture sampling from the renderer.
public sealed class PortalViews : IDisposable
{
    private sealed record Node(Node? Parent, PortalPassage Passage, SceneRenderView View,
        List<(uint Id, PortalFrame Frame)> Surfaces);
    private readonly GameContext context;
    private readonly PortalNetwork network;
    private readonly int lastPlacedPortalIndex;
    private readonly List<uint> ghostCloneIds = [];
    private readonly List<Node> nodes = [];
    private readonly List<SceneObject> mainSurfaces = [];
    private readonly List<SceneObject> mainOutlines = [];
    private readonly List<(uint Id, PortalFrame Frame)> mainFrames = [];
    private readonly uint[] markers;
    private readonly SceneObject[] worldObjects;
    private readonly Dictionary<uint, uint> surfaceIds = new();
    private readonly Dictionary<uint, uint> outlineIds = new();
    private readonly List<string> targetNames = [];
    private const float PortalTextureScale = 0.75f; // Unity RecursivePortalCamera.cs:60
    private int width, height;
    private bool disposed;

    public PortalViews(GameContext context, PortalNetwork network, int depth = 2,
        int width = 0, int height = 0, int maxViews = 24,
        IReadOnlyList<PortalSide>? unpairedSides = null, int lastPlacedPortalIndex = -1)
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
            if (next == 0) throw new InvalidDataException("No portal outline IDs available.");
            outlineIds.Add(portalId, next);
            used.Add(next--);
        }
        foreach (var passage in passages) AllocateIds(passage.Entry.Id);
        foreach (var side in unpaired) AllocateIds(side.Id);

        string BuildView(Node? parent, PortalPassage passage, string path, int remaining)
        {
            string target = "luo.portal." + path;
            var view = new SceneRenderView { Target = target, Camera = new CameraState(), MatchMainViewportAspect = true };
            SceneLighting.Apply(worldObjects, view.Features);
            var frames = new List<(uint, PortalFrame)>();
            var node = new Node(parent, passage, view, frames);
            nodes.Add(node);
            var objects = new List<SceneObject>(worldObjects);
            foreach (var child in passages)
            {
                // Match Unity RecursivePortalCamera: never render the exit portal's own outline/surface in its own view.
                if (child.Entry.Id == passage.Exit.Id) continue;
                string? texture = remaining > 1
                    ? BuildView(node, child, path + "." + child.Entry.Id, remaining - 1) : null;
                var outline = MakeOutline(child.Entry, outlineIds[child.Entry.Id], texture);
                objects.Add(outline);
                view.Features.UnlitObjects.Add(outline.Id);
                view.Features.NonShadowCasters.Add(outline.Id);
                var surface = MakeSurface(child.Entry, texture);
                objects.Add(surface); frames.Add((surface.Id, child.Entry.Frame));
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
            string target = BuildView(null, passage, passage.Entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), actualDepth);
            var outline = MakeOutline(passage.Entry, outlineIds[passage.Entry.Id], target);
            mainOutlines.Add(outline);
            context.Level.Objects.Add(outline);
            context.Rendering.Main.UnlitObjects.Add(outline.Id);
            context.Rendering.Main.NonShadowCasters.Add(outline.Id);
            var surface = MakeSurface(passage.Entry, target);
            mainSurfaces.Add(surface); mainFrames.Add((surface.Id, passage.Entry.Frame));
            context.Level.Objects.Add(surface);
            context.Rendering.Main.UnlitObjects.Add(surface.Id);
            context.Rendering.Main.NonShadowCasters.Add(surface.Id);
        }
        foreach (var side in unpaired)
        {
            var outline = MakeOutline(side, outlineIds[side.Id], null);
            mainOutlines.Add(outline);
            context.Level.Objects.Add(outline);
            context.Rendering.Main.UnlitObjects.Add(outline.Id);
            context.Rendering.Main.NonShadowCasters.Add(outline.Id);
            var surface = MakeSurface(side, null);
            mainSurfaces.Add(surface); mainFrames.Add((surface.Id, side.Frame));
            context.Level.Objects.Add(surface);
            context.Rendering.Main.UnlitObjects.Add(surface.Id);
            context.Rendering.Main.NonShadowCasters.Add(surface.Id);
        }
        foreach (uint marker in markers) context.Rendering.Main.HiddenObjects.Add(marker);
        Update(context.Camera);
    }

    private static Vector4 PortalSurfaceTint(string? texture) =>
        texture != null ? Vector4.One : new(.035f, .038f, .042f, 1f);

    // Recursive portal outline mats: PortalOutline.mat white, PortalOutline 1/2 black.
    private static Vector4 PortalOutlineColour(uint portalId) => portalId switch
    {
        90_001 or 11 => new(1f, 1f, 1f, 1f),
        90_002 or 12 => new(0f, 0f, 0f, 1f),
        _ => new(1f, 1f, 1f, 1f)
    };

    // portal.fbx bounds extents (1, 2): half-width 1, half-height 2.
    private static Vector3 PortalMeshScale(PortalFrame frame, float pad) =>
        new(frame.HalfSize.X * pad, frame.HalfSize.Y * .5f * pad, 1f);

    private SceneObject MakeSurface(PortalSide side, string? texture)
    {
        var frame = side.Frame;
        var surface = new SceneObject
        {
            Id = surfaceIds[side.Id], Name = "Portal surface " + side.Id,
            Position = frame.Position + frame.Normal * .002f, Rotation = frame.Rotation,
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
        // Unity PortalApertureRendererFeature.cs:202-205 + RecursivePortalCamera.cs:482:
        // partial aperture overlap uses the most recently placed portal's accent colour.
        if (lastPlacedPortalIndex == 1 && side.Id is 90_002 or 12)
            surface.Properties["overlapColor"] = "orange";
        return surface;
    }

    private static SceneObject MakeOutline(PortalSide side, uint id, string? apertureTexture)
    {
        var frame = side.Frame;
        // Unity RecursivePortalPair.prefab:30,93,176,239: Outline 0 = (1.1, 1.05, 0.5), Outline 1 = (1.05, 1.1, 0.5).
        bool isSecond = side.Id is 90_002 or 12;
        float sx = isSecond ? 1.05f : 1.1f;
        float sy = isSecond ? 1.1f : 1.05f;
        return new SceneObject
        {
            Id = id, Name = "Portal outline " + side.Id,
            Position = frame.Position + frame.Normal * .001f, Rotation = frame.Rotation,
            Scale = new(frame.HalfSize.X * sx, frame.HalfSize.Y * .5f * sy, 0.5f),
            Mesh = "Content/Meshes/portal.obj", Visible = true,
            Material = new LitMaterial
            {
                BaseColor = PortalOutlineColour(side.Id),
                Emission = PortalOutlineColour(side.Id).X > .5f ? new Vector3(.35f) : Vector3.Zero,
                Smoothness = .85f,
                DoubleSided = false
            }
        };
    }

    private static LevelData CopyLevel(LevelData source, List<SceneObject> objects) => new()
    {
        Id = source.Id, Name = source.Name, SpawnPosition = source.SpawnPosition,
        SpawnRotation = source.SpawnRotation, Ambient = source.Ambient,
        LightDirection = source.LightDirection, LightColor = source.LightColor,
        LightIntensity = source.LightIntensity, ClearColor = source.ClearColor, Objects = objects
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

    public void Update(CameraState camera, bool aperturesReady = true)
    {
        if (disposed) return;
        SyncTargetResolution();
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
            // Match Unity RecursivePortalCamera.cs:1072-1083 exit clip plane + camera clearance + frustum epsilon.
            Vector3 clipNormal = node.Passage.Exit.Frame.Normal;
            float planeW = Vector3.Dot(clipNormal, node.Passage.Exit.Frame.Position) - ExitClipOffsetUnity;
            float camDist = Vector3.Dot(clipNormal, dest.Position) - planeW;
            if (camDist > -ClipCameraClearanceUnity + FrustumEpsilonUnity)
                planeW += camDist + ClipCameraClearanceUnity;
            node.View.ClipPlane = new(clipNormal, -planeW);
            SetVisibility(node.View.Features, node.Surfaces, dest.Position, aperturesReady);
        }
        SetVisibility(context.Rendering.Main, mainFrames, camera.Position, aperturesReady);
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
        foreach (var outline in mainOutlines)
        {
            context.Level.Objects.Remove(outline);
            context.Rendering.Main.UnlitObjects.Remove(outline.Id);
            context.Rendering.Main.NonShadowCasters.Remove(outline.Id);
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
