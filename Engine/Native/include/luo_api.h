#pragma once
#include <stdint.h>
#include <stddef.h>
#ifdef _WIN32
#ifdef LUO_BUILD
#define LUO_API __declspec(dllexport)
#else
#define LUO_API __declspec(dllimport)
#endif
#define LUO_CALL __cdecl
#else
#define LUO_API
#define LUO_CALL
#endif
#ifdef __cplusplus
extern "C" {
#endif
typedef struct { float x,y,z; } LuoVec3;
typedef struct { float x,y,z,w; } LuoVec4;
typedef struct { float x,y,z,w; } LuoQuat;
typedef struct { float m[16]; } LuoMat4;
typedef struct { LuoVec3 position, normal; float u,v; } LuoVertex;
typedef struct {
    LuoVec4 baseColor;
    float metallic, smoothness;
    LuoVec3 emission;
    float alphaCutoff;
    uint32_t baseTexture, normalTexture, metalSmoothTexture, occlusionTexture, emissionTexture;
    float normalStrength, occlusionStrength;
    uint32_t flags;
} LuoMaterial;
typedef struct {
    LuoMat4 viewProjection;
    LuoVec3 cameraPosition; uint32_t flags;
    LuoVec3 lightDirection; float lightIntensity;
    LuoVec3 lightColor; float timeSeconds;
    LuoVec3 ambient; float padding2;
    LuoVec4 clearColor;
    uint32_t target;
    LuoVec4 portalOverlapColor;
    uint32_t portalOverlapFlags;
} LuoFrame;
enum { LUO_FRAME_DISABLE_OCCLUSION_CULLING = 1u << 0 };
typedef struct { LuoMat4 world, normalMatrix; uint32_t mesh; LuoMaterial material; } LuoDraw;
typedef struct {
    uint32_t body, entity;
    float fraction, penetration;
    LuoVec3 normal, point;
    int32_t hit;
} LuoHit;
enum { LUO_STATIC=0, LUO_KINEMATIC=1, LUO_DYNAMIC=2 };
enum { LUO_TRANSPARENT=1, LUO_ALPHA_CLIP=2, LUO_DOUBLE_SIDED=4, LUO_RENDER_UNLIT=8, LUO_RENDER_NO_SHADOW=16 };
LUO_API uint32_t LUO_CALL LuoApiVersion(void);
LUO_API const char* LUO_CALL LuoLastError(void);
/* Renderer, all calls on the window/render thread. Texture data is tightly packed RGBA8.
   Matrices use System.Numerics row-vector layout. Target 0 is the backbuffer.
   Render offscreen targets first, End each frame, then Present once. */
LUO_API void* LUO_CALL LuoRendererCreate(void* hwnd, int32_t width, int32_t height, const wchar_t* shaderPath);
LUO_API void LUO_CALL LuoRendererDestroy(void* renderer);
LUO_API int32_t LUO_CALL LuoRendererResize(void* renderer, int32_t width, int32_t height);
LUO_API uint32_t LUO_CALL LuoRendererCreateMesh(void* renderer, const LuoVertex* vertices, int32_t vertexCount, const uint32_t* indices, int32_t indexCount);
LUO_API void LUO_CALL LuoRendererDestroyMesh(void* renderer, uint32_t mesh);
LUO_API uint32_t LUO_CALL LuoRendererCreateTexture(void* renderer, int32_t width, int32_t height, const uint8_t* rgba, int32_t srgb);
LUO_API void LUO_CALL LuoRendererDestroyTexture(void* renderer, uint32_t texture);
LUO_API uint32_t LUO_CALL LuoRendererCreateTarget(void* renderer, int32_t width, int32_t height);
LUO_API void LUO_CALL LuoRendererDestroyTarget(void* renderer, uint32_t target);
LUO_API int32_t LUO_CALL LuoRendererCopyTarget(void* renderer, uint32_t source, uint32_t destination);
LUO_API int32_t LUO_CALL LuoRendererCopyTarget(void* renderer, uint32_t source, uint32_t destination);
LUO_API int32_t LUO_CALL LuoRendererBegin(void* renderer, const LuoFrame* frame);
LUO_API int32_t LUO_CALL LuoRendererDraw(void* renderer, const LuoDraw* draw);
LUO_API void LUO_CALL LuoRendererEnd(void* renderer);
/* Read the completed main view before Present. Output is tightly packed RGBA8,
   top row first. The caller supplies width * height * 4 bytes. Window thread only. */
LUO_API int32_t LUO_CALL LuoRendererReadMainPixels(void* renderer, uint8_t* rgba, size_t capacity);
LUO_API int32_t LUO_CALL LuoRendererPresent(void* renderer, int32_t vsync);

/* Renderer quality settings. Set them between frames on the window thread. */
typedef struct { float radius, intensity, bias; int32_t samples; } LuoAmbientOcclusionSettings;
/* Point = 0, spot = 1. Direction points out of the emitter. */
typedef struct {
    LuoVec3 position; float range;
    LuoVec3 color; float intensity;
    LuoVec3 direction; float cosOuter;
    float cosInner; int32_t type; float pad[2];
} LuoLocalLight;
typedef struct {
    uint32_t texture; float rotationRadians, intensity, pad0;
    LuoVec3 tint; float pad1;
} LuoEnvironmentSettings;
LUO_API uint32_t LUO_CALL LuoRendererCreateHdrTexture(void* renderer, int32_t width, int32_t height, const float* rgba);
LUO_API int32_t LUO_CALL LuoRendererSetEnvironmentLighting(void* renderer, const LuoEnvironmentSettings* settings);
typedef struct {
    uint32_t texture; float rotationRadians, exposure;
    LuoVec3 tint; float pad[2];
} LuoSkyboxSettings;
LUO_API int32_t LUO_CALL LuoRendererSetSamples(void* renderer, int32_t samples);
/* Upscaling modes: 0 = linear, 1 = FidelityFX FSR 1. */
LUO_API int32_t LUO_CALL LuoRendererSetUpscalingMode(void* renderer, int32_t mode);
/* Internal main-view resolution as an integer percentage from 50 through 100. Screen sprites remain full size. */
LUO_API int32_t LUO_CALL LuoRendererSetRenderScale(void* renderer, int32_t percent);
/* Directional shadow map size in pixels. Allowed values are 1024, 2048 and 4096. */
LUO_API int32_t LUO_CALL LuoRendererSetShadowResolution(void* renderer, int32_t resolution);
/* Material sampling cap. 1 disables anisotropy, 2 through 16 cap authored texture levels.
   Textures default to 1. Render targets and screen textures remain trilinear. */
LUO_API int32_t LUO_CALL LuoRendererSetMaterialAnisotropy(void* renderer, int32_t maxAnisotropy);
LUO_API int32_t LUO_CALL LuoRendererSetTextureAnisotropy(void* renderer, uint32_t texture, int32_t anisotropy);
/* Material texture filter: 0 point, 1 bilinear, 2 trilinear (default).
   Point ignores anisotropy. Bilinear and trilinear use anisotropy when its effective level exceeds 1. */
LUO_API int32_t LUO_CALL LuoRendererSetTextureFilter(void* renderer, uint32_t texture, int32_t filter);
LUO_API int32_t LUO_CALL LuoRendererSetAmbientOcclusion(void* renderer, const LuoAmbientOcclusionSettings* settings);
LUO_API int32_t LUO_CALL LuoRendererSetLocalLights(void* renderer, const LuoLocalLight* lights, int32_t count);
LUO_API int32_t LUO_CALL LuoRendererSetSkybox(void* renderer, const LuoSkyboxSettings* settings);
/* Render extensions. All calls use the window thread. */
typedef struct { LuoMat4 worldToLocal; LuoVec4 color; uint32_t texture; } LuoDecal;
typedef struct { float exposure, bloomIntensity, bloomThreshold, vignette; int32_t toneMapping; } LuoPostSettings;
LUO_API int32_t LUO_CALL LuoRendererSetClipPlane(void* renderer, LuoVec4 plane);
LUO_API int32_t LUO_CALL LuoRendererSetPostProcess(void* renderer, const LuoPostSettings* settings);
LUO_API int32_t LUO_CALL LuoRendererDrawDecal(void* renderer, const LuoDecal* decal);
LUO_API int32_t LUO_CALL LuoRendererDrawOverlay(void* renderer, const LuoDraw* draw, const LuoFrame* view);
/* Optional rendering features. Calls use the rendering thread. */
typedef struct {
    LuoVec4 rect;    // x, y, width, height in normalized target coordinates
    LuoVec4 uv;      // u, v, width, height; negative extents flip the image
    LuoVec4 color;   // linear RGBA, straight alpha
    uint32_t texture; // image handle, or zero for a solid color
    float rotationRadians; // Unity +Z rotation around the rectangle center
} LuoScreenSprite;
/* Unlit transparent mesh effects and video textures. Calls use the render thread. */
enum { LUO_SURFACE_DISTORT = 1, LUO_SURFACE_GLITCH = 2 };
typedef struct {
    LuoVec4 uvScaleOffset; // Unity UV scale XY and offset ZW
    float timeSeconds;
    int32_t kind;
    float pad[2];
} LuoSurfaceEffect;
LUO_API int32_t LUO_CALL LuoRendererDrawSurfaceEffect(void* renderer, const LuoDraw* draw,
    const LuoSurfaceEffect* effect);
typedef struct { int32_t width, height; int64_t duration100ns; } LuoVideoInfo;
// Video frames are top-left, tightly packed RGBA8. Read returns 1, end 0, error -1.
LUO_API void* LUO_CALL LuoVideoOpen(const wchar_t* path, LuoVideoInfo* info);
LUO_API int32_t LUO_CALL LuoVideoRead(void* video, uint8_t* rgba, size_t capacity, int64_t* timestamp100ns);
LUO_API int32_t LUO_CALL LuoVideoSeek(void* video, int64_t position100ns);
LUO_API void LUO_CALL LuoVideoClose(void* video);
LUO_API uint32_t LUO_CALL LuoRendererCreateMutableTexture(void* renderer, int32_t width, int32_t height,
    const uint8_t* rgba, int32_t srgb);
LUO_API int32_t LUO_CALL LuoRendererUpdateMutableTexture(void* renderer, uint32_t texture,
    const uint8_t* rgba, size_t capacity);
// Null clears the background. Drawn after the sky and before geometry and post-processing.
LUO_API int32_t LUO_CALL LuoRendererSetCameraBackground(void* renderer, const LuoScreenSprite* background);
LUO_API int32_t LUO_CALL LuoRendererSetAmbientProbe(void* renderer, const LuoVec3* coefficients, int32_t count);
LUO_API int32_t LUO_CALL LuoRendererSetFastApproximateAntialiasing(void* renderer, int32_t enabled);
/* Spatial antialiasing: 0 = off, 1 = FXAA, 2 = SMAA 1x high. */
LUO_API int32_t LUO_CALL LuoRendererSetAntialiasingMode(void* renderer, int32_t mode);
LUO_API int32_t LUO_CALL LuoRendererSetDithering(void* renderer, int32_t enabled);
LUO_API int32_t LUO_CALL LuoRendererSetBloomFilter(void* renderer, int32_t filter);
LUO_API int32_t LUO_CALL LuoRendererSetBloomScatter(void* renderer, float scatter);
LUO_API int32_t LUO_CALL LuoRendererDrawScreenSprite(void* renderer, const LuoScreenSprite* sprite);
LUO_API int32_t LUO_CALL LuoRendererDrawScreenSpriteGradient(
    void* renderer, const LuoScreenSprite* sprite, const LuoVec4* opacity);
LUO_API int32_t LUO_CALL LuoRendererDrawScreenSpriteClipped(
    void* renderer, const LuoScreenSprite* sprite, const LuoVec4* opacity, const LuoVec4* clip);
LUO_API int32_t LUO_CALL LuoRendererDrawScreenSpriteMipmapped(
    void* renderer, const LuoScreenSprite* sprite, const LuoVec4* opacity, const LuoVec4* clip, int32_t clipped);
/* Physics positions are shape centers. Motion 0 static, 1 kinematic, 2 dynamic.
   Layer is 0..31. Entity is a caller-owned ID. Body handles are 0 on failure.
   Set each symmetric collision-mask row before creating bodies.
   Box half extents and capsule cylinder half-height are in world units.
   Query fraction is in [0,1]. Normal points out of the target surface.
   OverlapBox returns the total number of hits, writes at most capacity.
   Ray and sweep return 1 for hit, 0 for miss, -1 for invalid input. */
LUO_API void* LUO_CALL LuoPhysicsCreate(void);
LUO_API void LUO_CALL LuoPhysicsDestroy(void* world);
LUO_API int32_t LUO_CALL LuoPhysicsSetLayerCollisionMask(void* world, uint32_t layer, uint32_t mask);
LUO_API uint32_t LUO_CALL LuoPhysicsAddBox(void* world, LuoVec3 position, LuoQuat rotation, LuoVec3 half, int32_t motion, uint32_t layer, int32_t sensor, float friction, float restitution, float mass, uint32_t entity);
LUO_API uint32_t LUO_CALL LuoPhysicsAddSphere(void* world, LuoVec3 position, LuoQuat rotation, float radius, int32_t motion, uint32_t layer, int32_t sensor, float friction, float restitution, float mass, uint32_t entity);
LUO_API uint32_t LUO_CALL LuoPhysicsAddCapsule(void* world, LuoVec3 position, LuoQuat rotation, float radius, float halfCylinder, int32_t motion, uint32_t layer, int32_t sensor, float friction, float restitution, float mass, uint32_t entity);
LUO_API uint32_t LUO_CALL LuoPhysicsAddMesh(void* world, const LuoVec3* vertices, int32_t vertexCount, const uint32_t* indices, int32_t indexCount, LuoVec3 position, LuoQuat rotation, uint32_t layer, int32_t sensor, uint32_t entity);
LUO_API uint32_t LUO_CALL LuoPhysicsAddMeshEx(void* world, const LuoVec3* vertices, int32_t vertexCount, const uint32_t* indices, int32_t indexCount, LuoVec3 position, LuoQuat rotation, int32_t motion, uint32_t layer, int32_t sensor, float friction, float restitution, float mass, uint32_t entity);
LUO_API void LUO_CALL LuoPhysicsRemove(void* world, uint32_t body);
LUO_API int32_t LUO_CALL LuoPhysicsSetPose(void* world, uint32_t body, LuoVec3 position, LuoQuat rotation);
LUO_API int32_t LUO_CALL LuoPhysicsGetPose(void* world, uint32_t body, LuoVec3* position, LuoQuat* rotation);
LUO_API int32_t LUO_CALL LuoPhysicsSetVelocity(void* world, uint32_t body, LuoVec3 velocity);
LUO_API int32_t LUO_CALL LuoPhysicsGetVelocity(void* world, uint32_t body, LuoVec3* velocity);
LUO_API int32_t LUO_CALL LuoPhysicsSetAngularVelocity(void* world, uint32_t body, LuoVec3 velocity);
LUO_API int32_t LUO_CALL LuoPhysicsGetAngularVelocity(void* world, uint32_t body, LuoVec3* velocity);
LUO_API void LUO_CALL LuoPhysicsSetGravity(void* world, LuoVec3 gravity);
LUO_API int32_t LUO_CALL LuoPhysicsStep(void* world, float dt);
LUO_API int32_t LUO_CALL LuoPhysicsRay(void* world, LuoVec3 origin, LuoVec3 displacement, uint32_t mask, uint32_t ignore, int32_t sensors, LuoHit* hit);
LUO_API int32_t LUO_CALL LuoPhysicsSweepBox(void* world, LuoVec3 center, LuoVec3 half, LuoQuat rotation, LuoVec3 displacement, uint32_t mask, uint32_t ignore, int32_t sensors, LuoHit* hit);
/* Returns total hits, one per body; writes at most capacity. */
LUO_API int32_t LUO_CALL LuoPhysicsSweepBoxAll(void* world, LuoVec3 center, LuoVec3 half, LuoQuat rotation, LuoVec3 displacement, uint32_t mask, uint32_t ignore, int32_t sensors, LuoHit* hits, int32_t capacity);
LUO_API int32_t LUO_CALL LuoPhysicsOverlapBox(void* world, LuoVec3 center, LuoVec3 half, LuoQuat rotation, uint32_t mask, uint32_t ignore, int32_t sensors, LuoHit* hits, int32_t capacity);
#ifdef __cplusplus
}
#endif
