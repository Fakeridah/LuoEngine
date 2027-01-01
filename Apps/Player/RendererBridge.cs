using Luo.Engine;
using Luo.Rendering;

namespace LuoPlayer;

internal sealed class RendererBridge : IDisposable
{
    private readonly Renderer renderer;
    private readonly GpuParticleEmitRequest[] gpuParticleRequests=new GpuParticleEmitRequest[SceneGpuParticleStep.MaxRequests];
    private int width, height;
    private CameraState? temporalCamera;
    private long temporalHistoryRevision;
    private readonly Dictionary<string, (int Width, int Height, uint Id)> targets = new(StringComparer.Ordinal);
    private readonly Dictionary<string,(SceneVideoTexture Spec,string Path,VideoTexture Video)> videos = new(StringComparer.Ordinal);
    private ScenePostProcess? currentPost;
    private int? currentSamples;
    private int? currentShadowResolution;
    private int? currentRenderScalePercent;
    private SceneUpscalingMode? currentUpscaling;
    private bool? currentAnisotropicFiltering;
    private readonly Dictionary<string,int> currentTextureAnisotropy = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string,SceneTextureFilter> currentTextureFilters = new(StringComparer.OrdinalIgnoreCase);
    private SceneAmbientOcclusion? currentAo;
    private SceneSkybox? currentSkybox;
    private SceneImageBasedLighting? currentEnvironment;
    private SceneLocalLight[]? currentLights;
    public RendererBridge(IntPtr hwnd, int width, int height)
    {
        string shader = Environment.GetEnvironmentVariable("LUO_SHADER_PATH") ??
            Path.Combine(AppContext.BaseDirectory, "Shaders", "Lit.hlsl");
        renderer = new Renderer(hwnd, width, height, shader);
        this.width = width; this.height = height;
    }
    public bool VSync { get => renderer.VSync; set => renderer.VSync = value; }
    public void Resize(int width, int height)
    {
        if (this.width == width && this.height == height) return;
        renderer.Resize(width, height);
        this.width = width; this.height = height;
    }
    public float MeasureText(string text, float size, string? file, bool bold, string root) =>
        renderer.MeasureTextWidth(text, size, file == null ? null : Path.GetFullPath(Path.Combine(root, file)), bold: bold);
    public System.Numerics.Vector2 MeasureTextSize(string text, float size, string? file, string family, bool bold, string root) =>
        renderer.MeasureText(text, size, file == null ? null : Path.GetFullPath(Path.Combine(root, file)), family, bold);
    private void SyncTargets(IEnumerable<SceneRenderTarget> requested)
    {
        var desired = new Dictionary<string, SceneRenderTarget>(StringComparer.Ordinal);
        foreach (var target in requested)
        {
            if (string.IsNullOrWhiteSpace(target.Name) || target.Width <= 0 || target.Height <= 0 || !desired.TryAdd(target.Name, target))
                throw new InvalidDataException("Invalid or duplicate render target: " + target.Name);
        }
        foreach (string name in targets.Keys.ToArray())
        {
            var current = targets[name];
            if (!desired.TryGetValue(name, out var spec) || spec.Width != current.Width || spec.Height != current.Height)
            {
                renderer.DestroyTarget(current.Id); targets.Remove(name);
            }
        }
        foreach (var (name, spec) in desired)
        {
            if (targets.ContainsKey(name)) continue;
            uint id = renderer.CreateTarget(spec.Width, spec.Height);
            renderer.BindTarget(name, id);
            targets.Add(name, (spec.Width, spec.Height, id));
        }
    }
    private Dictionary<string,(SceneVideoTexture Spec,string Path)> VideoPlan(SceneRenderPlan plan,string root)
    {
        if (!double.IsFinite(plan.VideoTimeSeconds) || plan.VideoTimeSeconds<0)
            throw new InvalidDataException("Invalid video clock.");
        string basePath=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string prefix=basePath+Path.DirectorySeparatorChar;
        var names=plan.Targets.Select(t=>t.Name).ToHashSet(StringComparer.Ordinal);
        var result=new Dictionary<string,(SceneVideoTexture,string)>(StringComparer.Ordinal);
        foreach (var spec in plan.Videos)
        {
            if (string.IsNullOrWhiteSpace(spec.Name) || string.IsNullOrWhiteSpace(spec.Path) ||
                !double.IsFinite(spec.StartSeconds) || spec.StartSeconds<0 || !names.Add(spec.Name) || Path.IsPathRooted(spec.Path))
                throw new InvalidDataException("Invalid or duplicate video: "+spec.Name);
            string path=Path.GetFullPath(Path.Combine(basePath,spec.Path));
            if (!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Video path leaves project: "+spec.Path);
            result.Add(spec.Name,(spec,path));
        }
        return result;
    }
    private void PruneVideos(Dictionary<string,(SceneVideoTexture Spec,string Path)> desired)
    {
        foreach (string name in videos.Keys.ToArray())
        {
            var current=videos[name];
            if (!desired.TryGetValue(name,out var next) || current.Spec!=next.Spec ||
                !string.Equals(current.Path,next.Path,StringComparison.OrdinalIgnoreCase))
            {
                current.Video.Dispose(); videos.Remove(name);
            }
        }
    }
    private void SyncVideos(Dictionary<string,(SceneVideoTexture Spec,string Path)> desired,double time)
    {
        foreach (var (name,entry) in desired)
        {
            if (!videos.TryGetValue(name,out var current))
            {
                current=(entry.Spec,entry.Path,renderer.OpenVideo(name,entry.Path,entry.Spec.Loop));
                videos.Add(name,current);
            }
            double elapsed=Math.Max(0,time-entry.Spec.StartSeconds);
            if(entry.Spec.NonBlocking) current.Video.UpdateAvailable(elapsed);
            else current.Video.Update(elapsed);
        }
    }
    private void Post(ScenePostProcess? settings)
    {
        if (currentPost == settings) return;
        renderer.SetPostProcess(settings is { } p
            ? new PostSettings(p.Exposure, p.BloomIntensity, p.BloomThreshold, p.Vignette, p.ToneMapping,
                (BloomFilter)p.BloomFilter, p.FastApproximateAntialiasing, p.Dithering,p.BloomScatter)
            : null);
        if (settings is { Antialiasing: { } mode }) renderer.SetAntialiasingMode((int)mode);
        currentPost = settings;
    }
    private void Quality(SceneRenderPlan plan, string root)
    {
        if (currentSamples != plan.Samples) { renderer.SetSamples(plan.Samples); currentSamples = plan.Samples; }
        if (currentShadowResolution != plan.ShadowResolution)
        {
            renderer.SetShadowResolution(plan.ShadowResolution);
            currentShadowResolution = plan.ShadowResolution;
        }
        if (currentRenderScalePercent != plan.RenderScalePercent)
        {
            renderer.SetRenderScale(plan.RenderScalePercent);
            currentRenderScalePercent = plan.RenderScalePercent;
        }
        if (currentUpscaling != plan.Upscaling)
        {
            renderer.SetUpscalingMode((int)plan.Upscaling);
            currentUpscaling = plan.Upscaling;
        }
        if (currentAnisotropicFiltering != plan.AnisotropicFiltering)
        {
            renderer.SetMaterialAnisotropy(plan.AnisotropicFiltering ? 16 : 1);
            currentAnisotropicFiltering = plan.AnisotropicFiltering;
        }
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (texture, level) in plan.TextureAnisotropy)
        {
            string path = Path.GetFullPath(Path.Combine(root, texture));
            wanted.Add(path);
            if (!currentTextureAnisotropy.TryGetValue(path, out int previous) || previous != level)
            {
                renderer.SetTextureAnisotropy(path, level);
                currentTextureAnisotropy[path] = level;
            }
        }
        foreach (string path in currentTextureAnisotropy.Keys.Where(p => !wanted.Contains(p)).ToArray())
        {
            renderer.SetTextureAnisotropy(path, 1);
            currentTextureAnisotropy.Remove(path);
        }
        var wantedFilters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (texture, filter) in plan.TextureFilters)
        {
            string path = Path.GetFullPath(Path.Combine(root, texture));
            wantedFilters.Add(path);
            if (!currentTextureFilters.TryGetValue(path, out var previous) || previous != filter)
            {
                renderer.SetTextureFilter(path, (TextureFilterMode)filter);
                currentTextureFilters[path] = filter;
            }
        }
        foreach (string path in currentTextureFilters.Keys.Where(p => !wantedFilters.Contains(p)).ToArray())
        {
            renderer.SetTextureFilter(path, TextureFilterMode.Trilinear);
            currentTextureFilters.Remove(path);
        }
        if (currentAo != plan.AmbientOcclusion)
        {
            renderer.SetAmbientOcclusion(plan.AmbientOcclusion is { } ao
                ? new AmbientOcclusionSettings(ao.Radius, ao.Intensity, ao.Bias, ao.Samples) : null);
            currentAo = plan.AmbientOcclusion;
        }
        if (currentSkybox != plan.Skybox)
        {
            renderer.SetSkybox(plan.Skybox?.Texture, plan.Skybox?.RotationDegrees ?? 0,
                plan.Skybox?.Exposure ?? 0, plan.Skybox?.Tint, root);
            currentSkybox = plan.Skybox;
        }
        
        if (currentEnvironment != plan.ImageBasedLighting)
        {
            renderer.SetImageBasedLighting(plan.ImageBasedLighting?.Texture, plan.ImageBasedLighting?.RotationDegrees ?? 0,
                plan.ImageBasedLighting?.Intensity ?? 1, plan.ImageBasedLighting?.Tint, root);
            currentEnvironment = plan.ImageBasedLighting;
        }
        SceneLocalLight[] lights = plan.LocalLights.ToArray();
        if (currentLights is null || !currentLights.AsSpan().SequenceEqual(lights))
        {
            renderer.SetLocalLights(lights.Select(l => new LocalLight(l.Position, l.Range, l.Color, l.Intensity,
                l.Direction, l.CosOuter, l.CosInner, (LocalLightKind)l.Kind)).ToArray());
            currentLights = lights;
        }
    }
    private static RenderOptions Options(SceneRenderFeatures features,IReadOnlyList<SceneGpuParticleDraw> gpuParticleDraws,
        bool matchMainViewportAspect=false, float? orthographicSize=null, float timeSeconds=0) => new()
    {
        MatchMainViewportAspect=matchMainViewportAspect,
        DisableOcclusionCulling=features.DisableOcclusionCulling,
        TimeSeconds=timeSeconds,
        OrthographicSize=orthographicSize,
        AmbientProbe=features.AmbientProbe,
        CameraBackground=features.CameraBackground is { } b
            ? new CameraBackground(b.Texture,b.Opacity,b.Rect,b.Uv,(CameraBackgroundFit)b.Fit,b.SourceSize) : null,
        SurfaceEffects=features.SurfaceEffects.ToDictionary(p=>p.Key,p=>new SurfaceEffect(
            (SurfaceEffectKind)p.Value.Kind,p.Value.TimeSeconds,p.Value.TextureScaleOffset)),
        ScreenSprites=features.ScreenSprites.Select(s=>new ScreenSprite(s.Rect,s.Color,s.Texture,s.Uv,s.DesignSize,s.CornerOpacity,s.FadeOutsideDesign,s.ClipRect,s.Slice,s.Mipmapped,s.RotationDegrees)).ToArray(),
        ScreenTexts=features.ScreenTexts.Select(t=>new ScreenText(t.Text,t.Rect,t.Color,t.FontSize,t.FontFile,t.FontFamily,t.Bold,(ScreenTextAlign)t.Horizontal,(ScreenTextAlign)t.Vertical,t.DesignSize,t.BaselineOffsetEm,(ScreenTextLayout)t.Layout,t.ClipRect) { AlignToPixels=t.AlignToPixels }).ToArray(),
        SceneParticleBatches=features.ParticleBatches,
        GpuParticleDraws=gpuParticleDraws,
        UnlitObjects = features.UnlitObjects, NonShadowCasters = features.NonShadowCasters,
        ShowColliders = Environment.GetEnvironmentVariable("LUO_COLLIDER_DEBUG") == "1",
        DebugLines = features.DebugLines.Count > 0
            ? features.DebugLines.Select(l => (l.A, l.B)).ToArray()
            : null,
        Decals = features.Decals.Select(d => new ProjectedDecal(d.WorldToLocal, d.Color, d.Texture)).ToArray(),
        Overlays = features.Overlays.Select(o => new OverlayObject(o.Object, o.Camera, o.Unlit, o.Camera.OrthographicSize)).ToArray()
    };
    private static LevelData Filter(LevelData level, SceneRenderFeatures features, bool suppressAmbient = false)
    {
        if (features.HiddenObjects.Count == 0 && !suppressAmbient) return level;
        return new LevelData
        {
            Id = level.Id, Name = level.Name, SpawnPosition = level.SpawnPosition, SpawnRotation = level.SpawnRotation,
            Ambient = suppressAmbient ? System.Numerics.Vector3.Zero : level.Ambient, LightDirection = level.LightDirection, LightColor = level.LightColor,
            LightIntensity = level.LightIntensity, ClearColor = level.ClearColor,
            PortalOverlapColor = level.PortalOverlapColor, PortalOverlapFlags = level.PortalOverlapFlags,
            Objects = level.Objects.Where(o => !features.HiddenObjects.Contains(o.Id)).ToList()
        };
    }
    public void Render(GameContext context, string root)
    {
        var plan = context.Rendering;
        while(plan.GpuParticleSteps.TryDequeue(out var step))
        {
            foreach(var definition in step.Definitions)
                renderer.ConfigureGpuParticleEmitter(definition.EmitterId,definition.Settings,
                    definition.EmitterTransform,definition.SimulationPaused,definition.ClearParticles);
            var requests=step.Requests;
            for(int i=0;i<requests.Length;i++)
            {
                var r=requests[i];
                gpuParticleRequests[i]=new GpuParticleEmitRequest(r.Position,r.Size,r.Velocity,r.Lifetime,
                    r.Color,r.Count,r.EmitterId,r.SizeY,r.Seed,r.RotationRadians,r.AngularSpeedRadians,
                    r.ShapeRotation,r.IndexOffset);
            }
            if(requests.Length>0) renderer.EmitGpuParticles(gpuParticleRequests.AsSpan(0,requests.Length));
            renderer.StepGpuParticles(step.DeltaTime,System.Numerics.Vector3.Zero,0);
        }
        var desired=VideoPlan(plan,root);
        PruneVideos(desired);
        SyncTargets(plan.Targets);
        SyncVideos(desired,plan.VideoTimeSeconds);
        Quality(plan, root);
        foreach (var view in plan.Views)
        {
            if (!view.Enabled) continue;
            if (!targets.TryGetValue(view.Target, out var target))
                throw new InvalidDataException("Unknown render target: " + view.Target);
            if (view.Level is { } diagnosticLevel &&
                (diagnosticLevel.PortalOverlapFlags & 0x80000000u) != 0 &&
                Environment.GetEnvironmentVariable("LUO_PORTAL_OVERLAP_DIAGNOSTICS") is not null)
                Console.WriteLine($"PortalOverlapTarget name={view.Target} id={target.Id} camera={view.Camera.Position} clip={view.ClipPlane}");
            // Unity RecursivePortalCamera.cs:992-999: blit the previous complete
            // image to the fallback before the terminal view samples it.
            if (!string.IsNullOrEmpty(view.SnapshotTarget))
            {
                if (!targets.TryGetValue(view.SnapshotTarget, out var snapshot))
                    throw new InvalidDataException("Unknown snapshot target: " + view.SnapshotTarget);
                renderer.CopyTarget(target.Id, snapshot.Id);
            }
            Post(view.PostProcess);
            var sourceLevel = view.Level ?? context.Level;
            renderer.RenderView(Filter(sourceLevel, view.Features, plan.ImageBasedLighting is { PreserveSceneAmbient: false }), view.Camera, root,
                target.Id, view.ClipPlane, Options(view.Features,plan.GpuParticleDraws,view.MatchMainViewportAspect,
                    view.Camera.OrthographicSize,plan.TimeSeconds), sourceLevel);
        }
        Post(plan.PostProcess);
        if (temporalCamera != null && (!ReferenceEquals(temporalCamera, context.Camera) ||
            temporalHistoryRevision != context.Camera.TemporalHistoryRevision))
            renderer.ResetTemporalHistory(0);
        renderer.RenderView(Filter(context.Level, plan.Main, plan.ImageBasedLighting is { PreserveSceneAmbient: false }), context.Camera,
            root, 0, plan.MainClipPlane, Options(plan.Main,plan.GpuParticleDraws,
                orthographicSize:context.Camera.OrthographicSize,timeSeconds:plan.TimeSeconds), context.Level);
        temporalCamera = context.Camera;
        temporalHistoryRevision = context.Camera.TemporalHistoryRevision;
        context.FrameCaptures.Process(renderer.ReadMainFrame,context.Log);
        renderer.Present();
    }
    public void Dispose() => renderer.Dispose();
}


