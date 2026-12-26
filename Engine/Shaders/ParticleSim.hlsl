// Fixed-capacity GPU particle simulation and billboard draw.
#pragma pack_matrix(row_major)

struct GpuParticle
{
    float3 position; float size;
    float3 velocity; float rotation;
    float age; float lifetime; float angularSpeed; uint seed;
    float4 color;
    uint emitterId; uint flags; uint2 pad;
};
struct EmitRequest
{
    float3 position; float size;
    float3 velocity; float lifetime;
    float4 color;
    float rotation; float angularSpeed; uint seed; uint count;
};
cbuffer ParticleSim : register(b0)
{
    float DeltaTime; float Drag; uint RequestCount; uint CurrentCountIndex;
    uint NextCountIndex; uint Capacity; float2 SimPad;
    float3 Gravity; float GravityPad;
};
cbuffer ParticleFrame : register(b7)
{
    row_major float4x4 ViewProjection;
    float3 CameraRight; uint Textured;
    float3 CameraUp; float ParticlePad;
    float4 ClipPlane;
};

RWStructuredBuffer<uint> Counts : register(u0);
RWStructuredBuffer<uint> FreeSlots : register(u1);
RWStructuredBuffer<GpuParticle> Pool : register(u2);
RWStructuredBuffer<uint> ActiveOut : register(u3);
RWByteAddressBuffer IndirectArgs : register(u4);
StructuredBuffer<EmitRequest> Requests : register(t0);
StructuredBuffer<uint> ActiveIn : register(t1);
StructuredBuffer<uint> DrawActive : register(t0);
StructuredBuffer<GpuParticle> DrawPool : register(t1);
Texture2D ParticleImage : register(t0);
SamplerState LinearClamp : register(s0);

uint Hash(uint x)
{
    x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
    return x;
}

bool PopFree(out uint slot)
{
    uint count = Counts[0];
    [loop] while (count > 0)
    {
        uint original;
        InterlockedCompareExchange(Counts[0], count, count - 1, original);
        if (original == count) { slot = FreeSlots[count - 1]; return true; }
        count = original;
    }
    slot = Capacity; return false;
}
void PushFree(uint slot)
{
    uint index; InterlockedAdd(Counts[0], 1, index);
    if (index < Capacity) FreeSlots[index] = slot;
}

[numthreads(64,1,1)]
void CS_Emit(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= RequestCount) return;
    EmitRequest r = Requests[id.x];
    [loop] for (uint n=0; n<r.count; ++n)
    {
        uint slot; if (!PopFree(slot)) break;
        GpuParticle p;
        p.position=r.position; p.size=r.size; p.velocity=r.velocity; p.rotation=r.rotation;
        p.age=0; p.lifetime=max(r.lifetime,1e-4); p.angularSpeed=r.angularSpeed;
        p.seed=Hash(r.seed+n); p.color=r.color; p.emitterId=0; p.flags=0; p.pad=0;
        Pool[slot]=p;
        uint activeIndex; InterlockedAdd(Counts[CurrentCountIndex],1,activeIndex);
        if (activeIndex < Capacity) ActiveOut[activeIndex]=slot;
        else PushFree(slot);
    }
}

[numthreads(1,1,1)]
void CS_ResetNextCount(uint3 id : SV_DispatchThreadID)
{
    Counts[NextCountIndex]=0;
}

[numthreads(1,1,1)]
void CS_BuildDispatchArgs(uint3 id : SV_DispatchThreadID)
{
    uint count=Counts[CurrentCountIndex];
    IndirectArgs.Store(0,max(1u,(count+63)/64)); IndirectArgs.Store(4,1); IndirectArgs.Store(8,1);
}

[numthreads(64,1,1)]
void CS_Update(uint3 id : SV_DispatchThreadID)
{
    uint count=Counts[CurrentCountIndex];
    if (id.x >= count) return;
    uint slot=ActiveIn[id.x];
    GpuParticle p=Pool[slot];
    p.age += DeltaTime;
    if (p.age >= p.lifetime) { PushFree(slot); return; }
    p.velocity=(p.velocity+Gravity*DeltaTime)*max(0,1-Drag*DeltaTime);
    p.position += p.velocity*DeltaTime;
    p.rotation += p.angularSpeed*DeltaTime;
    Pool[slot]=p;
    uint outIndex; InterlockedAdd(Counts[NextCountIndex],1,outIndex);
    if (outIndex < Capacity) ActiveOut[outIndex]=slot;
}

[numthreads(1,1,1)]
void CS_BuildDrawArgs(uint3 id : SV_DispatchThreadID)
{
    IndirectArgs.Store(0,6); IndirectArgs.Store(4,Counts[CurrentCountIndex]);
    IndirectArgs.Store(8,0); IndirectArgs.Store(12,0);
}

struct Vertex {
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
    float4 color : COLOR0;
    float clip : SV_ClipDistance0;
    float cull : SV_CullDistance0;
};
Vertex VSGpuParticle(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
{
    const float2 corners[6]={float2(0,0),float2(1,0),float2(0,1),float2(0,1),float2(1,0),float2(1,1)};
    GpuParticle p=DrawPool[DrawActive[instanceId]];
    float2 corner=corners[vertexId]; float2 q=float2(corner.x-.5,.5-corner.y)*p.size;
    float s,c; sincos(p.rotation,s,c); q=float2(q.x*c-q.y*s,q.x*s+q.y*c);
    float3 world=p.position+CameraRight*q.x+CameraUp*q.y;
    float4 center=mul(float4(p.position,1),ViewProjection);
    float radius=p.size*.70710678118;
    float3 extent=abs(mul(float4(CameraRight*radius,0),ViewProjection).xyz)
        +abs(mul(float4(CameraUp*radius,0),ViewProjection).xyz);
    bool outside=center.w<=0 || center.x+extent.x < -center.w || center.x-extent.x > center.w
        || center.y+extent.y < -center.w || center.y-extent.y > center.w
        || center.z+extent.z < 0 || center.z-extent.z > center.w;
    Vertex o; o.position=mul(float4(world,1),ViewProjection); o.uv=corner;
    o.color=p.color; o.clip=dot(float4(world,1),ClipPlane); o.cull=outside ? -1 : 1; return o;
}
float4 PSGpuParticle(Vertex input) : SV_Target
{
    float4 texel=Textured ? ParticleImage.Sample(LinearClamp,input.uv) : float4(1,1,1,1);
    return texel*input.color;
}
