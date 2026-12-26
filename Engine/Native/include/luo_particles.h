#pragma once
#include "luo_api.h"

#ifdef __cplusplus
extern "C" {
#endif
/* Camera-facing world-space billboards. Size is full width and height in world units.
   Rotation is in radians, counterclockwise in the camera plane. Color is linear,
   straight-alpha RGBA. UV is a top-left origin rectangle in the source texture. */
typedef struct {
    LuoVec3 position; float rotation;
    float sizeX, sizeY, pad[2];
    LuoVec4 color, uv;
} LuoParticle;
enum { LUO_PARTICLE_ALPHA = 0, LUO_PARTICLE_ADDITIVE = 1, LUO_MAX_PARTICLES_PER_VIEW = 262144 };
enum { LUO_MAX_GPU_PARTICLES = 262144, LUO_MAX_GPU_PARTICLE_EMIT_REQUESTS = 1024 };
/* Compact data driven GPU birth request. One record can emit count particles. */
typedef struct {
    LuoVec3 position; float size;
    LuoVec3 velocity; float lifetime;
    LuoVec4 color;
    float rotation, angularSpeed; uint32_t seed, count;
    uint32_t emitterId, pad[3];
} LuoGpuParticleEmitRequest;
/* One view-specific emitter/material descriptor. Adjacent descriptors with the same
   texture/blend are GPU-culled into one indirect batch. sortDepth is NDC depth. */
typedef struct {
    LuoVec3 right, up; float sortDepth;
    uint32_t texture; int32_t blend; uint32_t emitterId;
} LuoGpuParticleDraw;
/* Queue within Begin/End. The array is copied during the call. right/up are
   orthonormal world-space camera axes. Texture 0 is white. */
LUO_API int32_t LUO_CALL LuoRendererDrawParticles(void* renderer, const LuoParticle* particles,
    int32_t count, uint32_t texture, LuoVec3 right, LuoVec3 up, int32_t blend);
/* Queue requests while idle, step once with the caller's fixed dt before any view,
   then queue the shared pool once per view. Emit request storage is capped at 1024. */
LUO_API int32_t LUO_CALL LuoRendererEmitGpuParticles(void* renderer,
    const LuoGpuParticleEmitRequest* requests, int32_t count);
LUO_API int32_t LUO_CALL LuoRendererGpuParticleStep(void* renderer, float deltaTime,
    LuoVec3 gravity, float drag);
LUO_API int32_t LUO_CALL LuoRendererDrawGpuParticles(void* renderer, const LuoGpuParticleDraw* draw);
#ifdef __cplusplus
}
#endif
