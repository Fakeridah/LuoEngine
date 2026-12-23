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
    private readonly List<Node> nodes = [];
    private readonly List<SceneObject> mainSurfaces = [];
    private readonly List<(uint Id, PortalFrame Frame)> mainFrames = [];
    private readonly uint[] markers;
    private readonly SceneObject[] worldObjects;
    private readonly Dictionary<uint, uint> surfaceIds = new();
    private readonly int width, height;
    private bool disposed;

    public PortalViews(GameContext context, PortalNetwork network, int depth = 2,
        int width = 960, int height = 540, int maxViews = 24)
    {
        if (depth < 1 || depth > 4 || width < 1 || height < 1 || maxViews < 1)
            throw new ArgumentOutOfRangeException(nameof(depth));
        this.context = context; this.width = width; this.height = height;
        var passages = network.Passages;
        markers = passages.Select(p => p.Entry.Id).ToArray();
        worldObjects = context.Level.Objects.Where(o => !markers.Contains(o.Id)).ToArray();
        if (passages.Count == 0) return;
        if (passages.Count > maxViews) throw new InvalidDataException("Portal view budget exceeded.");
        long total = passages.Count;
        int actualDepth = 1;
        long row = passages.Count;
        while (actualDepth < depth && row <= maxViews / passages.Count &&
            total + row * passages.Count <= maxViews)
        { row *= passages.Count; total += row; actualDepth++; }

        var used = context.Level.Objects.Select(o => o.Id).ToHashSet();
        uint next = uint.MaxValue;
        foreach (var passage in passages)
        {
            while (used.Contains(next) && next > 0) next--;
            if (next == 0) throw new InvalidDataException("No portal surface IDs available.");
            surfaceIds.Add(passage.Entry.Id, next);
            used.Add(next--);
        }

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
                string? texture = remaining > 1
                    ? BuildView(node, child, path + "." + child.Entry.Id, remaining - 1) : null;
                var surface = MakeSurface(child.Entry, texture);
                objects.Add(surface); frames.Add((surface.Id, child.Entry.Frame));
                view.Features.UnlitObjects.Add(surface.Id);
                view.Features.NonShadowCasters.Add(surface.Id);
            }
            view.Level = CopyLevel(context.Level, objects);
            Vector3 n = passage.Exit.Frame.Normal;
            view.ClipPlane = new(n, -Vector3.Dot(n, passage.Exit.Frame.Position) - .001f);
            context.Rendering.Targets.Add(new(target, width, height));
            // Children are submitted first so their textures are ready for this view.
            context.Rendering.Views.Add(view);
            return target;
        }

        foreach (var passage in passages)
        {
            string target = BuildView(null, passage, passage.Entry.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), actualDepth);
            var surface = MakeSurface(passage.Entry, target);
            mainSurfaces.Add(surface); mainFrames.Add((surface.Id, passage.Entry.Frame));
            context.Level.Objects.Add(surface);
            context.Rendering.Main.UnlitObjects.Add(surface.Id);
            context.Rendering.Main.NonShadowCasters.Add(surface.Id);
        }
        foreach (uint marker in markers) context.Rendering.Main.HiddenObjects.Add(marker);
        Update(context.Camera);
    }

    private static Vector4 PortalSurfaceTint(uint portalId, string? texture)
    {
        if (texture != null) return Vector4.One;
        return portalId switch
        {
            90_001 => new(.2f, .45f, 1f, 1),
            90_002 => new(1f, .5f, .12f, 1),
            _ => new(.015f, .02f, .03f, 1)
        };
    }

    private SceneObject MakeSurface(PortalSide side, string? texture)
    {
        var frame = side.Frame;
        var surface = new SceneObject
        {
            Id = surfaceIds[side.Id], Name = "Portal surface " + side.Id,
            Position = frame.Position + frame.Normal * .002f, Rotation = frame.Rotation,
            Scale = new(frame.HalfSize.X * 2, frame.HalfSize.Y * 2, .002f),
            Mesh = "cube", Visible = true,
            Material = new LitMaterial
            {
                BaseColor = PortalSurfaceTint(side.Id, texture),
                BaseTexture = texture ?? "", DoubleSided = true
            }
        };
        if (texture != null) surface.Properties["baseTextureProjection"] = "screen";
        return surface;
    }

    private static LevelData CopyLevel(LevelData source, List<SceneObject> objects) => new()
    {
        Id = source.Id, Name = source.Name, SpawnPosition = source.SpawnPosition,
        SpawnRotation = source.SpawnRotation, Ambient = source.Ambient,
        LightDirection = source.LightDirection, LightColor = source.LightColor,
        LightIntensity = source.LightIntensity, ClearColor = source.ClearColor, Objects = objects
    };

    private static void SetVisibility(SceneRenderFeatures features, List<(uint Id, PortalFrame Frame)> surfaces,
        Vector3 cameraPosition)
    {
        foreach (var (id, frame) in surfaces)
        {
            if (frame.SignedDistance(cameraPosition) > .0001f) features.HiddenObjects.Remove(id);
            else features.HiddenObjects.Add(id);
        }
    }

    public void Update(CameraState camera)
    {
        if (disposed) return;
        // Nodes are created in parent-first order, independently of submission order.
        foreach (var node in nodes)
        {
            var source = node.Parent?.View.Camera ?? camera;
            var dest = node.View.Camera;
            dest.Position = node.Passage.Link.MapPoint(source.Position);
            dest.Rotation = node.Passage.Link.MapRotation(source.Rotation);
            dest.VerticalFov = source.VerticalFov; dest.Near = source.Near; dest.Far = source.Far;
            SetVisibility(node.View.Features, node.Surfaces, dest.Position);
        }
        SetVisibility(context.Rendering.Main, mainFrames, camera.Position);
    }

    public void CollectPlacementIgnores(ISet<uint> entities)
    {
        foreach (uint id in surfaceIds.Values) entities.Add(id);
        foreach (uint marker in markers) entities.Add(marker);
        foreach (var surface in mainSurfaces) entities.Add(surface.Id);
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
        foreach (var surface in mainSurfaces)
        {
            context.Level.Objects.Remove(surface);
            context.Rendering.Main.UnlitObjects.Remove(surface.Id);
            context.Rendering.Main.NonShadowCasters.Remove(surface.Id);
            context.Rendering.Main.HiddenObjects.Remove(surface.Id);
        }
        foreach (uint marker in markers) context.Rendering.Main.HiddenObjects.Remove(marker);
    }
}
