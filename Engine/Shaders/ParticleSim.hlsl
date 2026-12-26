// Fixed-capacity GPU particle simulation and billboard draw.
#pragma pack_matrix(row_major)

struct GpuParticle
{
    float3 position; float size;
    float3 velocity; float rotation;
    float age; float lifetime; float angularSpeed; uint seed;
    uint colorRG; uint colorBA; uint emitterId; uint flags;
};
struct EmitRequest
{
    float3 position; float size;
    float3 velocity; float lifetime;
    float4 color;
    float rotation; float angularSpeed; uint seed; uint count;
    uint emitterId; uint3 pad;
};
cbuffer ParticleSim : register(b0)
{
    float DeltaTime; float Drag; uint RequestCount; uint CurrentCountIndex;
    uint NextCountIndex; uint Capacity; uint HiZWidth; uint HiZHeight;
    uint HiZMipCount; uint EmitterFilterCount; uint SimPad0; uint SimPad1;
    float DepthBias; float3 Gravity;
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
StructuredBuffer<GpuParticle> CullPool : register(t2);
Texture2D<float> HiZ : register(t3);
StructuredBuffer<uint> EmitterFilter : register(t4);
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
        p.seed=Hash(r.seed+n);
        p.colorRG=f32tof16(r.color.x)|(f32tof16(r.color.y)<<16);
        p.colorBA=f32tof16(r.color.z)|(f32tof16(r.color.w)<<16);
        p.emitterId=r.emitterId; p.flags=0;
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

[numthreads(1,1,1)]
void CS_ResetViewCount(uint3 id : SV_DispatchThreadID)
{
    Counts[3]=0;
}

bool ParticleOccluded(GpuParticle p)
{
    float radius=p.size*.70710678118+.02;
    float3 lo=p.position-radius, hi=p.position+radius;
    float minU=1, minV=1, maxU=0, maxV=0, minZ=1, maxZ=0;
    float minX=1, minY=1, maxX=-1, maxY=-1;
    [unroll] for(int i=0;i<8;++i)
    {
        float3 point=float3((i&1)?hi.x:lo.x,(i&2)?hi.y:lo.y,(i&4)?hi.z:lo.z);
        float4 clip=mul(float4(point,1),ViewProjection);
        if(clip.w<=1e-5) return false;
        float3 ndc=clip.xyz/clip.w;
        float2 uv=ndc.xy*float2(.5,-.5)+.5;
        minU=min(minU,uv.x); minV=min(minV,uv.y); maxU=max(maxU,uv.x); maxV=max(maxV,uv.y);
        minX=min(minX,ndc.x); maxX=max(maxX,ndc.x); minY=min(minY,ndc.y); maxY=max(maxY,ndc.y);
        minZ=min(minZ,ndc.z); maxZ=max(maxZ,ndc.z);
    }
    if(maxX < -1 || minX > 1 || maxY < -1 || minY > 1 || maxZ < 0 || minZ > 1) return true;
    if(minZ<=0) return false;
    minU=saturate(minU); minV=saturate(minV); maxU=saturate(maxU); maxV=saturate(maxV);
    uint mip=0, mipW=HiZWidth, mipH=HiZHeight, levels=0;
    uint x0=0,y0=0,x1=0,y1=0;
    [loop] for(;;)
    {
        HiZ.GetDimensions(mip,mipW,mipH,levels);
        x0=min(mipW-1,uint(minU*mipW)); y0=min(mipH-1,uint(minV*mipH));
        x1=min(mipW-1,uint(max(0,ceil(maxU*mipW)-1)));
        y1=min(mipH-1,uint(max(0,ceil(maxV*mipH)-1)));
        if((x1-x0)<=1 && (y1-y0)<=1) break;
        if(mip+1>=HiZMipCount) break;
        ++mip;
    }
    float furthest=0;
    [loop] for(uint y=y0;y<=y1;++y)
        [loop] for(uint x=x0;x<=x1;++x)
            furthest=max(furthest,HiZ.Load(int3(x,y,mip)));
    return minZ>furthest+DepthBias;
}

[numthreads(64,1,1)]
void CS_CullParticles(uint3 id : SV_DispatchThreadID)
{
    uint count=Counts[CurrentCountIndex];
    if(id.x>=count) return;
    uint slot=ActiveIn[id.x];
    GpuParticle p=CullPool[slot];
    uint emitterId=p.emitterId;
    bool selected=false;
    [loop] for(uint i=0;i<EmitterFilterCount;++i)
        if(EmitterFilter[i]==emitterId) { selected=true; break; }
    if(!selected) return;
    float radius=p.size*.70710678118+.02;
    if(dot(float4(p.position,1),ClipPlane)+radius*length(ClipPlane.xyz)<0) return;
    if(ParticleOccluded(p)) return;
    uint visibleIndex; InterlockedAdd(Counts[3],1,visibleIndex);
    if(visibleIndex<Capacity) ActiveOut[visibleIndex]=slot;
}

[numthreads(1,1,1)]
void CS_BuildViewDrawArgs(uint3 id : SV_DispatchThreadID)
{
    IndirectArgs.Store(0,6); IndirectArgs.Store(4,Counts[3]);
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
    float radius=p.size*.70710678118+.02;
    float3 extent=abs(mul(float4(CameraRight*radius,0),ViewProjection).xyz)
        +abs(mul(float4(CameraUp*radius,0),ViewProjection).xyz);
    bool outside=center.w<=0 || center.x+extent.x < -center.w || center.x-extent.x > center.w
        || center.y+extent.y < -center.w || center.y-extent.y > center.w
        || center.z+extent.z < 0 || center.z-extent.z > center.w;
    Vertex o; o.position=mul(float4(world,1),ViewProjection); o.uv=corner;
    float4 color=float4(f16tof32(p.colorRG&0xffffu),f16tof32(p.colorRG>>16),
        f16tof32(p.colorBA&0xffffu),f16tof32(p.colorBA>>16));
    o.color=color; o.clip=dot(float4(world,1),ClipPlane); o.cull=outside ? -1 : 1; return o;
}
float4 PSGpuParticle(Vertex input) : SV_Target
{
    float4 texel=Textured ? ParticleImage.Sample(LinearClamp,input.uv) : float4(1,1,1,1);
    return texel*input.color;
}
