#pragma once
#include "luo_particles.h"

struct alignas(16) ParticleGpu {
    LuoMat4 viewProjection;
    LuoVec3 right; uint32_t textured;
    LuoVec3 up; uint32_t normalTextured;
    LuoVec4 clip;
    float invScreenSize[2]; uint32_t blendMode,receiveShadows;
    LuoMat4 inverseViewProjection;
    LuoVec3 lineTargetOffset; uint32_t outputMode;
    uint32_t meshPrimitive; float alphaClipThreshold; uint32_t planarPrimitive; float planarCropFactor;
    float alphaAnimationTime, alphaAnimationDuration, alphaAnimationPeriod; uint32_t alphaAnimationCurveCount;
    uint32_t alphaAnimationFlags; float normalBendingFactor; uint32_t pad5[2];
    float alphaAnimationLut[64];
    float outputColor[3]; uint32_t litOutput;
    float lightDirection[3]; float lightIntensity;
    float lightColor[3]; float shadowEnabled;
    float ambient[3]; float shadowTexelSize;
    LuoMat4 lightViewProjection;
    float particleSizeScale; LuoVec3 cameraPosition;
    uint32_t environmentEnabled,subpixelAA,lineScaleWithParticleSize,lineCentered;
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
static_assert(sizeof(LuoParticleForceField)==36 && sizeof(LuoGpuParticleEmitterDefinition)==2048
    && offsetof(LuoGpuParticleEmitterDefinition,emitterTransform)==192
    && offsetof(LuoGpuParticleEmitterDefinition,maxParticles)==140
    && offsetof(LuoGpuParticleEmitterDefinition,forceFields)==272
    && offsetof(LuoGpuParticleEmitterDefinition,sizeLut)==416
    && offsetof(LuoGpuParticleEmitterDefinition,colorLut)==544
    && offsetof(LuoGpuParticleEmitterDefinition,colorMultiplyLut)==1056
    && offsetof(LuoGpuParticleEmitterDefinition,materialMode)==1568
    && offsetof(LuoGpuParticleEmitterDefinition,portalRadius)==1584
    && offsetof(LuoGpuParticleEmitterDefinition,atlasColumns)==1616
    && offsetof(LuoGpuParticleEmitterDefinition,maxOutputExtent)==1632
    && offsetof(LuoGpuParticleEmitterDefinition,initialVelocityMin)==1648
    && offsetof(LuoGpuParticleEmitterDefinition,initialVelocityMax)==1660
    && offsetof(LuoGpuParticleEmitterDefinition,orbitCenter)==1672
    && offsetof(LuoGpuParticleEmitterDefinition,orbitAxis)==1684
    && offsetof(LuoGpuParticleEmitterDefinition,orbitAngularSpeedRadians)==1696
    && offsetof(LuoGpuParticleEmitterDefinition,orbitRandomnessMin)==1700
    && offsetof(LuoGpuParticleEmitterDefinition,orbitRandomnessMax)==1704
    && offsetof(LuoGpuParticleEmitterDefinition,orbitAnglePerStep)==1708
    && offsetof(LuoGpuParticleEmitterDefinition,sequentialCircleNormal)==1712
    && offsetof(LuoGpuParticleEmitterDefinition,sequentialCircleUp)==1724
    && offsetof(LuoGpuParticleEmitterDefinition,flipbookInitialFrameMin)==1736
    && offsetof(LuoGpuParticleEmitterDefinition,shapePositionCurveLut)==1744
    && offsetof(LuoGpuParticleEmitterDefinition,shapeRotationCurveLut)==1808
    && offsetof(LuoGpuParticleEmitterDefinition,orbitDistanceCurveLut)==1872
    && offsetof(LuoGpuParticleEmitterDefinition,shapeCurveIndexDivisor)==1936
    && offsetof(LuoGpuParticleEmitterDefinition,shapeRotationCenter)==1952
    && offsetof(LuoGpuParticleEmitterDefinition,shapeRotationAxis)==1968
    && offsetof(LuoGpuParticleEmitterDefinition,portalDepthFadeDistance)==1980
    && offsetof(LuoGpuParticleEmitterDefinition,cameraFadeFadedDistance)==1984
    && offsetof(LuoGpuParticleEmitterDefinition,cameraFadeMode)==1992
    && offsetof(LuoGpuParticleEmitterDefinition,turbulenceOffset)==2000
    && offsetof(LuoGpuParticleEmitterDefinition,turbulencePersistence)==2012
    && offsetof(LuoGpuParticleEmitterDefinition,turbulenceLacunarity)==2016
    && offsetof(LuoGpuParticleEmitterDefinition,massDensityKgPerCubicMeter)==2020
    && offsetof(LuoGpuParticleEmitterDefinition,turbulenceOctaves)==2024
    && offsetof(LuoGpuParticleEmitterDefinition,turbulenceMode)==2028
    && offsetof(LuoGpuParticleEmitterDefinition,shapeGridCounts)==48
    && offsetof(LuoGpuParticleEmitterDefinition,shapeOffsetPackedX)==60
    && offsetof(LuoGpuParticleEmitterDefinition,shapeOffsetPackedY)==1612
    && offsetof(LuoGpuParticleEmitterDefinition,shapeScale)==1636
    && offsetof(LuoGpuParticleEmitterDefinition,shapeOffsetPackedZ)==1964
    && offsetof(LuoGpuParticleEmitterDefinition,curveSpeedMin)==2032
    && offsetof(LuoGpuParticleEmitterDefinition,curveSpeedMax)==2036
    && offsetof(LuoGpuParticleEmitterDefinition,sizeSampleTime)==2040
    && offsetof(LuoGpuParticleEmitterDefinition,colorSampleTime)==2044);
static_assert(sizeof(LuoParticle)==64 && offsetof(LuoParticle,color)==32 && offsetof(LuoParticle,uv)==48);
static_assert(sizeof(ParticleGpu)==672 && offsetof(ParticleGpu,alphaAnimationTime)==224
    && offsetof(ParticleGpu,alphaAnimationCurveCount)==236 && offsetof(ParticleGpu,alphaAnimationFlags)==240
    && offsetof(ParticleGpu,alphaAnimationLut)==256 && offsetof(ParticleGpu,lightViewProjection)==576
    && offsetof(ParticleGpu,particleSizeScale)==640 && offsetof(ParticleGpu,cameraPosition)==644
    && offsetof(ParticleGpu,environmentEnabled)==656 && offsetof(ParticleGpu,subpixelAA)==660
    && offsetof(ParticleGpu,lineScaleWithParticleSize)==664 && offsetof(ParticleGpu,lineCentered)==668);
static_assert(sizeof(GpuParticle)==64 && offsetof(GpuParticle,colorRG)==48
    && offsetof(GpuParticle,emitterId)==56 && offsetof(GpuParticle,flags)==60);
static_assert(sizeof(LuoGpuParticleEmitRequest)==96 && offsetof(LuoGpuParticleEmitRequest,color)==32
    && offsetof(LuoGpuParticleEmitRequest,rotation)==48 && offsetof(LuoGpuParticleEmitRequest,emitterId)==64
    && offsetof(LuoGpuParticleEmitRequest,sizeY)==68 && offsetof(LuoGpuParticleEmitRequest,shapeRotation)==80
    && sizeof(ParticleSimGpu)==64 && offsetof(ParticleSimGpu,depthBias)==48
    && offsetof(ParticleSimGpu,gravity)==52);
static_assert(sizeof(LuoGpuParticleDraw)==400 && offsetof(LuoGpuParticleDraw,emitterId)==36
    && offsetof(LuoGpuParticleDraw,output)==40 && offsetof(LuoGpuParticleDraw,meshPrimitive)==44
    && offsetof(LuoGpuParticleDraw,noiseTexture)==48 && offsetof(LuoGpuParticleDraw,normalTexture)==52
    && offsetof(LuoGpuParticleDraw,lineTargetOffset)==56 && offsetof(LuoGpuParticleDraw,alphaClipThreshold)==68
    && offsetof(LuoGpuParticleDraw,alphaAnimationTime)==72 && offsetof(LuoGpuParticleDraw,alphaAnimationFlags)==88
    && offsetof(LuoGpuParticleDraw,sortFlags)==92
    && offsetof(LuoGpuParticleDraw,alphaAnimationLut)==96 && offsetof(LuoGpuParticleDraw,outputColor)==352
    && offsetof(LuoGpuParticleDraw,litOutput)==364
    && offsetof(LuoGpuParticleDraw,planarPrimitive)==368 && offsetof(LuoGpuParticleDraw,planarCropFactor)==372
    && offsetof(LuoGpuParticleDraw,normalBendingFactor)==376 && offsetof(LuoGpuParticleDraw,receiveShadows)==380
    && offsetof(LuoGpuParticleDraw,sizeScale)==384 && offsetof(LuoGpuParticleDraw,subpixelAA)==388
    && offsetof(LuoGpuParticleDraw,lineScaleWithParticleSize)==392 && offsetof(LuoGpuParticleDraw,lineCentered)==396
    && sizeof(LuoGpuParticleDraw)==400);
inline bool SameParticleAxes(LuoVec3 a,LuoVec3 b) {
    return a.x==b.x && a.y==b.y && a.z==b.z;
}
