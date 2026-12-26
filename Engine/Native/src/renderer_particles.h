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
    float color[4];
    uint32_t emitterId, flags, pad[2];
};
struct alignas(16) ParticleSimGpu {
    float deltaTime, drag; uint32_t requestCount, currentCountIndex;
    uint32_t nextCountIndex, capacity; float simPad[2];
    float gravity[3], gravityPad;
};
static_assert(sizeof(LuoParticle)==64 && offsetof(LuoParticle,color)==32 && offsetof(LuoParticle,uv)==48);
static_assert(sizeof(ParticleGpu)==112);
static_assert(sizeof(GpuParticle)==64 && offsetof(GpuParticle,color)==48);
static_assert(sizeof(LuoGpuParticleEmitRequest)==64 && offsetof(LuoGpuParticleEmitRequest,color)==32
    && offsetof(LuoGpuParticleEmitRequest,rotation)==48 && sizeof(ParticleSimGpu)==48);
static_assert(sizeof(LuoGpuParticleDraw)==36);
inline bool SameParticleAxes(LuoVec3 a,LuoVec3 b) {
    return a.x==b.x && a.y==b.y && a.z==b.z;
}
