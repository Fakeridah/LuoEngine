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
/* Queue within Begin/End. The array is copied during the call. right/up are
   orthonormal world-space camera axes. Texture 0 is white. */
LUO_API int32_t LUO_CALL LuoRendererDrawParticles(void* renderer, const LuoParticle* particles,
    int32_t count, uint32_t texture, LuoVec3 right, LuoVec3 up, int32_t blend);
#ifdef __cplusplus
}
#endif
