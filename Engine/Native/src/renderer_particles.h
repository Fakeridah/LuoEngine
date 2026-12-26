#pragma once
#include "luo_particles.h"

struct alignas(16) ParticleGpu {
    LuoMat4 viewProjection;
    LuoVec3 right; uint32_t textured;
    LuoVec3 up; float pad;
    LuoVec4 clip;
};
struct QueuedParticle {
    LuoParticle particle;
    LuoVec3 right, up;
    uint32_t texture;
    int32_t blend;
    float depth;
};
struct alignas(16) GpuParticle {
    float position[3]; float size;
    float velocity[3]; float rotation;
    float age, lifetime, angularSpeed; uint32_t seed;
    uint32_t colorRG, colorBA, emitterId, flags;
};
struct alignas(16) ParticleSimGpu {
    float deltaTime, drag; uint32_t requestCount, currentCountIndex;
    uint32_t nextCountIndex, capacity, hizWidth, hizHeight;
    uint32_t hizMipCount, emitterFilterCount, simPad[2];
    float depthBias; float gravity[3];
};
static_assert(sizeof(LuoParticleForceField)==36 && sizeof(LuoGpuParticleEmitterDefinition)==1664
    && offsetof(LuoGpuParticleEmitterDefinition,emitterTransform)==160
    && offsetof(LuoGpuParticleEmitterDefinition,forceFields)==240
    && offsetof(LuoGpuParticleEmitterDefinition,sizeLut)==384
    && offsetof(LuoGpuParticleEmitterDefinition,colorLut)==640);
static_assert(sizeof(LuoParticle)==64 && offsetof(LuoParticle,color)==32 && offsetof(LuoParticle,uv)==48);
static_assert(sizeof(ParticleGpu)==112);
static_assert(sizeof(GpuParticle)==64 && offsetof(GpuParticle,colorRG)==48
    && offsetof(GpuParticle,emitterId)==56 && offsetof(GpuParticle,flags)==60);
static_assert(sizeof(LuoGpuParticleEmitRequest)==96 && offsetof(LuoGpuParticleEmitRequest,color)==32
    && offsetof(LuoGpuParticleEmitRequest,rotation)==48 && offsetof(LuoGpuParticleEmitRequest,emitterId)==64
    && offsetof(LuoGpuParticleEmitRequest,sizeY)==68 && offsetof(LuoGpuParticleEmitRequest,shapeRotation)==80
    && sizeof(ParticleSimGpu)==64 && offsetof(ParticleSimGpu,depthBias)==48
    && offsetof(ParticleSimGpu,gravity)==52);
static_assert(sizeof(LuoGpuParticleDraw)==44 && offsetof(LuoGpuParticleDraw,emitterId)==36
    && offsetof(LuoGpuParticleDraw,output)==40);
inline bool SameParticleAxes(LuoVec3 a,LuoVec3 b) {
    return a.x==b.x && a.y==b.y && a.z==b.z;
}
