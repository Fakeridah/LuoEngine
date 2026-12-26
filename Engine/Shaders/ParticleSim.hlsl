// Fixed-capacity GPU particle simulation and billboard draw.
#pragma pack_matrix(row_major)

static const uint EmitterSpeedRange=1u;
static const uint EmitterLifetimeRange=2u;
static const uint EmitterSimulationPaused=4u;
static const uint ParticleSizeYMask=0x0000ffffu;
static const uint ParticleTimeEventFired=0x00010000u;
static const uint ParticleCollisionEventFired=0x00020000u;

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
    uint emitterId; float sizeY; uint2 pad; float4 shapeRotation;
};
struct ParticleForceField
{
    uint type; float strength; float radius;
    float3 position; float3 direction;
};
struct GpuEmitterDefinition
{
    uint shape; uint space; uint subEmitterId; uint subEmitterCount;
    uint subEmitterTrigger; uint lutCount; uint flags; uint reserved0;
    float3 shapeExtents; float coneAngle;
    float speedMin; float speedMax; float lifetimeMin; float lifetimeMax;
    float velocityDivergence; float drag; float turbulenceIntensity; float turbulenceFrequency;
    float subEmitterTime; float collisionBounce; float maxSizeScale; float reserved1;
    float3 gravity; float gravityPad;
    float3 force; float forcePad;
    float3 velocityOverLife; float velocityPad;
    float4 collisionPlane;
    row_major float4x4 emitterTransform;
    uint forceFieldCount; float3 reserved2;
    ParticleForceField forceFields[4];
    float sizeLut[64];
    float4 colorLut[64];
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
RWStructuredBuffer<uint> PendingFree : register(u5);
StructuredBuffer<EmitRequest> Requests : register(t0);
StructuredBuffer<uint> ActiveIn : register(t1);
StructuredBuffer<uint> DrawActive : register(t0);
StructuredBuffer<GpuParticle> DrawPool : register(t1);
StructuredBuffer<GpuParticle> CullPool : register(t2);
Texture2D<float> HiZ : register(t3);
StructuredBuffer<uint> EmitterFilter : register(t4);
StructuredBuffer<GpuEmitterDefinition> EmitterDefinitions : register(t5);
Texture2D ParticleImage : register(t0);
Texture2D<float> SceneDepth : register(t1);
SamplerState LinearClamp : register(s0);

uint Hash(uint x)
{
    x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
    return x;
}
float Random01(uint seed) { return (Hash(seed)&0x00ffffffu)*(1.0/16777216.0); }
float3 RandomUnit(uint seed)
{
    float z=2*Random01(seed)-1, angle=6.28318530718*Random01(seed^0xa511e9b3u);
    float radius=sqrt(max(0,1-z*z));
    return float3(radius*cos(angle),radius*sin(angle),z);
}
float3 RandomCone(float3 axis,float cone,uint seed)
{
    if(dot(axis,axis)<1e-12) axis=float3(0,0,1); else axis=normalize(axis);
    float3 helper=abs(axis.z)<.99 ? float3(0,0,1) : float3(0,1,0);
    float3 right=normalize(cross(helper,axis)), up=cross(axis,right);
    float cosTheta=lerp(cos(cone),1,Random01(seed));
    float sinTheta=sqrt(max(0,1-cosTheta*cosTheta)), angle=6.28318530718*Random01(seed^0x63d83595u);
    return normalize(axis*cosTheta+right*(sinTheta*cos(angle))+up*(sinTheta*sin(angle)));
}
float3 RotateByQuaternion(float3 value,float4 q)
{
    return value+2*cross(q.xyz,cross(q.xyz,value)+q.w*value);
}
float3 SampleShape(GpuEmitterDefinition def,uint seed,float4 shapeRotation)
{
    if(def.shape==1)
        return RotateByQuaternion(float3(Random01(seed)*2-1,Random01(seed^0x68bc21ebu)*2-1,
            Random01(seed^0x02e5be93u)*2-1)*def.shapeExtents,shapeRotation);
    if(def.shape==2)
        return RotateByQuaternion(RandomUnit(seed)*pow(Random01(seed^0x967a889bu),1.0/3.0)*def.shapeExtents,shapeRotation);
    if(def.shape==3)
        return RotateByQuaternion(RandomCone(float3(0,0,1),def.coneAngle,seed)*
            Random01(seed^0x7f4a7c15u)*def.shapeExtents,shapeRotation);
    if(def.shape==4)
    {
        float radius=sqrt(Random01(seed^0x94d049bbu))*def.shapeExtents.x;
        float angle=6.28318530718*Random01(seed^0x369dea0fu);
        return RotateByQuaternion(float3(radius*cos(angle),radius*sin(angle),0),shapeRotation);
    }
    return 0;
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
void DeferFree(uint slot)
{
    uint index; InterlockedAdd(Counts[4],1,index);
    if(index<Capacity) PendingFree[index]=slot;
}
float4 ParticleBaseColor(GpuParticle p)
{
    return float4(f16tof32(p.colorRG&0xffffu),f16tof32(p.colorRG>>16),
        f16tof32(p.colorBA&0xffffu),f16tof32(p.colorBA>>16));
}
float SampleSizeLut(GpuEmitterDefinition def,float life)
{
    uint count=clamp(def.lutCount,1,64); float lutPosition=saturate(life)*(count-1);
    uint lo=(uint)lutPosition,hi=min(lo+1,count-1); return lerp(def.sizeLut[lo],def.sizeLut[hi],lutPosition-lo);
}
float4 SampleColorLut(GpuEmitterDefinition def,float life)
{
    uint count=clamp(def.lutCount,1,64); float lutPosition=saturate(life)*(count-1);
    uint lo=(uint)lutPosition,hi=min(lo+1,count-1); return lerp(def.colorLut[lo],def.colorLut[hi],lutPosition-lo);
}
void AppendActive(uint slot)
{
    uint index; InterlockedAdd(Counts[NextCountIndex],1,index);
    if(index<Capacity) ActiveOut[index]=slot; else PushFree(slot);
}
bool SpawnChildren(uint emitterId,uint childCount,float3 position,float3 direction,
    float sizeX,float sizeY,float4 color,uint seed,uint preferredSlot,bool allowPreferred)
{
    GpuEmitterDefinition def=EmitterDefinitions[emitterId]; bool usedPreferred=false;
    [loop] for(uint n=0;n<childCount;++n)
    {
        uint slot;
        if(n==0 && allowPreferred) { slot=preferredSlot; usedPreferred=true; }
        else if(!PopFree(slot)) break;
        uint childSeed=Hash(seed^Hash(n+emitterId*0x9e3779b9u));
        float speed=lerp(def.speedMin,def.speedMax,Random01(childSeed^0x165667b1u));
        float life=lerp(def.lifetimeMin,def.lifetimeMax,Random01(childSeed^0x85ebca6bu));
        GpuParticle child;
        float childSize=def.reserved2.z>0 ? lerp(def.reserved2.y,def.reserved2.z,Random01(childSeed^0xa511e9b3u)) : sizeX;
        child.position=position+SampleShape(def,childSeed,float4(0,0,0,1)); child.size=childSize;
        child.velocity=RandomCone(direction,def.velocityDivergence,childSeed^0xd3a2646cu)*speed;
        child.rotation=0; child.age=0; child.lifetime=max(life,1e-4); child.angularSpeed=0;
        child.seed=childSeed;
        child.colorRG=f32tof16(color.x)|(f32tof16(color.y)<<16);
        child.colorBA=f32tof16(color.z)|(f32tof16(color.w)<<16);
        child.emitterId=emitterId; child.flags=f32tof16(sizeY);
        Pool[slot]=child; AppendActive(slot);
    }
    return usedPreferred;
}
float3 NoiseVector(float3 position,float age,float frequency,uint seed)
{
    float3 p=position*frequency+age*frequency*float3(.73,1.17,1.91);
    float3 cell=floor(p),f=frac(p); f=f*f*(3-2*f);
    float3 v=0;
    [unroll] for(uint axis=0;axis<3;++axis)
    {
        uint salt=seed+axis*0x9e3779b9u;
        float n000=Random01(Hash(salt^asuint(cell.x)^Hash(asuint(cell.y))^Hash(asuint(cell.z))));
        float n100=Random01(Hash(salt^asuint(cell.x+1)^Hash(asuint(cell.y))^Hash(asuint(cell.z))));
        float n010=Random01(Hash(salt^asuint(cell.x)^Hash(asuint(cell.y+1))^Hash(asuint(cell.z))));
        float n110=Random01(Hash(salt^asuint(cell.x+1)^Hash(asuint(cell.y+1))^Hash(asuint(cell.z))));
        float n001=Random01(Hash(salt^asuint(cell.x)^Hash(asuint(cell.y))^Hash(asuint(cell.z+1))));
        float n101=Random01(Hash(salt^asuint(cell.x+1)^Hash(asuint(cell.y))^Hash(asuint(cell.z+1))));
        float n011=Random01(Hash(salt^asuint(cell.x)^Hash(asuint(cell.y+1))^Hash(asuint(cell.z+1))));
        float n111=Random01(Hash(salt^asuint(cell.x+1)^Hash(asuint(cell.y+1))^Hash(asuint(cell.z+1))));
        float z0=lerp(lerp(n000,n100,f.x),lerp(n010,n110,f.x),f.y);
        float z1=lerp(lerp(n001,n101,f.x),lerp(n011,n111,f.x),f.y);
        v[axis]=lerp(z0,z1,f.z)*2-1;
    }
    return v;
}
float3 ForceFieldAcceleration(GpuEmitterDefinition def,float3 position)
{
    float3 force=def.force;
    [loop] for(uint i=0;i<min(def.forceFieldCount,4);++i)
    {
        ParticleForceField field=def.forceFields[i]; float3 delta=position-field.position;
        float distance=length(delta); float attenuation=field.radius>0 ? saturate(1-distance/field.radius) : 1;
        if(field.type==0) force+=normalize(field.direction)*field.strength*attenuation;
        else if(field.type==1 && distance>1e-6) force+=(-delta/distance)*field.strength*attenuation;
        else if(field.type==2 && distance>1e-6) force+=(delta/distance)*field.strength*attenuation;
        else if(field.type==3 && distance>1e-6)
            force+=normalize(cross(normalize(field.direction),delta))*field.strength*attenuation;
    }
    return force;
}
float3 ParticleWorldPosition(GpuParticle particle,GpuEmitterDefinition def)
{
    if(def.space==1) return mul(float4(particle.position,1),def.emitterTransform).xyz;
    return particle.position;
}

[numthreads(64,1,1)]
void CS_Emit(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= RequestCount) return;
    EmitRequest r = Requests[id.x];
    GpuEmitterDefinition def=EmitterDefinitions[r.emitterId];
    [loop] for (uint n=0; n<r.count; ++n)
    {
        uint slot; if (!PopFree(slot)) break;
        uint seed=Hash(r.seed+n);
        float inputSpeed=length(r.velocity);
        float speed=(def.flags&EmitterSpeedRange)!=0 ? lerp(def.speedMin,def.speedMax,Random01(seed^0x165667b1u)) : inputSpeed;
        float lifetime=(def.flags&EmitterLifetimeRange)!=0
            ? lerp(def.lifetimeMin,def.lifetimeMax,Random01(seed^0x85ebca6bu)) : r.lifetime;
        GpuParticle p;
        float particleSize=def.reserved2.z>0 ? lerp(def.reserved2.y,def.reserved2.z,Random01(seed^0xa511e9b3u)) : r.size;
        p.position=r.position+SampleShape(def,seed,r.shapeRotation); p.size=particleSize;
        p.velocity=RandomCone(r.velocity,def.velocityDivergence,seed^0xd3a2646cu)*speed; p.rotation=r.rotation;
        p.age=-DeltaTime; p.lifetime=max(lifetime,1e-4); p.angularSpeed=r.angularSpeed;
        p.seed=seed;
        p.colorRG=f32tof16(r.color.x)|(f32tof16(r.color.y)<<16);
        p.colorBA=f32tof16(r.color.z)|(f32tof16(r.color.w)<<16);
        p.emitterId=r.emitterId; p.flags=f32tof16(r.sizeY);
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
    Counts[4]=0;
}

[numthreads(1,1,1)]
void CS_BuildDispatchArgs(uint3 id : SV_DispatchThreadID)
{
    uint count=Counts[CurrentCountIndex];
    IndirectArgs.Store(0,max(1u,(count+63)/64)); IndirectArgs.Store(4,1); IndirectArgs.Store(8,1);
}

[numthreads(1,1,1)]
void CS_BuildFreeArgs(uint3 id : SV_DispatchThreadID)
{
    uint count=Counts[4];
    IndirectArgs.Store(0,max(1u,(count+63)/64)); IndirectArgs.Store(4,1); IndirectArgs.Store(8,1);
}

[numthreads(64,1,1)]
void CS_CommitFree(uint3 id : SV_DispatchThreadID)
{
    if(id.x>=Counts[4]) return;
    PushFree(PendingFree[id.x]);
}

[numthreads(64,1,1)]
void CS_Update(uint3 id : SV_DispatchThreadID)
{
    uint count=Counts[CurrentCountIndex];
    if (id.x >= count) return;
    uint slot=ActiveIn[id.x];
    GpuParticle p=Pool[slot];
    GpuEmitterDefinition def=EmitterDefinitions[p.emitterId];
    if((def.flags&EmitterSimulationPaused)!=0) { AppendActive(slot); return; }
    float oldAge=p.age;
    p.age += DeltaTime;
    float oldLife=saturate(oldAge/max(p.lifetime,1e-5));
    float life=saturate(p.age/max(p.lifetime,1e-5));
    float sizeY=f16tof32(p.flags&ParticleSizeYMask);
    float4 baseColor=ParticleBaseColor(p);
    if(p.age>=p.lifetime)
    {
        if(def.subEmitterTrigger==1 && def.subEmitterId!=0xffffffffu)
        {
            float sizeScale=SampleSizeLut(def,1); float4 color=baseColor*SampleColorLut(def,1);
            bool reused=SpawnChildren(def.subEmitterId,def.subEmitterCount,p.position,p.velocity,
                p.size*sizeScale,sizeY*sizeScale,color,p.seed,slot,true);
            if(!reused) DeferFree(slot);
        }
        else if(def.subEmitterTrigger==3 && def.subEmitterTime>=1 && def.subEmitterId!=0xffffffffu)
        {
            float sizeScale=SampleSizeLut(def,1); float4 color=baseColor*SampleColorLut(def,1);
            bool reused=SpawnChildren(def.subEmitterId,def.subEmitterCount,p.position,p.velocity,
                p.size*sizeScale,sizeY*sizeScale,color,p.seed,slot,true);
            if(!reused) DeferFree(slot);
        }
        else DeferFree(slot);
        return;
    }
    uint bits=p.flags;
    bool timeTrigger=def.subEmitterTrigger==3 && def.subEmitterId!=0xffffffffu &&
        ((oldAge==0 && def.subEmitterTime==0) || (oldLife<def.subEmitterTime && life>=def.subEmitterTime)) &&
        (bits&ParticleTimeEventFired)==0;
    bool collision=false;
    float planeLength=length(def.collisionPlane.xyz);
    float3 oldPosition=p.position;
    float3 acceleration=Gravity+def.gravity+ForceFieldAcceleration(def,p.position);
    if(def.turbulenceFrequency>0)
        acceleration+=NoiseVector(p.position,p.age,def.turbulenceFrequency,p.seed)*def.turbulenceIntensity;
    p.velocity=(p.velocity+acceleration*DeltaTime)*max(0,1-(Drag+def.drag)*DeltaTime);
    float3 nextPosition=p.position+(p.velocity+def.velocityOverLife*life)*DeltaTime;
    if(planeLength>1e-6)
    {
        float3 normal=def.collisionPlane.xyz/planeLength;
        float before=dot(oldPosition,normal)+def.collisionPlane.w/planeLength;
        float after=dot(nextPosition,normal)+def.collisionPlane.w/planeLength;
        collision=before>=0 && after<0;
        if(collision)
        {
            nextPosition-=normal*after;
            float normalSpeed=dot(p.velocity,normal);
            if(normalSpeed<0) p.velocity-=normal*((1+def.collisionBounce)*normalSpeed);
        }
    }
    bool collisionTrigger=collision && def.subEmitterTrigger==2 && def.subEmitterId!=0xffffffffu &&
        (bits&ParticleCollisionEventFired)==0;
    if(timeTrigger || collisionTrigger)
    {
        float eventLife=timeTrigger ? def.subEmitterTime : life;
        float eventSize=SampleSizeLut(def,eventLife);
        float4 eventColor=baseColor*SampleColorLut(def,eventLife);
        float3 eventPosition=nextPosition;
        if(timeTrigger && life>oldLife)
        {
            float blend=saturate((eventLife-oldLife)/(life-oldLife));
            eventPosition=lerp(oldPosition,nextPosition,blend);
        }
        SpawnChildren(def.subEmitterId,def.subEmitterCount,eventPosition,p.velocity,
            p.size*eventSize,sizeY*eventSize,eventColor,p.seed,Capacity,false);
        if(timeTrigger) bits|=ParticleTimeEventFired;
        if(collisionTrigger) bits|=ParticleCollisionEventFired;
    }
    p.position=nextPosition; p.flags=bits;
    p.rotation += p.angularSpeed*DeltaTime;
    Pool[slot]=p;
    AppendActive(slot);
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
    GpuEmitterDefinition def=EmitterDefinitions[p.emitterId];
    float sizeY=f16tof32(p.flags&ParticleSizeYMask);
    float meshScale=def.reserved2.x==1 ? .8660254 : .70710678;
    float radius=max(p.size,sizeY)*max(def.maxSizeScale,0)*meshScale+.02;
    float3 center=ParticleWorldPosition(p,def);
    float3 lo=center-radius, hi=center+radius;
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
    GpuEmitterDefinition def=EmitterDefinitions[emitterId];
    float sizeY=f16tof32(p.flags&ParticleSizeYMask);
    float meshScale=def.reserved2.x==1 ? .8660254 : .70710678;
    float radius=max(p.size,sizeY)*max(def.maxSizeScale,0)*meshScale+.02;
    float3 worldPosition=ParticleWorldPosition(p,def);
    if(dot(float4(worldPosition,1),ClipPlane)+radius*length(ClipPlane.xyz)<0) return;
    if(ParticleOccluded(p)) return;
    uint visibleIndex; InterlockedAdd(Counts[3],1,visibleIndex);
    if(visibleIndex<Capacity) ActiveOut[visibleIndex]=slot;
}

[numthreads(1,1,1)]
void CS_BuildViewDrawArgs(uint3 id : SV_DispatchThreadID)
{
    IndirectArgs.Store(0,SimPad0==36 ? 36 : 6); IndirectArgs.Store(4,Counts[3]);
    IndirectArgs.Store(8,0); IndirectArgs.Store(12,0);
}

struct Vertex {
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
    float softFade : TEXCOORD1;
    float3 normal : TEXCOORD2;
    float meshOutput : TEXCOORD3;
    float4 color : COLOR0;
    float clip : SV_ClipDistance0;
    float cull : SV_CullDistance0;
};
Vertex VSGpuParticle(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
{
    const float2 corners[6]={float2(0,0),float2(1,0),float2(0,1),float2(0,1),float2(1,0),float2(1,1)};
    const float3 cube[36]={
        float3(-.5,-.5,-.5),float3(-.5,.5,-.5),float3(.5,.5,-.5),float3(-.5,-.5,-.5),float3(.5,.5,-.5),float3(.5,-.5,-.5),
        float3(-.5,-.5,.5),float3(.5,.5,.5),float3(-.5,.5,.5),float3(-.5,-.5,.5),float3(.5,-.5,.5),float3(.5,.5,.5),
        float3(-.5,-.5,-.5),float3(.5,-.5,.5),float3(-.5,-.5,.5),float3(-.5,-.5,-.5),float3(.5,-.5,-.5),float3(.5,-.5,.5),
        float3(-.5,.5,-.5),float3(-.5,.5,.5),float3(.5,.5,.5),float3(-.5,.5,-.5),float3(.5,.5,.5),float3(.5,.5,-.5),
        float3(-.5,-.5,-.5),float3(-.5,.5,.5),float3(-.5,-.5,.5),float3(-.5,-.5,-.5),float3(-.5,.5,-.5),float3(-.5,.5,.5),
        float3(.5,-.5,-.5),float3(.5,-.5,.5),float3(.5,.5,.5),float3(.5,-.5,-.5),float3(.5,.5,.5),float3(.5,.5,-.5)
    };
    const float3 faceNormals[6]={float3(0,0,-1),float3(0,0,1),float3(0,-1,0),
        float3(0,1,0),float3(-1,0,0),float3(1,0,0)};
    GpuParticle p=DrawPool[DrawActive[instanceId]];
    GpuEmitterDefinition def=EmitterDefinitions[p.emitterId];
    float life=saturate(p.age/max(p.lifetime,1e-5));
    uint lutCount=clamp(def.lutCount,1,64);
    float lutPosition=life*(lutCount-1); uint lo=(uint)lutPosition, hi=min(lo+1,lutCount-1); float f=lutPosition-lo;
    float sizeScale=lerp(def.sizeLut[lo],def.sizeLut[hi],f);
    float4 colorScale=lerp(def.colorLut[lo],def.colorLut[hi],f);
    float sizeY=f16tof32(p.flags&ParticleSizeYMask);
    float3 centerPosition=ParticleWorldPosition(p,def);
    float3 right=CameraRight,up=CameraUp;
    if(def.reserved0==1)
    {
        float3 forward=normalize(cross(CameraRight,CameraUp));
        float3 velocity=p.velocity;
        if(def.space==1) velocity=mul(float4(velocity,0),def.emitterTransform).xyz;
        up=velocity-forward*dot(velocity,forward);
        if(dot(up,up)<1e-10) up=CameraUp; else up=normalize(up);
        right=normalize(cross(up,forward));
    }
    else if(def.reserved0==2)
    {
        right=normalize(mul(float4(1,0,0,0),def.emitterTransform).xyz);
        up=mul(float4(0,1,0,0),def.emitterTransform).xyz;
        up=up-right*dot(up,right);
        if(dot(up,up)<1e-10) up=CameraUp; else up=normalize(up);
    }
    float3 normal=normalize(cross(right,up));
    bool meshOutput=def.reserved2.x==1;
    float2 corner=corners[vertexId%6];
    float3 world;
    if(meshOutput)
    {
        float3 local=cube[vertexId]*float3(p.size,sizeY,p.size)*sizeScale;
        float s,c; sincos(p.rotation,s,c);
        local.xy=float2(local.x*c-local.y*s,local.x*s+local.y*c);
        right=normalize(mul(float4(1,0,0,0),def.emitterTransform).xyz);
        up=normalize(mul(float4(0,1,0,0),def.emitterTransform).xyz);
        float3 forward=normalize(cross(right,up));
        normal=normalize(right*faceNormals[vertexId/6].x+up*faceNormals[vertexId/6].y+forward*faceNormals[vertexId/6].z);
        world=centerPosition+right*local.x+up*local.y+forward*local.z;
    }
    else
    {
        float2 q=float2(corner.x-.5,.5-corner.y)*float2(p.size,sizeY)*sizeScale;
        float s,c; sincos(p.rotation,s,c); q=float2(q.x*c-q.y*s,q.x*s+q.y*c);
        world=centerPosition+right*q.x+up*q.y;
    }
    float4 center=mul(float4(centerPosition,1),ViewProjection);
    float radius=max(p.size,sizeY)*max(def.maxSizeScale,0)*(meshOutput ? .8660254 : .70710678)+.02;
    float3 extent=abs(mul(float4(right*radius,0),ViewProjection).xyz)
        +abs(mul(float4(up*radius,0),ViewProjection).xyz);
    bool outside=center.w<=0 || center.x+extent.x < -center.w || center.x-extent.x > center.w
        || center.y+extent.y < -center.w || center.y-extent.y > center.w
        || center.z+extent.z < 0 || center.z-extent.z > center.w;
    Vertex o; o.position=mul(float4(world,1),ViewProjection); o.uv=corner;
    o.softFade=def.reserved1;
    o.normal=normal; o.meshOutput=meshOutput ? 1 : 0;
    float4 color=float4(f16tof32(p.colorRG&0xffffu),f16tof32(p.colorRG>>16),
        f16tof32(p.colorBA&0xffffu),f16tof32(p.colorBA>>16));
    o.color=color*colorScale; o.clip=dot(float4(world,1),ClipPlane); o.cull=outside ? -1 : 1; return o;
}
float4 PSGpuParticle(Vertex input) : SV_Target
{
    float4 texel=Textured ? ParticleImage.Sample(LinearClamp,input.uv) : float4(1,1,1,1);
    float fade=1;
    if(input.softFade>1e-6)
    {
        float sceneDepth=SceneDepth.Load(int3(uint2(input.position.xy),0));
        fade=saturate((sceneDepth-input.position.z)/input.softFade);
    }
    float lighting=input.meshOutput>0.5 ? .25+.75*saturate(dot(normalize(input.normal),normalize(float3(.4,.8,.2)))) : 1;
    return texel*input.color*fade*lighting;
}
float4 PSGpuParticleReactive(Vertex input) : SV_Target
{
    float4 texel=Textured ? ParticleImage.Sample(LinearClamp,input.uv) : float4(1,1,1,1);
    float fade=1;
    if(input.softFade>1e-6)
    {
        float sceneDepth=SceneDepth.Load(int3(uint2(input.position.xy),0));
        fade=saturate((sceneDepth-input.position.z)/input.softFade);
    }
    clip(texel.a*input.color.a*fade-.01);
    return float4(0,0,0,-1);
}
