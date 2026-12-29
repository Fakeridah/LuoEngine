// Fixed-capacity GPU particle simulation and billboard draw.
#pragma pack_matrix(row_major)

static const uint EmitterSpeedRange=1u;
static const uint EmitterLifetimeRange=2u;
static const uint EmitterSimulationPaused=4u;
static const uint EmitterVelocityVectorRange=8u;
static const uint EmitterOrbitRandomDirection=16u;
static const uint EmitterColorMultiplyRandom=32u;
static const uint EmitterSubEmitterClampToOne=0x00040000u;
static const uint EmitterShapeOffsetUniform=0x00080000u;
static const uint EmitterVelocityRangeUniform=0x00100000u;
static const uint EmitterNoiseTimeFollowsEffectTime=0x00200000u;
static const uint EmitterClearParticles=0x00400000u;
static const uint ParticleSizeYMask=0x0000ffffu;
static const uint ParticleTimeEventFired=0x00010000u;
static const uint ParticleCollisionEventFired=0x00020000u;
static const uint EmitterLiveCountOffset=8u;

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
    uint emitterId; float sizeY; uint indexOffset; uint pad0; float4 shapeRotation;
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
    float3 shapeGridCounts; uint shapeOffsetPackedX;
    float speedMin; float speedMax; float lifetimeMin; float lifetimeMax;
    float rotationMinRadians; float rotationMaxRadians; float angularSpeedMinRadians; float angularSpeedMaxRadians;
    float velocityDivergence; float drag; float turbulenceIntensity; float turbulenceFrequency;
    float subEmitterTime; float collisionBounce; float maxSizeScale; float reserved1;
    float3 gravity; uint maxParticles;
    float3 force; float forcePad;
    float3 velocityOverLife; float velocityPad;
    float4 collisionPlane;
    row_major float4x4 emitterTransform;
    uint forceFieldCount; float3 reserved2;
    ParticleForceField forceFields[4];
    float sizeLut[32];
    float4 colorLut[32];
    float4 colorMultiplyLut[32];
    uint materialMode; uint meshPrimitive; float alphaPower; float alphaScale;
    float portalRadius; float distortionThickness; float displacementAngle; float distortionIntensity;
    float noiseIntensity; float noiseTime; float alphaClipThreshold; uint shapeOffsetPackedY;
    uint atlasColumns; uint atlasRows; uint flipbookMode; float flipbookFrameRate;
    float maxOutputExtent; float3 shapeScale;
    float3 initialVelocityMin; float3 initialVelocityMax; float3 orbitCenter; float3 orbitAxis;
    float orbitAngularSpeedRadians; float orbitRandomnessMin; float orbitRandomnessMax; uint orbitAnglePerStep;
    float3 sequentialCircleNormal; float3 sequentialCircleUp;
    float flipbookInitialFrameMin; float flipbookInitialFrameMax;
    float shapePositionCurveLut[16];
    float shapeRotationCurveLut[16];
    float orbitDistanceCurveLut[16];
    float shapeCurveIndexDivisor; float shapeRotationCurveInputMax; float shapeRotationScale; float orbitDistanceCurveMax;
    float3 shapeRotationCenter; uint shapeOffsetPackedZ;
    float3 shapeRotationAxis; float portalDepthFadeDistance;
    float cameraFadeFadedDistance; float cameraFadeVisibleDistance;
    uint cameraFadeMode; uint cameraFadeCullWhenFaded;
    float3 turbulenceOffset; float turbulencePersistence;
    float turbulenceLacunarity; float massDensityKgPerCubicMeter;
    uint turbulenceOctaves; uint turbulenceMode;
    float curveSpeedMin; float curveSpeedMax; float sizeSampleTime; float colorSampleTime;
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
    float3 CameraUp; uint NormalTextured;
    float4 ClipPlane;
    float2 InvScreenSize; uint ParticleBlendMode; uint ReceiveShadows;
    row_major float4x4 InverseViewProjection;
    float3 LineTargetOffset; uint OutputMode;
    uint MeshPrimitive; float AlphaClipThreshold; uint PlanarPrimitive; float PlanarCropFactor;
    float AlphaAnimationTime; float AlphaAnimationDuration; float AlphaAnimationPeriod; uint AlphaAnimationCurveCount;
    uint AlphaAnimationFlags; float NormalBendingFactor; uint2 ParticlePad5;
    float4 AlphaAnimationLut[16];
    float3 OutputColor; uint LitOutput;
    float3 LightDirection; float LightIntensity;
    float3 LightColor; float ShadowEnabled;
    float3 AmbientColor; float ShadowTexelSize;
    row_major float4x4 LightViewProjection;
    float ParticleSizeScale; float3 CameraPosition;
    uint EnvironmentEnabled; uint SubpixelAA; uint LineScaleWithParticleSize; uint LineCentered;
};
struct ParticleLocalLight
{
    float3 position; float range;
    float3 color; float intensity;
    float3 direction; float cosOuter;
    float cosInner; uint type; float2 pad;
};
cbuffer ParticleLocalLighting : register(b2)
{
    ParticleLocalLight ParticleLights[32];
    uint ParticleLightCount; float3 ParticleLightPad;
};
cbuffer ParticleEnvironmentLighting : register(b3)
{
    float3 EnvironmentTint; float EnvironmentIntensity;
    float EnvironmentRotation; float3 ParticleEnvironmentPad;
};
cbuffer ParticleAmbientProbe : register(b5)
{
    float4 AmbientCoefficients[9];
    float AmbientProbeEnabled; float3 ParticleAmbientProbePad;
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
Texture2D NormalImage : register(t2);
Texture2D NoiseImage : register(t3);
Texture2D SceneColor : register(t4);
Texture2D<float> ParticleShadowMap : register(t5);
Texture2D<float4> ParticleDiffuseEnvironment : register(t7);
Texture2D<float4> ParticleSpecularEnvironment : register(t8);
SamplerState LinearClamp : register(s0);
SamplerState LinearWrap : register(s1);
SamplerComparisonState ParticleShadowSampler : register(s2);
SamplerState ParticleEnvironmentSampler : register(s3);

uint Hash(uint x)
{
    x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
    return x;
}
float Random01(uint seed) { return (Hash(seed)&0x00ffffffu)*(1.0/16777216.0); }
float AlphaAnimationLutSample(uint index)
{
    float4 packed=AlphaAnimationLut[index>>2];
    return packed[index&3u];
}
float EvaluateOutputAlphaAnimation(uint seed)
{
    uint count=min(AlphaAnimationCurveCount,64u);
    if(count==0u) return 1;
    float time=AlphaAnimationTime;
    if((AlphaAnimationFlags&1u)!=0u && AlphaAnimationPeriod>0)
        time+=Random01(seed^0x5bd1e995u)*AlphaAnimationPeriod;
    if(AlphaAnimationPeriod>0) time=fmod(max(time,0),AlphaAnimationPeriod);
    float position=saturate(time/max(AlphaAnimationDuration,1e-6))*(count-1u);
    uint lo=min((uint)position,count-1u),hi=min(lo+1u,count-1u);
    if((AlphaAnimationFlags&2u)!=0u) return AlphaAnimationLutSample(lo);
    return lerp(AlphaAnimationLutSample(lo),AlphaAnimationLutSample(hi),position-lo);
}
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
float SampleShapePositionCurve(GpuEmitterDefinition def,float time)
{
    float position=saturate(time)*15; uint lo=(uint)position,hi=min(lo+1,15u);
    return lerp(def.shapePositionCurveLut[lo],def.shapePositionCurveLut[hi],position-lo);
}
float SampleShapeRotationCurve(GpuEmitterDefinition def,float time)
{
    float position=saturate(time)*15; uint lo=(uint)position,hi=min(lo+1,15u);
    return lerp(def.shapeRotationCurveLut[lo],def.shapeRotationCurveLut[hi],position-lo);
}
float SampleOrbitDistanceCurve(GpuEmitterDefinition def,float time)
{
    float position=saturate(time)*15; uint lo=(uint)position,hi=min(lo+1,15u);
    return lerp(def.orbitDistanceCurveLut[lo],def.orbitDistanceCurveLut[hi],position-lo);
}
float3 ApplyShapeModules(GpuEmitterDefinition def,float3 position,uint seed,float4 shapeRotation)
{
    float offsetSample=Random01(seed^0x13a5ba1du);
    float3 randomOffset=(def.flags&EmitterShapeOffsetUniform)!=0 ? float3(offsetSample,offsetSample,offsetSample) :
        float3(offsetSample,Random01(seed^0x91e10da5u),Random01(seed^0x6d2b79f5u));
    float3 offsetMin=float3(f16tof32(def.shapeOffsetPackedX&0xffffu),
        f16tof32(def.shapeOffsetPackedY&0xffffu),f16tof32(def.shapeOffsetPackedZ&0xffffu));
    float3 offsetMax=float3(f16tof32(def.shapeOffsetPackedX>>16),
        f16tof32(def.shapeOffsetPackedY>>16),f16tof32(def.shapeOffsetPackedZ>>16));
    position+=lerp(offsetMin,offsetMax,randomOffset);
    position*=def.shapeScale;
    float rotationTime=length(position-def.shapeRotationCenter)/max(def.shapeRotationCurveInputMax,1e-6);
    float angle=SampleShapeRotationCurve(def,rotationTime)*def.shapeRotationScale;
    if(abs(angle)>1e-8 && dot(def.shapeRotationAxis,def.shapeRotationAxis)>1e-12) {
        float3 axis=normalize(def.shapeRotationAxis),relative=position-def.shapeRotationCenter;
        float3 projected=axis*dot(axis,relative),u=relative-projected,v=cross(u,axis);
        position=def.shapeRotationCenter+projected+u*cos(angle)+v*sin(angle);
    }
    return RotateByQuaternion(position,shapeRotation);
}
float3 SampleShape(GpuEmitterDefinition def,uint seed,uint sampleIndex,float4 shapeRotation)
{
    float3 position=float3(0,0,0);
    if(def.shape==1)
        position=float3(Random01(seed)*2-1,Random01(seed^0x68bc21ebu)*2-1,
            Random01(seed^0x02e5be93u)*2-1)*def.shapeExtents;
    else if(def.shape==2)
        position=RandomUnit(seed)*pow(Random01(seed^0x967a889bu),1.0/3.0)*def.shapeExtents;
    else if(def.shape==3)
        position=RandomCone(float3(0,0,1),def.coneAngle,seed)*
            Random01(seed^0x7f4a7c15u)*def.shapeExtents;
    else if(def.shape==4)
    {
        float radius=sqrt(Random01(seed^0x94d049bbu))*def.shapeExtents.x;
        float angle=6.28318530718*Random01(seed^0x369dea0fu);
        position=float3(radius*cos(angle),radius*sin(angle),0);
    }
    else if(def.shape==5)
    {
        float major=max(def.shapeExtents.x,1e-6),minor=max(def.shapeExtents.y,0);
        float arc=clamp(def.shapeExtents.z,0,6.28318530718);
        float u=Random01(seed^0x7f4a7c15u),v=Random01(seed^0x94d049bbu);
        float theta=6.28318530718*u,ratio=saturate(minor/major);
        float s1x=1+ratio*cos(theta),s1z=ratio*sin(theta);
        float s2x=1-ratio*cos(theta),s2z=s1z;
        float split=s1x/max(s1x+s2x,1e-6);
        bool outer=v<split;
        float phi=outer ? arc*v/max(split,1e-6) : arc*(v-split)/max(1-split,1e-6);
        float ring=outer ? s1x : s2x;
        float height=outer ? s1z : s2z;
        position=major*float3(cos(phi)*ring,sin(phi)*ring,height);
    }
    else if(def.shape==6)
    {
        uint nx=max((uint)round(def.shapeGridCounts.x),1u);
        uint ny=max((uint)round(def.shapeGridCounts.y),1u);
        uint nz=max((uint)round(def.shapeGridCounts.z),1u);
        uint index=sampleIndex%(nx*ny*nz);
        uint iz=index%nz,iy=(index/nz)%ny,ix=index/(ny*nz);
        float3 normalized=float3(nx>1 ? (2.0*ix/(nx-1)-1) : 0,
            ny>1 ? (2.0*iy/(ny-1)-1) : 0,nz>1 ? (2.0*iz/(nz-1)-1) : 0);
        position=normalized*def.shapeExtents;
    }
    else if(def.shape==7)
    {
        uint count=max((uint)round(def.shapeGridCounts.x),1u);
        uint index=sampleIndex%count;
        float angle=(float)index/count*6.28318530718;
        float3 normal=normalize(def.sequentialCircleNormal);
        float3 up=normalize(def.sequentialCircleUp-normal*dot(def.sequentialCircleUp,normal));
        float3 left=normalize(cross(normal,up));
        position=(cos(angle)*up+sin(angle)*left)*def.shapeExtents.x;
    }
    else if(def.shape==8) {
        float curveTime=sampleIndex/max(def.shapeCurveIndexDivisor,1e-6);
        position=def.shapeExtents*SampleShapePositionCurve(def,curveTime);
    }
    return ApplyShapeModules(def,position,seed,shapeRotation);
}
float3 RotateAroundAxis(float3 position,float3 center,float3 axis,float angle)
{
    axis=normalize(axis); float3 relative=position-center;
    float3 projected=axis*dot(axis,relative),u=relative-projected,v=cross(u,axis);
    return center+projected+u*cos(angle)+v*sin(angle);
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
bool ReserveEmitterParticle(uint emitterId,uint maximum)
{
    uint index=EmitterLiveCountOffset+emitterId;
    uint count=Counts[index];
    [loop] while(count<maximum) {
        uint previous;
        InterlockedCompareExchange(Counts[index],count,count+1u,previous);
        if(previous==count) return true;
        count=previous;
    }
    return false;
}
void ReleaseEmitterParticle(uint emitterId)
{
    uint previous;
    InterlockedAdd(Counts[EmitterLiveCountOffset+emitterId],0xffffffffu,previous);
}
void DeferFree(uint slot)
{
    uint index; InterlockedAdd(Counts[4],1,index);
    if(index<Capacity) {
        PendingFree[index]=slot;
        ReleaseEmitterParticle(Pool[slot].emitterId);
    }
}
float4 ParticleBaseColor(GpuParticle p)
{
    return float4(f16tof32(p.colorRG&0xffffu),f16tof32(p.colorRG>>16),
        f16tof32(p.colorBA&0xffffu),f16tof32(p.colorBA>>16));
}
float SampleSizeLut(GpuEmitterDefinition def,float life)
{
    uint count=clamp(def.lutCount,1,32); float lutPosition=saturate(life)*(count-1);
    uint lo=(uint)lutPosition,hi=min(lo+1,count-1); return lerp(def.sizeLut[lo],def.sizeLut[hi],lutPosition-lo);
}
float4 SampleColorLut(GpuEmitterDefinition def,float life)
{
    uint count=clamp(def.lutCount,1,32); float lutPosition=saturate(life)*(count-1);
    uint lo=(uint)lutPosition,hi=min(lo+1,count-1); return lerp(def.colorLut[lo],def.colorLut[hi],lutPosition-lo);
}
float CurveSampleTime(uint mode,float life,float3 velocity,float speedMin,float speedMax,uint seed,float customTime)
{
    if(mode==1u) return saturate((length(velocity)-speedMin)/max(speedMax-speedMin,1e-6));
    if(mode==2u) return Random01(seed^(uint)(saturate(life)*65535.0)^0xa511e9b3u);
    if(mode==3u) return Random01(seed^0x5bd1e995u);
    if(mode==4u) return customTime;
    return life;
}
float ComposeCurve(float original,float sampled,uint composition)
{
    if(composition==1u) return original+sampled;
    if(composition==2u) return sampled;
    return original*sampled;
}
float ParticleSizeAt(GpuEmitterDefinition def,float baseSize,float life,float3 velocity,uint seed)
{
    uint sampleMode=(def.flags>>8)&7u,composition=(def.flags>>6)&3u;
    float t=CurveSampleTime(sampleMode,life,velocity,def.curveSpeedMin,def.curveSpeedMax,seed,def.sizeSampleTime);
    return max(0,ComposeCurve(baseSize,SampleSizeLut(def,t),composition));
}
float4 ParticleColorAt(GpuEmitterDefinition def,float4 baseColor,float life,float3 velocity,uint seed)
{
    uint sampleMode=(def.flags>>13)&7u;
    uint colorComposition=(def.flags>>11)&3u,alphaComposition=(def.flags>>16)&3u;
    float t=CurveSampleTime(sampleMode,life,velocity,def.curveSpeedMin,def.curveSpeedMax,seed,def.colorSampleTime);
    float4 sampled=SampleColorLut(def,t);
    float4 color=float4(ComposeCurve(baseColor.x,sampled.x,colorComposition),
        ComposeCurve(baseColor.y,sampled.y,colorComposition),ComposeCurve(baseColor.z,sampled.z,colorComposition),
        ComposeCurve(baseColor.w,sampled.w,alphaComposition));
    float multiplyT=(def.flags&EmitterColorMultiplyRandom)!=0 ? Random01(seed^0x5bd1e995u) : life;
    return color*SampleColorLut(def,multiplyT);
}
void AppendActive(uint slot)
{
    uint index; InterlockedAdd(Counts[NextCountIndex],1,index);
    if(index<Capacity) ActiveOut[index]=slot;
    else { ReleaseEmitterParticle(Pool[slot].emitterId); PushFree(slot); }
}
bool SpawnChildren(uint emitterId,uint childCount,float3 position,float3 direction,
    float sizeX,float sizeY,float4 color,uint seed,float3 segmentDelta,uint preferredSlot,bool allowPreferred)
{
    GpuEmitterDefinition def=EmitterDefinitions[emitterId]; bool usedPreferred=false;
    [loop] for(uint n=0;n<childCount;++n)
    {
        uint slot;
        if(n==0 && allowPreferred) {
            slot=preferredSlot;
            uint parentEmitterId=Pool[slot].emitterId;
            if(parentEmitterId!=emitterId) {
                if(!ReserveEmitterParticle(emitterId,def.maxParticles)) break;
                ReleaseEmitterParticle(parentEmitterId);
            }
            usedPreferred=true;
        }
        else {
            if(!PopFree(slot)) break;
            if(!ReserveEmitterParticle(emitterId,def.maxParticles)) { PushFree(slot); break; }
        }
        uint childSeed=Hash(seed^Hash(n+emitterId*0x9e3779b9u));
        float speed=lerp(def.speedMin,def.speedMax,Random01(childSeed^0x165667b1u));
        float life=lerp(def.lifetimeMin,def.lifetimeMax,Random01(childSeed^0x85ebca6bu));
        GpuParticle child;
        float childSize=def.reserved2.z>0 ? lerp(def.reserved2.y,def.reserved2.z,Random01(childSeed^0xa511e9b3u)) : sizeX;
        child.position=position+SampleShape(def,childSeed,n,float4(0,0,0,1)); child.size=childSize;
        child.velocity=def.reserved2.x==3 ? segmentDelta :
            ((def.flags&EmitterVelocityVectorRange)!=0
                ? lerp(def.initialVelocityMin,def.initialVelocityMax,
                    (def.flags&EmitterVelocityRangeUniform)!=0 ?
                        float3(Random01(childSeed^0x243f6a88u),Random01(childSeed^0x243f6a88u),Random01(childSeed^0x243f6a88u)) :
                        float3(Random01(childSeed^0x243f6a88u),Random01(childSeed^0x85a308d3u),Random01(childSeed^0x13198a2eu)))
                : RandomCone(direction,def.velocityDivergence,childSeed^0xd3a2646cu)*speed);
        float childSizeY=def.reserved2.z>0 ? childSize : sizeY;
        child.rotation=lerp(def.rotationMinRadians,def.rotationMaxRadians,Random01(childSeed^0x7f4a7c15u));
        child.age=0; child.lifetime=max(life,1e-4);
        child.angularSpeed=lerp(def.angularSpeedMinRadians,def.angularSpeedMaxRadians,Random01(childSeed^0x94d049bbu));
        child.seed=childSeed;
        child.colorRG=f32tof16(color.x)|(f32tof16(color.y)<<16);
        child.colorBA=f32tof16(color.z)|(f32tof16(color.w)<<16);
        child.emitterId=emitterId; child.flags=f32tof16(childSizeY);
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
float3 ParticlePerlinNoise2D(float2 coordinate)
{
    float2 cell=floor(coordinate);
    float4 f=coordinate.xyxy-float4(cell,cell+1);
    float4 p=float4(cell,cell+1);
    p-=floor(p*(1.0/71.0))*71.0;
    p+=float4(26.0,161.0,26.0,161.0);
    p*=p;
    p=p.xzxz*p.yyww;
    float4 hashX=frac(p*(1.0/951.135664));
    float4 hashY=frac(p*(1.0/642.949883));
    float4 gradientX=hashX-0.49999,gradientY=hashY-0.49999;
    float4 inverseLength=rsqrt(max(gradientX*gradientX+gradientY*gradientY,1e-20));
    gradientX*=inverseLength; gradientY*=inverseLength;
    float4 dotValue=gradientX*f.xzxz+gradientY*f.yyww;
    float3 corner0=float3(dotValue.x,gradientX.x,gradientY.x);
    float3 corner1=float3(dotValue.y,gradientX.y,gradientY.y);
    float3 corner2=float3(dotValue.z,gradientX.z,gradientY.z);
    float3 corner3=float3(dotValue.w,gradientX.w,gradientY.w);
    float3 k0=corner1-corner0;
    float3 k1=corner2-corner0;
    float3 k2=corner3-corner2-k0;
    float2 f2=f.xy*f.xy;
    float2 smooth=f2*f.xy*(f.xy*(f.xy*6.0-15.0)+10.0);
    float2 derivative=30.0*f2*(1.0-f.xy)*(1.0-f.xy);
    float3 result=corner0+smooth.x*k0+smooth.y*(k1+smooth.x*k2);
    result.yz+=derivative*(float2(k0.x,k1.x)+smooth.yx*k2.xx);
    return result*1.4142135623730951;
}
float3 ParticlePerlinCurlNoise(float3 coordinate,float frequency,uint octaveCount,float persistence,float lacunarity)
{
    float2 total0=0,total1=0,total2=0;
    float amplitude=1,totalAmplitude=0;
    [loop] for(uint octave=0;octave<octaveCount;++octave)
    {
        float3 sample0=ParticlePerlinNoise2D(coordinate.zy*frequency);
        float3 sample1=ParticlePerlinNoise2D((coordinate.xz+100.0)*frequency);
        float3 sample2=ParticlePerlinNoise2D((coordinate.yx+200.0)*frequency);
        total0+=sample0.yz*amplitude;
        total1+=sample1.yz*amplitude;
        total2+=sample2.yz*amplitude;
        totalAmplitude+=amplitude;
        amplitude*=persistence;
        frequency*=lacunarity;
    }
    float inverseAmplitude=rcp(max(totalAmplitude,1e-6));
    return float3(total2.x-total1.y,total0.x-total2.y,total1.x-total0.y)*inverseAmplitude;
}
float ParticleMass(GpuParticle particle,GpuEmitterDefinition def)
{
    if(def.massDensityKgPerCubicMeter<=0) return 1;
    float sizeX=max(abs(particle.size),1e-6);
    float sizeY=max(abs(f16tof32(particle.flags&ParticleSizeYMask)),1e-6);
    float radiusProduct=sizeX*sizeY*sizeX*0.125;
    return max((4.188790204786391*radiusProduct)*def.massDensityKgPerCubicMeter,1e-6);
}
float3 ForceFieldAcceleration(GpuEmitterDefinition def,float3 position)
{
    float3 force=0;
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
float ParticleSubpixelMinSize(float3 worldPosition)
{
    if(SubpixelAA==0u || OutputMode!=0u) return 0;
    float4 projectedCenter=mul(float4(worldPosition,1),ViewProjection);
    if(projectedCenter.w<=0) return 0;
    float horizontalScale=abs(mul(float4(CameraRight,0),ViewProjection).x)/max(InvScreenSize.x,1e-8);
    float verticalScale=abs(mul(float4(CameraUp,0),ViewProjection).y)/max(InvScreenSize.y,1e-8);
    return projectedCenter.w/max(.5*min(horizontalScale,verticalScale),1e-8);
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
        if(!ReserveEmitterParticle(r.emitterId,def.maxParticles)) { PushFree(slot); break; }
        uint seed=Hash(r.seed+n);
        float inputSpeed=length(r.velocity);
        float speed=(def.flags&EmitterSpeedRange)!=0 ? lerp(def.speedMin,def.speedMax,Random01(seed^0x165667b1u)) : inputSpeed;
        float lifetime=(def.flags&EmitterLifetimeRange)!=0
            ? lerp(def.lifetimeMin,def.lifetimeMax,Random01(seed^0x85ebca6bu)) : r.lifetime;
        GpuParticle p;
        float particleSize=def.reserved2.z>0 ? lerp(def.reserved2.y,def.reserved2.z,Random01(seed^0xa511e9b3u)) : r.size;
        p.position=r.position+SampleShape(def,seed,r.indexOffset+n,r.shapeRotation); p.size=particleSize;
        p.velocity=(def.flags&EmitterVelocityVectorRange)!=0
            ? lerp(def.initialVelocityMin,def.initialVelocityMax,
                (def.flags&EmitterVelocityRangeUniform)!=0 ?
                    float3(Random01(seed^0x243f6a88u),Random01(seed^0x243f6a88u),Random01(seed^0x243f6a88u)) :
                    float3(Random01(seed^0x243f6a88u),Random01(seed^0x85a308d3u),Random01(seed^0x13198a2eu)))
            : RandomCone(r.velocity,def.velocityDivergence,seed^0xd3a2646cu)*speed;
        p.rotation=r.rotation+lerp(def.rotationMinRadians,def.rotationMaxRadians,Random01(seed^0x7f4a7c15u));
        p.age=-DeltaTime; p.lifetime=max(lifetime,1e-4);
        p.angularSpeed=r.angularSpeed+lerp(def.angularSpeedMinRadians,def.angularSpeedMaxRadians,Random01(seed^0x94d049bbu));
        p.seed=seed;
        p.colorRG=f32tof16(r.color.x)|(f32tof16(r.color.y)<<16);
        p.colorBA=f32tof16(r.color.z)|(f32tof16(r.color.w)<<16);
        float particleSizeY=def.reserved2.z>0 ? particleSize : r.sizeY;
        p.emitterId=r.emitterId; p.flags=f32tof16(particleSizeY);
        Pool[slot]=p;
        uint activeIndex; InterlockedAdd(Counts[CurrentCountIndex],1,activeIndex);
        if (activeIndex < Capacity) ActiveOut[activeIndex]=slot;
        else { ReleaseEmitterParticle(r.emitterId); PushFree(slot); }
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
    if((def.flags&EmitterClearParticles)!=0) { DeferFree(slot); return; }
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
            float childSize=ParticleSizeAt(def,p.size,1,p.velocity,p.seed);
            float childSizeY=ParticleSizeAt(def,sizeY,1,p.velocity,p.seed);
            float4 color=ParticleColorAt(def,baseColor,1,p.velocity,p.seed);
            bool reused=SpawnChildren(def.subEmitterId,def.subEmitterCount,p.position,p.velocity,
                childSize,childSizeY,color,p.seed,0,slot,true);
            if(!reused) DeferFree(slot);
        }
        else if(def.subEmitterTrigger==3 && def.subEmitterTime>=1 && def.subEmitterId!=0xffffffffu)
        {
            float childSize=ParticleSizeAt(def,p.size,1,p.velocity,p.seed);
            float childSizeY=ParticleSizeAt(def,sizeY,1,p.velocity,p.seed);
            float4 color=ParticleColorAt(def,baseColor,1,p.velocity,p.seed);
            bool reused=SpawnChildren(def.subEmitterId,def.subEmitterCount,p.position,p.velocity,
                childSize,childSizeY,color,p.seed,0,slot,true);
            if(!reused) DeferFree(slot);
        }
        else DeferFree(slot);
        return;
    }
    if(def.reserved2.x==3)
    {
        Pool[slot]=p; AppendActive(slot); return;
    }
    uint bits=p.flags;
    bool timeTrigger=def.subEmitterTrigger==3 && def.subEmitterId!=0xffffffffu &&
        ((oldAge==0 && def.subEmitterTime==0) || (oldLife<def.subEmitterTime && life>=def.subEmitterTime)) &&
        (bits&ParticleTimeEventFired)==0;
    bool collision=false;
    float planeLength=length(def.collisionPlane.xyz);
    float3 oldPosition=p.position;
    float mass=ParticleMass(p,def);
    float3 emitterForce=def.force;
    if(def.turbulenceFrequency>0 && def.turbulenceIntensity>0)
    {
        float3 turbulence=def.turbulenceMode==1
            ? ParticlePerlinCurlNoise(p.position+def.turbulenceOffset+0.5,def.turbulenceFrequency,
                max(def.turbulenceOctaves,1u),def.turbulencePersistence,def.turbulenceLacunarity)
            : NoiseVector(p.position+def.turbulenceOffset,p.age,def.turbulenceFrequency,p.seed);
        emitterForce+=turbulence*def.turbulenceIntensity;
    }
    float massScale=def.massDensityKgPerCubicMeter>0 ? rcp(mass) : 1;
    float3 acceleration=Gravity+def.gravity+ForceFieldAcceleration(def,p.position)+emitterForce*massScale;
    float dragMultiplier=def.massDensityKgPerCubicMeter>0
        ? max(0,1-Drag*DeltaTime)*exp(-def.drag*DeltaTime/mass)
        : max(0,1-(Drag+def.drag)*DeltaTime);
    p.velocity=(p.velocity+acceleration*DeltaTime)*dragMultiplier;
    float3 nextPosition=p.position+(p.velocity+def.velocityOverLife*life)*DeltaTime;
    float orbitAngularSpeed=def.orbitAngularSpeedRadians;
    if(def.orbitDistanceCurveMax>0)
        orbitAngularSpeed=SampleOrbitDistanceCurve(def,length(nextPosition-def.orbitCenter)/def.orbitDistanceCurveMax);
    if(abs(orbitAngularSpeed)>1e-8)
    {
        float orbitSpeed=orbitAngularSpeed*
            lerp(def.orbitRandomnessMin,def.orbitRandomnessMax,Random01(p.seed^0x9e3779b9u));
        if((def.flags&EmitterOrbitRandomDirection)!=0 && Random01(p.seed^0x7f4a7c15u)<.5) orbitSpeed=-orbitSpeed;
        nextPosition=RotateAroundAxis(nextPosition,def.orbitCenter,def.orbitAxis,
            orbitSpeed*(def.orbitAnglePerStep!=0 ? 1 : DeltaTime));
    }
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
        float eventSize=ParticleSizeAt(def,p.size,eventLife,p.velocity,p.seed);
        float eventSizeY=ParticleSizeAt(def,sizeY,eventLife,p.velocity,p.seed);
        float4 eventColor=ParticleColorAt(def,baseColor,eventLife,p.velocity,p.seed);
        float3 eventPosition=nextPosition;
        if(timeTrigger && life>oldLife)
        {
            float blend=saturate((eventLife-oldLife)/(life-oldLife));
            eventPosition=lerp(oldPosition,nextPosition,blend);
        }
        SpawnChildren(def.subEmitterId,def.subEmitterCount,eventPosition,p.velocity,
            eventSize,eventSizeY,eventColor,p.seed,0,Capacity,false);
        if(timeTrigger) bits|=ParticleTimeEventFired;
        if(collisionTrigger) bits|=ParticleCollisionEventFired;
    }
    if(def.subEmitterTrigger==4 && def.subEmitterId!=0xffffffffu && def.subEmitterTime>0)
    {
        float rate=def.subEmitterTime,fromAge=max(oldAge,0),toAge=max(p.age,0),ageDelta=toAge-fromAge;
        if(ageDelta>1e-8)
        {
            uint first=(uint)floor(fromAge*rate+1e-6),last=(uint)floor(toAge*rate+1e-6);
            uint eventCount=min(last-first,
                (def.flags&EmitterSubEmitterClampToOne)!=0 ? 1u : 1024u);
            [loop] for(uint eventIndex=0;eventIndex<eventCount;++eventIndex)
            {
                float eventAge=(first+eventIndex+1)/rate,previousAge=eventAge-1/rate;
                float t0=(previousAge-fromAge)/ageDelta,t1=(eventAge-fromAge)/ageDelta;
                float3 segmentStart=lerp(oldPosition,nextPosition,t0),segmentEnd=lerp(oldPosition,nextPosition,t1);
                float eventLife=saturate(eventAge/max(p.lifetime,1e-5));
                float eventSize=ParticleSizeAt(def,p.size,eventLife,p.velocity,p.seed);
                float eventSizeY=ParticleSizeAt(def,sizeY,eventLife,p.velocity,p.seed);
                float4 eventColor=ParticleColorAt(def,baseColor,eventLife,p.velocity,p.seed);
                SpawnChildren(def.subEmitterId,def.subEmitterCount,(segmentStart+segmentEnd)*.5,p.velocity,
                    eventSize,eventSizeY,eventColor,Hash(p.seed^first^eventIndex),
                    segmentEnd-segmentStart,Capacity,false);
            }
        }
    }
    if(def.subEmitterTrigger==5 && def.subEmitterId!=0xffffffffu && def.subEmitterTime>0)
    {
        float rateCount=(bits>>16)*(1.0/65536.0);
        float3 distanceDelta=nextPosition-oldPosition;
        float distanceStep=length(distanceDelta);
        float total=rateCount+distanceStep*def.subEmitterTime;
        float whole=min(floor(max(total,0)),1024.0);
        uint eventCount=(uint)whole;
        bool clampToOne=(def.flags&EmitterSubEmitterClampToOne)!=0;
        if(clampToOne) eventCount=min(eventCount,1u);
        uint rateCountFixed=min((uint)(frac(max(total,0))*65536.0),65535u);
        bits=(bits&ParticleSizeYMask)|(rateCountFixed<<16);
        bool trailSegment=EmitterDefinitions[def.subEmitterId].reserved2.x==3;
        float3 distanceDirection=distanceStep>1e-8 ? distanceDelta/distanceStep : 0;
        [loop] for(uint eventIndex=0;eventIndex<eventCount;++eventIndex)
        {
            float eventsToCross=clampToOne ? whole : eventIndex+1;
            float distanceToEvent=max(0,eventsToCross-rateCount)/def.subEmitterTime;
            float eventT=distanceStep>1e-8 ? saturate(distanceToEvent/distanceStep) : 1;
            float eventLife=saturate(lerp(oldLife,life,eventT));
            float eventSize=ParticleSizeAt(def,p.size,eventLife,p.velocity,p.seed);
            float eventSizeY=ParticleSizeAt(def,sizeY,eventLife,p.velocity,p.seed);
            float4 eventColor=ParticleColorAt(def,baseColor,eventLife,p.velocity,p.seed);
            uint eventSeed=Hash(p.seed^asuint(p.age)^(eventIndex*0x9e3779b9u));
            float segmentEvents=clampToOne ? whole : 1;
            float3 segmentDelta=distanceDirection*(segmentEvents/def.subEmitterTime);
            float3 eventPosition=oldPosition+distanceDirection*distanceToEvent;
            // TrailSegment uses this vector for both facing and quad length.
            if(trailSegment) eventPosition-=segmentDelta*.5;
            SpawnChildren(def.subEmitterId,def.subEmitterCount,eventPosition,p.velocity,
                eventSize,eventSizeY,eventColor,eventSeed,segmentDelta,Capacity,false);
        }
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
    float meshScale=def.reserved2.x==1 ? (def.meshPrimitive==1 ? .5 : .8660254) : .70710678;
    float outputScale=def.space==1 ? max(length(mul(float4(1,0,0,0),def.emitterTransform).xyz),
        max(length(mul(float4(0,1,0,0),def.emitterTransform).xyz),length(mul(float4(0,0,1,0),def.emitterTransform).xyz))) : 1;
    float trailExtent=def.reserved2.x==3 ? length(p.velocity)*.5 : 0;
    float3 center=ParticleWorldPosition(p,def);
    float radius=max(p.size,sizeY)*max(def.maxSizeScale,0)*meshScale+def.maxOutputExtent*outputScale+
        trailExtent+ParticleSubpixelMinSize(center)*.70710678+.02;
    float3 lo=center-radius, hi=center+radius;
    float minU=1, minV=1, maxU=0, maxV=0, minZ=1, maxZ=0;
    float minX=1, minY=1, maxX=-1, maxY=-1;
    [unroll] for(int i=0;i<8;++i)
    {
        float3 corner=float3((i&1)?hi.x:lo.x,(i&2)?hi.y:lo.y,(i&4)?hi.z:lo.z);
        float4 clip=mul(float4(corner,1),ViewProjection);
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
    float meshScale=def.reserved2.x==1 ? (def.meshPrimitive==1 ? .5 : .8660254) : .70710678;
    float outputScale=def.space==1 ? max(length(mul(float4(1,0,0,0),def.emitterTransform).xyz),
        max(length(mul(float4(0,1,0,0),def.emitterTransform).xyz),length(mul(float4(0,0,1,0),def.emitterTransform).xyz))) : 1;
    float trailExtent=def.reserved2.x==3 ? length(p.velocity)*.5*outputScale : 0;
    float3 worldPosition=ParticleWorldPosition(p,def);
    float radius=max(p.size,sizeY)*max(def.maxSizeScale,0)*meshScale+def.maxOutputExtent*outputScale+
        trailExtent+ParticleSubpixelMinSize(worldPosition)*.70710678+.02;
    if(dot(float4(worldPosition,1),ClipPlane)+radius*length(ClipPlane.xyz)<0) return;
    if(ParticleOccluded(p)) return;
    uint visibleIndex; InterlockedAdd(Counts[3],1,visibleIndex);
    if(visibleIndex<Capacity) ActiveOut[visibleIndex]=slot;
}

float ParticleSortKey(uint activeIndex,uint sortFlags)
{
    uint slot=ActiveOut[activeIndex];
    if(slot==0xffffffffu) return asfloat(0x7f7fffffu);
    GpuParticle p=CullPool[slot];
    uint mode=(sortFlags>>1)&3u;
    float key;
    if(mode==1u) key=p.age;
    else {
        GpuEmitterDefinition def=EmitterDefinitions[p.emitterId];
        float3 worldPosition=ParticleWorldPosition(p,def);
        if(mode==2u) {
            float4 clip=mul(float4(worldPosition,1),ViewProjection);
            key=clip.z/max(abs(clip.w),1e-6);
        } else key=dot(worldPosition-CameraPosition,worldPosition-CameraPosition);
    }
    if(!isfinite(key)) key=asfloat(0x7f7ffffeu);
    return (sortFlags&8u)!=0u ? key : -key;
}

[numthreads(64,1,1)]
void CS_FillParticleSortSentinels(uint3 id : SV_DispatchThreadID)
{
    if(id.x>=Counts[3] && id.x<Capacity) ActiveOut[id.x]=0xffffffffu;
}

[numthreads(64,1,1)]
void CS_SortVisibleParticles(uint3 id : SV_DispatchThreadID)
{
    uint left=id.x;
    if(left>=Capacity) return;
    uint right=left^NextCountIndex;
    if(right>=Capacity || left>=right) return;
    float leftKey=ParticleSortKey(left,SimPad1);
    float rightKey=ParticleSortKey(right,SimPad1);
    bool ascending=(left&SimPad0)==0u;
    if((ascending && leftKey>rightKey) || (!ascending && leftKey<rightKey)) {
        uint leftSlot=ActiveOut[left],rightSlot=ActiveOut[right];
        ActiveOut[left]=rightSlot; ActiveOut[right]=leftSlot;
    }
}

[numthreads(1,1,1)]
void CS_BuildViewDrawArgs(uint3 id : SV_DispatchThreadID)
{
    IndirectArgs.Store(0,max(SimPad0,1u)); IndirectArgs.Store(4,Counts[3]);
    IndirectArgs.Store(8,0); IndirectArgs.Store(12,0);
}

struct Vertex {
    float4 position : SV_Position;
    float2 uv : TEXCOORD0;
    float2 uvNext : TEXCOORD12;
    float softFade : TEXCOORD1;
    float3 normal : TEXCOORD2;
    float meshOutput : TEXCOORD3;
    float4 color : COLOR0;
    float clip : SV_ClipDistance0;
    float cull : SV_CullDistance0;
    nointerpolation uint materialMode : TEXCOORD4;
    float alphaPower : TEXCOORD5;
    float alphaScale : TEXCOORD6;
    float4 portalParams : TEXCOORD7;
    float4 noiseParams : TEXCOORD8;
    float3 tangent : TEXCOORD10;
    float3 bitangent : TEXCOORD11;
    float frameBlend : TEXCOORD13;
    float3 worldPosition : TEXCOORD14;
    float outputAlpha : TEXCOORD15;
    float2 bentFactors : TEXCOORD16;
    float pixelDepth : TEXCOORD9;
    float portalDepthFadeDistance : TEXCOORD17;
};
void SphereVertex(uint vertexId,out float3 normal,out float2 uv)
{
    const uint segments=16,rings=12;
    uint corner=vertexId%6,quad=vertexId/6,segment=quad%segments,ring=quad/segments;
    float u=(corner==2 || corner==4 || corner==5) ? 1 : 0;
    float v=(corner==1 || corner==2 || corner==4) ? 1 : 0;
    float phi=6.28318530718*(segment+u)/segments;
    float theta=3.14159265359*(ring+v)/rings;
    float sinTheta=sin(theta);
    normal=float3(sinTheta*cos(phi),cos(theta),sinTheta*sin(phi));
    uv=float2((segment+u)/segments,(ring+v)/rings);
}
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
    float sizeX=ParticleSizeAt(def,p.size,life,p.velocity,p.seed);
    float sizeY=ParticleSizeAt(def,f16tof32(p.flags&ParticleSizeYMask),life,p.velocity,p.seed);
    float sizeScale=ParticleSizeScale;
    float subpixelFade=1;
    float subpixelMinSize=ParticleSubpixelMinSize(ParticleWorldPosition(p,def));
    if(subpixelMinSize>0)
    {
        float2 localSize=float2(sizeX,sizeY)*sizeScale;
        float2 clampedSize=max(localSize,subpixelMinSize.xx);
        subpixelFade=(localSize.x*localSize.y)/max(clampedSize.x*clampedSize.y,1e-12);
        sizeX=clampedSize.x/max(sizeScale,1e-8);
        sizeY=clampedSize.y/max(sizeScale,1e-8);
    }
    float4 color=ParticleColorAt(def,ParticleBaseColor(p),life,p.velocity,p.seed);
    float3 centerPosition=ParticleWorldPosition(p,def);
    float3 right=CameraRight,up=CameraUp;
    float3 tangent=right,bitangent=up;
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
    else if(def.reserved0==3 || def.reserved0==4)
    {
        float3 target=CameraPosition;
        if(def.reserved0==4)
            target=def.space==1 ? mul(float4(0,0,0,1),def.emitterTransform).xyz : float3(0,0,0);
        float3 forward=centerPosition-target;
        if(dot(forward,forward)<1e-10) forward=normalize(cross(CameraRight,CameraUp));
        else forward=normalize(forward);
        right=cross(CameraUp,forward);
        if(dot(right,right)<1e-10) right=CameraRight; else right=normalize(right);
        up=normalize(cross(forward,right));
    }
    float3 normal=normalize(cross(right,up));
    bool meshOutput=OutputMode==1;
    bool lineOutput=OutputMode==2;
    bool trailSegmentOutput=OutputMode==3;
    float outputRotation=p.rotation;
    if(trailSegmentOutput)
    {
        float3 segment=def.space==1 ? mul(float4(p.velocity,0),def.emitterTransform).xyz : p.velocity;
        float x=dot(segment,CameraRight),y=dot(segment,CameraUp);
        sizeY=length(float2(x,y));
        outputRotation=atan2(-x,y);
    }
    uint meshPrimitive=MeshPrimitive;
    float2 corner=OutputMode==2 ? float2((float)vertexId,0) : corners[vertexId%6];
    float2 planarUv=corner;
    if(OutputMode==0 && PlanarPrimitive==0)
    {
        const float2 triangleOffsets[3]={float2(-.5,-.28867513),float2(0,.57735026),float2(.5,-.28867513)};
        float2 offset=triangleOffsets[vertexId%3];
        corner=float2(offset.x+.5,.5-offset.y);
        planarUv=float2(.5+offset.x*.86602539,.5-offset.y*.86602539);
    }
    else if(OutputMode==0 && PlanarPrimitive==2)
    {
        const float2 octagonOffsets[8]={float2(-.5,0),float2(-.5,.5),float2(0,.5),float2(.5,.5),
            float2(.5,0),float2(.5,-.5),float2(0,-.5),float2(-.5,-.5)};
        uint octagonTriangle=vertexId/3,vertexInTriangle=vertexId%3;
        uint octagonPoint=vertexInTriangle==1 ? octagonTriangle : (octagonTriangle+1)&7;
        float2 offset=vertexInTriangle==0 ? float2(0,0) : octagonOffsets[octagonPoint];
        if(vertexInTriangle!=0 && (octagonPoint&1)!=0) offset*=1-PlanarCropFactor;
        corner=float2(offset.x+.5,.5-offset.y);
        planarUv=corner;
    }
    float2 planarOffset=float2(corner.x-.5,.5-corner.y);
    float2 uv=planarUv;
    float2 uvNext=uv; float frameBlend=0;
    float3 world;
    if(meshOutput)
    {
        right=normalize(mul(float4(1,0,0,0),def.emitterTransform).xyz);
        up=normalize(mul(float4(0,1,0,0),def.emitterTransform).xyz);
        float3 forward=normalize(cross(right,up));
        float3 local,localNormal;
        if(meshPrimitive==1) SphereVertex(vertexId,localNormal,uv);
        else localNormal=faceNormals[vertexId/6];
        if(meshPrimitive==1) local=localNormal*float3(sizeX,sizeY,sizeX)*(.5*sizeScale);
        else local=cube[vertexId]*float3(sizeX,sizeY,sizeX)*sizeScale;
        float s,c; sincos(p.rotation,s,c);
        local.xy=float2(local.x*c-local.y*s,local.x*s+local.y*c);
        normal=normalize(right*localNormal.x+up*localNormal.y+forward*localNormal.z);
        tangent=right; bitangent=up;
        world=centerPosition+right*local.x+up*local.y+forward*local.z;
    }
    else if(lineOutput)
    {
        float3 lineOffset=LineTargetOffset;
        if(def.space==1) lineOffset=mul(float4(lineOffset,0),def.emitterTransform).xyz;
        float3 forward=normalize(cross(CameraRight,CameraUp));
        float lineScale=LineScaleWithParticleSize!=0u ? sizeX*sizeScale : 1;
        float lineT=LineCentered!=0u ? corner.x-.5 : corner.x;
        world=centerPosition+lineOffset*(lineT*lineScale);
        normal=forward; tangent=CameraRight; bitangent=CameraUp;
        right=CameraRight; up=CameraUp; uv=float2(corner.x,0);
    }
    else
    {
        float2 q=float2(corner.x-.5,.5-corner.y)*float2(sizeX,sizeY)*sizeScale;
        float s,c; sincos(outputRotation,s,c); q=float2(q.x*c-q.y*s,q.x*s+q.y*c);
        tangent=right*c+up*s; bitangent=-right*s+up*c;
        world=centerPosition+right*q.x+up*q.y;
        uint columns=max(def.atlasColumns,1u),rows=max(def.atlasRows,1u),frames=min(columns*rows,65536u);
        float frameStart=lerp(def.flipbookInitialFrameMin,def.flipbookInitialFrameMax,Random01(p.seed^0x6d2b79f5u));
        float frame=frameStart;
        if((def.flipbookMode&1u)!=0)
            frame=fmod(max(0,frame+p.age*def.flipbookFrameRate),frames);
        else frame+=life*frames;
        float frameFloor=floor(max(frame,0));
        uint cell=min(frames-1,(uint)frameFloor);
        uint nextCell=min(cell+1,frames-1);
        frameBlend=(def.flipbookMode&2u)!=0 ? frac(max(frame,0)) : 0;
        uv=(planarUv+float2(cell%columns,cell/columns))/float2(columns,rows);
        uvNext=(planarUv+float2(nextCell%columns,nextCell/columns))/float2(columns,rows);
    }
    float4 center=mul(float4(centerPosition,1),ViewProjection);
    float meshRadius=meshPrimitive==1 ? .5 : .8660254;
    float outputScale=def.space==1 ? max(length(mul(float4(1,0,0,0),def.emitterTransform).xyz),
        max(length(mul(float4(0,1,0,0),def.emitterTransform).xyz),length(mul(float4(0,0,1,0),def.emitterTransform).xyz))) : 1;
    float trailExtent=trailSegmentOutput ? length(p.velocity)*.5*outputScale : 0;
    float radius=max(p.size,sizeY)*max(def.maxSizeScale,0)*(meshOutput ? meshRadius : .70710678)
        +def.maxOutputExtent*outputScale+trailExtent+.02;
    radius=max(radius,subpixelMinSize*.70710678);
    float3 extent=abs(mul(float4(right*radius,0),ViewProjection).xyz)
        +abs(mul(float4(up*radius,0),ViewProjection).xyz);
    bool outside=center.w<=0 || center.x+extent.x < -center.w || center.x-extent.x > center.w
        || center.y+extent.y < -center.w || center.y-extent.y > center.w
        || center.z+extent.z < 0 || center.z-extent.z > center.w;
    Vertex o;
    float4 projectedPosition=mul(float4(world,1),ViewProjection);
    o.position=projectedPosition;
    // Pixel Depth.shadersubgraph selects A from raw Screen Position, which is clip W.
    o.pixelDepth=projectedPosition.w;
    o.worldPosition=world;
    o.uv=uv; o.uvNext=uvNext; o.frameBlend=frameBlend;
    o.softFade=def.reserved1;
    o.outputAlpha=EvaluateOutputAlphaAnimation(p.seed);
    o.bentFactors=OutputMode==0 ? planarOffset*(NormalBendingFactor*1.41421356) : 0;
    o.normal=normal; o.meshOutput=meshOutput ? 1 : 0; o.tangent=tangent; o.bitangent=bitangent;
    o.color=color; o.color.rgb*=OutputColor; o.color.a*=subpixelFade;
    float cameraFade=saturate((center.w-def.cameraFadeFadedDistance)/
        max(def.cameraFadeVisibleDistance-def.cameraFadeFadedDistance,1e-6));
    if((def.cameraFadeMode&1u)!=0u) o.color*=cameraFade;
    if((def.cameraFadeMode&2u)!=0u) o.color.a*=cameraFade;
    o.clip=dot(float4(world,1),ClipPlane);
    o.cull=(outside || (def.cameraFadeCullWhenFaded!=0u && cameraFade==0)) ? -1 : 1;
    o.materialMode=def.materialMode; o.alphaPower=def.alphaPower; o.alphaScale=def.alphaScale;
    o.portalParams=float4(def.portalRadius,def.distortionThickness,def.displacementAngle,def.distortionIntensity);
    o.portalDepthFadeDistance=def.portalDepthFadeDistance;
    float noiseTime=(def.flags&EmitterNoiseTimeFollowsEffectTime)!=0u ? AlphaAnimationTime : def.noiseTime;
    o.noiseParams=float4(def.noiseIntensity,noiseTime,def.alphaClipThreshold,def.alphaScale);
    o.noiseParams.z=AlphaClipThreshold;
    return o;
}
float ParticleShadow(float3 position,float3 normal,float3 toLight)
{
    if(ShadowEnabled<.5 || ReceiveShadows==0) return 1;
    float4 projected=mul(float4(position,1),LightViewProjection);
    float3 p=projected.xyz/projected.w;
    float2 uv=p.xy*float2(.5,-.5)+.5;
    if(any(uv<0) || any(uv>1) || p.z<0 || p.z>1) return 1;
    float bias=max(.00035,.0015*(1-saturate(dot(normal,toLight))));
    float result=0;
    [unroll] for(int y=-1;y<=1;++y)
        [unroll] for(int x=-1;x<=1;++x)
            result+=ParticleShadowMap.SampleCmpLevelZero(ParticleShadowSampler,
                uv+float2(x,y)*ShadowTexelSize,p.z-bias);
    return result/9;
}
float3 ParticleDirectBrdf(float3 baseColor,float3 specularColor,float smoothness,
    float3 normal,float3 viewDirection,float3 lightDirection)
{
    float nl=saturate(dot(normal,lightDirection));
    float3 halfVector=viewDirection+lightDirection;
    float3 h=halfVector*rsqrt(max(dot(halfVector,halfVector),1e-8));
    float nh=saturate(dot(normal,h));
    float lh=saturate(dot(lightDirection,h));
    float a=max((1-smoothness)*(1-smoothness),.0078125);
    float a2=max(a*a,.00006103515625);
    float d=nh*nh*(a2-1)+1.00001;
    float specular=a2/(d*d*max(.1,lh*lh)*(4*a+2));
    float reflectivity=saturate(max(specularColor.x,max(specularColor.y,specularColor.z)));
    float3 diffuse=baseColor*(1-reflectivity);
    float3 f0=saturate(specularColor);
    return (diffuse+f0*specular)*nl;
}
float3 ParticleEvaluateAmbientProbe(float3 normal)
{
    float3 value=AmbientCoefficients[0].rgb*normal.x+AmbientCoefficients[1].rgb*normal.y+
        AmbientCoefficients[2].rgb*normal.z+AmbientCoefficients[3].rgb+
        AmbientCoefficients[4].rgb*(normal.x*normal.y)+AmbientCoefficients[5].rgb*(normal.y*normal.z)+
        AmbientCoefficients[6].rgb*(normal.z*normal.z)+AmbientCoefficients[7].rgb*(normal.z*normal.x)+
        AmbientCoefficients[8].rgb*(normal.x*normal.x-normal.y*normal.y);
    return max(value,0);
}
float2 ParticleEnvironmentUv(float3 direction)
{
    direction=normalize(direction);
    return float2(atan2(direction.x,direction.z)/6.28318530718+.5+EnvironmentRotation/6.28318530718,
        acos(clamp(direction.y,-1,1))/3.14159265359);
}
float3 ParticleIndirectLighting(float3 baseColor,float3 specularColor,float smoothness,
    float3 normal,float3 viewDirection)
{
    float reflectivity=saturate(max(specularColor.x,max(specularColor.y,specularColor.z)));
    float3 diffuseBase=baseColor*(1-reflectivity);
    float3 ambient=(AmbientProbeEnabled>.5 ? ParticleEvaluateAmbientProbe(normal) : max(AmbientColor,0))*diffuseBase;
    if(EnvironmentEnabled!=0)
    {
        float perceptualRoughness=1-smoothness;
        float roughness=max(perceptualRoughness*perceptualRoughness,.0078125);
        float nv=saturate(dot(normal,viewDirection));
        float fresnel=pow(1-nv,4);
        float3 diffuse=ParticleDiffuseEnvironment.SampleLevel(ParticleEnvironmentSampler,
            ParticleEnvironmentUv(normal),0).rgb;
        float3 reflected=reflect(-viewDirection,normal);
        float3 specular=ParticleSpecularEnvironment.SampleLevel(ParticleEnvironmentSampler,
            ParticleEnvironmentUv(reflected),perceptualRoughness*(1.7-.7*perceptualRoughness)*6).rgb;
        float grazing=saturate(smoothness+reflectivity);
        float3 environmentSpecular=lerp(saturate(specularColor),grazing.xxx,fresnel)/(1+roughness*roughness);
        if(AmbientProbeEnabled<.5) ambient+=diffuse*diffuseBase*EnvironmentTint*EnvironmentIntensity;
        ambient+=specular*environmentSpecular*EnvironmentTint*EnvironmentIntensity;
    }
    return ambient;
}
float3 ParticleDirectLighting(float3 position,float3 normal,float3 viewDirection,
    float3 baseColor,float3 specularColor,float smoothness)
{
    float3 lightDirection=dot(LightDirection,LightDirection)>1e-8
        ? normalize(-LightDirection) : float3(0,1,0);
    float3 direct=ParticleDirectBrdf(baseColor,specularColor,smoothness,normal,viewDirection,lightDirection)*
        max(LightColor,0)*max(LightIntensity,0)*ParticleShadow(position,normal,lightDirection);
    [loop] for(uint i=0;i<min(ParticleLightCount,32u);++i)
    {
        ParticleLocalLight light=ParticleLights[i];
        float3 delta=light.position-position; float distanceSquared=dot(delta,delta);
        if(distanceSquared<1e-6 || distanceSquared>=light.range*light.range) continue;
        float distance=sqrt(distanceSquared); float3 toLight=delta/distance;
        float ratio=distance/light.range;
        float falloff=saturate(1-ratio*ratio*ratio*ratio);
        float attenuation=falloff*falloff/max(distanceSquared,.01);
        if(light.type==1) attenuation*=smoothstep(light.cosOuter,light.cosInner,dot(-toLight,light.direction));
        direct+=ParticleDirectBrdf(baseColor,specularColor,smoothness,normal,viewDirection,toLight)*
            max(light.color,0)*max(light.intensity,0)*attenuation;
    }
    return direct;
}
float SoftParticleFade(float2 pixelPosition,float3 worldPosition,float fadeDistance)
{
    float sceneDepth=SceneDepth.Load(int3(uint2(pixelPosition),0));
    float2 uv=pixelPosition*InvScreenSize;
    float2 ndc=uv*float2(2,-2)+float2(-1,1);
    float4 sceneWorld=mul(float4(ndc,sceneDepth,1),InverseViewProjection);
    float3 scenePosition=sceneWorld.xyz/max(abs(sceneWorld.w),1e-6);
    float3 cameraForward=normalize(cross(CameraRight,CameraUp));
    float linearDepthDelta=dot(scenePosition-worldPosition,cameraForward);
    float fade=saturate(linearDepthDelta/max(fadeDistance,1e-6));
    return fade*fade*(3-2*fade);
}
float4 PSGpuParticle(Vertex input) : SV_Target
{
    float4 texel=Textured ? lerp(ParticleImage.Sample(LinearClamp,input.uv),
        ParticleImage.Sample(LinearClamp,input.uvNext),input.frameBlend) : float4(1,1,1,1);
    float fade=1;
    if(input.softFade>1e-6)
        fade=SoftParticleFade(input.position.xy,input.worldPosition,input.softFade);
    float3 surfaceNormal=normalize(input.normal);
    float3 tangent=input.tangent,bitangent=input.bitangent;
    if(input.meshOutput<0.5 && NormalBendingFactor>1e-6)
    {
        float3 bentFactors=float3(input.bentFactors,sqrt(max(0,1-dot(input.bentFactors,input.bentFactors))));
        surfaceNormal=normalize(tangent*bentFactors.x+bitangent*bentFactors.y+surfaceNormal*bentFactors.z);
        tangent=normalize(cross(surfaceNormal,bitangent));
        bitangent=cross(tangent,surfaceNormal);
    }
    if(NormalTextured && input.meshOutput<0.5)
    {
        float4 packedNormal=lerp(NormalImage.Sample(LinearClamp,input.uv),
            NormalImage.Sample(LinearClamp,input.uvNext),input.frameBlend);
        packedNormal.w*=packedNormal.x;
        float3 mapNormal;
        mapNormal.xy=packedNormal.wy*2-1;
        mapNormal.z=sqrt(1-saturate(dot(mapNormal.xy,mapNormal.xy)));
        surfaceNormal=normalize(tangent*mapNormal.x+bitangent*mapNormal.y+surfaceNormal*mapNormal.z);
    }
    float4 outputColor=texel*input.color;
    if(LitOutput!=0 || input.meshOutput>0.5 || NormalTextured)
    {
        float3 viewDelta=CameraPosition-input.worldPosition;
        float3 viewDirection=dot(viewDelta,viewDelta)>1e-10 ? normalize(viewDelta) : float3(0,0,1);
        float3 baseColor=max(outputColor.rgb,0);
        // AlphaPower is used by the two migrated URP ShaderGraphs. Both have
        // an unconnected zero Specular block and a zero Smoothness block.
        float3 specularColor=input.materialMode==1 ? 0.0.xxx : .04.xxx;
        float smoothness=input.materialMode==1 ? 0.0 : .5;
        float3 direct=ParticleDirectLighting(input.worldPosition,surfaceNormal,viewDirection,
            baseColor,specularColor,smoothness);
        float3 ambient=ParticleIndirectLighting(baseColor,specularColor,smoothness,surfaceNormal,viewDirection);
        outputColor.rgb=max(direct+ambient,0);
    }
    outputColor.a*=fade*input.outputAlpha;
    if(input.materialMode==1)
    {
        // Unity VFXCommonOutput multiplies ShaderGraph alpha by particle alpha.
        outputColor.a=pow(saturate(texel.a),input.alphaPower)*input.alphaScale*fade*
            input.outputAlpha*input.color.a;
        clip(outputColor.a-input.noiseParams.z);
    }
    else if(input.materialMode==2)
    {
        float radialDistance=length(input.uv*2-1)-max(input.portalParams.x,1e-4);
        float noise=NoiseImage.Sample(LinearWrap,float2(radialDistance,input.noiseParams.y)).r*2-1;
        float thickness=max(input.portalParams.y,1e-4);
        float radialEdge=saturate(1+radialDistance/thickness);
        float depthFade=saturate(input.pixelDepth/max(input.portalDepthFadeDistance,1e-6));
        float insideEdge=radialDistance<0 ? radialEdge : 0;
        float angle=input.portalParams.z*input.portalParams.w*depthFade*
            insideEdge*insideEdge*(1-noise*input.noiseParams.x);
        float s,c; sincos(angle,s,c);
        float2 centeredUv=input.uv*2-1;
        float2 rotatedUv=float2(c*centeredUv.x-s*centeredUv.y,s*centeredUv.x+c*centeredUv.y);
        float2 screenUvDerivative=float2(ddx(centeredUv.x),ddy(centeredUv.y));
        float2 screenUv=saturate(input.position.xy*InvScreenSize+
            (rotatedUv-centeredUv)/screenUvDerivative);
        float4 scene=SceneColor.Sample(LinearClamp,screenUv);
        float radialInside=saturate(1-sign(radialDistance));
        float alpha=radialInside*input.noiseParams.w*input.color.a*input.outputAlpha;
        clip(alpha-input.noiseParams.z);
        outputColor=float4(scene.rgb*input.color.rgb,alpha);
    }
    else if(input.noiseParams.z>0) clip(outputColor.a-input.noiseParams.z);
    if(ParticleBlendMode==2) outputColor.rgb*=outputColor.a;
    return outputColor;
}
float4 PSGpuParticleReactive(Vertex input) : SV_Target
{
    float4 texel=Textured ? lerp(ParticleImage.Sample(LinearClamp,input.uv),
        ParticleImage.Sample(LinearClamp,input.uvNext),input.frameBlend) : float4(1,1,1,1);
    float fade=1;
    if(input.softFade>1e-6)
        fade=SoftParticleFade(input.position.xy,input.worldPosition,input.softFade);
    float alpha=input.materialMode==1 ? pow(saturate(texel.a),input.alphaPower)*input.alphaScale*fade*
            input.outputAlpha*input.color.a
        : input.materialMode==2 ? input.noiseParams.w*input.color.a*texel.a*fade*input.outputAlpha
        : texel.a*input.color.a*fade*input.outputAlpha;
    clip(alpha-max(.01,input.noiseParams.z));
    return float4(0,0,0,-1);
}
