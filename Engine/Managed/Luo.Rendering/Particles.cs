using Luo.Engine;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Luo.Rendering;

// Size is the full width and height in world units. Rotation is counterclockwise
// in the camera plane in radians. Color is linear, with straight alpha.
public readonly record struct BillboardParticle(Vector3 Position,Vector2 Size,Vector4 Color,
    float Rotation=0,Vector4? Uv=null);
public enum ParticleBlend { Alpha=0, Additive=1, Premultiplied=2, Opaque=3 }
public readonly record struct GpuParticleDraw(uint EmitterId,string? Texture,ParticleBlend Blend,Vector3 SortPosition,
    SceneParticleOutput Output=SceneParticleOutput.Billboard);
// One GPU birth request. Count is expanded on the GPU; Color is linear straight-alpha HDR.
[StructLayout(LayoutKind.Sequential)]
public readonly struct GpuParticleEmitRequest
{
    public readonly Vector3 Position;
    public readonly float Size;
    public readonly Vector3 Velocity;
    public readonly float Lifetime;
    public readonly Vector4 Color;
    public readonly float Rotation, AngularSpeed;
    public readonly uint Seed, Count, EmitterId;
    public readonly float SizeY;
    public readonly uint IndexOffset, Pad1;
    public readonly Quaternion ShapeRotation;
    public GpuParticleEmitRequest(Vector3 position,float size,Vector3 velocity,float lifetime,
        Vector4 color,uint count,uint emitterId,float sizeY,uint seed=1,float rotation=0,float angularSpeed=0,
        Quaternion? shapeRotation=null,uint indexOffset=0)
    { Position=position; Size=size; Velocity=velocity; Lifetime=lifetime; Color=color;
      Count=count; EmitterId=emitterId; SizeY=sizeY; Seed=seed; Rotation=rotation; AngularSpeed=angularSpeed;
      IndexOffset=indexOffset; Pad1=0; ShapeRotation=shapeRotation ?? Quaternion.Identity; }
    public GpuParticleEmitRequest(Vector3 position,float size,Vector3 velocity,float lifetime,
        Vector4 color,uint count,uint emitterId,uint seed=1,float rotation=0,float angularSpeed=0)
        : this(position,size,velocity,lifetime,color,count,emitterId,size,seed,rotation,angularSpeed,null) { }
}
// UV uses a top-left origin. A null UV selects the entire texture.
public sealed record ParticleBatch(IReadOnlyList<BillboardParticle> Particles,string? Texture=null,
    ParticleBlend Blend=ParticleBlend.Alpha);

[StructLayout(LayoutKind.Sequential)]
internal struct ParticleData
{
    public Vector3 Position;
    public float Rotation;
    public Vector2 Size, Padding;
    public Vector4 Color, Uv;
}
internal static unsafe class ParticleNative
{
    [DllImport("LuoNative",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    internal static extern int LuoRendererDrawParticles(nint renderer,ParticleData* particles,int count,
        uint texture,Vector3 right,Vector3 up,int blend);
    [DllImport("LuoNative",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    internal static extern int LuoRendererEmitGpuParticles(nint renderer,GpuParticleEmitRequest* requests,int count);
    [DllImport("LuoNative",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    internal static extern int LuoRendererGpuParticleStep(nint renderer,float deltaTime,Vector3 gravity,float drag);
    [DllImport("LuoNative",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    internal static extern int LuoRendererConfigureGpuParticleEmitter(nint renderer,uint emitterId,
        GpuParticleEmitterDefinitionData* definition);
    [DllImport("LuoNative",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    internal static extern int LuoRendererDrawGpuParticles(nint renderer,GpuParticleDrawData* draw);
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct GpuParticleDrawData
{
    public Vector3 Right,Up;
    public float SortDepth;
    public uint Texture;
    public int Blend;
    public uint EmitterId;
    public uint Output;
    public uint MeshPrimitive;
    public uint NoiseTexture;
    public uint NormalTexture;
    public Vector3 LineTargetOffset;
    public float AlphaClipThreshold;
    public float AlphaAnimationTime,AlphaAnimationDuration,AlphaAnimationPeriod;
    public uint AlphaAnimationCurveCount,AlphaAnimationFlags;
    public uint SortFlags;
    public fixed float AlphaAnimationLut[64];
    public Vector3 OutputColor;
    public uint LitOutput;
    public uint PlanarPrimitive;
    public float PlanarCropFactor;
    public float NormalBendingFactor;
    public uint ReceiveShadows;
    public float SizeScale;
    public uint SubpixelAA,LineScaleWithParticleSize,LineCentered;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct GpuParticleEmitterDefinitionData
{
    public uint Shape,Space,SubEmitterId,SubEmitterCount;
    public uint SubEmitterTrigger,LutCount,Flags,Reserved0;
    public Vector3 ShapeExtents;
    public float ConeAngle;
    public Vector3 ShapeGridCounts;
    public uint ShapeOffsetPackedX;
    public float SpeedMin,SpeedMax,LifetimeMin,LifetimeMax;
    public float RotationMinRadians,RotationMaxRadians,AngularSpeedMinRadians,AngularSpeedMaxRadians;
    public float VelocityDivergence,Drag,TurbulenceIntensity,TurbulenceFrequency;
    public float SubEmitterTime,CollisionBounce,MaxSizeScale,Reserved1;
    public Vector3 Gravity;
    public uint MaxParticles;
    public Vector3 Force;
    public float ForcePad;
    public Vector3 VelocityOverLife;
    public float VelocityPad;
    public Vector4 CollisionPlane;
    public Matrix4x4 EmitterTransform;
    public uint ForceFieldCount;
    public fixed float Reserved2[3];
    public fixed byte ForceFields[144];
    public fixed float SizeLut[32];
    public fixed float ColorLut[128];
    public fixed float ColorMultiplyLut[128];
    public uint MaterialMode,MeshPrimitive;
    public float AlphaPower,AlphaScale;
    public float PortalRadius,DistortionThickness,DisplacementAngle,DistortionIntensity;
    public float NoiseIntensity,NoiseTime,AlphaClipThreshold;
    public uint ShapeOffsetPackedY;
    public uint AtlasColumns,AtlasRows,FlipbookMode;
    public float FlipbookFrameRate;
    public float MaxOutputExtent;
    public Vector3 ShapeScale;
    public Vector3 InitialVelocityMin,InitialVelocityMax,OrbitCenter,OrbitAxis;
    public float OrbitAngularSpeedRadians,OrbitRandomnessMin,OrbitRandomnessMax;
    public uint OrbitAnglePerStep;
    public Vector3 SequentialCircleNormal,SequentialCircleUp;
    public float FlipbookInitialFrameMin,FlipbookInitialFrameMax;
    public fixed float ShapePositionCurveLut[16];
    public fixed float ShapeRotationCurveLut[16];
    public fixed float OrbitDistanceCurveLut[16];
    public float ShapeCurveIndexDivisor,ShapeRotationCurveInputMax,ShapeRotationScale,OrbitDistanceCurveMax;
    public Vector3 ShapeRotationCenter; public uint ShapeOffsetPackedZ;
    public Vector3 ShapeRotationAxis; public float PortalDepthFadeDistance;
    public float CameraFadeFadedDistance,CameraFadeVisibleDistance;
    public uint CameraFadeMode,CameraFadeCullWhenFaded;
    public Vector3 TurbulenceOffset; public float TurbulencePersistence;
    public float TurbulenceLacunarity,MassDensityKgPerCubicMeter;
    public uint TurbulenceOctaves,TurbulenceMode;
    public float CurveSpeedMin,CurveSpeedMax,SizeSampleTime,ColorSampleTime;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuParticleForceFieldData
{
    public uint Type;
    public float Strength,Radius;
    public Vector3 Position,Direction;
}

public sealed partial class Renderer
{
    private const int MaxParticlesPerView=262144;
    private const uint EmitterShapeOffsetUniform=1u<<19;
    private const uint EmitterVelocityRangeUniform=1u<<20;
    private const uint EmitterNoiseTimeFollowsEffectTime=1u<<21;
    private const uint EmitterClearParticles=1u<<22;
    private readonly List<(int Offset,int Count,uint Texture,ParticleBlend Blend)> preparedParticleBatches=new(16);
    private ParticleData[] particleUploadBuffer=[];
    private readonly Dictionary<(string Root,string Name,bool Srgb),uint> particleTextures=new();
    private static bool ParticleFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
    private static bool ParticleFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    private static bool ParticleFinite(Vector4 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && float.IsFinite(v.W);
    private static Vector3 EmitterTransformScale(Matrix4x4 transform)
    {
        if(!Matrix4x4.Decompose(transform,out var scale,out _,out _))
            throw new ArgumentException("GPU particle emitter transform must be decomposable.",nameof(transform));
        return scale;
    }
    private static uint PackHalfRange(float min,float max)
    {
        if(!float.IsFinite(min) || !float.IsFinite(max) || MathF.Abs(min)>65504 || MathF.Abs(max)>65504)
            throw new ArgumentException("GPU particle position offsets must fit in finite half precision.");
        ushort low=unchecked((ushort)BitConverter.HalfToInt16Bits((Half)min));
        ushort high=unchecked((ushort)BitConverter.HalfToInt16Bits((Half)max));
        return low|((uint)high<<16);
    }

    public unsafe void EmitGpuParticles(ReadOnlySpan<GpuParticleEmitRequest> requests)
    {
        if (Marshal.SizeOf<GpuParticleEmitRequest>()!=96)
            throw new TypeLoadException("GPU particle request ABI layout mismatch.");
        fixed (GpuParticleEmitRequest* data=requests)
            Check(ParticleNative.LuoRendererEmitGpuParticles(handle,data,requests.Length));
    }

    // Call once per fixed simulation tick before Begin; every view then draws the same pool.
    public void StepGpuParticles(float deltaTime,Vector3 gravity,float drag)
    {
        if (!float.IsFinite(deltaTime) || !ParticleFinite(gravity) || !float.IsFinite(drag))
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        Check(ParticleNative.LuoRendererGpuParticleStep(handle,deltaTime,gravity,drag));
    }

    public unsafe void ConfigureGpuParticleEmitter(uint emitterId,SceneParticleEmitterSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ConfigureGpuParticleEmitter(emitterId,settings,settings.EmitterTransform,settings.SimulationPaused);
    }

    public unsafe void ConfigureGpuParticleEmitter(uint emitterId,SceneParticleEmitterSettings settings,
        Matrix4x4 emitterTransform,bool simulationPaused,bool clearParticles=false)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if(settings.ForceFields is null || settings.ForceFields.Count>4 ||
           settings.SizeOverLife is null || settings.ColorOverLife is null || settings.ColorMultiplyOverLife is null ||
           !Enum.IsDefined(settings.Shape) || !ParticleFinite(settings.ShapeGridCounts) ||
           !settings.InitialVelocityRange.Valid || !ParticleFinite(settings.OrbitCenter) ||
           !ParticleFinite(settings.OrbitAxis) || !float.IsFinite(settings.OrbitAngularSpeedRadians) ||
           !settings.OrbitRandomness.Valid || settings.OrbitRandomness.Min<0 ||
           !settings.FlipbookInitialFrameRange.Valid || settings.FlipbookInitialFrameRange.Min<0 ||
           settings.FlipbookInitialFrameRange.Max>=settings.AtlasColumns*settings.AtlasRows ||
           settings.ShapePositionCurve is null || settings.ShapeRotationCurve is null || settings.OrbitDistanceCurve is null ||
           !float.IsFinite(settings.ShapeCurveIndexDivisor) || settings.ShapeCurveIndexDivisor<=0 ||
           !float.IsFinite(settings.ShapeRotationCurveInputMax) || settings.ShapeRotationCurveInputMax<=0 ||
           !float.IsFinite(settings.ShapeRotationScale) || !float.IsFinite(settings.OrbitDistanceCurveMax) || settings.OrbitDistanceCurveMax<0 ||
           !ParticleFinite(settings.ShapeRotationCenter) || !ParticleFinite(settings.ShapeRotationAxis) ||
           !float.IsFinite(settings.CameraFadeFadedDistance) || settings.CameraFadeFadedDistance<0 ||
           !float.IsFinite(settings.CameraFadeVisibleDistance) || settings.CameraFadeVisibleDistance<=settings.CameraFadeFadedDistance ||
           !Enum.IsDefined(settings.CameraFadeMode) ||
           (settings.Shape==SceneParticleShape.Curve && settings.ShapeRotationScale!=0 && settings.ShapeRotationAxis.LengthSquared()<1e-12f) ||
           (settings.OrbitDistanceCurveMax>0 && settings.OrbitAxis.LengthSquared()<1e-12f) ||
           !ParticleFinite(settings.SequentialCircleNormal) || !ParticleFinite(settings.SequentialCircleUp) ||
           (MathF.Abs(settings.OrbitAngularSpeedRadians)>1e-8f && settings.OrbitAxis.LengthSquared()<1e-12f) ||
           (settings.Shape==SceneParticleShape.SequentialCircle &&
            (settings.ShapeExtents.X<=0 || settings.ShapeGridCounts.X<1 || settings.SequentialCircleNormal.LengthSquared()<1e-12f ||
             settings.SequentialCircleUp.LengthSquared()<1e-12f ||
             Vector3.Cross(settings.SequentialCircleNormal,settings.SequentialCircleUp).LengthSquared()<1e-12f)) ||
           !settings.RotationRadians.Valid || !settings.AngularSpeedRadians.Valid ||
           settings.ShapeGridCounts.X<1 || settings.ShapeGridCounts.Y<1 || settings.ShapeGridCounts.Z<1 ||
           settings.ShapeGridCounts.X>65535 || settings.ShapeGridCounts.Y>65535 || settings.ShapeGridCounts.Z>65535 ||
           MathF.Abs(settings.ShapeGridCounts.X-MathF.Round(settings.ShapeGridCounts.X))>1e-5f ||
           MathF.Abs(settings.ShapeGridCounts.Y-MathF.Round(settings.ShapeGridCounts.Y))>1e-5f ||
           MathF.Abs(settings.ShapeGridCounts.Z-MathF.Round(settings.ShapeGridCounts.Z))>1e-5f ||
           (settings.Shape==SceneParticleShape.SequentialGrid &&
            (double)settings.ShapeGridCounts.X*settings.ShapeGridCounts.Y*settings.ShapeGridCounts.Z>262144) ||
           !Enum.IsDefined(settings.Alignment) || !Enum.IsDefined(settings.Output) ||
           settings.MaxParticles<1 || settings.MaxParticles>MaxParticlesPerView ||
           !Enum.IsDefined(settings.MeshPrimitive) || !Enum.IsDefined(settings.MaterialMode) ||
           !ParticleFinite(settings.LineTargetOffset) || !float.IsFinite(settings.MaxOutputExtent) || settings.MaxOutputExtent<0 ||
           (settings.MaterialMode==SceneParticleMaterialMode.PortalDistortion &&
            (settings.Output!=SceneParticleOutput.Mesh || string.IsNullOrWhiteSpace(settings.NoiseTexture))) ||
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
           settings.AtlasColumns<1 || settings.AtlasRows<1 ||
           (long)settings.AtlasColumns*settings.AtlasRows>65536 || !Enum.IsDefined(settings.FlipbookMode) ||
           !float.IsFinite(settings.FlipbookFrameRate) || settings.FlipbookFrameRate<0 ||
           !float.IsFinite(settings.SoftParticleFadeDistance) ||
            settings.SoftParticleFadeDistance<0 ||
            !Enum.IsDefined(settings.SizeOverLifeComposition) || !Enum.IsDefined(settings.SizeOverLifeSampleMode) ||
            !Enum.IsDefined(settings.ColorOverLifeComposition) || !Enum.IsDefined(settings.AlphaOverLifeComposition) ||
            !Enum.IsDefined(settings.ColorOverLifeSampleMode) || !settings.CurveSpeedRange.Valid ||
            (settings.SizeOverLifeSampleMode==ParticleCurveSampleMode.BySpeed && settings.CurveSpeedRange.Min>=settings.CurveSpeedRange.Max) ||
            (settings.ColorOverLifeSampleMode==ParticleCurveSampleMode.BySpeed && settings.CurveSpeedRange.Min>=settings.CurveSpeedRange.Max) ||
            !float.IsFinite(settings.SizeOverLifeSampleTime) || !float.IsFinite(settings.ColorOverLifeSampleTime))
            throw new ArgumentException("Invalid GPU particle emitter settings.",nameof(settings));
        if (Marshal.SizeOf<GpuParticleEmitterDefinitionData>()!=2048 || Marshal.SizeOf<GpuParticleForceFieldData>()!=36)
            throw new TypeLoadException("GPU particle emitter definition ABI layout mismatch.");
        if(Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.EmitterTransform)).ToInt32()!=192 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ForceFields)).ToInt32()!=272 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.SizeLut)).ToInt32()!=416 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ColorLut)).ToInt32()!=544 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ColorMultiplyLut)).ToInt32()!=1056 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.MaterialMode)).ToInt32()!=1568 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.PortalRadius)).ToInt32()!=1584 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.AtlasColumns)).ToInt32()!=1616 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.MaxOutputExtent)).ToInt32()!=1632 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.InitialVelocityMin)).ToInt32()!=1648 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.InitialVelocityMax)).ToInt32()!=1660 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.OrbitCenter)).ToInt32()!=1672 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.OrbitAxis)).ToInt32()!=1684 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.OrbitAngularSpeedRadians)).ToInt32()!=1696 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.OrbitRandomnessMin)).ToInt32()!=1700 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.OrbitRandomnessMax)).ToInt32()!=1704 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.OrbitAnglePerStep)).ToInt32()!=1708 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.SequentialCircleNormal)).ToInt32()!=1712 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.SequentialCircleUp)).ToInt32()!=1724 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.FlipbookInitialFrameMin)).ToInt32()!=1736 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ShapePositionCurveLut)).ToInt32()!=1744 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ShapeRotationCurveLut)).ToInt32()!=1808 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.OrbitDistanceCurveLut)).ToInt32()!=1872 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ShapeCurveIndexDivisor)).ToInt32()!=1936 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ShapeRotationCenter)).ToInt32()!=1952 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ShapeRotationAxis)).ToInt32()!=1968 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.MaxParticles)).ToInt32()!=140 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.CameraFadeFadedDistance)).ToInt32()!=1984 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.CameraFadeMode)).ToInt32()!=1992 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.TurbulenceOffset)).ToInt32()!=2000 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.TurbulencePersistence)).ToInt32()!=2012 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.TurbulenceLacunarity)).ToInt32()!=2016 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.MassDensityKgPerCubicMeter)).ToInt32()!=2020 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.TurbulenceOctaves)).ToInt32()!=2024 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.TurbulenceMode)).ToInt32()!=2028 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ShapeOffsetPackedX)).ToInt32()!=60 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ShapeOffsetPackedY)).ToInt32()!=1612 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ShapeScale)).ToInt32()!=1636 ||
            Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ShapeOffsetPackedZ)).ToInt32()!=1964 ||
            Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.PortalDepthFadeDistance)).ToInt32()!=1980 ||
            Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.CurveSpeedMin)).ToInt32()!=2032 ||
            Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.CurveSpeedMax)).ToInt32()!=2036 ||
            Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.SizeSampleTime)).ToInt32()!=2040 ||
            Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ColorSampleTime)).ToInt32()!=2044)
            throw new TypeLoadException("GPU particle emitter definition field offsets mismatch.");
        var data=new GpuParticleEmitterDefinitionData {
            Shape=(uint)settings.Shape,Space=(uint)settings.Space,Reserved0=(uint)settings.Alignment,
            SubEmitterId=settings.SubEmitterId ?? uint.MaxValue,SubEmitterCount=(uint)settings.SubEmitterCount,
            SubEmitterTrigger=(uint)settings.SubEmitterTrigger,LutCount=32,
            Flags=(settings.UseSpeedRange ? 1u : 0u) | (settings.UseLifetimeRange ? 2u : 0u) |
                (simulationPaused ? 4u : 0u) | (settings.UseInitialVelocityRange ? 8u : 0u) |
                (settings.OrbitRandomDirection ? 16u : 0u) |
                (settings.ColorMultiplyRandomConstantPerParticle ? 32u : 0u) |
                ((uint)settings.SizeOverLifeComposition<<6) | ((uint)settings.SizeOverLifeSampleMode<<8) |
                ((uint)settings.ColorOverLifeComposition<<11) | ((uint)settings.ColorOverLifeSampleMode<<13) |
                ((uint)settings.AlphaOverLifeComposition<<16) |
                (settings.SubEmitterClampToOne ? 1u<<18 : 0u) |
                (settings.InitialPositionOffsetUniform ? EmitterShapeOffsetUniform : 0u) |
                (settings.InitialVelocityRangeUniform ? EmitterVelocityRangeUniform : 0u) |
                (settings.NoiseTimeFollowsEffectTime ? EmitterNoiseTimeFollowsEffectTime : 0u) |
                (clearParticles ? EmitterClearParticles : 0u),
            ShapeExtents=settings.ShapeExtents,ConeAngle=settings.ConeAngleRadians,
            ShapeGridCounts=settings.ShapeGridCounts,
            SpeedMin=settings.Speed.Min,SpeedMax=settings.Speed.Max,
            LifetimeMin=settings.LifetimeSeconds.Min,LifetimeMax=settings.LifetimeSeconds.Max,
            RotationMinRadians=settings.RotationRadians.Min,RotationMaxRadians=settings.RotationRadians.Max,
            AngularSpeedMinRadians=settings.AngularSpeedRadians.Min,AngularSpeedMaxRadians=settings.AngularSpeedRadians.Max,
            VelocityDivergence=settings.VelocityDivergenceRadians,Drag=settings.Drag,
            TurbulenceIntensity=settings.TurbulenceIntensity,TurbulenceFrequency=settings.TurbulenceFrequency,
            SubEmitterTime=settings.SubEmitterTime,CollisionBounce=settings.CollisionBounce,
            Gravity=settings.Gravity,MaxParticles=(uint)settings.MaxParticles,
            Force=settings.Force,VelocityOverLife=settings.VelocityOverLife,
            CollisionPlane=settings.CollisionPlane,EmitterTransform=emitterTransform,
            Reserved1=settings.SoftParticleFadeDistance,
            ForceFieldCount=(uint)settings.ForceFields.Count,
            MaterialMode=(uint)settings.MaterialMode,MeshPrimitive=(uint)settings.MeshPrimitive,
            AlphaPower=settings.AlphaPower,AlphaScale=settings.AlphaScale,
            PortalRadius=settings.PortalRadius,DistortionThickness=settings.DistortionThickness,
            DisplacementAngle=settings.DisplacementAngle,DistortionIntensity=settings.DistortionIntensity,
            NoiseIntensity=settings.NoiseIntensity,NoiseTime=settings.NoiseTime,
            AlphaClipThreshold=settings.AlphaClipThreshold,
            AtlasColumns=(uint)settings.AtlasColumns,AtlasRows=(uint)settings.AtlasRows,
            FlipbookMode=(uint)settings.FlipbookMode|(settings.FlipbookBlendFrames ? 2u : 0u),
            FlipbookFrameRate=settings.FlipbookFrameRate,MaxOutputExtent=settings.MaxOutputExtent,
            InitialVelocityMin=settings.InitialVelocityRange.Min,InitialVelocityMax=settings.InitialVelocityRange.Max,
            OrbitCenter=settings.OrbitCenter,OrbitAxis=settings.OrbitAxis,
            OrbitAngularSpeedRadians=settings.OrbitAngularSpeedRadians,
            OrbitRandomnessMin=settings.OrbitRandomness.Min,OrbitRandomnessMax=settings.OrbitRandomness.Max,
            OrbitAnglePerStep=settings.OrbitAnglePerStep ? 1u : 0u,
            ShapeScale=settings.Space==SceneParticleSpace.World
                ? Vector3.Multiply(settings.ShapeScale,EmitterTransformScale(settings.EmitterTransform))
                : settings.ShapeScale,
            ShapeOffsetPackedX=PackHalfRange(settings.InitialPositionOffsetMin.X,settings.InitialPositionOffsetMax.X),
            ShapeOffsetPackedY=PackHalfRange(settings.InitialPositionOffsetMin.Y,settings.InitialPositionOffsetMax.Y),
            ShapeOffsetPackedZ=PackHalfRange(settings.InitialPositionOffsetMin.Z,settings.InitialPositionOffsetMax.Z),
            SequentialCircleNormal=settings.SequentialCircleNormal,SequentialCircleUp=settings.SequentialCircleUp,
            FlipbookInitialFrameMin=settings.FlipbookInitialFrameRange.Min,
            FlipbookInitialFrameMax=settings.FlipbookInitialFrameRange.Max,
            ShapeCurveIndexDivisor=settings.ShapeCurveIndexDivisor,
            ShapeRotationCurveInputMax=settings.ShapeRotationCurveInputMax,
            ShapeRotationScale=settings.ShapeRotationScale,OrbitDistanceCurveMax=settings.OrbitDistanceCurveMax,
            ShapeRotationCenter=settings.ShapeRotationCenter,ShapeRotationAxis=settings.ShapeRotationAxis,
            PortalDepthFadeDistance=settings.PortalDepthFadeDistance,
            CameraFadeFadedDistance=settings.CameraFadeFadedDistance,
            CameraFadeVisibleDistance=settings.CameraFadeVisibleDistance,
            CameraFadeMode=(uint)settings.CameraFadeMode,
            CameraFadeCullWhenFaded=settings.CameraFadeCullWhenFaded ? 1u : 0u,
            TurbulenceOffset=settings.TurbulenceOffset,TurbulencePersistence=settings.TurbulencePersistence,
            TurbulenceLacunarity=settings.TurbulenceLacunarity,
            MassDensityKgPerCubicMeter=settings.MassDensityKgPerCubicMeter,
            TurbulenceOctaves=(uint)settings.TurbulenceOctaves,TurbulenceMode=(uint)settings.TurbulenceMode,
            CurveSpeedMin=settings.CurveSpeedRange.Min,CurveSpeedMax=settings.CurveSpeedRange.Max,
            SizeSampleTime=settings.SizeOverLifeSampleTime,ColorSampleTime=settings.ColorOverLifeSampleTime
        };
        float* shapePositionCurve=data.ShapePositionCurveLut;
        float* shapeRotationCurve=data.ShapeRotationCurveLut;
        float* orbitDistanceCurve=data.OrbitDistanceCurveLut;
        for(int i=0;i<16;i++)
        {
            float time=i/15f;
            shapePositionCurve[i]=settings.ShapePositionCurve.Evaluate(time);
            shapeRotationCurve[i]=settings.ShapeRotationCurve.Evaluate(time);
            orbitDistanceCurve[i]=settings.OrbitDistanceCurve.Evaluate(time);
        }
        float* reserved=data.Reserved2;
        reserved[0]=(uint)settings.Output;
        reserved[1]=settings.StartSizeRange.Min; reserved[2]=settings.StartSizeRange.Max;
        byte* raw=data.ForceFields;
        {
            var fields=(GpuParticleForceFieldData*)raw;
            for(int i=0;i<settings.ForceFields.Count;i++)
            {
                var f=settings.ForceFields[i];
                fields[i]=new GpuParticleForceFieldData { Type=(uint)f.Type,Strength=f.Strength,
                    Radius=f.Radius,Position=f.Position,Direction=f.Direction };
            }
        }
        float* sizes=data.SizeLut;
        float* colors=data.ColorLut;
        float* colorMultiply=data.ColorMultiplyLut;
        {
            float maximumCurveValue=float.NegativeInfinity;
            for(int i=0;i<32;i++)
            {
                float t=i/31f, size=settings.SizeCurveOnCpu ? 1 : settings.SizeOverLife.Evaluate(t);
                Vector4 color=settings.ColorOverLife.Evaluate(t);
                Vector4 multiply=settings.ColorMultiplyOverLife.Evaluate(t);
                if(!float.IsFinite(size) || MathF.Abs(size)>65504 || !ParticleFinite(color) || !ParticleFinite(multiply))
                    throw new ArgumentException("GPU particle curve values must fit finite half precision.",nameof(settings));
                sizes[i]=size; maximumCurveValue=MathF.Max(maximumCurveValue,size);
                int j=i*4; colors[j]=color.X; colors[j+1]=color.Y; colors[j+2]=color.Z; colors[j+3]=color.W;
                colorMultiply[j]=multiply.X; colorMultiply[j+1]=multiply.Y;
                colorMultiply[j+2]=multiply.Z; colorMultiply[j+3]=multiply.W;
            }
            float minimumBaseSize=settings.StartSizeRange.Min>0 ? settings.StartSizeRange.Min :
                MathF.Min(settings.StartSize.X,settings.StartSize.Y);
            float maximumBaseSize=settings.StartSizeRange.Max>0 ? settings.StartSizeRange.Max :
                MathF.Max(settings.StartSize.X,settings.StartSize.Y);
            float maximumEffectiveSize=settings.SizeOverLifeComposition switch
            {
                ParticleCurveComposition.Add => maximumBaseSize+maximumCurveValue,
                ParticleCurveComposition.Overwrite => maximumCurveValue,
                _ => maximumBaseSize*MathF.Max(0,maximumCurveValue)
            };
            data.MaxSizeScale=MathF.Max(0,maximumEffectiveSize)/minimumBaseSize;
            if(!float.IsFinite(data.MaxSizeScale))
                throw new ArgumentException("GPU particle maximum size scale must be finite.",nameof(settings));
        }
        Check(ParticleNative.LuoRendererConfigureGpuParticleEmitter(handle,emitterId,&data));
    }

    public unsafe void DrawGpuParticles(uint emitterId,string? texture,string contentRoot,Vector3 right,Vector3 up,
        float sortDepth,ParticleBlend blend=ParticleBlend.Alpha,SceneParticleOutput output=SceneParticleOutput.Billboard,
        SceneParticleMeshPrimitive meshPrimitive=SceneParticleMeshPrimitive.Cube,string? noiseTexture=null,
        string? normalTexture=null,Vector3 lineTargetOffset=default,float alphaClipThreshold=0,
        float alphaAnimationTime=0,float alphaAnimationDuration=0,float alphaAnimationPeriod=0,
        uint alphaAnimationFlags=0,float[]? alphaAnimationLut=null,Vector3? outputColor=null,bool litOutput=false,
        SceneParticlePlanarPrimitive planarPrimitive=SceneParticlePlanarPrimitive.Quad,float planarCropFactor=0.293f,
        float normalBendingFactor=0,bool receiveShadows=false,float sizeScale=1,bool subpixelAA=false,
        bool lineScaleWithParticleSize=false,bool lineCentered=false,uint sortFlags=0)
    {
        if (!ParticleFinite(right) || !ParticleFinite(up) || !float.IsFinite(sortDepth) || !Enum.IsDefined(blend) ||
            !Enum.IsDefined(output) || !Enum.IsDefined(meshPrimitive) || !ParticleFinite(lineTargetOffset) ||
            !float.IsFinite(alphaClipThreshold) || alphaClipThreshold<0 || alphaClipThreshold>1 ||
            !float.IsFinite(alphaAnimationTime) || !float.IsFinite(alphaAnimationDuration) || alphaAnimationDuration<0 ||
            !float.IsFinite(alphaAnimationPeriod) || alphaAnimationPeriod<0 || alphaAnimationFlags>3 ||
            !Enum.IsDefined(planarPrimitive) || !float.IsFinite(planarCropFactor) || planarCropFactor<0 || planarCropFactor>1 ||
            !float.IsFinite(normalBendingFactor) || normalBendingFactor<0 || normalBendingFactor>1 ||
            !float.IsFinite(sizeScale) || sizeScale<=0 || (sortFlags&~31u)!=0 ||
            ((sortFlags&1u)!=0 && ((sortFlags>>1)&3u)==3u) ||
            (alphaAnimationLut is { Length: >64 }) ||
            (alphaAnimationLut is { Length: >0 } && alphaAnimationDuration<=0) ||
            (outputColor.HasValue && !ParticleFinite(outputColor.Value)))
            throw new ArgumentException("Invalid GPU particle draw parameters.");
        uint textureId=ParticleTexture(texture,contentRoot,true);
        uint noiseTextureId=ParticleTexture(noiseTexture,contentRoot,false);
        uint normalTextureId=ParticleTexture(normalTexture,contentRoot,false);
        var draw=new GpuParticleDrawData { Right=right,Up=up,SortDepth=sortDepth,Texture=textureId,Blend=(int)blend,
            EmitterId=emitterId,Output=(uint)output,MeshPrimitive=(uint)meshPrimitive,
            NoiseTexture=noiseTextureId,NormalTexture=normalTextureId,LineTargetOffset=lineTargetOffset,
            AlphaClipThreshold=alphaClipThreshold,AlphaAnimationTime=alphaAnimationTime,
            AlphaAnimationDuration=alphaAnimationDuration,AlphaAnimationPeriod=alphaAnimationPeriod,
            AlphaAnimationCurveCount=(uint)(alphaAnimationLut?.Length??0),AlphaAnimationFlags=alphaAnimationFlags,
            OutputColor=outputColor??Vector3.One,LitOutput=litOutput ? 1u : 0u,
            PlanarPrimitive=(uint)planarPrimitive,PlanarCropFactor=planarCropFactor,
            NormalBendingFactor=normalBendingFactor,ReceiveShadows=receiveShadows ? 1u : 0u,SizeScale=sizeScale,
            SubpixelAA=subpixelAA ? 1u : 0u,
            LineScaleWithParticleSize=lineScaleWithParticleSize ? 1u : 0u,
            LineCentered=lineCentered ? 1u : 0u,SortFlags=sortFlags };
        if(alphaAnimationLut is { Length: >0 })
            for(int i=0;i<alphaAnimationLut.Length;i++)
            {
                if(!float.IsFinite(alphaAnimationLut[i]))
                    throw new ArgumentException("Output animation LUT must contain finite values.",nameof(alphaAnimationLut));
                draw.AlphaAnimationLut[i]=alphaAnimationLut[i];
            }
        if (Marshal.SizeOf<GpuParticleDrawData>()!=400)
            throw new TypeLoadException("GPU particle draw ABI layout mismatch.");
        if (Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.NoiseTexture)).ToInt32()!=48 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.NormalTexture)).ToInt32()!=52 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.LineTargetOffset)).ToInt32()!=56 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.AlphaClipThreshold)).ToInt32()!=68 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.AlphaAnimationCurveCount)).ToInt32()!=84 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.SortFlags)).ToInt32()!=92 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.AlphaAnimationLut)).ToInt32()!=96 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.OutputColor)).ToInt32()!=352 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.PlanarPrimitive)).ToInt32()!=368 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.PlanarCropFactor)).ToInt32()!=372 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.NormalBendingFactor)).ToInt32()!=376 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.ReceiveShadows)).ToInt32()!=380 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.SizeScale)).ToInt32()!=384 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.SubpixelAA)).ToInt32()!=388 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.LineScaleWithParticleSize)).ToInt32()!=392 ||
            Marshal.OffsetOf<GpuParticleDrawData>(nameof(GpuParticleDrawData.LineCentered)).ToInt32()!=396)
            throw new TypeLoadException("GPU particle draw field offsets mismatch.");
        Check(ParticleNative.LuoRendererDrawGpuParticles(handle,&draw));
    }

    private List<(int Offset,int Count,uint Texture,ParticleBlend Blend)> PrepareParticles(
        IReadOnlyList<ParticleBatch>? batches,IReadOnlyList<SceneParticleBatch>? sceneBatches,string root)
    {
        var result=preparedParticleBatches;
        result.Clear();
        if (batches is null && sceneBatches is null) return result;
        IReadOnlyList<ParticleBatch> particleBatches=batches ?? Array.Empty<ParticleBatch>();
        IReadOnlyList<SceneParticleBatch> gpuSceneBatches=sceneBatches ?? Array.Empty<SceneParticleBatch>();
        if (Marshal.SizeOf<ParticleData>()!=64) throw new TypeLoadException("Particle ABI layout mismatch.");
        int total=0;
        for(int batchIndex=0;batchIndex<particleBatches.Count;batchIndex++)
        {
            var batch=particleBatches[batchIndex];
            if (batch is null || batch.Particles is null || batch.Blend is not (ParticleBlend.Alpha or ParticleBlend.Additive) ||
                batch.Particles.Count>MaxParticlesPerView-total)
                throw new ArgumentException("Invalid particle batch.",nameof(batches));
            total+=batch.Particles.Count;
        }
        for(int batchIndex=0;batchIndex<gpuSceneBatches.Count;batchIndex++)
        {
            var batch=gpuSceneBatches[batchIndex];
            if(batch is null || batch.Particles is null || batch.Blend is not (SceneParticleBlend.Alpha or SceneParticleBlend.Additive) ||
               batch.Particles.Count>MaxParticlesPerView-total)
                throw new ArgumentException("Invalid scene particle batch.",nameof(sceneBatches));
            total+=batch.Particles.Count;
        }
        if(total>particleUploadBuffer.Length)
        {
            int capacity=particleUploadBuffer.Length==0 ? total :
                Math.Min(MaxParticlesPerView,Math.Max(total,particleUploadBuffer.Length*2));
            particleUploadBuffer=new ParticleData[capacity];
        }
        int offset=0;
        for(int batchIndex=0;batchIndex<particleBatches.Count;batchIndex++)
        {
            var batch=particleBatches[batchIndex];
            if(batch is null || batch.Particles is null)
                throw new ArgumentException("Particle batches changed while being prepared.",nameof(batches));
            int count=batch.Particles.Count;
            if(count==0) continue;
            if(count>total-offset) throw new ArgumentException("Particle batches changed while being prepared.",nameof(batches));
            uint texture=ParticleTexture(batch.Texture,root,true);
            for (int i=0;i<count;i++)
            {
                var p=batch.Particles[i];
                Vector4 uv=p.Uv ?? new Vector4(0,0,1,1);
                if (!ParticleFinite(p.Position) || !ParticleFinite(p.Size) || p.Size.X<=0 || p.Size.Y<=0 ||
                    !float.IsFinite(p.Rotation) || !ParticleFinite(p.Color) || p.Color.X<0 || p.Color.Y<0 ||
                    p.Color.Z<0 || p.Color.W<0 || p.Color.W>1 || !ParticleFinite(uv) ||
                    (texture!=0 && (uv.Z==0 || uv.W==0)))
                    throw new ArgumentException("Invalid billboard particle.",nameof(batches));
                particleUploadBuffer[offset+i]=new ParticleData { Position=p.Position,Rotation=p.Rotation,Size=p.Size,Color=p.Color,Uv=uv };
            }
            result.Add((offset,count,texture,batch.Blend));
            offset+=count;
        }
        for(int batchIndex=0;batchIndex<gpuSceneBatches.Count;batchIndex++)
        {
            var batch=gpuSceneBatches[batchIndex];
            if(batch is null || batch.Particles is null)
                throw new ArgumentException("Scene particle batches changed while being prepared.",nameof(sceneBatches));
            int count=batch.Particles.Count;
            if(count==0) continue;
            if(count>total-offset) throw new ArgumentException("Scene particle batches changed while being prepared.",nameof(sceneBatches));
            uint texture=ParticleTexture(batch.Texture,root,true);
            ParticleBlend blend=batch.Blend==SceneParticleBlend.Alpha ? ParticleBlend.Alpha : ParticleBlend.Additive;
            for(int i=0;i<count;i++)
            {
                var p=batch.Particles[i];
                Vector4 uv=p.Uv ?? new Vector4(0,0,1,1);
                if(!ParticleFinite(p.Position) || !ParticleFinite(p.Size) || p.Size.X<=0 || p.Size.Y<=0 ||
                   !float.IsFinite(p.RotationRadians) || !ParticleFinite(p.Color) || p.Color.X<0 || p.Color.Y<0 ||
                   p.Color.Z<0 || p.Color.W<0 || p.Color.W>1 || !ParticleFinite(uv) ||
                   (texture!=0 && (uv.Z==0 || uv.W==0)))
                    throw new ArgumentException("Invalid scene billboard particle.",nameof(sceneBatches));
                particleUploadBuffer[offset+i]=new ParticleData { Position=p.Position,Rotation=p.RotationRadians,
                    Size=p.Size,Color=p.Color,Uv=uv };
            }
            result.Add((offset,count,texture,blend));
            offset+=count;
        }
        return result;
    }
    private unsafe void QueueParticles(List<(int Offset,int Count,uint Texture,ParticleBlend Blend)> batches,CameraState camera)
    {
        if (batches.Count==0) return;
        Quaternion q=Quaternion.Normalize(camera.Rotation);
        Vector3 right=Vector3.Transform(Vector3.UnitX,q), up=Vector3.Transform(Vector3.UnitY,q);
        fixed (ParticleData* data=particleUploadBuffer)
            for(int i=0;i<batches.Count;i++)
            {
                var batch=batches[i];
                Check(ParticleNative.LuoRendererDrawParticles(handle,data+batch.Offset,batch.Count,batch.Texture,right,up,(int)batch.Blend));
            }
    }
    private uint ParticleTexture(string? name,string root,bool srgb)
    {
        if(string.IsNullOrEmpty(name)) return 0;
        if(targetNames.ContainsKey(name)) return Texture(name,root,srgb);
        var key=(root,name,srgb);
        if(particleTextures.TryGetValue(key,out uint texture)) return texture;
        texture=Texture(name,root,srgb);
        particleTextures.Add(key,texture);
        return texture;
    }
    private void QueueGpuParticles(IReadOnlyList<SceneGpuParticleDraw>? draws,CameraState camera,FrameData frame,string root)
    {
        if(draws is null || draws.Count==0) return;
        Quaternion rotation=Quaternion.Normalize(camera.Rotation);
        Vector3 right=Vector3.Transform(Vector3.UnitX,rotation),up=Vector3.Transform(Vector3.UnitY,rotation);
        for(int i=0;i<draws.Count;i++)
        {
            var draw=draws[i];
            if(!Enum.IsDefined(draw.Blend) || !ParticleFinite(draw.SortPosition))
                throw new ArgumentException("Invalid GPU particle draw.",nameof(draws));
            Vector4 clip=Vector4.Transform(new Vector4(draw.SortPosition,1),frame.ViewProjection);
            float depth=MathF.Abs(clip.W)>1e-6f ? clip.Z/clip.W : -float.MaxValue;
            DrawGpuParticles(draw.EmitterId,draw.Texture,root,right,up,depth,
                (ParticleBlend)draw.Blend,draw.Output,
                draw.MeshPrimitive,draw.NoiseTexture,draw.NormalTexture,draw.LineTargetOffset,draw.AlphaClipThreshold,
                draw.AlphaAnimationTimeSeconds,draw.AlphaAnimationDurationSeconds,draw.AlphaAnimationPeriodSeconds,
                draw.AlphaAnimationFlags,draw.AlphaAnimationLut,draw.OutputColor,draw.LitOutput,
                draw.PlanarPrimitive,draw.PlanarCropFactor,draw.NormalBendingFactor,draw.ReceiveShadows,
                draw.SizeScale,draw.SubpixelAA,draw.LineScaleWithParticleSize,draw.LineCentered,
                draw.Sorting.NativeFlags);
        }
    }
}
