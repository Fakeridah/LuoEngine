#include "luo_api.h"
#include "luo_particles.h"
#include <cstddef>
#include <fstream>

int main(int argc, char** argv) {
    if (argc != 2) return 2;
    std::ofstream out(argv[1], std::ios::binary);
    if (!out) return 1;
#define TYPE(name, native) { using T = native; out << name << '\t' << sizeof(T);
#define FIELD(managed, native) out << '\t' << #managed << ':' << offsetof(T, native);
#define OFFSET(managed, native, extra) out << '\t' << #managed << ':' << offsetof(T, native) + (extra);
#define END out << '\n'; }
    TYPE("Luo.Physics.NativeHit", LuoHit)
        FIELD(Body, body) FIELD(Entity, entity) FIELD(Fraction, fraction) FIELD(Penetration, penetration)
        FIELD(Normal, normal) FIELD(Point, point) FIELD(Hit, hit) END
    TYPE("Luo.Rendering.Vertex", LuoVertex)
        FIELD(Position, position) FIELD(Normal, normal) FIELD(U, u) FIELD(V, v) END
    TYPE("Luo.Rendering.MaterialData", LuoMaterial)
        FIELD(BaseColor, baseColor) FIELD(Metallic, metallic) FIELD(Smoothness, smoothness)
        FIELD(Emission, emission) FIELD(AlphaCutoff, alphaCutoff) FIELD(BaseTexture, baseTexture)
        FIELD(NormalTexture, normalTexture) FIELD(MetalSmoothTexture, metalSmoothTexture)
        FIELD(OcclusionTexture, occlusionTexture) FIELD(EmissionTexture, emissionTexture)
        FIELD(NormalStrength, normalStrength) FIELD(OcclusionStrength, occlusionStrength) FIELD(Flags, flags) END
    TYPE("Luo.Rendering.FrameData", LuoFrame)
        FIELD(ViewProjection, viewProjection) FIELD(CameraPosition, cameraPosition) FIELD(Padding0, padding0)
        FIELD(LightDirection, lightDirection) FIELD(LightIntensity, lightIntensity) FIELD(LightColor, lightColor)
        FIELD(Padding1, padding1) FIELD(Ambient, ambient) FIELD(Padding2, padding2) FIELD(ClearColor, clearColor)
        FIELD(Target, target) END
    TYPE("Luo.Rendering.DrawData", LuoDraw)
        FIELD(World, world) FIELD(NormalMatrix, normalMatrix) FIELD(Mesh, mesh) FIELD(Material, material) END
    TYPE("Luo.Rendering.DecalData", LuoDecal)
        FIELD(WorldToLocal, worldToLocal) FIELD(Color, color) FIELD(Texture, texture) END
    TYPE("Luo.Rendering.EnvironmentData", LuoEnvironmentSettings)
        FIELD(Texture, texture) FIELD(RotationRadians, rotationRadians) FIELD(Intensity, intensity)
        FIELD(Pad0, pad0) FIELD(Tint, tint) FIELD(Pad1, pad1) END
    TYPE("Luo.Rendering.SkyboxData", LuoSkyboxSettings)
        FIELD(Texture, texture) FIELD(RotationRadians, rotationRadians) FIELD(Exposure, exposure)
        FIELD(Tint, tint) FIELD(Pad0, pad) OFFSET(Pad1, pad, sizeof(float)) END
    TYPE("Luo.Rendering.LocalLightData", LuoLocalLight)
        FIELD(Position, position) FIELD(Range, range) FIELD(Color, color) FIELD(Intensity, intensity)
        FIELD(Direction, direction) FIELD(CosOuter, cosOuter) FIELD(CosInner, cosInner) FIELD(Type, type)
        FIELD(Pad0, pad) OFFSET(Pad1, pad, sizeof(float)) END
    TYPE("Luo.Rendering.AoData", LuoAmbientOcclusionSettings)
        FIELD(Radius, radius) FIELD(Intensity, intensity) FIELD(Bias, bias) FIELD(Samples, samples) END
    TYPE("Luo.Rendering.ScreenSpriteData", LuoScreenSprite)
        FIELD(Rect, rect) FIELD(Uv, uv) FIELD(Color, color) FIELD(Texture, texture) END
    TYPE("Luo.Rendering.SurfaceEffectData", LuoSurfaceEffect)
        FIELD(UvScaleOffset, uvScaleOffset) FIELD(TimeSeconds, timeSeconds) FIELD(Kind, kind)
        FIELD(Pad0, pad) OFFSET(Pad1, pad, sizeof(float)) END
    TYPE("Luo.Rendering.PostData", LuoPostSettings)
        FIELD(Exposure, exposure) FIELD(BloomIntensity, bloomIntensity) FIELD(BloomThreshold, bloomThreshold)
        FIELD(Vignette, vignette) FIELD(ToneMapping, toneMapping) END
    TYPE("Luo.Rendering.ParticleData", LuoParticle)
        FIELD(Position, position) FIELD(Rotation, rotation) FIELD(Size, sizeX) FIELD(Padding, pad)
        FIELD(Color, color) FIELD(Uv, uv) END
#undef TYPE
#undef FIELD
#undef OFFSET
#undef END
    return out.good() ? 0 : 1;
}
