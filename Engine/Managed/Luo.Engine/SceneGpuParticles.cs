using System.Numerics;

namespace Luo.Engine;

public readonly record struct SceneGpuParticleEmitRequest(Vector3 Position,float Size,Vector3 Velocity,
    float Lifetime,Vector4 Color,uint Count,uint EmitterId,float SizeY,uint Seed,float RotationRadians,
    float AngularSpeedRadians,Quaternion ShapeRotation);
public readonly record struct SceneGpuParticleEmitterDefinition(uint EmitterId,ulong Revision,
    SceneParticleEmitterSettings Settings,Matrix4x4 EmitterTransform,bool SimulationPaused);
public readonly record struct SceneGpuParticleDraw(uint EmitterId,string? Texture,SceneParticleBlend Blend,
    Vector3 SortPosition,SceneParticleOutput Output=SceneParticleOutput.Billboard);

public sealed class SceneGpuParticleStep
{
    public const int MaxRequests=1024;
    public const int MaxDefinitions=1024;
    private readonly SceneGpuParticleEmitRequest[] requests=new SceneGpuParticleEmitRequest[MaxRequests];
    private readonly SceneGpuParticleEmitterDefinition[] definitions=new SceneGpuParticleEmitterDefinition[MaxDefinitions];
    private int requestCount,definitionCount;
    public float DeltaTime { get; private set; }
    public int RequestCount=>requestCount;
    public int DefinitionCount=>definitionCount;
    public ReadOnlySpan<SceneGpuParticleEmitRequest> Requests=>requests.AsSpan(0,requestCount);
    public ReadOnlySpan<SceneGpuParticleEmitterDefinition> Definitions=>definitions.AsSpan(0,definitionCount);
    internal void Reset(float deltaTime)
    { DeltaTime=deltaTime; requestCount=0; definitionCount=0; }
    public bool TryAddRequest(in SceneGpuParticleEmitRequest request)
    {
        if(requestCount==requests.Length) return false;
        requests[requestCount++]=request; return true;
    }
    public bool TryAddDefinition(in SceneGpuParticleEmitterDefinition definition)
    {
        if(definitionCount==definitions.Length) return false;
        definitions[definitionCount++]=definition; return true;
    }
}

public sealed class SceneGpuParticleStepQueue
{
    private const int Capacity=16;
    private readonly SceneGpuParticleStep[] steps=Enumerable.Range(0,Capacity)
        .Select(_=>new SceneGpuParticleStep()).ToArray();
    private int head,count;
    public int Count=>count;
    public bool TryEnqueue(float deltaTime,out SceneGpuParticleStep step)
    {
        if(!float.IsFinite(deltaTime) || deltaTime<0) throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if(count==steps.Length) { step=null!; return false; }
        int index=(head+count)%steps.Length; step=steps[index]; step.Reset(deltaTime); count++; return true;
    }
    public bool TryDequeue(out SceneGpuParticleStep step)
    {
        if(count==0) { step=null!; return false; }
        step=steps[head]; head=(head+1)%steps.Length; count--; return true;
    }
    public void Clear() { head=0; count=0; }
}
