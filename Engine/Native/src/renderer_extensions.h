#pragma once
#include "luo_api.h"

// Four influences per vertex. Matrices transform bind-space positions into posed mesh space.
typedef struct {
    LuoVertex vertex; uint32_t joints[4]; float weights[4];
} LuoSkinnedVertex;
#ifdef __cplusplus
extern "C" {
#endif
LUO_API uint32_t LUO_CALL LuoRendererCreateSkinnedMesh(void* renderer, const LuoSkinnedVertex* vertices,
    int32_t vertexCount, const uint32_t* indices, int32_t indexCount, int32_t boneCount);
LUO_API int32_t LUO_CALL LuoRendererSetSkinPose(void* renderer, uint32_t mesh, const LuoMat4* bones, int32_t boneCount);
#ifdef __cplusplus
}
#endif

// UV2 uses Unity's bottom-left convention. The atlas scale and offset apply before the Y flip.
typedef struct { LuoVertex vertex; float lightU, lightV; } LuoLightmappedVertex;
typedef struct {
    uint32_t colorTexture, directionTexture;
    LuoVec4 scaleOffset;
    float multiplier;
    int32_t encoding; /* 0 = linear RGB, 1 = RGBM */
} LuoLightmapBinding;
#ifdef __cplusplus
extern "C" {
#endif
LUO_API uint32_t LUO_CALL LuoRendererCreateExrTexture(void* renderer, const wchar_t* path);
LUO_API uint32_t LUO_CALL LuoRendererCreateLightmappedMesh(void* renderer, const LuoLightmappedVertex* vertices,
    int32_t vertexCount, const uint32_t* indices, int32_t indexCount);
LUO_API int32_t LUO_CALL LuoRendererDrawLightmapped(void* renderer, const LuoDraw* draw, const LuoLightmapBinding* lightmap);
/* Stable per-view identities support temporal reprojection. */
LUO_API int32_t LUO_CALL LuoRendererDrawTracked(void* renderer,const LuoDraw* draw,uint32_t id,
    const LuoLightmapBinding* lightmap,const LuoSurfaceEffect* surface);
LUO_API int32_t LUO_CALL LuoRendererResetTemporalHistory(void* renderer,uint32_t target);
#ifdef __cplusplus
}
#endif
