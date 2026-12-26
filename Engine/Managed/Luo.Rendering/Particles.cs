using Luo.Engine;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Luo.Rendering;

// Size is the full width and height in world units. Rotation is counterclockwise
// in the camera plane in radians. Color is linear, with straight alpha.
public readonly record struct BillboardParticle(Vector3 Position,Vector2 Size,Vector4 Color,
    float Rotation=0,Vector4? Uv=null);
public enum ParticleBlend { Alpha=0, Additive=1 }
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
    public readonly uint Pad0, Pad1;
    public GpuParticleEmitRequest(Vector3 position,float size,Vector3 velocity,float lifetime,
        Vector4 color,uint count,uint emitterId,float sizeY,uint seed=1,float rotation=0,float angularSpeed=0)
    { Position=position; Size=size; Velocity=velocity; Lifetime=lifetime; Color=color;
      Count=count; EmitterId=emitterId; SizeY=sizeY; Seed=seed; Rotation=rotation; AngularSpeed=angularSpeed;
      Pad0=Pad1=0; }
    public GpuParticleEmitRequest(Vector3 position,float size,Vector3 velocity,float lifetime,
        Vector4 color,uint count,uint emitterId,uint seed=1,float rotation=0,float angularSpeed=0)
        : this(position,size,velocity,lifetime,color,count,emitterId,size,seed,rotation,angularSpeed) { }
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
internal struct GpuParticleDrawData
{
    public Vector3 Right,Up;
    public float SortDepth;
    public uint Texture;
    public int Blend;
    public uint EmitterId;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct GpuParticleEmitterDefinitionData
{
    public uint Shape,Space,SubEmitterId,SubEmitterCount;
    public uint SubEmitterTrigger,LutCount,Flags,Reserved0;
    public Vector3 ShapeExtents;
    public float ConeAngle;
    public float SpeedMin,SpeedMax,LifetimeMin,LifetimeMax;
    public float VelocityDivergence,Drag,TurbulenceIntensity,TurbulenceFrequency;
    public float SubEmitterTime,CollisionBounce,MaxSizeScale,Reserved1;
    public Vector3 Gravity;
    public float GravityPad;
    public Vector3 Force;
    public float ForcePad;
    public Vector3 VelocityOverLife;
    public float VelocityPad;
    public Vector4 CollisionPlane;
    public uint ForceFieldCount;
    private fixed uint reserved2[3];
    public fixed byte ForceFields[144];
    public fixed float SizeLut[64];
    public fixed float ColorLut[256];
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
    private static bool ParticleFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);
    private static bool ParticleFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    private static bool ParticleFinite(Vector4 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z) && float.IsFinite(v.W);

    public unsafe void EmitGpuParticles(ReadOnlySpan<GpuParticleEmitRequest> requests)
    {
        if (Marshal.SizeOf<GpuParticleEmitRequest>()!=80)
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
        if(settings.ForceFields is null || settings.ForceFields.Count>4 ||
           settings.SizeOverLife is null || settings.ColorOverLife is null)
            throw new ArgumentException("Invalid GPU particle emitter settings.",nameof(settings));
        if (Marshal.SizeOf<GpuParticleEmitterDefinitionData>()!=1600 || Marshal.SizeOf<GpuParticleForceFieldData>()!=36)
            throw new TypeLoadException("GPU particle emitter definition ABI layout mismatch.");
        if(Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ForceFields)).ToInt32()!=176 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.SizeLut)).ToInt32()!=320 ||
           Marshal.OffsetOf<GpuParticleEmitterDefinitionData>(nameof(GpuParticleEmitterDefinitionData.ColorLut)).ToInt32()!=576)
            throw new TypeLoadException("GPU particle emitter definition field offsets mismatch.");
        var data=new GpuParticleEmitterDefinitionData {
            Shape=(uint)settings.Shape,Space=(uint)settings.Space,
            SubEmitterId=settings.SubEmitterId ?? uint.MaxValue,SubEmitterCount=(uint)settings.SubEmitterCount,
            SubEmitterTrigger=(uint)settings.SubEmitterTrigger,LutCount=64,Flags=3,
            ShapeExtents=settings.ShapeExtents,ConeAngle=settings.ConeAngleRadians,
            SpeedMin=settings.Speed.Min,SpeedMax=settings.Speed.Max,
            LifetimeMin=settings.LifetimeSeconds.Min,LifetimeMax=settings.LifetimeSeconds.Max,
            VelocityDivergence=settings.VelocityDivergenceRadians,Drag=settings.Drag,
            TurbulenceIntensity=settings.TurbulenceIntensity,TurbulenceFrequency=settings.TurbulenceFrequency,
            SubEmitterTime=settings.SubEmitterTime,CollisionBounce=settings.CollisionBounce,
            Gravity=settings.Gravity,Force=settings.Force,VelocityOverLife=settings.VelocityOverLife,
            CollisionPlane=settings.CollisionPlane,ForceFieldCount=(uint)settings.ForceFields.Count
        };
        fixed(byte* raw=data.ForceFields)
        {
            var fields=(GpuParticleForceFieldData*)raw;
            for(int i=0;i<settings.ForceFields.Count;i++)
            {
                var f=settings.ForceFields[i];
                fields[i]=new GpuParticleForceFieldData { Type=(uint)f.Type,Strength=f.Strength,
                    Radius=f.Radius,Position=f.Position,Direction=f.Direction };
            }
        }
        fixed(float* sizes=data.SizeLut)
        fixed(float* colors=data.ColorLut)
        {
            for(int i=0;i<64;i++)
            {
                float t=i/63f, size=MathF.Max(0,settings.SizeOverLife.Evaluate(t));
                Vector4 color=settings.ColorOverLife.Evaluate(t);
                sizes[i]=size; data.MaxSizeScale=MathF.Max(data.MaxSizeScale,size);
                int j=i*4; colors[j]=color.X; colors[j+1]=color.Y; colors[j+2]=color.Z; colors[j+3]=color.W;
            }
        }
        Check(ParticleNative.LuoRendererConfigureGpuParticleEmitter(handle,emitterId,&data));
    }

    public unsafe void DrawGpuParticles(uint emitterId,string? texture,string contentRoot,Vector3 right,Vector3 up,
        float sortDepth,ParticleBlend blend=ParticleBlend.Alpha)
    {
        if (!ParticleFinite(right) || !ParticleFinite(up) || !float.IsFinite(sortDepth) || !Enum.IsDefined(blend))
            throw new ArgumentException("Invalid GPU particle draw parameters.");
        uint textureId=Texture(texture,contentRoot,true);
        var draw=new GpuParticleDrawData { Right=right,Up=up,SortDepth=sortDepth,Texture=textureId,Blend=(int)blend,EmitterId=emitterId };
        if (Marshal.SizeOf<GpuParticleDrawData>()!=40)
            throw new TypeLoadException("GPU particle draw ABI layout mismatch.");
        Check(ParticleNative.LuoRendererDrawGpuParticles(handle,&draw));
    }

    private List<(ParticleData[] Data,uint Texture,ParticleBlend Blend)> PrepareParticles(
        IReadOnlyList<ParticleBatch>? batches,string root)
    {
        var result=new List<(ParticleData[],uint,ParticleBlend)>();
        if (batches is null) return result;
        if (Marshal.SizeOf<ParticleData>()!=64) throw new TypeLoadException("Particle ABI layout mismatch.");
        int total=0;
        foreach (var batch in batches)
        {
            if (batch?.Particles is null || !Enum.IsDefined(batch.Blend) ||
                batch.Particles.Count>MaxParticlesPerView-total)
                throw new ArgumentException("Invalid particle batch.",nameof(batches));
            total+=batch.Particles.Count;
            if (batch.Particles.Count==0) continue;
            uint texture=Texture(batch.Texture,root,true);
            var data=new ParticleData[batch.Particles.Count];
            for (int i=0;i<data.Length;i++)
            {
                var p=batch.Particles[i];
                Vector4 uv=p.Uv ?? new Vector4(0,0,1,1);
                if (!ParticleFinite(p.Position) || !ParticleFinite(p.Size) || p.Size.X<=0 || p.Size.Y<=0 ||
                    !float.IsFinite(p.Rotation) || !ParticleFinite(p.Color) || p.Color.X<0 || p.Color.Y<0 ||
                    p.Color.Z<0 || p.Color.W<0 || p.Color.W>1 || !ParticleFinite(uv) ||
                    (texture!=0 && (uv.Z==0 || uv.W==0)))
                    throw new ArgumentException("Invalid billboard particle.",nameof(batches));
                data[i]=new ParticleData { Position=p.Position,Rotation=p.Rotation,Size=p.Size,Color=p.Color,Uv=uv };
            }
            result.Add((data,texture,batch.Blend));
        }
        return result;
    }
    private unsafe void QueueParticles(List<(ParticleData[] Data,uint Texture,ParticleBlend Blend)> batches,CameraState camera)
    {
        if (batches.Count==0) return;
        Quaternion q=Quaternion.Normalize(camera.Rotation);
        Vector3 right=Vector3.Transform(Vector3.UnitX,q), up=Vector3.Transform(Vector3.UnitY,q);
        foreach (var batch in batches)
            fixed (ParticleData* data=batch.Data)
                Check(ParticleNative.LuoRendererDrawParticles(handle,data,batch.Data.Length,batch.Texture,right,up,(int)batch.Blend));
    }
}
