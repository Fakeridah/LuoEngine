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
    public readonly uint Seed, Count;
    public readonly uint EmitterId, Pad0, Pad1, Pad2;
    public GpuParticleEmitRequest(Vector3 position,float size,Vector3 velocity,float lifetime,
        Vector4 color,uint count,uint emitterId,uint seed=1,float rotation=0,float angularSpeed=0)
    { Position=position; Size=size; Velocity=velocity; Lifetime=lifetime; Color=color;
      Count=count; EmitterId=emitterId; Seed=seed; Rotation=rotation; AngularSpeed=angularSpeed;
      Pad0=Pad1=Pad2=0; }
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
