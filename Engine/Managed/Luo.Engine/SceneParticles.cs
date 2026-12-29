using System.Numerics;
using System.Text.Json.Serialization;

namespace Luo.Engine;

public enum SceneParticleBlend { Alpha=0, Additive=1, Premultiplied=2, Opaque=3 }
public enum SceneParticleSpace { World=0, Local=1 }
public enum SceneParticleShape { Point=0, Box=1, Sphere=2, Cone=3, Circle=4, Torus=5, SequentialGrid=6, SequentialCircle=7, Curve=8 }
public enum SceneParticleAlignment { Camera=0, Velocity=1, Fixed=2, CameraPosition=3, LookAtEmitterOrigin=4 }
public enum SceneParticleOutput { Billboard=0, Mesh=1, Line=2, TrailSegment=3 }
public enum SceneParticleMeshPrimitive { Cube=0, Sphere=1 }
public enum SceneParticlePlanarPrimitive { Triangle=0, Quad=1, Octagon=2 }
public enum SceneParticleMaterialMode { Standard=0, AlphaPower=1, PortalDistortion=2 }
public enum SceneParticleSortMode { DistanceToCamera=0, YoungestInFront=1, CameraDepth=2, Custom=3 }
public readonly record struct SceneParticleSorting(bool Enabled=false,
    SceneParticleSortMode Mode=SceneParticleSortMode.DistanceToCamera,bool Reversed=false,bool OwnOutput=false)
{
    [JsonIgnore]
    public uint NativeFlags => (Enabled ? 1u : 0u) | ((uint)Mode << 1) |
        (Reversed ? 1u << 3 : 0u) | (OwnOutput ? 1u << 4 : 0u);
}
public enum SceneParticleFlipbookMode { Lifetime=0, FixedRate=1 }
public enum SceneParticleCameraFadeMode { None=0, Color=1, Alpha=2, ColorAndAlpha=3 }
public enum SceneParticleTurbulenceMode { HashVector=0, PerlinCurl=1 }
public enum SceneParticleSubEmitterTrigger { None=0, Death=1, Collision=2, NormalizedTime=3, OverTime=4, OverDistance=5 }
public enum SceneParticleForceType { Directional=0, Attract=1, Repel=2, Vortex=3 }
public enum ParticleCurveComposition { Multiply=0, Add=1, Overwrite=2 }
public enum ParticleCurveSampleMode { OverLife=0, BySpeed=1, Random=2, RandomConstantPerParticle=3, Custom=4 }
public readonly record struct SceneParticleForceField(SceneParticleForceType Type,Vector3 Position,
    Vector3 Direction,float Strength,float Radius=0);

public readonly record struct SceneParticle(Vector3 Position, Vector2 Size, Vector4 Color,
    float RotationRadians=0, Vector4? Uv=null);
public sealed record SceneParticleBatch(IReadOnlyList<SceneParticle> Particles, string? Texture=null,
    SceneParticleBlend Blend=SceneParticleBlend.Alpha);
public readonly record struct ParticleRange(float Min, float Max)
{
    internal float Sample(Random random) => Min+(Max-Min)*random.NextSingle();
    public bool Valid => float.IsFinite(Min) && float.IsFinite(Max) && Min<=Max;
}
public readonly record struct ParticleVector3Range(Vector3 Min,Vector3 Max)
{
    public bool Valid => float.IsFinite(Min.X) && float.IsFinite(Min.Y) && float.IsFinite(Min.Z) &&
        float.IsFinite(Max.X) && float.IsFinite(Max.Y) && float.IsFinite(Max.Z) &&
        Min.X<=Max.X && Min.Y<=Max.Y && Min.Z<=Max.Z;
}
public readonly record struct ParticleBurst(float TimeSeconds, int Count,int MinCount=0,int MaxCount=0);
public readonly record struct ParticleCurveKey(float Time, float Value);

// Piecewise-linear values in normalized particle lifetime.
public sealed class ParticleCurve
{
    private readonly ParticleCurveKey[] keys;
    public static ParticleCurve Constant(float value) => new(new(0,value),new(1,value));
    public ParticleCurve(params ParticleCurveKey[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if(keys.Length==0) throw new ArgumentException("A particle curve needs a key.",nameof(keys));
        this.keys=(ParticleCurveKey[])keys.Clone();
        float last=-1;
        foreach(var key in this.keys)
        {
            if(!float.IsFinite(key.Time) || !float.IsFinite(key.Value) ||
               key.Time<0 || key.Time>1 || key.Time<=last)
                throw new ArgumentException("Particle curve times must increase from 0 to 1.",nameof(keys));
            last=key.Time;
        }
    }
    public float Evaluate(float t)
    {
        if(!float.IsFinite(t)) throw new ArgumentOutOfRangeException(nameof(t));
        if(t<=keys[0].Time) return keys[0].Value;
        for(int i=1;i<keys.Length;i++)
            if(t<=keys[i].Time)
                {
                float a=(t-keys[i-1].Time)/(keys[i].Time-keys[i-1].Time);
                return keys[i-1].Value+(keys[i].Value-keys[i-1].Value)*a;
            }
        return keys[^1].Value;
    }
}
public readonly record struct ParticleColorKey(float Time, Vector4 Color);
public readonly record struct ParticleAlphaKey(float Time, float Alpha);
public sealed class ParticleGradient
{
    private readonly ParticleColorKey[] colorKeys;
    private readonly ParticleAlphaKey[] alphaKeys;
    public static ParticleGradient White => new(new ParticleColorKey[] { new(0,Vector4.One),new(1,Vector4.One) });
    internal static bool ValidColor(Vector4 c) => float.IsFinite(c.X) && float.IsFinite(c.Y) &&
        float.IsFinite(c.Z) && float.IsFinite(c.W) && c.X>=0 && c.Y>=0 && c.Z>=0 && c.W>=0 && c.W<=1;
    public ParticleGradient(params ParticleColorKey[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if(keys.Length==0) throw new ArgumentException("A particle gradient needs a key.",nameof(keys));
        colorKeys=(ParticleColorKey[])keys.Clone();
        float last=-1;
        foreach(var key in colorKeys)
        {
            if(!float.IsFinite(key.Time) || key.Time<0 || key.Time>1 || key.Time<=last || !ValidColor(key.Color))
                throw new ArgumentException("Invalid particle gradient key.",nameof(keys));
            last=key.Time;
        }
        alphaKeys=colorKeys.Select(k=>new ParticleAlphaKey(k.Time,k.Color.W)).ToArray();
    }
    public ParticleGradient(IReadOnlyList<ParticleColorKey> colors,IReadOnlyList<ParticleAlphaKey> alphas)
    {
        ArgumentNullException.ThrowIfNull(colors); ArgumentNullException.ThrowIfNull(alphas);
        if(colors.Count==0 || alphas.Count==0) throw new ArgumentException("A gradient needs color and alpha keys.");
        colorKeys=colors.ToArray(); alphaKeys=alphas.ToArray();
        float last=-1;
        foreach(var key in colorKeys)
        {
            if(!float.IsFinite(key.Time) || key.Time<0 || key.Time>1 || key.Time<=last ||
               !float.IsFinite(key.Color.X) || !float.IsFinite(key.Color.Y) || !float.IsFinite(key.Color.Z) ||
               key.Color.X<0 || key.Color.Y<0 || key.Color.Z<0)
                throw new ArgumentException("Invalid particle color key.",nameof(colors));
            last=key.Time;
        }
        last=-1;
        foreach(var key in alphaKeys)
        {
            if(!float.IsFinite(key.Time) || key.Time<0 || key.Time>1 || key.Time<=last ||
               !float.IsFinite(key.Alpha) || key.Alpha<0 || key.Alpha>1)
                throw new ArgumentException("Invalid particle alpha key.",nameof(alphas));
            last=key.Time;
        }
    }
    public Vector4 Evaluate(float t)
    {
        if(!float.IsFinite(t)) throw new ArgumentOutOfRangeException(nameof(t));
        Vector3 rgb=EvaluateColor(t); float alpha=EvaluateAlpha(t);
        return new(rgb,alpha);
    }
    private Vector3 EvaluateColor(float t)
    {
        if(t<=colorKeys[0].Time) return new(colorKeys[0].Color.X,colorKeys[0].Color.Y,colorKeys[0].Color.Z);
        for(int i=1;i<colorKeys.Length;i++)
            if(t<=colorKeys[i].Time)
                return Vector3.Lerp(new(colorKeys[i-1].Color.X,colorKeys[i-1].Color.Y,colorKeys[i-1].Color.Z),
                    new(colorKeys[i].Color.X,colorKeys[i].Color.Y,colorKeys[i].Color.Z),
                    (t-colorKeys[i-1].Time)/(colorKeys[i].Time-colorKeys[i-1].Time));
        var c=colorKeys[^1].Color; return new(c.X,c.Y,c.Z);
    }
    private float EvaluateAlpha(float t)
    {
        if(t<=alphaKeys[0].Time) return alphaKeys[0].Alpha;
        for(int i=1;i<alphaKeys.Length;i++)
            if(t<=alphaKeys[i].Time)
                return alphaKeys[i-1].Alpha+(alphaKeys[i].Alpha-alphaKeys[i-1].Alpha)*
                    ((t-alphaKeys[i-1].Time)/(alphaKeys[i].Time-alphaKeys[i-1].Time));
        return alphaKeys[^1].Alpha;
    }
}
public sealed record SceneParticleEmitterSettings
{
    public float DurationSeconds { get; init; }=5;
    public float StartDelaySeconds { get; init; }
    public bool Loop { get; init; }=true;
    public float RatePerSecond { get; init; }=10;
    public IReadOnlyList<ParticleBurst> Bursts { get; init; }=Array.Empty<ParticleBurst>();
    public int MaxParticles { get; init; }=1024;
    public int Seed { get; init; }=1;
    public ParticleRange LifetimeSeconds { get; init; }=new(1,1);
    public ParticleRange Speed { get; init; }=new(1,1);
    public Vector3 InitialVelocity { get; init; }=Vector3.UnitZ;
    public ParticleVector3Range InitialVelocityRange { get; init; }=new(Vector3.Zero,Vector3.Zero);
    public bool UseInitialVelocityRange { get; init; }
    public bool InitialVelocityRangeUniform { get; init; }
    public bool UseSpeedRange { get; init; }=true;
    public bool UseLifetimeRange { get; init; }=true;
    public bool SimulationPaused { get; init; }
    public float VelocityDivergenceRadians { get; init; }
    public ParticleRange RotationRadians { get; init; }=new(0,0);
    public ParticleRange AngularSpeedRadians { get; init; }=new(0,0);
    public Vector2 StartSize { get; init; }=Vector2.One;
    public ParticleRange StartSizeRange { get; init; }=new(0,0);
    public Vector4 StartColor { get; init; }=Vector4.One;
    public ParticleCurve SizeOverLife { get; init; }=ParticleCurve.Constant(1);
    public ParticleCurveComposition SizeOverLifeComposition { get; init; }=ParticleCurveComposition.Multiply;
    public ParticleCurveSampleMode SizeOverLifeSampleMode { get; init; }=ParticleCurveSampleMode.OverLife;
    public ParticleRange CurveSpeedRange { get; init; }=new(0,1);
    public float SizeOverLifeSampleTime { get; init; }
    public bool SizeCurveOnCpu { get; init; }
    public ParticleGradient ColorOverLife { get; init; }=ParticleGradient.White;
    public ParticleCurveComposition ColorOverLifeComposition { get; init; }=ParticleCurveComposition.Multiply;
    public ParticleCurveComposition AlphaOverLifeComposition { get; init; }=ParticleCurveComposition.Multiply;
    public ParticleCurveSampleMode ColorOverLifeSampleMode { get; init; }=ParticleCurveSampleMode.OverLife;
    public float ColorOverLifeSampleTime { get; init; }
    public ParticleGradient ColorMultiplyOverLife { get; init; }=ParticleGradient.White;
    public bool ColorMultiplyRandomConstantPerParticle { get; init; }
    public Vector3 Gravity { get; init; }
    public Vector3 Force { get; init; }
    public IReadOnlyList<SceneParticleForceField> ForceFields { get; init; }=Array.Empty<SceneParticleForceField>();
    public Vector3 VelocityOverLife { get; init; }
    public float Drag { get; init; }
    public float TurbulenceIntensity { get; init; }
    public float TurbulenceFrequency { get; init; }=1;
    public SceneParticleTurbulenceMode TurbulenceMode { get; init; }=SceneParticleTurbulenceMode.HashVector;
    public Vector3 TurbulenceOffset { get; init; }
    public int TurbulenceOctaves { get; init; }=1;
    public float TurbulencePersistence { get; init; }=0.5f;
    public float TurbulenceLacunarity { get; init; }=2;
    public float MassDensityKgPerCubicMeter { get; init; }
    public uint? SubEmitterId { get; init; }
    public int SubEmitterCount { get; init; }
    public SceneParticleSubEmitterTrigger SubEmitterTrigger { get; init; }
    public float SubEmitterTime { get; init; }=1;
    public bool SubEmitterClampToOne { get; init; }
    public Vector4 CollisionPlane { get; init; }
    public float CollisionBounce { get; init; }=1;
    public Matrix4x4 EmitterTransform { get; init; }=Matrix4x4.Identity;
    public SceneParticleSpace Space { get; init; }=SceneParticleSpace.World;
    public SceneParticleShape Shape { get; init; }=SceneParticleShape.Point;
    public Vector3 ShapeExtents { get; init; }=Vector3.One;
    public Vector3 ShapeScale { get; init; }=Vector3.One;
    public Vector3 InitialPositionOffsetMin { get; init; }
    public Vector3 InitialPositionOffsetMax { get; init; }
    public bool InitialPositionOffsetUniform { get; init; }
    public Vector3 ShapeGridCounts { get; init; }=Vector3.One;
    public ParticleCurve ShapePositionCurve { get; init; }=ParticleCurve.Constant(1);
    public float ShapeCurveIndexDivisor { get; init; }=1;
    public ParticleCurve ShapeRotationCurve { get; init; }=ParticleCurve.Constant(0);
    public float ShapeRotationCurveInputMax { get; init; }=1;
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
    public ParticleCurve OrbitDistanceCurve { get; init; }=ParticleCurve.Constant(0);
    public float OrbitDistanceCurveMax { get; init; }
    public float ConeAngleRadians { get; init; }
    public SceneParticleAlignment Alignment { get; init; }=SceneParticleAlignment.Camera;
    public SceneParticleOutput Output { get; init; }=SceneParticleOutput.Billboard;
    public SceneParticlePlanarPrimitive PlanarPrimitive { get; init; }=SceneParticlePlanarPrimitive.Quad;
    public float PlanarCropFactor { get; init; }=0.293f;
    public SceneParticleMeshPrimitive MeshPrimitive { get; init; }=SceneParticleMeshPrimitive.Cube;
    public Vector3 LineTargetOffset { get; init; }=Vector3.UnitY;
    public bool LineScaleWithParticleSize { get; init; }
    public bool LineCentered { get; init; }
    public float MaxOutputExtent { get; init; }
    public SceneParticleMaterialMode MaterialMode { get; init; }=SceneParticleMaterialMode.Standard;
    public float AlphaPower { get; init; }=1;
    public float AlphaScale { get; init; }=1;
    public float PortalRadius { get; init; }=1;
    public float DistortionThickness { get; init; }=0.7f;
    public float PortalDepthFadeDistance { get; init; }=3;
    public float DisplacementAngle { get; init; }
    public float DistortionIntensity { get; init; }=1;
    public float NoiseIntensity { get; init; }=1;
    public float NoiseTime { get; init; }
    public bool NoiseTimeFollowsEffectTime { get; init; }
    public float AlphaClipThreshold { get; init; }
    public string? NoiseTexture { get; init; }
    public string? NormalTexture { get; init; }
    public Vector3 EmitterOffset { get; init; }
    public float SoftParticleFadeDistance { get; init; }
    public string? Texture { get; init; }
    public SceneParticleBlend Blend { get; init; }
    public int AtlasColumns { get; init; }=1;
    public int AtlasRows { get; init; }=1;
    public SceneParticleFlipbookMode FlipbookMode { get; init; }=SceneParticleFlipbookMode.Lifetime;
    public float FlipbookFrameRate { get; init; }
    public ParticleRange FlipbookInitialFrameRange { get; init; }=new(0,0);
    public bool FlipbookBlendFrames { get; init; }
    public float CameraFadeFadedDistance { get; init; }
    public float CameraFadeVisibleDistance { get; init; }=1;
    public SceneParticleCameraFadeMode CameraFadeMode { get; init; }
    public bool CameraFadeCullWhenFaded { get; init; }
}

// Times and positions are in seconds and world or emitter-local units respectively.
// Spawn events are processed at their scheduled times, including when an update crosses a loop boundary.
public sealed class SceneParticleEmitter
{
    private sealed class Particle
    {
        public Vector3 Position, Velocity;
        public Vector2 Size;
        public double Birth, Lifetime;
        public float Rotation, AngularSpeed, FlipbookInitialFrame;
        public float ColorMultiplySampleT;
        public uint Seed;
        public float OrbitSpeedMultiplier=1;
        public int Index;
    }
    private readonly SceneParticleEmitterSettings settings;
    private readonly ParticleBurst[] bursts;
    private readonly List<Particle> particles=new();
    private readonly PriorityQueue<Particle,double> expirations=new();
    private Random random;
    private double time;
    private long rateIndex, cycle;
    private int burstIndex;
    private uint particleIndex;
    private bool emitting;
    private static uint Hash(uint x)
    {
        x^=x>>16; x*=0x7feb352du; x^=x>>15; x*=0x846ca68bu; x^=x>>16; return x;
    }
    private static float Random01(uint seed) => (Hash(seed)&0x00ffffffu)*(1f/16777216f);
    private static float SampleTime(ParticleCurveSampleMode mode,float life,float speed,ParticleRange speedRange,
        uint seed,float customTime) => mode switch
    {
        ParticleCurveSampleMode.OverLife => life,
        ParticleCurveSampleMode.BySpeed => Math.Clamp((speed-speedRange.Min)/(speedRange.Max-speedRange.Min),0,1),
        ParticleCurveSampleMode.Random => Random01(seed^(uint)(life*65535f)^0xa511e9b3u),
        ParticleCurveSampleMode.RandomConstantPerParticle => Random01(seed^0x5bd1e995u),
        ParticleCurveSampleMode.Custom => customTime,
        _ => life
    };
    private static float Compose(float original,float sampled,ParticleCurveComposition composition) => composition switch
    {
        ParticleCurveComposition.Add => original+sampled,
        ParticleCurveComposition.Overwrite => sampled,
        _ => original*sampled
    };
    public int Count => particles.Count;
    public bool IsEmitting => emitting;
    public bool IsAlive => emitting || particles.Count!=0;
    public double TimeSeconds => time;
    private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    private static bool FiniteHalf(Vector3 v) => Finite(v) && MathF.Abs(v.X)<=65504 && MathF.Abs(v.Y)<=65504 && MathF.Abs(v.Z)<=65504;
    private static bool Finite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
    private static bool Finite(Vector4 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) &&
        float.IsFinite(v.Z) && float.IsFinite(v.W);
    public SceneParticleEmitter(SceneParticleEmitterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if(!float.IsFinite(settings.DurationSeconds) || settings.DurationSeconds<=0 ||
           !float.IsFinite(settings.StartDelaySeconds) || settings.StartDelaySeconds<0 ||
           !float.IsFinite(settings.RatePerSecond) || settings.RatePerSecond<0 || settings.RatePerSecond>100000 ||
           settings.MaxParticles<1 || settings.MaxParticles>262144 ||
           !settings.LifetimeSeconds.Valid || settings.LifetimeSeconds.Min<=0 ||
           !settings.Speed.Valid || !Finite(settings.InitialVelocity) || !settings.InitialVelocityRange.Valid ||
           !Finite(settings.OrbitCenter) || !Finite(settings.OrbitAxis) || !float.IsFinite(settings.OrbitAngularSpeedRadians) ||
           !settings.OrbitRandomness.Valid || settings.OrbitRandomness.Min<0 || settings.OrbitDistanceCurve is null ||
           !float.IsFinite(settings.OrbitDistanceCurveMax) || settings.OrbitDistanceCurveMax<0 ||
           (settings.OrbitDistanceCurveMax>0 && settings.OrbitAxis.LengthSquared()<1e-12f) ||
           (MathF.Abs(settings.OrbitAngularSpeedRadians)>1e-8f && settings.OrbitAxis.LengthSquared()<1e-12f) ||
           !Finite(settings.ShapeScale) || !FiniteHalf(settings.InitialPositionOffsetMin) || !FiniteHalf(settings.InitialPositionOffsetMax) ||
           !Finite(settings.SequentialCircleNormal) || !Finite(settings.SequentialCircleUp) ||
           (settings.Shape==SceneParticleShape.SequentialCircle &&
            (settings.ShapeExtents.X<=0 || settings.ShapeGridCounts.X<1 ||
             settings.SequentialCircleNormal.LengthSquared()<1e-12f || settings.SequentialCircleUp.LengthSquared()<1e-12f ||
             Vector3.Cross(settings.SequentialCircleNormal,settings.SequentialCircleUp).LengthSquared()<1e-12f)) ||
           settings.ShapePositionCurve is null || settings.ShapeRotationCurve is null ||
           !float.IsFinite(settings.ShapeCurveIndexDivisor) || settings.ShapeCurveIndexDivisor<=0 ||
           !float.IsFinite(settings.ShapeRotationCurveInputMax) || settings.ShapeRotationCurveInputMax<=0 ||
           !float.IsFinite(settings.ShapeRotationScale) || !Finite(settings.ShapeRotationCenter) || !Finite(settings.ShapeRotationAxis) ||
           (settings.Shape==SceneParticleShape.Curve && settings.ShapeRotationScale!=0 && settings.ShapeRotationAxis.LengthSquared()<1e-12f) ||
           !float.IsFinite(settings.VelocityDivergenceRadians) ||
           settings.VelocityDivergenceRadians<0 || settings.VelocityDivergenceRadians>MathF.PI ||
           !settings.RotationRadians.Valid || !settings.AngularSpeedRadians.Valid ||
           !Finite(settings.StartSize) || settings.StartSize.X<=0 || settings.StartSize.Y<=0 ||
           !settings.StartSizeRange.Valid ||
           ((settings.StartSizeRange.Min!=0 || settings.StartSizeRange.Max!=0) && settings.StartSizeRange.Min<=0) ||
            !ParticleGradient.ValidColor(settings.StartColor) || !Finite(settings.EmitterOffset) ||
            !float.IsFinite(settings.AlphaPower) || settings.AlphaPower<=0 ||
            !float.IsFinite(settings.AlphaScale) || settings.AlphaScale<0 ||
            !float.IsFinite(settings.PortalRadius) || settings.PortalRadius<=0 ||
            !float.IsFinite(settings.DistortionThickness) || settings.DistortionThickness<0 ||
            !float.IsFinite(settings.PortalDepthFadeDistance) || settings.PortalDepthFadeDistance<=0 ||
            !float.IsFinite(settings.DisplacementAngle) ||
            !float.IsFinite(settings.DistortionIntensity) || settings.DistortionIntensity<0 ||
            !float.IsFinite(settings.NoiseIntensity) || settings.NoiseIntensity<0 ||
            !float.IsFinite(settings.NoiseTime) ||
            !float.IsFinite(settings.AlphaClipThreshold) || settings.AlphaClipThreshold<0 || settings.AlphaClipThreshold>1 ||
            !Finite(settings.Gravity) || !Finite(settings.Force) ||
           !Finite(settings.VelocityOverLife) || !float.IsFinite(settings.Drag) || settings.Drag<0 ||
           settings.ForceFields is null || settings.ForceFields.Count>4 ||
           settings.ForceFields.Any(f=>!Enum.IsDefined(f.Type) || !Finite(f.Position) || !Finite(f.Direction) ||
               !float.IsFinite(f.Strength) || !float.IsFinite(f.Radius) || f.Radius<0 ||
               ((f.Type is SceneParticleForceType.Directional or SceneParticleForceType.Vortex) &&
                f.Direction.LengthSquared()<1e-12f)) ||
           !float.IsFinite(settings.TurbulenceIntensity) || settings.TurbulenceIntensity<0 ||
           !float.IsFinite(settings.TurbulenceFrequency) || settings.TurbulenceFrequency<0 ||
           !Enum.IsDefined(settings.TurbulenceMode) || !Finite(settings.TurbulenceOffset) ||
           settings.TurbulenceOctaves<1 || settings.TurbulenceOctaves>16 ||
           !float.IsFinite(settings.TurbulencePersistence) || settings.TurbulencePersistence<0 ||
           !float.IsFinite(settings.TurbulenceLacunarity) || settings.TurbulenceLacunarity<=0 ||
           !float.IsFinite(settings.MassDensityKgPerCubicMeter) || settings.MassDensityKgPerCubicMeter<0 ||
           (settings.SubEmitterId.HasValue && settings.SubEmitterId.Value>=1024) ||
           settings.SubEmitterCount<0 || settings.SubEmitterCount>262144 ||
           !Enum.IsDefined(settings.SubEmitterTrigger) ||
           (settings.SubEmitterTrigger!=SceneParticleSubEmitterTrigger.None && !settings.SubEmitterId.HasValue) ||
           !float.IsFinite(settings.SubEmitterTime) || settings.SubEmitterTime<0 ||
           (settings.SubEmitterTrigger is SceneParticleSubEmitterTrigger.OverTime or SceneParticleSubEmitterTrigger.OverDistance
                ? settings.SubEmitterTime<=0 || settings.SubEmitterTime>100000
                : settings.SubEmitterTime>1) ||
           !Finite(settings.CollisionPlane) || !float.IsFinite(settings.CollisionBounce) ||
           settings.CollisionBounce<0 || settings.CollisionBounce>1 ||
           !FiniteMatrix(settings.EmitterTransform) ||
           !Finite(settings.ShapeExtents) || settings.ShapeExtents.X<0 || settings.ShapeExtents.Y<0 || settings.ShapeExtents.Z<0 ||
           !Finite(settings.ShapeGridCounts) || settings.ShapeGridCounts.X<1 || settings.ShapeGridCounts.Y<1 || settings.ShapeGridCounts.Z<1 ||
           settings.ShapeGridCounts.X>65535 || settings.ShapeGridCounts.Y>65535 || settings.ShapeGridCounts.Z>65535 ||
           MathF.Abs(settings.ShapeGridCounts.X-MathF.Round(settings.ShapeGridCounts.X))>1e-5f ||
           MathF.Abs(settings.ShapeGridCounts.Y-MathF.Round(settings.ShapeGridCounts.Y))>1e-5f ||
           MathF.Abs(settings.ShapeGridCounts.Z-MathF.Round(settings.ShapeGridCounts.Z))>1e-5f ||
           (settings.Shape==SceneParticleShape.SequentialGrid &&
            (double)settings.ShapeGridCounts.X*settings.ShapeGridCounts.Y*settings.ShapeGridCounts.Z>262144) ||
           !float.IsFinite(settings.ConeAngleRadians) || settings.ConeAngleRadians<0 || settings.ConeAngleRadians>MathF.PI ||
            !Enum.IsDefined(settings.Alignment) || !Enum.IsDefined(settings.Output) ||
            !Enum.IsDefined(settings.PlanarPrimitive) || !float.IsFinite(settings.PlanarCropFactor) ||
            settings.PlanarCropFactor<0 || settings.PlanarCropFactor>1 ||
            !Enum.IsDefined(settings.MeshPrimitive) || !Enum.IsDefined(settings.MaterialMode) ||
            !Finite(settings.LineTargetOffset) || !float.IsFinite(settings.MaxOutputExtent) || settings.MaxOutputExtent<0 ||
           (settings.MaterialMode==SceneParticleMaterialMode.PortalDistortion &&
            (settings.Output!=SceneParticleOutput.Mesh || string.IsNullOrWhiteSpace(settings.NoiseTexture))) ||
           !float.IsFinite(settings.SoftParticleFadeDistance) ||
           settings.SoftParticleFadeDistance<0 ||
           !Enum.IsDefined(settings.Space) || !Enum.IsDefined(settings.Shape) || !Enum.IsDefined(settings.Blend) ||
           settings.AtlasColumns<1 || settings.AtlasRows<1 || (long)settings.AtlasColumns*settings.AtlasRows>65536 ||
           !Enum.IsDefined(settings.FlipbookMode) || !float.IsFinite(settings.FlipbookFrameRate) || settings.FlipbookFrameRate<0 ||
           !settings.FlipbookInitialFrameRange.Valid || settings.FlipbookInitialFrameRange.Min<0 ||
           settings.FlipbookInitialFrameRange.Max>=settings.AtlasColumns*settings.AtlasRows ||
           !float.IsFinite(settings.CameraFadeFadedDistance) || settings.CameraFadeFadedDistance<0 ||
           !float.IsFinite(settings.CameraFadeVisibleDistance) || settings.CameraFadeVisibleDistance<=settings.CameraFadeFadedDistance ||
           !Enum.IsDefined(settings.CameraFadeMode) ||
             !Enum.IsDefined(settings.SizeOverLifeComposition) || !Enum.IsDefined(settings.SizeOverLifeSampleMode) ||
             !Enum.IsDefined(settings.ColorOverLifeComposition) || !Enum.IsDefined(settings.AlphaOverLifeComposition) ||
             !Enum.IsDefined(settings.ColorOverLifeSampleMode) || !settings.CurveSpeedRange.Valid ||
             (settings.SizeOverLifeSampleMode==ParticleCurveSampleMode.BySpeed && settings.CurveSpeedRange.Min>=settings.CurveSpeedRange.Max) ||
             (settings.ColorOverLifeSampleMode==ParticleCurveSampleMode.BySpeed && settings.CurveSpeedRange.Min>=settings.CurveSpeedRange.Max) ||
             !float.IsFinite(settings.SizeOverLifeSampleTime) || !float.IsFinite(settings.ColorOverLifeSampleTime) ||
             settings.SizeOverLife is null || settings.ColorOverLife is null ||
            settings.ColorMultiplyOverLife is null || settings.Bursts is null)
            throw new ArgumentException("Invalid particle emitter settings.",nameof(settings));
        this.settings=settings;
        bursts=settings.Bursts.OrderBy(b=>b.TimeSeconds).ToArray();
        foreach(var b in bursts)
            if(!float.IsFinite(b.TimeSeconds) || b.TimeSeconds<0 || b.TimeSeconds>=settings.DurationSeconds ||
               b.Count<0 || b.MinCount<0 || b.MaxCount<0 ||
               (b.MaxCount==0 && (b.MinCount!=0 || b.Count<0)) ||
               (b.MaxCount>0 && (b.Count!=0 || b.MinCount>b.MaxCount || b.MaxCount>262144)))
                throw new ArgumentException("Invalid particle burst.",nameof(settings));
        random=new(settings.Seed);
        Restart();
    }
    public void Restart()
    {
        particles.Clear(); expirations.Clear(); random=new(settings.Seed); time=0; rateIndex=1; cycle=0; burstIndex=0; particleIndex=0; emitting=true;
    }
    public void Stop(bool clear=false)
    {
        emitting=false;
        if(clear) { particles.Clear(); expirations.Clear(); }
    }
    private double RateTime => settings.RatePerSecond>0
        ? settings.StartDelaySeconds+rateIndex/(double)settings.RatePerSecond : double.PositiveInfinity;
    private double BurstTime => bursts.Length==0 || (!settings.Loop && cycle>0) ? double.PositiveInfinity :
        settings.StartDelaySeconds+cycle*(double)settings.DurationSeconds+bursts[burstIndex].TimeSeconds;
    private bool InEmission(double t) => settings.Loop || t<=settings.StartDelaySeconds+(double)settings.DurationSeconds+1e-9;
    public void Advance(double seconds, Matrix4x4 localToWorld) =>
        Advance(seconds,localToWorld,localToWorld);

    // Interpolate emitter poses at each scheduled birth when the emitter moves during an update.
    public void Advance(double seconds, Matrix4x4 from, Matrix4x4 to)
    {
        if(!double.IsFinite(seconds) || seconds<0) throw new ArgumentOutOfRangeException(nameof(seconds));
        if(!FiniteMatrix(from) || !FiniteMatrix(to)) throw new ArgumentException("Invalid emitter transform.");
        bool interpolate=from!=to && settings.Space==SceneParticleSpace.World && seconds>0;
        Vector3 scaleA=Vector3.One,scaleB=Vector3.One,posA=Vector3.Zero,posB=Vector3.Zero;
        Quaternion rotA=Quaternion.Identity,rotB=Quaternion.Identity;
        if(interpolate && (!Matrix4x4.Decompose(from,out scaleA,out rotA,out posA) ||
                           !Matrix4x4.Decompose(to,out scaleB,out rotB,out posB)))
            throw new ArgumentException("Moving emitter transforms must be decomposable.");
        double start=time;
        Matrix4x4 Pose(double at)
        {
            if(!interpolate) return to;
            float t=(float)Math.Clamp((at-start)/seconds,0,1);
            return Matrix4x4.CreateScale(Vector3.Lerp(scaleA,scaleB,t)) *
                Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(rotA,rotB,t)) *
                Matrix4x4.CreateTranslation(Vector3.Lerp(posA,posB,t));
        }
        double end=time+seconds;
        if(!double.IsFinite(end)) throw new ArgumentOutOfRangeException(nameof(seconds));
        if(emitting)
        {
            // Bound work for an accidentally enormous time jump before changing the simulation.
            double emissionSpan=settings.Loop ? seconds :
                Math.Max(0,Math.Min(end,settings.StartDelaySeconds+(double)settings.DurationSeconds)-
                           Math.Max(time,(double)settings.StartDelaySeconds));
            double events=emissionSpan*settings.RatePerSecond+
                (emissionSpan/settings.DurationSeconds+2)*bursts.Length;
            if(events>1000000) throw new ArgumentOutOfRangeException(nameof(seconds),"Advance in smaller intervals.");
            while(true)
            {
                double rate=RateTime, burst=BurstTime, next=Math.Min(rate,burst);
                if(next>end+1e-9 || !InEmission(next)) break;
                Step(Math.Max(0,next-time)); time=next;
                // Bursts precede rate emissions at the same instant.
                if(burst<=next+1e-9)
                {
                    var burstDef=bursts[burstIndex];
                    int count=burstDef.MaxCount>0 ? random.Next(burstDef.MinCount,burstDef.MaxCount+1) : burstDef.Count;
                    Spawn(count,Pose(next));
                    if(++burstIndex==bursts.Length) { burstIndex=0; cycle++; }
                }
                if(rate<=next+1e-9) { Spawn(1,Pose(next)); rateIndex++; }
            }
            if(!settings.Loop && end>=settings.StartDelaySeconds+(double)settings.DurationSeconds) emitting=false;
        }
        Step(Math.Max(0,end-time)); time=end;
    }
    private void Step(double dt)
    {
        double until=time+dt;
        while(expirations.TryPeek(out Particle? p,out double expiry) && expiry<=until+1e-9)
        {
            expirations.Dequeue();
            int index=p.Index, last=particles.Count-1;
            if(index!=last) { particles[index]=particles[last]; particles[index].Index=index; }
            particles.RemoveAt(last);
        }
        if(dt>0 && settings.OrbitDistanceCurveMax>0)
        {
            Vector3 axis=Vector3.Normalize(settings.OrbitAxis);
            foreach(var particle in particles)
            {
                float distance=Vector3.Distance(particle.Position,settings.OrbitCenter);
                float angularSpeed=settings.OrbitDistanceCurve.Evaluate(Math.Clamp(distance/settings.OrbitDistanceCurveMax,0,1));
                float angle=(float)Math.IEEERemainder((double)angularSpeed*particle.OrbitSpeedMultiplier*
                    (settings.OrbitAnglePerStep ? 1 : dt),2*Math.PI);
                particle.Position=settings.OrbitCenter+Vector3.Transform(particle.Position-settings.OrbitCenter,
                    Quaternion.CreateFromAxisAngle(axis,angle));
            }
        }
    }
    private Vector3 UnitSphere()
    {
        float z=2*random.NextSingle()-1, a=2*MathF.PI*random.NextSingle();
        float r=MathF.Sqrt(MathF.Max(0,1-z*z));
        return new(r*MathF.Cos(a),r*MathF.Sin(a),z);
    }
    private void Spawn(int count,Matrix4x4 transform)
    {
        int n=Math.Min(count,settings.MaxParticles-particles.Count);
        for(int i=0;i<n;i++)
        {
            Vector3 pos=Vector3.Zero,dir=Vector3.UnitZ;
            switch(settings.Shape)
            {
                case SceneParticleShape.Box:
                    pos=new(2*random.NextSingle()-1,2*random.NextSingle()-1,2*random.NextSingle()-1);
                    pos*=settings.ShapeExtents; break;
                case SceneParticleShape.Sphere:
                    dir=UnitSphere(); pos=dir*MathF.Cbrt(random.NextSingle())*settings.ShapeExtents; break;
                case SceneParticleShape.Cone:
                    float cos=1-random.NextSingle()*(1-MathF.Cos(settings.ConeAngleRadians));
                    float angle=2*MathF.PI*random.NextSingle(), sin=MathF.Sqrt(MathF.Max(0,1-cos*cos));
                    dir=new(sin*MathF.Cos(angle),sin*MathF.Sin(angle),cos);
                    pos=new Vector3(dir.X,dir.Y,0)*settings.ShapeExtents; break;
                case SceneParticleShape.Circle:
                    float radius=MathF.Sqrt(random.NextSingle())*settings.ShapeExtents.X;
                    float theta=2*MathF.PI*random.NextSingle();
                    pos=new(radius*MathF.Cos(theta),radius*MathF.Sin(theta),0); break;
                case SceneParticleShape.Torus:
                    float major=MathF.Max(settings.ShapeExtents.X,1e-6f);
                    float minor=MathF.Max(settings.ShapeExtents.Y,0);
                    float crossAngle=2*MathF.PI*random.NextSingle();
                    float arcSample=random.NextSingle(), arc=Math.Clamp(settings.ShapeExtents.Z,0,2*MathF.PI);
                    float ratio=Math.Clamp(minor/major,0,1);
                    float s1x=1+ratio*MathF.Cos(crossAngle),s1z=ratio*MathF.Sin(crossAngle);
                    float s2x=1-ratio*MathF.Cos(crossAngle),s2z=s1z;
                    float split=s1x/MathF.Max(s1x+s2x,1e-6f);
                    float phi=arcSample<split ? arc*arcSample/MathF.Max(split,1e-6f) :
                        arc*(arcSample-split)/MathF.Max(1-split,1e-6f);
                    pos=major*new Vector3(MathF.Cos(phi)*s1x,MathF.Sin(phi)*s1x,s1z);
                    if(arcSample>=split) pos=major*new Vector3(MathF.Cos(phi)*s2x,MathF.Sin(phi)*s2x,s2z);
                    break;
                case SceneParticleShape.SequentialGrid:
                    uint nx=(uint)settings.ShapeGridCounts.X,ny=(uint)settings.ShapeGridCounts.Y,nz=(uint)settings.ShapeGridCounts.Z;
                    uint index=particleIndex+(uint)i;
                    uint zi=index%nz,yi=(index/nz)%ny,xi=index/(ny*nz);
                    float dx=nx>1 ? 2f*xi/(nx-1)-1 : 0;
                    float dy=ny>1 ? 2f*yi/(ny-1)-1 : 0;
                    float dz=nz>1 ? 2f*zi/(nz-1)-1 : 0;
                    pos=new(dx*settings.ShapeExtents.X,dy*settings.ShapeExtents.Y,dz*settings.ShapeExtents.Z);
                    dir=pos.LengthSquared()>1e-12f ? Vector3.Normalize(pos) : Vector3.UnitZ;
                    break;
                case SceneParticleShape.SequentialCircle:
                    float circleCount=settings.ShapeGridCounts.X;
                    float circleIndex=(particleIndex+(uint)i)%Math.Max(1,(uint)circleCount);
                    float circleAngle=circleIndex/circleCount*(2*MathF.PI);
                    Vector3 normal=Vector3.Normalize(settings.SequentialCircleNormal);
                    Vector3 up=Vector3.Normalize(settings.SequentialCircleUp-normal*Vector3.Dot(settings.SequentialCircleUp,normal));
                    Vector3 left=Vector3.Normalize(Vector3.Cross(normal,up));
                    pos=(MathF.Cos(circleAngle)*up+MathF.Sin(circleAngle)*left)*settings.ShapeExtents.X;
                    dir=Vector3.Normalize(pos);
                    break;
                case SceneParticleShape.Curve:
                    float curveIndex=(particleIndex+(uint)i)/settings.ShapeCurveIndexDivisor;
                    float curveScale=settings.ShapePositionCurve.Evaluate(Math.Clamp(curveIndex,0,1));
                    pos=settings.ShapeExtents*curveScale;
                    dir=pos.LengthSquared()>1e-12f ? Vector3.Normalize(pos) : Vector3.UnitZ;
                    break;
            }
            bool hasPositionOffset=settings.InitialPositionOffsetMin!=Vector3.Zero || settings.InitialPositionOffsetMax!=Vector3.Zero;
            if(hasPositionOffset)
            {
                Vector3 sample=settings.InitialPositionOffsetUniform
                    ? new Vector3(random.NextSingle())
                    : new Vector3(random.NextSingle(),random.NextSingle(),random.NextSingle());
                pos+=settings.InitialPositionOffsetMin+Vector3.Multiply(
                    settings.InitialPositionOffsetMax-settings.InitialPositionOffsetMin,sample);
            }
            if(settings.ShapeScale!=Vector3.One) pos*=settings.ShapeScale;
            float rotationT=Vector3.Distance(pos,settings.ShapeRotationCenter)/settings.ShapeRotationCurveInputMax;
            float shapeAngle=settings.ShapeRotationCurve.Evaluate(Math.Clamp(rotationT,0,1))*settings.ShapeRotationScale;
            if(MathF.Abs(shapeAngle)>1e-8f && settings.ShapeRotationAxis.LengthSquared()>1e-12f)
                pos=settings.ShapeRotationCenter+Vector3.Transform(pos-settings.ShapeRotationCenter,
                    Quaternion.CreateFromAxisAngle(Vector3.Normalize(settings.ShapeRotationAxis),shapeAngle));
            if(hasPositionOffset || settings.ShapeScale!=Vector3.One || MathF.Abs(shapeAngle)>1e-8f)
                dir=pos.LengthSquared()>1e-12f ? Vector3.Normalize(pos) : Vector3.UnitZ;
            Vector3 velocity=settings.UseInitialVelocityRange
                ? SampleVelocityRange(settings,random)
                : dir*settings.Speed.Sample(random);
            if(settings.Space==SceneParticleSpace.World)
            {
                pos=Vector3.Transform(pos,transform);
                var rotated=Vector3.TransformNormal(velocity,transform);
                float length=rotated.Length();
                velocity=length>1e-8f ? rotated*(velocity.Length()/length) : Vector3.Zero;
            }
            uint particleSeed=Hash(unchecked((uint)settings.Seed)+particleIndex+(uint)i);
            var p=new Particle { Position=pos, Velocity=velocity, Size=settings.StartSize, Birth=time,
                Lifetime=settings.LifetimeSeconds.Sample(random), Rotation=settings.RotationRadians.Sample(random),
                AngularSpeed=settings.AngularSpeedRadians.Sample(random),
                ColorMultiplySampleT=settings.ColorMultiplyRandomConstantPerParticle ? Random01(particleSeed^0x5bd1e995u) : 0,
                Seed=particleSeed,
                FlipbookInitialFrame=settings.FlipbookInitialFrameRange.Min==settings.FlipbookInitialFrameRange.Max
                    ? settings.FlipbookInitialFrameRange.Min : settings.FlipbookInitialFrameRange.Sample(random),
                OrbitSpeedMultiplier=settings.OrbitDistanceCurveMax>0 ?
                    settings.OrbitRandomness.Sample(random)*(settings.OrbitRandomDirection && random.NextSingle()<0.5f ? -1 : 1) : 1,
                Index=particles.Count };
            particles.Add(p); expirations.Enqueue(p,p.Birth+p.Lifetime);
        }
        particleIndex=uint.MaxValue-particleIndex<(uint)n ? uint.MaxValue : particleIndex+(uint)n;
    }

    private static Vector3 SampleVelocityRange(SceneParticleEmitterSettings settings,Random random)
    {
        Vector3 sample=settings.InitialVelocityRangeUniform
            ? new Vector3(random.NextSingle())
            : new Vector3(random.NextSingle(),random.NextSingle(),random.NextSingle());
        return settings.InitialVelocityRange.Min+Vector3.Multiply(
            settings.InitialVelocityRange.Max-settings.InitialVelocityRange.Min,sample);
    }
    private static bool FiniteMatrix(Matrix4x4 m) =>
        float.IsFinite(m.M11)&&float.IsFinite(m.M12)&&float.IsFinite(m.M13)&&float.IsFinite(m.M14)&&
        float.IsFinite(m.M21)&&float.IsFinite(m.M22)&&float.IsFinite(m.M23)&&float.IsFinite(m.M24)&&
        float.IsFinite(m.M31)&&float.IsFinite(m.M32)&&float.IsFinite(m.M33)&&float.IsFinite(m.M34)&&
        float.IsFinite(m.M41)&&float.IsFinite(m.M42)&&float.IsFinite(m.M43)&&float.IsFinite(m.M44);
    public SceneParticleBatch BuildBatch(Matrix4x4 localToWorld)
    {
        if(!FiniteMatrix(localToWorld)) throw new ArgumentException("Invalid emitter transform.",nameof(localToWorld));
        var result=new SceneParticle[particles.Count];
        int cells=settings.AtlasColumns*settings.AtlasRows;
        for(int i=0;i<result.Length;i++)
        {
            var p=particles[i]; double age=Math.Max(0,time-p.Birth);
            float life=(float)Math.Clamp(age/p.Lifetime,0,1), dt=(float)age, speed=p.Velocity.Length();
            float sizeT=SampleTime(settings.SizeOverLifeSampleMode,life,speed,settings.CurveSpeedRange,p.Seed,
                settings.SizeOverLifeSampleTime);
            float sizeValue=settings.SizeOverLife.Evaluate(sizeT);
            Vector2 size=new(MathF.Max(0,Compose(p.Size.X,sizeValue,settings.SizeOverLifeComposition)),
                MathF.Max(0,Compose(p.Size.Y,sizeValue,settings.SizeOverLifeComposition)));
            float colorT=SampleTime(settings.ColorOverLifeSampleMode,life,speed,settings.CurveSpeedRange,p.Seed,
                settings.ColorOverLifeSampleTime);
            Vector4 colorCurve=settings.ColorOverLife.Evaluate(colorT);
            Vector4 color=new(Compose(settings.StartColor.X,colorCurve.X,settings.ColorOverLifeComposition),
                Compose(settings.StartColor.Y,colorCurve.Y,settings.ColorOverLifeComposition),
                Compose(settings.StartColor.Z,colorCurve.Z,settings.ColorOverLifeComposition),
                Compose(settings.StartColor.W,colorCurve.W,settings.AlphaOverLifeComposition));
            double frame=p.FlipbookInitialFrame+
                (settings.FlipbookMode==SceneParticleFlipbookMode.FixedRate ? age*settings.FlipbookFrameRate : life*cells);
            if(settings.FlipbookMode==SceneParticleFlipbookMode.FixedRate) frame%=cells;
            frame=Math.Floor(Math.Max(0,frame));
            int cell=Math.Min(cells-1,(int)frame);
            Vector4 uv=new((cell%settings.AtlasColumns)/(float)settings.AtlasColumns,
                (cell/settings.AtlasColumns)/(float)settings.AtlasRows,
                1f/settings.AtlasColumns,1f/settings.AtlasRows);
            Vector3 position=p.Position+p.Velocity*dt+settings.Gravity*(.5f*dt*dt)+settings.EmitterOffset;
            Vector3 pos=settings.Space==SceneParticleSpace.Local ? Vector3.Transform(position,localToWorld) : position;
            // The renderer requires positive dimensions. A zero-size particle is omitted below.
            result[i]=new(pos,size,color*
                settings.ColorMultiplyOverLife.Evaluate(settings.ColorMultiplyRandomConstantPerParticle
                    ? p.ColorMultiplySampleT : life),p.Rotation+p.AngularSpeed*dt,uv);
        }
        return new(result.Where(p=>p.Size.X>0 && p.Size.Y>0 && p.Color.W>0).ToArray(),settings.Texture,settings.Blend);
    }
}
