using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Luo.Engine;

public enum ParticleEmitterInput { Rate=0, LineSegments=1, LineEnds=2, Impacts=3, Trail=4, LineMarkers=5 }
public enum ParticleParameterTarget { RatePerSecond=0, SpeedMin=1, SpeedMax=2, SizeX=3, SizeY=4,
    ColorR=5, ColorG=6, ColorB=7, ColorA=8, GravityX=9, GravityY=10, GravityZ=11 }
public enum ParticleEffectEventAction { EmitBurst=0, Play=1, Stop=2, Pause=3, Resume=4, Restart=5 }
public sealed record ParticleParameterAsset(string Name,string Emitter,ParticleParameterTarget Target,float Default,float Min,float Max);
public sealed record ParticleEffectEvent(string Name,ParticleEffectEventAction Action,string? Emitter=null,uint Count=0);

public sealed record ParticleEffectAsset
{
    public string Name { get; init; }="";
    public int MaxInstances { get; init; }=16;
    public ParticleEmitterAsset[] Emitters { get; set; }=[];
    public ParticleParameterAsset[] Parameters { get; set; }=[];
    public ParticleEffectEvent[] Events { get; set; }=[];
    public string? SourceContract { get; init; }
    public JsonElement[] SourceParameters { get; set; }=[];
    public string[] CompatibilityNotes { get; set; }=[];

    public static ParticleEffectAsset Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        using var stream=File.OpenRead(path);
        return Load(stream);
    }
    public static ParticleEffectAsset Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var asset=JsonSerializer.Deserialize<ParticleEffectAsset>(stream,LuoJson.Options)
            ?? throw new InvalidDataException("Empty particle effect asset.");
        asset.NormalizeArrays();
        asset.Validate(); return asset;
    }
    private void NormalizeArrays()
    {
        Emitters ??= [];
        Parameters ??= [];
        Events ??= [];
        SourceParameters ??= [];
        CompatibilityNotes ??= [];
        foreach(var emitter in Emitters)
        {
            if(emitter is null) continue;
            if(string.IsNullOrWhiteSpace(emitter.Name)) emitter.Name="Emitter";
            emitter.Bursts ??= [];
            emitter.AdditionalOutputs ??= [];
            emitter.AlphaAnimationOverEffectTime ??= [];
            emitter.SizeOverLife ??= [new(0,1),new(1,1)];
            emitter.ShapePositionCurve ??= [new(0,1),new(1,1)];
            emitter.ShapeRotationCurve ??= [new(0,0),new(1,0)];
            emitter.OrbitDistanceCurve ??= [new(0,0),new(1,0)];
            emitter.ColorOverLife ??= [new(0,Vector4.One),new(1,Vector4.One)];
            emitter.AlphaOverLife ??= [];
            emitter.ColorMultiplyOverLife ??= [new(0,Vector4.One),new(1,Vector4.One)];
            emitter.AlphaMultiplyOverLife ??= [];
            emitter.ForceFields ??= [];
            // NativeAOT source-generated JSON sets omitted value properties to
            // default(T) instead of the C# property initializers. Restore the
            // documented defaults for fields whose zero value fails validation.
            if(emitter.DurationSeconds<=0) emitter.DurationSeconds=1;
            if(emitter.ShapeCurveIndexDivisor<=0) emitter.ShapeCurveIndexDivisor=1;
            if(emitter.ShapeRotationCurveInputMax<=0) emitter.ShapeRotationCurveInputMax=1;
            if(emitter.CameraFadeVisibleDistance<=0) emitter.CameraFadeVisibleDistance=1;
            if(emitter.AlphaPower<=0) emitter.AlphaPower=1;
            if(emitter.AlphaScale<=0) emitter.AlphaScale=1;
            if(emitter.PortalRadius<=0) emitter.PortalRadius=1;
            if(emitter.PortalDepthFadeDistance<=0) emitter.PortalDepthFadeDistance=3;
            if(emitter.TurbulenceFrequency<=0) emitter.TurbulenceFrequency=1;
            if(emitter.TurbulenceOctaves<1) emitter.TurbulenceOctaves=1;
            if(emitter.TurbulenceLacunarity<=0) emitter.TurbulenceLacunarity=2;
            if(emitter.SubEmitterTime<=0) emitter.SubEmitterTime=1;
            if(emitter.CollisionBounce<=0) emitter.CollisionBounce=1;
            if(emitter.ShapeScale==Vector3.Zero) emitter.ShapeScale=Vector3.One;
            if(emitter.InputCount==0) emitter.InputCount=1;
            if(emitter.AtlasColumns<1) emitter.AtlasColumns=1;
            if(emitter.AtlasRows<1) emitter.AtlasRows=1;
            if(emitter.LineWidth<=0) emitter.LineWidth=0.07f;
            if(emitter.LineMarkerSize<=0) emitter.LineMarkerSize=0.18f;
            if(emitter.LineSubdivisions<1) emitter.LineSubdivisions=8;
            if(emitter.TrailLifetimeSeconds<=0) emitter.TrailLifetimeSeconds=0.5f;
            if(emitter.TrailWidth<=0) emitter.TrailWidth=0.05f;
            if(emitter.StartSize.X<=0 || emitter.StartSize.Y<=0) emitter.StartSize=Vector2.One;
            if(emitter.ShapeGridCounts==Vector3.Zero) emitter.ShapeGridCounts=Vector3.One;
        }
    }
    public ParticleEffectAsset Validate()
    {
        if(string.IsNullOrWhiteSpace(Name)) throw new InvalidDataException("Invalid particle effect asset header: missing Name.");
        if(MaxInstances<1 || MaxInstances>128) throw new InvalidDataException($"Invalid particle effect asset header: MaxInstances={MaxInstances} in '{Name}'.");
        if(Emitters is null || Emitters.Length<1 || Emitters.Length>32 || Emitters.Any(e=>e is null))
            throw new InvalidDataException($"Invalid particle effect asset header: Emitters in '{Name}'.");
        if(Parameters is null || Parameters.Length>128 || Parameters.Any(p=>p is null))
            throw new InvalidDataException($"Invalid particle effect asset header: Parameters in '{Name}'.");
        if(Events is null || Events.Length>128 || Events.Any(e=>e is null))
            throw new InvalidDataException($"Invalid particle effect asset header: Events in '{Name}'.");
        if(SourceParameters is null || CompatibilityNotes is null)
            throw new InvalidDataException($"Invalid particle effect asset header: SourceParameters={SourceParameters is not null}, CompatibilityNotes={CompatibilityNotes is not null} in '{Name}'.");
        var byName=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<Emitters.Length;i++)
            if(string.IsNullOrWhiteSpace(Emitters[i].Name) || !byName.TryAdd(Emitters[i].Name,i))
                throw new InvalidDataException("Particle emitter names must be nonempty and unique.");
        for(int i=0;i<Emitters.Length;i++)
        {
            var emitter=Emitters[i];
            if(emitter.Bursts is null || emitter.AdditionalOutputs is null || emitter.AdditionalOutputs.Length>4 ||
               emitter.AdditionalOutputs.Any(o=>o is null || string.IsNullOrWhiteSpace(o.Name) ||
                   (o.Blend.HasValue && !Enum.IsDefined(o.Blend.Value)) ||
                   (o.Output.HasValue && !Enum.IsDefined(o.Output.Value)) ||
                   (o.Sorting.HasValue && (!Enum.IsDefined(o.Sorting.Value.Mode) ||
                    (o.Sorting.Value.Enabled && o.Sorting.Value.Mode==SceneParticleSortMode.Custom))) ||
                   (o.MeshPrimitive.HasValue && !Enum.IsDefined(o.MeshPrimitive.Value)) ||
                   (o.PlanarPrimitive.HasValue && !Enum.IsDefined(o.PlanarPrimitive.Value)) ||
                   (o.PlanarCropFactor.HasValue && (!float.IsFinite(o.PlanarCropFactor.Value) ||
                    o.PlanarCropFactor.Value<0 || o.PlanarCropFactor.Value>1)) ||
                   (o.NormalBendingFactor.HasValue && (!float.IsFinite(o.NormalBendingFactor.Value) ||
                    o.NormalBendingFactor.Value<0 || o.NormalBendingFactor.Value>1)) ||
                   (o.LineTargetOffset.HasValue &&
                    (!float.IsFinite(o.LineTargetOffset.Value.X) || !float.IsFinite(o.LineTargetOffset.Value.Y) ||
                     !float.IsFinite(o.LineTargetOffset.Value.Z))) ||
                   (o.OutputColor.HasValue &&
                    (!float.IsFinite(o.OutputColor.Value.X) || !float.IsFinite(o.OutputColor.Value.Y) ||
                     !float.IsFinite(o.OutputColor.Value.Z))) ||
                   (o.SizeScale.HasValue && (!float.IsFinite(o.SizeScale.Value) || o.SizeScale.Value<=0)) ||
                   (o.AlphaClipThreshold.HasValue &&
                    (!float.IsFinite(o.AlphaClipThreshold.Value) || o.AlphaClipThreshold.Value<0 || o.AlphaClipThreshold.Value>1)) ||
                   !ParticleOutputAlphaCurve.Valid(o.AlphaAnimationOverEffectTime,o.AlphaAnimationPeriodSeconds)) ||
               !Enum.IsDefined(emitter.Sorting.Mode) ||
               (emitter.Sorting.Enabled && emitter.Sorting.Mode==SceneParticleSortMode.Custom) ||
               !ParticleOutputAlphaCurve.Valid(emitter.AlphaAnimationOverEffectTime,emitter.AlphaAnimationPeriodSeconds) ||
               emitter.SizeOverLife is null || emitter.ColorOverLife is null ||
               emitter.AlphaOverLife is null || emitter.ColorMultiplyOverLife is null ||
               emitter.AlphaMultiplyOverLife is null || emitter.ForceFields is null)
                throw new InvalidDataException("Particle emitter arrays must be present.");
            for(int burstIndex=1;burstIndex<emitter.Bursts.Length;burstIndex++)
            {
                var burst=emitter.Bursts[burstIndex];
                int insertAt=burstIndex;
                while(insertAt>0 && burst.TimeSeconds.CompareTo(emitter.Bursts[insertAt-1].TimeSeconds)<0)
                {
                    emitter.Bursts[insertAt]=emitter.Bursts[insertAt-1];
                    insertAt--;
                }
                emitter.Bursts[insertAt]=burst;
            }
            if(!emitter.DurationRangeSeconds.Valid ||
               ((emitter.DurationRangeSeconds.Min!=0 || emitter.DurationRangeSeconds.Max!=0) &&
                emitter.DurationRangeSeconds.Min<=0))
                throw new InvalidDataException("Particle duration range must be positive or disabled.");
            if(emitter.SubEmitter is { } child && !byName.ContainsKey(child))
                throw new InvalidDataException($"Unknown child emitter '{child}' in '{Name}'.");
            if(emitter.SubEmitterTrigger is SceneParticleSubEmitterTrigger.OverTime or SceneParticleSubEmitterTrigger.OverDistance)
            {
                float rate=emitter.SubEmitterTrigger==SceneParticleSubEmitterTrigger.OverTime
                    ? emitter.SubEmitterRatePerSecond : emitter.SubEmitterRatePerUnit;
                if(emitter.SubEmitter is null || !float.IsFinite(rate) || rate<=0 || rate>100000)
                    throw new InvalidDataException("Rate-driven particle events require a child emitter and a positive finite rate.");
            }
            if(!Enum.IsDefined(emitter.Input) || !Enum.IsDefined(emitter.PlanarPrimitive) ||
               !float.IsFinite(emitter.PlanarCropFactor) || emitter.PlanarCropFactor<0 || emitter.PlanarCropFactor>1 ||
               !float.IsFinite(emitter.NormalBendingFactor) || emitter.NormalBendingFactor<0 || emitter.NormalBendingFactor>1)
                throw new InvalidDataException("Invalid particle emitter input or planar output primitive.");
            if((emitter.Input is ParticleEmitterInput.LineSegments or ParticleEmitterInput.LineEnds or ParticleEmitterInput.Impacts or ParticleEmitterInput.Trail) &&
               (!float.IsFinite(emitter.LineWidth) || emitter.LineWidth<=0 ||
                !float.IsFinite(emitter.LineMarkerSize) || emitter.LineMarkerSize<=0 ||
                emitter.LineSubdivisions<1 || emitter.LineSubdivisions>64 || emitter.Space!=SceneParticleSpace.World ||
                !Enum.IsDefined(emitter.Output)))
                throw new InvalidDataException($"Invalid line particle settings in '{Name}/{emitter.Name}': width={emitter.LineWidth}, marker={emitter.LineMarkerSize}, subdivs={emitter.LineSubdivisions}, space={emitter.Space}, output={emitter.Output}.");
            if((emitter.Input is ParticleEmitterInput.LineSegments or ParticleEmitterInput.LineEnds or ParticleEmitterInput.Trail) &&
               (emitter.UseSpeedRange || emitter.UseLifetimeRange))
                throw new InvalidDataException("Ribbon emitters must use zero velocity and one-step lifetimes.");
            if(emitter.Input==ParticleEmitterInput.Trail &&
               (!float.IsFinite(emitter.TrailLifetimeSeconds) || emitter.TrailLifetimeSeconds<=0 ||
                !float.IsFinite(emitter.TrailWidth) || emitter.TrailWidth<=0))
                throw new InvalidDataException("Invalid particle trail settings.");
            if(emitter.MaterialMode==SceneParticleMaterialMode.PortalDistortion &&
               (emitter.Output!=SceneParticleOutput.Mesh || string.IsNullOrWhiteSpace(emitter.NoiseTexture)))
                throw new InvalidDataException("Portal distortion emitters require mesh output and a noise texture.");
            if(emitter.OutputColor is { } outputColor &&
               (!float.IsFinite(outputColor.X) || !float.IsFinite(outputColor.Y) || !float.IsFinite(outputColor.Z)))
                throw new InvalidDataException("Particle output color must contain finite RGB values.");
            if(!float.IsFinite(emitter.EmitterRotationDegrees.X) || !float.IsFinite(emitter.EmitterRotationDegrees.Y) ||
               !float.IsFinite(emitter.EmitterRotationDegrees.Z) || !float.IsFinite(emitter.EmitterScale.X) ||
               !float.IsFinite(emitter.EmitterScale.Y) || !float.IsFinite(emitter.EmitterScale.Z))
                throw new InvalidDataException("Particle emitter transform must contain finite rotation and scale values.");
            if(emitter.Input==ParticleEmitterInput.Impacts && emitter.InputCount==0)
                throw new InvalidDataException("Impact emitter count must be positive.");
            emitter.BakedAlphaAnimation=ParticleOutputAlphaCurve.Bake(emitter.AlphaAnimationOverEffectTime,
                emitter.AlphaAnimationStep);
            foreach(var output in emitter.AdditionalOutputs)
                output.BakedAlphaAnimation=output.AlphaAnimationOverEffectTime is { Length: >0 } curve
                    ? ParticleOutputAlphaCurve.Bake(curve,output.AlphaAnimationStep??emitter.AlphaAnimationStep)
                    : null;
            var settings=emitter.ToSettings(emitter.SubEmitter is null ? null : 0u);
            try
            {
                _=new SceneParticleEmitter(settings);
            }
            catch(ArgumentException ex)
            {
                throw new InvalidDataException($"Invalid particle effect '{Name}', emitter '{emitter.Name}' " +
                    $"(duration={settings.DurationSeconds}, rate={settings.RatePerSecond}, max={settings.MaxParticles}, " +
                    $"life={settings.LifetimeSeconds}, speed={settings.Speed}, startSize={settings.StartSize}, " +
                    $"velocity={settings.InitialVelocity}/{settings.InitialVelocityRange}, rotation={settings.RotationRadians}/{settings.AngularSpeedRadians}, " +
                    $"divergence={settings.VelocityDivergenceRadians}, startRange={settings.StartSizeRange}, color={settings.StartColor}, " +
                    $"shape={settings.Shape}, extents={settings.ShapeExtents}, grid={settings.ShapeGridCounts}, " +
                    $"curves={settings.ShapeCurveIndexDivisor}/{settings.ShapeRotationCurveInputMax}, " +
                    $"rotation={settings.ShapeRotationScale}/{settings.ShapeRotationAxis}, orbit={settings.OrbitAngularSpeedRadians}/{settings.OrbitDistanceCurveMax}/{settings.OrbitAxis}, " +
                    $"fade={settings.CameraFadeFadedDistance}/{settings.CameraFadeVisibleDistance}, " +
                    $"sub={settings.SubEmitterTrigger}/{settings.SubEmitterTime}, collision={settings.CollisionBounce}, " +
                    $"forces={settings.ForceFields.Count}, drag={settings.Drag}, turbulence={settings.TurbulenceIntensity}/{settings.TurbulenceFrequency}, " +
                    $"atlas={settings.AtlasColumns}x{settings.AtlasRows}/{settings.FlipbookInitialFrameRange}, " +
                    $"crop={settings.PlanarCropFactor}, softFade={settings.SoftParticleFadeDistance}, " +
                    $"blend={settings.Blend}, output={settings.Output}, material={settings.MaterialMode}, " +
                    $"transform={settings.EmitterTransform}): {ex.Message}",ex);
            }
        }
        var parameterNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var parameter in Parameters)
        {
            if(string.IsNullOrWhiteSpace(parameter.Name) || !parameterNames.Add(parameter.Name) ||
               string.IsNullOrWhiteSpace(parameter.Emitter) || !byName.ContainsKey(parameter.Emitter) || !Enum.IsDefined(parameter.Target) ||
               !float.IsFinite(parameter.Default) || !float.IsFinite(parameter.Min) || !float.IsFinite(parameter.Max) ||
               parameter.Min>parameter.Default || parameter.Default>parameter.Max)
                throw new InvalidDataException("Invalid particle parameter binding.");
            var emitter=Emitters[byName[parameter.Emitter]];
            bool invalidRange=parameter.Target switch
            {
                ParticleParameterTarget.RatePerSecond => parameter.Min<0 || parameter.Max>100000,
                ParticleParameterTarget.SizeX or ParticleParameterTarget.SizeY => parameter.Min<=0,
                ParticleParameterTarget.ColorA => parameter.Min<0 || parameter.Max>1,
                ParticleParameterTarget.SpeedMin => parameter.Max>emitter.Speed.Max,
                ParticleParameterTarget.SpeedMax => parameter.Min<emitter.Speed.Min,
                _ => false
            };
            if(invalidRange) throw new InvalidDataException("Particle parameter range violates its emitter contract.");
        }
        var eventNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var evt in Events)
            if(string.IsNullOrWhiteSpace(evt.Name) || !eventNames.Add(evt.Name) || !Enum.IsDefined(evt.Action) ||
               (evt.Action==ParticleEffectEventAction.EmitBurst &&
                (evt.Emitter is null || !byName.ContainsKey(evt.Emitter) || evt.Count==0 || evt.Count>262144)))
                throw new InvalidDataException("Invalid particle event binding.");
        var state=new byte[Emitters.Length]; var childLifetimes=new float[Emitters.Length];
        float Visit(int i)
        {
            if(state[i]==1) throw new InvalidDataException("Particle sub-emitter references must be acyclic.");
            if(state[i]==2) return EmitterLifetime(Emitters[i])+childLifetimes[i];
            state[i]=1;
            float child=Emitters[i].SubEmitter is { } name ? Visit(byName[name]) : 0;
            childLifetimes[i]=child; state[i]=2; return EmitterLifetime(Emitters[i])+child;
        }
        for(int i=0;i<Emitters.Length;i++) _=Visit(i);
        return this;
    }
    private static float EmitterLifetime(ParticleEmitterAsset emitter)=>
        emitter.Input==ParticleEmitterInput.Trail
            ? emitter.TrailLifetimeSeconds+emitter.LifetimeSeconds.Max
            : emitter.LifetimeSeconds.Max;
    public float MaximumCascadeLifetime
    {
        get
        {
            float maximum=0;
            for(int i=0;i<Emitters.Length;i++)
            {
                float lifetime=CascadeLifetime(i,0);
                if(lifetime>maximum) maximum=lifetime;
            }
            return maximum;
        }
    }
    private float CascadeLifetime(int index,int depth)
    {
        if(depth>Emitters.Length) return 0;
        var emitter=Emitters[index];
        if(emitter.SubEmitter is not { } childName) return EmitterLifetime(emitter);
        int childIndex=-1;
        for(int i=0;i<Emitters.Length;i++)
            if(string.Equals(Emitters[i].Name,childName,StringComparison.OrdinalIgnoreCase))
            { childIndex=i; break; }
        if(childIndex<0) throw new KeyNotFoundException("Unknown child emitter: "+childName);
        return EmitterLifetime(emitter)+CascadeLifetime(childIndex,depth+1);
    }
}

public sealed record ParticleEmitterAsset
{
    public string Name { get; set; }="Emitter";
    public ParticleEmitterInput Input { get; init; }
    public float DurationSeconds { get; set; }=1;
    public float StartDelaySeconds { get; init; }
    public bool Loop { get; init; }
    public float RatePerSecond { get; init; }
    public ParticleRange DurationRangeSeconds { get; init; }=new(0,0);
    public ParticleBurst[] Bursts { get; set; }=[];
    public ParticleEmitterOutputAsset[] AdditionalOutputs { get; set; }=[];
    public SceneParticleSorting Sorting { get; init; }
    public int MaxParticles { get; init; }=1024;
    public int Seed { get; init; }=1;
    public ParticleRange LifetimeSeconds { get; init; }=new(1,1);
    public ParticleRange Speed { get; init; }=new(1,1);
    public Vector3 InitialVelocity { get; init; }=Vector3.UnitZ;
    public ParticleVector3Range InitialVelocityRange { get; init; }=new(Vector3.Zero,Vector3.Zero);
    public bool UseInitialVelocityRange { get; init; }
    public bool InitialVelocityRangeUniform { get; init; }
    public float VelocityDivergenceRadians { get; init; }
    public ParticleRange RotationRadians { get; init; }=new(0,0);
    public ParticleRange AngularSpeedRadians { get; init; }=new(0,0);
    public Vector2 StartSize { get; set; }=Vector2.One;
    public ParticleRange StartSizeRange { get; init; }=new(0,0);
    public Vector4 StartColor { get; init; }=Vector4.One;
    public Vector3? OutputColor { get; init; }
    public ParticleCurveKey[] SizeOverLife { get; set; }=[new(0,1),new(1,1)];
    public ParticleCurveComposition SizeOverLifeComposition { get; init; }=ParticleCurveComposition.Multiply;
    public ParticleCurveSampleMode SizeOverLifeSampleMode { get; init; }=ParticleCurveSampleMode.OverLife;
    public ParticleRange CurveSpeedRange { get; init; }=new(0,1);
    public float SizeOverLifeSampleTime { get; init; }
    public ParticleColorKey[] ColorOverLife { get; set; }=[new(0,Vector4.One),new(1,Vector4.One)];
    public ParticleAlphaKey[] AlphaOverLife { get; set; }=[];
    public ParticleCurveComposition ColorOverLifeComposition { get; init; }=ParticleCurveComposition.Multiply;
    public ParticleCurveComposition AlphaOverLifeComposition { get; init; }=ParticleCurveComposition.Multiply;
    public ParticleCurveSampleMode ColorOverLifeSampleMode { get; init; }=ParticleCurveSampleMode.OverLife;
    public float ColorOverLifeSampleTime { get; init; }
    public ParticleColorKey[] ColorMultiplyOverLife { get; set; }=[new(0,Vector4.One),new(1,Vector4.One)];
    public ParticleAlphaKey[] AlphaMultiplyOverLife { get; set; }=[];
    public bool ColorMultiplyRandomConstantPerParticle { get; init; }
    public Vector3 Gravity { get; init; }
    public Vector3 Force { get; init; }
    public SceneParticleForceField[] ForceFields { get; set; }=[];
    public Vector3 VelocityOverLife { get; init; }
    public float Drag { get; init; }
    public float TurbulenceIntensity { get; init; }
    public float TurbulenceFrequency { get; set; }=1;
    public SceneParticleTurbulenceMode TurbulenceMode { get; init; }=SceneParticleTurbulenceMode.HashVector;
    public Vector3 TurbulenceOffset { get; init; }
    public int TurbulenceOctaves { get; set; }=1;
    public float TurbulencePersistence { get; init; }=0.5f;
    public float TurbulenceLacunarity { get; set; }=2;
    public float MassDensityKgPerCubicMeter { get; init; }
    public string? SubEmitter { get; init; }
    public int SubEmitterCount { get; init; }
    public SceneParticleSubEmitterTrigger SubEmitterTrigger { get; init; }
    public float SubEmitterTime { get; set; }=1;
    public float SubEmitterRatePerSecond { get; init; }
    public float SubEmitterRatePerUnit { get; init; }
    public bool SubEmitterClampToOne { get; init; }
    public Vector4 CollisionPlane { get; init; }
    public float CollisionBounce { get; set; }=1;
    public SceneParticleSpace Space { get; init; }
    public SceneParticleShape Shape { get; init; }
    public Vector3 ShapeExtents { get; init; }=Vector3.One;
    public Vector3 ShapeScale { get; set; }=Vector3.One;
    public Vector3 InitialPositionOffsetMin { get; init; }
    public Vector3 InitialPositionOffsetMax { get; init; }
    public bool InitialPositionOffsetUniform { get; init; }
    public Vector3 ShapeGridCounts { get; set; }=Vector3.One;
    public ParticleCurveKey[] ShapePositionCurve { get; set; }=[new(0,1),new(1,1)];
    public float ShapeCurveIndexDivisor { get; set; }=1;
    public ParticleCurveKey[] ShapeRotationCurve { get; set; }=[new(0,0),new(1,0)];
    public float ShapeRotationCurveInputMax { get; set; }=1;
    public float ShapeRotationScale { get; init; }=1;
    public Vector3 ShapeRotationCenter { get; init; }
    public Vector3 ShapeRotationAxis { get; init; }=Vector3.UnitY;
    public Vector3 SequentialCircleNormal { get; init; }=Vector3.UnitZ;
    public Vector3 SequentialCircleUp { get; init; }=Vector3.UnitY;
    public Vector3 OrbitCenter { get; init; }
    public Vector3 OrbitAxis { get; init; }=Vector3.UnitY;
    public float OrbitAngularSpeedRadians { get; init; }
    public ParticleRange OrbitRandomness { get; init; }=new(1,1);
    public bool OrbitRandomDirection { get; init; }
    public bool OrbitAnglePerStep { get; init; }
    public ParticleCurveKey[] OrbitDistanceCurve { get; set; }=[new(0,0),new(1,0)];
    public float OrbitDistanceCurveMax { get; init; }
    public float ConeAngleRadians { get; init; }
    public SceneParticleAlignment Alignment { get; init; }=SceneParticleAlignment.Camera;
    public SceneParticleOutput Output { get; init; }=SceneParticleOutput.Billboard;
    public SceneParticlePlanarPrimitive PlanarPrimitive { get; init; }=SceneParticlePlanarPrimitive.Quad;
    public float PlanarCropFactor { get; init; }=0.293f;
    public float NormalBendingFactor { get; init; }
    public bool ReceiveShadows { get; init; }
    public bool SubpixelAA { get; init; }
    public SceneParticleMeshPrimitive MeshPrimitive { get; init; }=SceneParticleMeshPrimitive.Cube;
    public Vector3 LineTargetOffset { get; init; }=Vector3.UnitY;
    public bool LineScaleWithParticleSize { get; init; }
    public bool LineCentered { get; init; }
    public SceneParticleMaterialMode MaterialMode { get; init; }=SceneParticleMaterialMode.Standard;
    public bool LitOutput { get; init; }
    public float AlphaPower { get; set; }=1;
    public float AlphaScale { get; set; }=1;
    public float PortalRadius { get; set; }=1;
    public float DistortionThickness { get; init; }=0.7f;
    public float PortalDepthFadeDistance { get; set; }=3;
    public float DisplacementAngle { get; init; }
    public float DistortionIntensity { get; init; }=1;
    public float NoiseIntensity { get; init; }=1;
    public float NoiseTime { get; init; }
    public bool NoiseTimeFollowsEffectTime { get; init; }
    public float AlphaClipThreshold { get; init; }
    public Vector3 EmitterOffset { get; init; }
    public Vector3 EmitterRotationDegrees { get; init; }
    public Vector3 EmitterScale { get; init; }=Vector3.One;
    public float SoftParticleFadeDistance { get; init; }
    public string? Texture { get; init; }
    public string? NoiseTexture { get; init; }
    public string? NormalTexture { get; init; }
    public SceneParticleBlend Blend { get; init; }
    public uint InputCount { get; set; }=1;
    public int AtlasColumns { get; set; }=1;
    public int AtlasRows { get; set; }=1;
    public SceneParticleFlipbookMode FlipbookMode { get; init; }=SceneParticleFlipbookMode.Lifetime;
    public float FlipbookFrameRate { get; init; }
    public ParticleRange FlipbookInitialFrameRange { get; init; }=new(0,0);
    public bool FlipbookBlendFrames { get; init; }
    public float CameraFadeFadedDistance { get; init; }
    public float CameraFadeVisibleDistance { get; set; }=1;
    public SceneParticleCameraFadeMode CameraFadeMode { get; init; }
    public bool CameraFadeCullWhenFaded { get; init; }
    public bool UseSpeedRange { get; init; }=true;
    public bool UseLifetimeRange { get; init; }=true;
    public float LineWidth { get; set; }=0.07f;
    public float LineMarkerSize { get; set; }=0.18f;
    public int LineSubdivisions { get; set; }=8;
    public float TrailLifetimeSeconds { get; set; }=0.5f;
    public float TrailWidth { get; set; }=0.05f;
    public ParticleOutputCurveKey[] AlphaAnimationOverEffectTime { get; set; }=[];
    public float? AlphaAnimationPeriodSeconds { get; init; }
    public bool AlphaAnimationStep { get; init; }
    public bool RandomizeAlphaAnimationPhase { get; init; }
    [JsonIgnore] internal ParticleOutputAlphaCurve? BakedAlphaAnimation { get; set; }

    internal SceneParticleEmitterSettings ToSettings(uint? subEmitterId,bool paused=false) => new()
    {
        DurationSeconds=DurationRangeSeconds.Max>0 ? DurationRangeSeconds.Max : DurationSeconds,
        StartDelaySeconds=StartDelaySeconds,Loop=Loop,RatePerSecond=RatePerSecond,
        Bursts=Bursts,MaxParticles=MaxParticles,Seed=Seed,LifetimeSeconds=LifetimeSeconds,Speed=Speed,
        InitialVelocity=InitialVelocity,InitialVelocityRange=InitialVelocityRange,
        UseInitialVelocityRange=UseInitialVelocityRange,InitialVelocityRangeUniform=InitialVelocityRangeUniform,
        StartSizeRange=StartSizeRange,
        UseSpeedRange=UseSpeedRange,UseLifetimeRange=UseLifetimeRange,VelocityDivergenceRadians=VelocityDivergenceRadians,
        RotationRadians=RotationRadians,AngularSpeedRadians=AngularSpeedRadians,StartSize=StartSize,StartColor=StartColor,
        SizeOverLife=new ParticleCurve(SizeOverLife),SizeOverLifeComposition=SizeOverLifeComposition,
        SizeOverLifeSampleMode=SizeOverLifeSampleMode,CurveSpeedRange=CurveSpeedRange,
        SizeOverLifeSampleTime=SizeOverLifeSampleTime,SizeCurveOnCpu=Input==ParticleEmitterInput.Trail,
        ColorOverLife=AlphaOverLife.Length==0 ? new ParticleGradient(ColorOverLife) : new ParticleGradient(ColorOverLife,AlphaOverLife),
        ColorOverLifeComposition=ColorOverLifeComposition,AlphaOverLifeComposition=AlphaOverLifeComposition,
        ColorOverLifeSampleMode=ColorOverLifeSampleMode,ColorOverLifeSampleTime=ColorOverLifeSampleTime,
        ColorMultiplyOverLife=AlphaMultiplyOverLife.Length==0 ? new ParticleGradient(ColorMultiplyOverLife) :
            new ParticleGradient(ColorMultiplyOverLife,AlphaMultiplyOverLife),
        ColorMultiplyRandomConstantPerParticle=ColorMultiplyRandomConstantPerParticle,
        Gravity=Gravity,Force=Force,ForceFields=ForceFields,VelocityOverLife=VelocityOverLife,Drag=Drag,
        TurbulenceIntensity=TurbulenceIntensity,TurbulenceFrequency=TurbulenceFrequency,
        TurbulenceMode=TurbulenceMode,TurbulenceOffset=TurbulenceOffset,TurbulenceOctaves=TurbulenceOctaves,
        TurbulencePersistence=TurbulencePersistence,TurbulenceLacunarity=TurbulenceLacunarity,
        MassDensityKgPerCubicMeter=MassDensityKgPerCubicMeter,
        SubEmitterId=subEmitterId,SubEmitterCount=SubEmitterCount,SubEmitterTrigger=SubEmitterTrigger,
        SubEmitterTime=SubEmitterTrigger switch
        {
            SceneParticleSubEmitterTrigger.OverTime=>SubEmitterRatePerSecond,
            SceneParticleSubEmitterTrigger.OverDistance=>SubEmitterRatePerUnit,
            _=>SubEmitterTime
        },
        SubEmitterClampToOne=SubEmitterClampToOne,
        CollisionPlane=CollisionPlane,CollisionBounce=CollisionBounce,
        SimulationPaused=paused,Space=Space,Shape=Shape,ShapeExtents=ShapeExtents,ShapeScale=ShapeScale,
        InitialPositionOffsetMin=InitialPositionOffsetMin,InitialPositionOffsetMax=InitialPositionOffsetMax,
        InitialPositionOffsetUniform=InitialPositionOffsetUniform,
        ShapeGridCounts=ShapeGridCounts,
        ShapePositionCurve=new ParticleCurve(ShapePositionCurve),ShapeCurveIndexDivisor=ShapeCurveIndexDivisor,
        ShapeRotationCurve=new ParticleCurve(ShapeRotationCurve),ShapeRotationCurveInputMax=ShapeRotationCurveInputMax,
        ShapeRotationScale=ShapeRotationScale,ShapeRotationCenter=ShapeRotationCenter,ShapeRotationAxis=ShapeRotationAxis,
        SequentialCircleNormal=SequentialCircleNormal,SequentialCircleUp=SequentialCircleUp,
        OrbitCenter=OrbitCenter,OrbitAxis=OrbitAxis,OrbitAngularSpeedRadians=OrbitAngularSpeedRadians,
        OrbitRandomness=OrbitRandomness,OrbitRandomDirection=OrbitRandomDirection,OrbitAnglePerStep=OrbitAnglePerStep,
        OrbitDistanceCurve=new ParticleCurve(OrbitDistanceCurve),OrbitDistanceCurveMax=OrbitDistanceCurveMax,
        ConeAngleRadians=ConeAngleRadians,
        Alignment=Alignment,Output=Output,PlanarPrimitive=PlanarPrimitive,PlanarCropFactor=PlanarCropFactor,
        SoftParticleFadeDistance=SoftParticleFadeDistance,
        LineTargetOffset=LineTargetOffset,LineScaleWithParticleSize=LineScaleWithParticleSize,
        LineCentered=LineCentered,MaxOutputExtent=MaximumOutputExtent,
        MeshPrimitive=MeshPrimitive,MaterialMode=MaterialMode,AlphaPower=AlphaPower,AlphaScale=AlphaScale,
        PortalRadius=PortalRadius,DistortionThickness=DistortionThickness,PortalDepthFadeDistance=PortalDepthFadeDistance,
        DisplacementAngle=DisplacementAngle,
        DistortionIntensity=DistortionIntensity,NoiseIntensity=NoiseIntensity,NoiseTime=NoiseTime,
        NoiseTimeFollowsEffectTime=NoiseTimeFollowsEffectTime,
        AlphaClipThreshold=AlphaClipThreshold,NoiseTexture=NoiseTexture,NormalTexture=NormalTexture,
        EmitterOffset=EmitterOffset,
        EmitterTransform=Matrix4x4.CreateScale(EmitterScale)*Matrix4x4.CreateFromQuaternion(
            Quaternion.CreateFromYawPitchRoll(EmitterRotationDegrees.Y*(MathF.PI/180f),
                EmitterRotationDegrees.X*(MathF.PI/180f),EmitterRotationDegrees.Z*(MathF.PI/180f))),
        Texture=Texture,Blend=Blend,AtlasColumns=AtlasColumns,AtlasRows=AtlasRows,
        FlipbookMode=FlipbookMode,FlipbookFrameRate=FlipbookFrameRate,
        FlipbookInitialFrameRange=FlipbookInitialFrameRange,FlipbookBlendFrames=FlipbookBlendFrames,
        CameraFadeFadedDistance=CameraFadeFadedDistance,CameraFadeVisibleDistance=CameraFadeVisibleDistance,
        CameraFadeMode=CameraFadeMode,CameraFadeCullWhenFaded=CameraFadeCullWhenFaded
    };

    private float MaximumOutputExtent
    {
        get
        {
            float extent=Output==SceneParticleOutput.Line ? LineTargetOffset.Length() : 0;
            float particleSize=MathF.Max(StartSize.X,StartSize.Y);
            if(StartSizeRange.Max>0) particleSize=MathF.Max(particleSize,StartSizeRange.Max);
            float maximumCurveValue=0;
            foreach(var key in SizeOverLife)
                maximumCurveValue=MathF.Max(maximumCurveValue,key.Value);
            float minimumBaseSize=StartSizeRange.Min>0 ? StartSizeRange.Min : MathF.Min(StartSize.X,StartSize.Y);
            float maximumBaseSize=StartSizeRange.Max>0 ? StartSizeRange.Max : MathF.Max(StartSize.X,StartSize.Y);
            float maximumEffectiveSize=SizeOverLifeComposition switch
            {
                ParticleCurveComposition.Add => maximumBaseSize+maximumCurveValue,
                ParticleCurveComposition.Overwrite => maximumCurveValue,
                _ => maximumBaseSize*MathF.Max(0,maximumCurveValue)
            };
            if(Output==SceneParticleOutput.Line)
            {
                float lineExtent=LineTargetOffset.Length();
                if(LineScaleWithParticleSize)
                    lineExtent*=maximumEffectiveSize*(LineCentered ? 0.5f : 1f);
                extent=MathF.Max(extent,lineExtent);
            }
            float maximumSizeScale=MathF.Max(0,maximumEffectiveSize)/minimumBaseSize;
            foreach(var output in AdditionalOutputs)
            {
                if(output.Output==SceneParticleOutput.Line && output.LineTargetOffset is { } offset)
                {
                    float lineExtent=offset.Length();
                    if(output.LineScaleWithParticleSize==true)
                        lineExtent*=maximumEffectiveSize*(output.LineCentered==true ? 0.5f : 1f);
                    extent=MathF.Max(extent,lineExtent);
                }
                if(output.SizeScale is { } sizeScale && sizeScale>1)
                    extent=MathF.Max(extent,particleSize*maximumSizeScale*(sizeScale-1)*0.70710678f);
            }
            return extent;
        }
    }
}

public sealed record ParticleEmitterOutputAsset
{
    public string Name { get; init; }="Output";
    public SceneParticleSorting? Sorting { get; init; }
    public string? Texture { get; init; }
    public SceneParticleBlend? Blend { get; init; }
    public SceneParticleOutput? Output { get; init; }
    public SceneParticleMeshPrimitive? MeshPrimitive { get; init; }
    public SceneParticlePlanarPrimitive? PlanarPrimitive { get; init; }
    public float? PlanarCropFactor { get; init; }
    public float? NormalBendingFactor { get; init; }
    public Vector3? LineTargetOffset { get; init; }
    public bool? LineScaleWithParticleSize { get; init; }
    public bool? LineCentered { get; init; }
    public float? AlphaClipThreshold { get; init; }
    public Vector3? OutputColor { get; init; }
    public bool? LitOutput { get; init; }
    public bool? ReceiveShadows { get; init; }
    public bool? SubpixelAA { get; init; }
    public float? SizeScale { get; init; }
    public ParticleOutputCurveKey[]? AlphaAnimationOverEffectTime { get; init; }
    public float? AlphaAnimationPeriodSeconds { get; init; }
    public bool? AlphaAnimationStep { get; init; }
    public bool? RandomizeAlphaAnimationPhase { get; init; }
    public string? NoiseTexture { get; init; }
    public string? NormalTexture { get; init; }
    [JsonIgnore] internal ParticleOutputAlphaCurve? BakedAlphaAnimation { get; set; }
}

public readonly record struct ParticleOutputCurveKey(float Time,float Value);

internal sealed class ParticleOutputAlphaCurve
{
    public const int SampleCount=64;
    public required float[] Samples { get; init; }
    public required float DurationSeconds { get; init; }
    public required bool Step { get; init; }

    public static bool Valid(ParticleOutputCurveKey[]? keys,float? period)
    {
        if(period is { } seconds && (!float.IsFinite(seconds) || seconds<=0)) return false;
        if(keys is null || keys.Length==0) return true;
        if(keys.Length>SampleCount || !float.IsFinite(keys[0].Time) || keys[0].Time<0 ||
           !float.IsFinite(keys[0].Value)) return false;
        float last=keys[0].Time;
        for(int i=1;i<keys.Length;i++)
        {
            if(!float.IsFinite(keys[i].Time) || keys[i].Time<=last || !float.IsFinite(keys[i].Value)) return false;
            last=keys[i].Time;
        }
        return true;
    }

    public static ParticleOutputAlphaCurve? Bake(ParticleOutputCurveKey[]? keys,bool step)
    {
        if(keys is null || keys.Length==0) return null;
        if(!Valid(keys,null)) throw new InvalidDataException("Invalid particle output animation curve.");
        float duration=Math.Max(keys[^1].Time,1e-6f);
        var samples=new float[SampleCount];
        for(int sample=0;sample<samples.Length;sample++)
        {
            float time=duration*sample/(samples.Length-1);
            if(time<=keys[0].Time) { samples[sample]=keys[0].Value; continue; }
            bool found=false;
            for(int i=1;i<keys.Length;i++)
            {
                if(step)
                {
                    if(time<keys[i].Time)
                    {
                        samples[sample]=keys[i-1].Value; found=true; break;
                    }
                    samples[sample]=keys[i].Value;
                    continue;
                }
                if(time<=keys[i].Time)
                {
                    float t=(time-keys[i-1].Time)/(keys[i].Time-keys[i-1].Time);
                    samples[sample]=keys[i-1].Value+(keys[i].Value-keys[i-1].Value)*t;
                    found=true; break;
                }
            }
            if(!found) samples[sample]=keys[^1].Value;
        }
        return new ParticleOutputAlphaCurve { Samples=samples,DurationSeconds=duration,Step=step };
    }
}
