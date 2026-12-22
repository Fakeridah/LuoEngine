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
static_assert(sizeof(LuoParticle)==64 && offsetof(LuoParticle,color)==32 && offsetof(LuoParticle,uv)==48);
static_assert(sizeof(ParticleGpu)==112);
inline bool SameParticleAxes(LuoVec3 a,LuoVec3 b) {
    return a.x==b.x && a.y==b.y && a.z==b.z;
}
