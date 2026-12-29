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
enum { LUO_PARTICLE_ALPHA = 0, LUO_PARTICLE_ADDITIVE = 1, LUO_PARTICLE_PREMULTIPLIED = 2,
    LUO_PARTICLE_OPAQUE = 3, LUO_MAX_PARTICLES_PER_VIEW = 262144 };
enum { LUO_MAX_GPU_PARTICLES = 262144, LUO_MAX_GPU_PARTICLE_EMIT_REQUESTS = 1024,
    LUO_MAX_GPU_PARTICLE_EMITTERS = 1024,
    LUO_MAX_GPU_PARTICLE_DRAWS = LUO_MAX_GPU_PARTICLE_EMITTERS * 5,
    LUO_GPU_PARTICLE_COUNTERS = 8, LUO_PARTICLE_LUT_SAMPLES = 32 };
enum { LUO_PARTICLE_SHAPE_CURVE_SAMPLES = 16 };
enum { LUO_PARTICLE_SHAPE_POINT=0, LUO_PARTICLE_SHAPE_BOX=1, LUO_PARTICLE_SHAPE_SPHERE=2,
    LUO_PARTICLE_SHAPE_CONE=3, LUO_PARTICLE_SHAPE_CIRCLE=4, LUO_PARTICLE_SHAPE_TORUS=5,
    LUO_PARTICLE_SHAPE_SEQUENTIAL_GRID=6, LUO_PARTICLE_SHAPE_SEQUENTIAL_CIRCLE=7,
    LUO_PARTICLE_SHAPE_CURVE=8 };
enum { LUO_PARTICLE_SUB_NONE=0, LUO_PARTICLE_SUB_DEATH=1, LUO_PARTICLE_SUB_COLLISION=2,
    LUO_PARTICLE_SUB_TIME=3, LUO_PARTICLE_SUB_RATE=4, LUO_PARTICLE_SUB_DISTANCE=5 };
enum { LUO_PARTICLE_FORCE_DIRECTIONAL=0, LUO_PARTICLE_FORCE_ATTRACT=1,
    LUO_PARTICLE_FORCE_REPEL=2, LUO_PARTICLE_FORCE_VORTEX=3, LUO_MAX_PARTICLE_FORCE_FIELDS=4 };
enum { LUO_PARTICLE_EMITTER_SPEED_RANGE=1, LUO_PARTICLE_EMITTER_LIFETIME_RANGE=2,
    LUO_PARTICLE_EMITTER_PAUSED=4, LUO_PARTICLE_EMITTER_VELOCITY_VECTOR_RANGE=8,
    LUO_PARTICLE_EMITTER_ORBIT_RANDOM_DIRECTION=16,
    LUO_PARTICLE_EMITTER_COLOR_MULTIPLY_RANDOM=32,
    LUO_PARTICLE_EMITTER_SUB_EMITTER_CLAMP_TO_ONE=262144,
    LUO_PARTICLE_EMITTER_SHAPE_OFFSET_UNIFORM=524288,
    LUO_PARTICLE_EMITTER_VELOCITY_RANGE_UNIFORM=1048576 };
typedef struct {
    uint32_t type;
    float strength, radius;
    LuoVec3 position;
    LuoVec3 direction;
} LuoParticleForceField;
/* Compact data driven GPU birth request. One record can emit count particles. */
typedef struct {
    LuoVec3 position; float size;
    LuoVec3 velocity; float lifetime;
    LuoVec4 color;
    float rotation, angularSpeed; uint32_t seed, count;
    uint32_t emitterId; float sizeY; uint32_t indexOffset, pad0;
    LuoQuat shapeRotation;
} LuoGpuParticleEmitRequest;
/* Persistent, data-driven modules and two baked lifetime LUTs. */
typedef struct {
    uint32_t shape, space, subEmitterId, subEmitterCount;
    uint32_t subEmitterTrigger, lutCount, flags, reserved0;
    LuoVec3 shapeExtents; float coneAngle;
    LuoVec3 shapeGridCounts; uint32_t shapeOffsetPackedX;
    float speedMin, speedMax, lifetimeMin, lifetimeMax;
    float rotationMinRadians, rotationMaxRadians, angularSpeedMinRadians, angularSpeedMaxRadians;
    float velocityDivergence, drag, turbulenceIntensity, turbulenceFrequency;
    float subEmitterTime, collisionBounce, maxSizeScale, reserved1;
    LuoVec3 gravity; uint32_t maxParticles;
    LuoVec3 force; float forcePad;
    LuoVec3 velocityOverLife; float velocityPad;
    LuoVec4 collisionPlane;
    LuoMat4 emitterTransform;
    uint32_t forceFieldCount; float reserved2[3];
    LuoParticleForceField forceFields[LUO_MAX_PARTICLE_FORCE_FIELDS];
    float sizeLut[LUO_PARTICLE_LUT_SAMPLES];
    LuoVec4 colorLut[LUO_PARTICLE_LUT_SAMPLES];
    LuoVec4 colorMultiplyLut[LUO_PARTICLE_LUT_SAMPLES];
    uint32_t materialMode, meshPrimitive;
    float alphaPower, alphaScale;
    float portalRadius, distortionThickness, displacementAngle, distortionIntensity;
    float noiseIntensity, noiseTime, alphaClipThreshold; uint32_t shapeOffsetPackedY;
    uint32_t atlasColumns, atlasRows, flipbookMode;
    float flipbookFrameRate;
    float maxOutputExtent; LuoVec3 shapeScale;
    LuoVec3 initialVelocityMin, initialVelocityMax, orbitCenter, orbitAxis;
    float orbitAngularSpeedRadians, orbitRandomnessMin, orbitRandomnessMax;
    uint32_t orbitAnglePerStep;
    LuoVec3 sequentialCircleNormal, sequentialCircleUp;
    float flipbookInitialFrameMin, flipbookInitialFrameMax;
    float shapePositionCurveLut[LUO_PARTICLE_SHAPE_CURVE_SAMPLES];
    float shapeRotationCurveLut[LUO_PARTICLE_SHAPE_CURVE_SAMPLES];
    float orbitDistanceCurveLut[LUO_PARTICLE_SHAPE_CURVE_SAMPLES];
    float shapeCurveIndexDivisor, shapeRotationCurveInputMax, shapeRotationScale, orbitDistanceCurveMax;
    LuoVec3 shapeRotationCenter; uint32_t shapeOffsetPackedZ;
    LuoVec3 shapeRotationAxis; float portalDepthFadeDistance;
    float cameraFadeFadedDistance, cameraFadeVisibleDistance;
    uint32_t cameraFadeMode, cameraFadeCullWhenFaded;
    LuoVec3 turbulenceOffset; float turbulencePersistence;
    float turbulenceLacunarity, massDensityKgPerCubicMeter;
    uint32_t turbulenceOctaves, turbulenceMode;
    float curveSpeedMin, curveSpeedMax, sizeSampleTime, colorSampleTime;
} LuoGpuParticleEmitterDefinition;
/* One view-specific emitter/material descriptor. Adjacent descriptors with matching
   shader state are GPU-culled into one indirect batch. sortDepth is NDC depth. */
typedef struct {
    LuoVec3 right, up; float sortDepth;
    uint32_t texture; int32_t blend; uint32_t emitterId, output, meshPrimitive, noiseTexture, normalTexture;
    LuoVec3 lineTargetOffset;
    float alphaClipThreshold;
    float alphaAnimationTime, alphaAnimationDuration, alphaAnimationPeriod;
    uint32_t alphaAnimationCurveCount, alphaAnimationFlags;
    uint32_t sortFlags;
    float alphaAnimationLut[64];
    LuoVec3 outputColor; uint32_t litOutput;
    uint32_t planarPrimitive; float planarCropFactor;
    float normalBendingFactor; uint32_t receiveShadows;
    float sizeScale; uint32_t subpixelAA, lineScaleWithParticleSize, lineCentered;
} LuoGpuParticleDraw;
#ifdef __cplusplus
static_assert(sizeof(LuoParticle) == 64, "LuoParticle ABI must remain 64 bytes.");
static_assert(sizeof(LuoGpuParticleEmitRequest) == 96, "GPU particle emit request ABI mismatch.");
static_assert(sizeof(LuoGpuParticleEmitterDefinition) == 2048, "GPU particle emitter definition ABI mismatch.");
static_assert(sizeof(LuoGpuParticleDraw) == 400, "GPU particle draw ABI mismatch.");
#endif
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
LUO_API int32_t LUO_CALL LuoRendererConfigureGpuParticleEmitter(void* renderer,uint32_t emitterId,
    const LuoGpuParticleEmitterDefinition* definition);
LUO_API int32_t LUO_CALL LuoRendererDrawGpuParticles(void* renderer, const LuoGpuParticleDraw* draw);
#ifdef __cplusplus
}
#endif
