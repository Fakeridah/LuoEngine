#ifndef NOMINMAX
#define NOMINMAX
#endif
#include "luo_api.h"
#include "luo_error.h"
#include "renderer_extensions.h"
#include "renderer_sprites.h"
#include "renderer_particles.h"
#include "renderer_bloom.h"
#include "renderer_samples.h"
#include "renderer_ambient_probe.h"
#include "renderer_fxaa.h"
#include "../../ThirdParty/SMAA/AreaTex.h"
#include "../../ThirdParty/SMAA/SearchTex.h"
#include "renderer_dithering.h"
#include "renderer_blue_noise.h"
#include "renderer_surface_effects.h"
#include "renderer_transparency.h"
#include "renderer_video.h"
#include <windows.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi.h>
#include <DirectXMath.h>
#include <wrl/client.h>
#include <algorithm>
#include <cstdio>
#include <cstdlib>
#include <array>
#include <cmath>
#include <cfloat>
#include <climits>
#include <cstddef>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include "exr_texture.h"
#include <limits>
#include <memory>
#include <stdexcept>
#include <string>
#include <unordered_map>
#include <unordered_set>
#include <vector>

using Microsoft::WRL::ComPtr;
using namespace DirectX;

namespace {
constexpr UINT DefaultShadowSize = 2048;
constexpr UINT MaxSize = D3D11_REQ_TEXTURE2D_U_OR_V_DIMENSION;
constexpr uint32_t Transparent = LUO_TRANSPARENT, AlphaClip = LUO_ALPHA_CLIP, DoubleSided = LUO_DOUBLE_SIDED;
constexpr uint32_t ScreenTexture = 32;
// Unity _OverlapColor is passed per-frame via LuoFrame.portalOverlapColor.
constexpr uint32_t PortalSlot1 = 256;
// Unity Portal.SetPortalEffectRenderOrder: later placed VFX renders after its partner.
constexpr uint32_t PortalFringeRenderAfterPartner = 128;
constexpr uint32_t PortalFringeRenderBeforePartner = 512;
// Managed flag: Portals/Outline mesh on the main view (stencil ref 0).
// portalWhite / portalBlack noise fringe (alpha clip), drawn after portal composite.
constexpr uint32_t PortalFringe = 1024;
constexpr uint32_t PortalGunStencil = 2048;
// Bits 12-15 encode up to 16 RecursivePortal pair batches (one pass per pair).
constexpr uint32_t PortalBatchBit0 = 4096;
constexpr uint32_t PortalBatchBit1 = 8192;
constexpr uint32_t PortalBatchBit2 = 16384;
constexpr uint32_t PortalBatchBit3 = 32768;
// Unity RecursivePortalMask on offscreen RT apertures (not main-camera PortalPass).
constexpr uint32_t PortalRecursiveMask = 65536;

[[noreturn]] void Fail(const std::string& message) { throw std::runtime_error(message); }
void Check(HRESULT hr, const char* operation) {
    if (FAILED(hr)) {
        char text[128];
        std::snprintf(text, sizeof(text), "%s failed (HRESULT 0x%08X)", operation, unsigned(hr));
        Fail(text);
    }
}
bool Finite(float x) { return std::isfinite(x); }
bool Finite(LuoVec3 v) { return Finite(v.x) && Finite(v.y) && Finite(v.z); }
bool Finite(LuoVec4 v) { return Finite(v.x) && Finite(v.y) && Finite(v.z) && Finite(v.w); }
bool Finite(const LuoMat4& m) { for (float x : m.m) if (!Finite(x)) return false; return true; }
struct ExrPixels { int width, height; std::vector<float> rgba; };
struct ExrHeaderGuard {
    EXRHeader header;
    ExrHeaderGuard() { InitEXRHeader(&header); }
    ~ExrHeaderGuard() { FreeEXRHeader(&header); }
};
void ExrCheck(int status, const char* error, const char* operation) {
    std::string detail = error ? error : "";
    if (error) FreeEXRErrorMessage(error);
    if (status != TINYEXR_SUCCESS) Fail(std::string(operation) + ": " + detail);
}
ExrPixels DecodeExr(const unsigned char* bytes, size_t size) {
    EXRVersion version{};
    if (!bytes || size < 8 || ParseEXRVersionFromMemory(&version,bytes,size) != TINYEXR_SUCCESS ||
        version.tiled || version.non_image || version.multipart)
        Fail("OpenEXR requires a single-part scanline image");
    ExrHeaderGuard guard; const char* error = nullptr;
    int status = ParseEXRHeaderFromMemory(&guard.header,&version,bytes,size,&error);
    ExrCheck(status,error,"Read OpenEXR header");
    const auto& h = guard.header;
    int64_t width = int64_t(h.data_window.max_x)-h.data_window.min_x+1;
    int64_t height = int64_t(h.data_window.max_y)-h.data_window.min_y+1;
    if (width <= 0 || height <= 0 || width > 16384 || height > 16384 ||
        width*height > 33554432 || h.num_channels <= 0 || h.num_channels > 64)
        Fail("Invalid OpenEXR dimensions or channel count");
    float* pixels = nullptr; int w=0, heightOut=0; error=nullptr;
    status = LoadEXRFromMemory(&pixels,&w,&heightOut,bytes,size,&error);
    std::unique_ptr<float,decltype(&std::free)> owner(pixels,&std::free);
    ExrCheck(status,error,"Decode OpenEXR");
    if (!pixels || w != width || heightOut != height) Fail("Invalid decoded OpenEXR size");
    size_t count = size_t(w)*size_t(heightOut)*4;
    for (size_t i=0;i<count;++i)
        if (!std::isfinite(pixels[i]) || pixels[i] < 0) Fail("OpenEXR pixels must be finite and nonnegative");
    return {w,heightOut,std::vector<float>(pixels,pixels+count)};
}
ExrPixels ReadExr(const wchar_t* path) {
    if (!path || !*path) Fail("Invalid OpenEXR path");
    std::ifstream file(std::filesystem::path(path),std::ios::binary|std::ios::ate);
    if (!file) Fail("Cannot open OpenEXR file");
    auto length = file.tellg();
    if (length < 8 || length > 536870912) Fail("Invalid OpenEXR file size");
    std::vector<unsigned char> bytes(static_cast<size_t>(length));
    file.seekg(0);
    if (!file.read(reinterpret_cast<char*>(bytes.data()),length)) Fail("Cannot read OpenEXR file");
    return DecodeExr(bytes.data(),bytes.size());
}
bool SizeOk(int w, int h) { return w > 0 && h > 0 && UINT(w) <= MaxSize && UINT(h) <= MaxSize; }
XMMATRIX Matrix(const LuoMat4& m) {
    XMFLOAT4X4 f; std::memcpy(&f, m.m, sizeof(f)); return XMLoadFloat4x4(&f);
}
LuoMat4 StoreMatrix(FXMMATRIX m) {
    XMFLOAT4X4 f; XMStoreFloat4x4(&f, m);
    LuoMat4 out; std::memcpy(out.m, &f, sizeof(f)); return out;
}
XMVECTOR Vector(LuoVec3 v) { return XMVectorSet(v.x, v.y, v.z, 0); }
LuoVec3 StoreVector(FXMVECTOR v) {
    XMFLOAT3 f; XMStoreFloat3(&f, v); return { f.x, f.y, f.z };
}
bool Mirrored(const LuoMat4& m) {
    return XMVectorGetX(XMMatrixDeterminant(Matrix(m))) < 0;
}
bool ValidFrame(const LuoFrame& f) {
    return Finite(f.viewProjection) && Finite(f.cameraPosition) && Finite(f.lightDirection) &&
        Finite(f.lightColor) && Finite(f.ambient) && Finite(f.clearColor) && Finite(f.portalOverlapColor) &&
        Finite(f.lightIntensity) && Finite(f.timeSeconds);
}
bool ValidDraw(const LuoDraw& d) {
    const auto& m = d.material;
    return Finite(d.world) && Finite(d.normalMatrix) && Finite(m.baseColor) && Finite(m.emission) &&
        Finite(m.metallic) && Finite(m.smoothness) && Finite(m.alphaCutoff) &&
        Finite(m.normalStrength) && Finite(m.occlusionStrength) &&
        (!(m.flags & ScreenTexture) || m.baseTexture != 0) &&
        (!(m.flags & LuoPreserveTransparentSpecular) || ((m.flags & Transparent) && !(m.flags & (AlphaClip | LUO_RENDER_UNLIT | ScreenTexture)))) &&
        !(m.flags & ~(Transparent | AlphaClip | DoubleSided | LUO_RENDER_UNLIT | LUO_RENDER_NO_SHADOW | ScreenTexture | LuoPreserveTransparentSpecular | PortalFringeRenderAfterPartner | PortalFringeRenderBeforePartner | PortalSlot1 | PortalFringe | PortalGunStencil | PortalBatchBit0 | PortalBatchBit1 | PortalBatchBit2 | PortalBatchBit3 | PortalRecursiveMask));
}
template<class T, class F> T Safe(T fallback, F&& f) noexcept {
    try { LuoSetError(""); return f(); }
    catch (const std::exception& e) { LuoSetError(e.what()); }
    catch (...) { LuoSetError("Unknown renderer error"); }
    return fallback;
}
ComPtr<ID3DBlob> Compile(const std::filesystem::path& file, const char* entry, const char* profile) {
    ComPtr<ID3DBlob> code, errors;
    HRESULT hr = D3DCompileFromFile(file.c_str(), nullptr, D3D_COMPILE_STANDARD_FILE_INCLUDE, entry, profile,
        D3DCOMPILE_ENABLE_STRICTNESS | D3DCOMPILE_OPTIMIZATION_LEVEL3 | D3DCOMPILE_PACK_MATRIX_ROW_MAJOR,
        0, &code, &errors);
    if (FAILED(hr)) {
        auto utf8 = file.u8string();
        std::string message(reinterpret_cast<const char*>(utf8.data()), utf8.size());
        message += " ["; message += entry; message += "] ";
        if (errors) message.append(static_cast<const char*>(errors->GetBufferPointer()), errors->GetBufferSize());
        else { char text[32]; std::snprintf(text, sizeof(text), "0x%08X", unsigned(hr)); message += text; }
        Fail(message);
    }
    return code;
}
struct ColorBuffer {
    UINT width = 0, height = 0;
    ComPtr<ID3D11Texture2D> texture;
    ComPtr<ID3D11RenderTargetView> rtv;
    ComPtr<ID3D11ShaderResourceView> srv;
};
struct DepthBuffer {
    ComPtr<ID3D11Texture2D> texture;
    ComPtr<ID3D11DepthStencilView> dsv;
    ComPtr<ID3D11ShaderResourceView> srv;
};
struct Target {
    UINT width = 0, height = 0;
    ColorBuffer color;
    DepthBuffer depth;
};
constexpr int MaxSkinBones = 128;
struct BoneBounds { LuoVec3 min{}, max{}; bool valid = false; };
struct SkinGpu { LuoMat4 matrices[MaxSkinBones], normals[MaxSkinBones]; };
static_assert(sizeof(LuoSkinnedVertex) == 64 && sizeof(SkinGpu) == 16384);
struct Mesh {
    ComPtr<ID3D11Buffer> vertices, indices, bones;
    UINT indexCount = 0, boneCount = 0;
    bool lightmapped = false;
    LuoVec3 min{}, max{};
    std::vector<BoneBounds> boneBounds;
    std::vector<LuoMat4> pose;
};
struct Image { ComPtr<ID3D11ShaderResourceView> srv; ComPtr<ID3D11Texture2D> mutableTexture;
    UINT width=0, height=0, anisotropy=1; int filter=2; };

struct alignas(16) FrameGpu {
    LuoMat4 viewProjection;
    LuoVec3 cameraPosition; float screenOcclusion;
    LuoVec3 lightDirection; float lightIntensity;
    LuoVec3 lightColor; float shadowEnabled;
    LuoVec3 ambient; float environmentEnabled;
    LuoMat4 lightViewProjection;
    LuoVec4 clipPlane;
    float targetWidth, targetHeight, targetPad[2];
};
struct alignas(16) AmbientProbeGpu {
    LuoVec4 coefficients[9]{};
    float enabled = 0, pad[3]{};
};
static_assert(sizeof(AmbientProbeGpu) == 160);
struct alignas(16) ObjectGpu {
    LuoMat4 world, normalMatrix;
    LuoVec4 baseColor;
    float metallic, smoothness, alphaCutoff, normalStrength;
    LuoVec3 emission; float occlusionStrength;
    uint32_t materialFlags, textureFlags; float pad[2];
    LuoVec4 lightmapScaleOffset;
    uint32_t lightmapEnabled, directionalLightmap, lightmapEncoding; float lightmapMultiplier;
};
struct alignas(16) SpriteGpu {
    LuoVec4 rect, uv, color;
    uint32_t textured; float rotationRadians, targetWidth, targetHeight;
    LuoVec4 opacity;
};
struct QueuedSprite { LuoScreenSprite sprite; LuoVec4 opacity, clip; bool clipped, mipmapped; };
static_assert(sizeof(SpriteGpu)==80 && sizeof(LuoScreenSprite)==56);
struct alignas(16) PostGpu {
    float texelX, texelY, exposure, bloomIntensity;
    float bloomThreshold, vignette; int32_t toneMapping, dithering;
    int32_t fxaa; uint32_t noiseX, noiseY; float bloomScatter;
};
struct alignas(16) DecalGpu {
    LuoMat4 inverseViewProjection, worldToLocal;
    LuoVec4 color;
    uint32_t hasTexture; float pad[3];
};
static_assert(sizeof(FrameGpu) == 224 && sizeof(ObjectGpu) == 224);
static_assert(sizeof(PostGpu) == 48 && sizeof(DecalGpu) == 160);
struct alignas(16) AoGpu {
    LuoMat4 viewProjection, inverseViewProjection;
    LuoVec3 cameraPosition; float radius;
    float intensity, bias; uint32_t samples; float pad;
    float texelX, texelY, directionX, directionY;
};
static_assert(sizeof(AoGpu) == 176);
constexpr int MaxLocalLights = 32;
struct LocalLightsGpu {
    LuoLocalLight lights[MaxLocalLights];
    uint32_t count; float pad[3];
};
static_assert(sizeof(LuoLocalLight) == 64 && sizeof(LocalLightsGpu) == 2064);
struct alignas(16) SkyGpu {
    LuoMat4 inverseViewProjection;
    LuoVec3 tint; float exposure;
    float rotation; float pad[3];
};
static_assert(sizeof(SkyGpu) == 96 && sizeof(LuoSkyboxSettings) == 32);
constexpr UINT EnvironmentMips = 7;
struct EnvironmentMap {
    ComPtr<ID3D11Texture2D> texture;
    ComPtr<ID3D11ShaderResourceView> srv;
    std::array<ComPtr<ID3D11RenderTargetView>,EnvironmentMips> rtvs;
};
struct EnvironmentGpu {
    LuoVec3 tint; float intensity;
    float rotation; float pad[3];
};
struct EnvironmentBuildGpu { float roughness; float pad[3]; };
static_assert(sizeof(LuoEnvironmentSettings) == 32 && sizeof(EnvironmentGpu) == 32);
struct Overlay { LuoDraw draw; LuoFrame view; };
struct RenderDraw : LuoDraw { LuoLightmapBinding lightmap{}; LuoSurfaceEffect surface{}; uint32_t trackingId=0; };
struct GBufferSet { std::array<ColorBuffer,4> buffers; UINT samples=0; bool fullPrecision=false; };
struct TemporalObject { LuoMat4 world{}; uint32_t mesh=0; std::vector<LuoMat4> pose; };
struct HiZPyramid {
    UINT width=0, height=0, mips=0;
    ComPtr<ID3D11Texture2D> texture;
    ComPtr<ID3D11ShaderResourceView> srv;
    std::vector<ComPtr<ID3D11RenderTargetView>> rtvs;
    std::vector<ComPtr<ID3D11ShaderResourceView>> mipSrvs;
};
struct OcclusionHistory {
    HiZPyramid hiz;
    DepthBuffer depth;
    LuoMat4 viewProjection{};
    LuoVec3 camera{};
    bool valid=false;
};
struct OcclusionItem { LuoVec3 min{}; float minPad=0; LuoVec3 max{}; float maxPad=0; };
struct alignas(16) OcclusionGpu {
    LuoMat4 viewProjection;
    uint32_t count=0, mipCount=0, width=0, height=0;
    float depthBias=.00025f; float pad[3]{};
};
static_assert(sizeof(OcclusionItem)==32 && sizeof(OcclusionGpu)==96);
struct TemporalHistory {
    UINT width=0,height=0,outputWidth=0,outputHeight=0,read=0,sequence=0; bool valid=false;
    uint64_t skyRevision=0;
    float jitter[2]{},previousJitter[2]{};
    ColorBuffer color[2],depth[2],motion;
    LuoMat4 previousViewProjection{};
    std::unordered_map<uint32_t,TemporalObject> objects;
};
struct alignas(16) TemporalDrawGpu { LuoMat4 previousWorldViewProjection; float invX,invY,valid,pad; };
struct alignas(16) TemporalResolveGpu {
    LuoMat4 inverseCurrent,previous; float invX,invY,valid,weight;
    float rejectBackground,skyEnabled,pad[2]; float jitter[4];
};
static_assert(sizeof(TemporalDrawGpu)==80 && sizeof(TemporalResolveGpu)==176);
static constexpr float TemporalJitter[8][2]={
    {0,-1.f/6},{-.25f,1.f/6},{.25f,-.38888889f},{-.375f,-.05555556f},
    {.125f,.27777778f},{-.125f,-.27777778f},{.375f,.05555556f},{-.4375f,.38888889f}
};
static_assert(sizeof(LuoSurfaceEffect)==32);
static_assert(sizeof(LuoLightmappedVertex) == 40 && sizeof(LuoLightmapBinding) == 32);

struct Renderer {
    DWORD thread = GetCurrentThreadId();
    HWND window = nullptr;
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> context;
    ComPtr<IDXGISwapChain> swap;
    Target back;
    std::unordered_map<uint32_t, Mesh> meshes;
    std::unordered_map<uint32_t, Image> images;
    std::unordered_map<uint32_t, Target> targets;
    uint32_t nextMesh = 1, nextImage = 1;
    ComPtr<ID3D11VertexShader> vs, shadowVs, postVs, decalVs, skinVs, skinShadowVs, lightmapVs, spriteVs, particleVs, portalVs;
    ComPtr<ID3D11VertexShader> depthVs, depthSkinVs, depthLightmapVs;
    ComPtr<ID3D11PixelShader> occlusionCopyPs, occlusionReducePs;
    ComPtr<ID3D11ComputeShader> occlusionCs;
    ComPtr<ID3D11ComputeShader> particleEmitCs, particleResetCs, particleDispatchArgsCs, particleBuildFreeArgsCs;
    ComPtr<ID3D11ComputeShader> particleUpdateCs, particleDrawArgsCs, particleCommitFreeCs;
    ComPtr<ID3D11ComputeShader> particleCullCs, particleSortCs, particleSortSentinelsCs;
    ComPtr<ID3D11ComputeShader> particleResetViewCountCs, particleViewDrawArgsCs;
    ComPtr<ID3D11VertexShader> gpuParticleVs;
    ComPtr<ID3D11PixelShader> gpuParticlePs,gpuParticleReactivePs;
    ComPtr<ID3D11PixelShader> smaaGammaPs, smaaEdgesPs, smaaWeightsPs, smaaBlendPs, ditherOnlyPs;
    ComPtr<ID3D11VertexShader> temporalVs, temporalLightmapVs, temporalSkinVs;
    ComPtr<ID3D11PixelShader> reactivePs, temporalResolvePs, temporalDepthPs, temporalUpscalePs, temporalUpscaleDepthPs, particleReactivePs, decalReactivePs;
    ComPtr<ID3D11PixelShader> gbufferPs, gbufferTemporalPs, deferredPs, deferredMsPs;
    ComPtr<ID3D11Buffer> deferredViewBuffer;
    std::unordered_map<uint32_t,GBufferSet> gbuffers;
    ComPtr<ID3D11Buffer> temporalDrawBuffer, temporalResolveBuffer, previousBonesBuffer;
    std::unordered_map<uint32_t,TemporalHistory> temporalHistories;
    std::unordered_map<uint32_t,OcclusionHistory> occlusionHistories;
    ComPtr<ID3D11Buffer> occlusionConstants, occlusionItems, occlusionVisible, occlusionStaging;
    ComPtr<ID3D11ShaderResourceView> occlusionItemsSrv;
    ComPtr<ID3D11UnorderedAccessView> occlusionVisibleUav;
    UINT occlusionCapacity=0;
    std::vector<uint8_t> drawVisible;
    std::unordered_set<uint32_t> trackedIds;
    ColorBuffer temporalMsMotion; UINT temporalMsSamples=0;
    ComPtr<ID3D11ShaderResourceView> smaaArea, smaaSearch;
    ComPtr<ID3D11SamplerState> pointClampSampler;
    ComPtr<ID3D11PixelShader> ps, shadowPs, downsamplePs, extractPs, blurHPs, blurVPs, compositePs, decalPs, spritePs, particlePs, portalCompositePs, portalDepthPs, portalNearCapPs, portalOverlapPs, portalDepthFixPs, portalFringePs;
    ComPtr<ID3D11VertexShader> recursivePortalVs;
    ComPtr<ID3D11PixelShader> recursivePortalPs;
    ComPtr<ID3D11Buffer> portalCapBuffer;
    ComPtr<ID3D11PixelShader> urpPrefilterPs, urpHorizontalPs, urpVerticalPs, urpUpsamplePs, fxaaPs, upscalePs, easuPs, rcasPs;
    ComPtr<ID3D11PixelShader> normalsPs, aoPs, aoBlurPs, depthResolvePs, skyPs, diffuseEnvPs, specularEnvPs, surfacePs;
    ComPtr<ID3D11InputLayout> layout, skinLayout, lightmapLayout, particleLayout;
    ComPtr<ID3D11Buffer> upscaleBuffer;
    ComPtr<ID3D11Buffer> frameBuffer, objectBuffer, postBuffer, decalBuffer, aoBuffer, localLightsBuffer, skyBuffer, environmentBuffer, environmentBuildBuffer, spriteBuffer, ambientProbeBuffer, surfaceBuffer;
    ComPtr<ID3D11Buffer> particleBuffer, particleInstances;
    UINT particleCapacity=0;
    ComPtr<ID3D11Buffer> gpuParticlePool, gpuParticleFreeSlots, gpuParticleActive[2], gpuParticleCounts, gpuParticlePendingFree;
    ComPtr<ID3D11Buffer> gpuParticleEmitRequests, gpuParticleSimBuffer, gpuParticleDrawArgs, gpuParticleEmitterFilter;
    ComPtr<ID3D11Buffer> gpuParticleEmitterDefinitions;
    ComPtr<ID3D11ShaderResourceView> gpuParticlePoolSrv, gpuParticleActiveSrv[2], gpuParticleEmitSrv, gpuParticleEmitterFilterSrv;
    ComPtr<ID3D11ShaderResourceView> gpuParticleEmitterDefinitionsSrv;
    ComPtr<ID3D11UnorderedAccessView> gpuParticlePoolUav, gpuParticleFreeUav, gpuParticleActiveUav[2], gpuParticleCountsUav, gpuParticleDrawArgsUav, gpuParticlePendingFreeUav;
    std::array<bool,LUO_MAX_GPU_PARTICLE_EMITTERS> gpuParticlePortalMaterials{};
    ColorBuffer gpuParticleSceneCopy;
    std::array<LuoGpuParticleEmitRequest,LUO_MAX_GPU_PARTICLE_EMIT_REQUESTS> gpuEmitRequests{};
    std::array<LuoGpuParticleDraw,LUO_MAX_GPU_PARTICLE_DRAWS> gpuParticleDraws{};
    std::array<uint32_t,LUO_MAX_GPU_PARTICLE_EMITTERS> gpuParticleEmitterMaxParticles{};
    UINT gpuEmitRequestCount=0, gpuParticleDrawCount=0, gpuParticleCurrent=0;
    ComPtr<ID3D11RasterizerState> raster[2][2][2], spriteScissorRaster;
    ComPtr<ID3D11DepthStencilState> depthWrite, depthRead, noDepth, depthAlways;
    ComPtr<ID3D11DepthStencilState> portalMark[2], portalNearCap[2], portalDepthClear[2], portalTest[2], portalCompositeFull[2], portalDepthRestore[2], portalStencilClear, portalOverlap;
    ComPtr<ID3D11RasterizerState> portalMarkRaster;
    std::array<ComPtr<ID3D11RasterizerState>, 2> portalRecursiveMaskRaster;
    ComPtr<ID3D11BlendState> alphaBlend, premultipliedBlend, additiveBlend, noColor;
    ComPtr<ID3D11SamplerState> materialSampler, materialPointSampler, materialBilinearSampler, clampSampler, shadowSampler, skySampler;
    std::array<ComPtr<ID3D11SamplerState>,17> anisotropicSamplers;
    ComPtr<ID3D11ShaderResourceView> ditherNoise;
    DepthBuffer shadow, aoDepth, msDepth;
    Target scaledScene;
    ColorBuffer fsrIntermediate, smaaGamma, smaaEdges, smaaWeights, smaaResult;
    UINT upscaleMode = 0;
    UINT shadowSize = DefaultShadowSize, renderPercent = 100, sceneWidth = 0, sceneHeight = 0;
    ColorBuffer hdr, postColor, bloomHalf, bloomA, bloomB, normalBuffer, aoRaw, aoTemp, msColor;
    std::array<ColorBuffer,6> urpBloomDown, urpBloomUp;
    LuoAmbientOcclusionSettings aoSettings{};
    LocalLightsGpu localLights{};
    LuoSkyboxSettings sky{};
    uint64_t skyRevision=0;
    LuoScreenSprite cameraBackground{}; bool hasCameraBackground=false;
    LuoEnvironmentSettings environment{};
    AmbientProbeGpu ambientProbe{};
    EnvironmentMap diffuseEnvironment, specularEnvironment;
    UINT sampleCount = 1, msSampleCount = 1, materialAnisotropy = 16;
    bool aoEnabled = false, aoReady = false;
    LuoVec4 clipPlane{};
    LuoPostSettings post{};
    bool postEnabled = false, fxaaEnabled = false, smaaEnabled = false, taaEnabled = false, ditheringEnabled = false, active = false;
    bool feedbackRejected = false;
    uint32_t ditherFrame = 0;
    int32_t bloomFilter = 0;
    float bloomScatter = 0.68f;
    LuoFrame frame{};
    std::vector<RenderDraw> draws;
    std::vector<LuoDecal> decals;
    std::vector<Overlay> overlays;
    std::vector<QueuedSprite> sprites;
    std::vector<QueuedParticle> particles;

    void Thread() const { if (GetCurrentThreadId() != thread) Fail("Renderer called from a different thread"); }
    void Idle() const { Thread(); if (active) Fail("Renderer is inside Begin/End"); }
    void Active() const { Thread(); if (!active) Fail("Renderer is outside Begin/End"); }
    bool SupportsSamples(UINT samples) const {
        if (samples==1) return true;
        if (samples!=2 && samples!=4 && samples!=8) return false;
        UINT colorLevels=0, depthLevels=0, gbufferLevels=0, preciseLevels=0, support=0, gbufferSupport=0, preciseSupport=0;
        Check(device->CheckMultisampleQualityLevels(DXGI_FORMAT_R16G16B16A16_FLOAT,samples,&colorLevels),"Check color MSAA");
        Check(device->CheckMultisampleQualityLevels(DXGI_FORMAT_D24_UNORM_S8_UINT,samples,&depthLevels),"Check depth MSAA");
        Check(device->CheckMultisampleQualityLevels(DXGI_FORMAT_R32_FLOAT,samples,&gbufferLevels),"Check GBuffer MSAA");
        Check(device->CheckMultisampleQualityLevels(DXGI_FORMAT_R32G32B32A32_FLOAT,samples,&preciseLevels),"Check precise GBuffer MSAA");
        Check(device->CheckFormatSupport(DXGI_FORMAT_R32G32B32A32_FLOAT,&preciseSupport),"Check precise GBuffer support");
        Check(device->CheckFormatSupport(DXGI_FORMAT_R32_FLOAT,&gbufferSupport),"Check GBuffer sample support");
        Check(device->CheckFormatSupport(DXGI_FORMAT_R16G16B16A16_FLOAT,&support),"Check resolve support");
        return colorLevels && depthLevels && gbufferLevels && preciseLevels
            && (preciseSupport & D3D11_FORMAT_SUPPORT_MULTISAMPLE_RENDERTARGET)
            && (preciseSupport & D3D11_FORMAT_SUPPORT_MULTISAMPLE_LOAD)
            && (gbufferSupport & D3D11_FORMAT_SUPPORT_MULTISAMPLE_RENDERTARGET)
            && (gbufferSupport & D3D11_FORMAT_SUPPORT_MULTISAMPLE_LOAD)
            && (support & D3D11_FORMAT_SUPPORT_MULTISAMPLE_RESOLVE);
    }
    void Unbind() {
        ID3D11ShaderResourceView* empty[19]{};
        context->PSSetShaderResources(0, 19, empty);
        context->OMSetRenderTargets(0, nullptr, nullptr);
        ID3D11Buffer* noVertex = nullptr; UINT zero = 0;
        context->IASetVertexBuffers(0, 1, &noVertex, &zero, &zero);
        context->IASetIndexBuffer(nullptr, DXGI_FORMAT_UNKNOWN, 0);
    }
    void EnsureDitherNoise() {
        if (ditherNoise) return;
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width=64; desc.Height=64; desc.MipLevels=1; desc.ArraySize=1;
        desc.Format=DXGI_FORMAT_R8_UNORM; desc.SampleDesc.Count=1;
        desc.Usage=D3D11_USAGE_IMMUTABLE; desc.BindFlags=D3D11_BIND_SHADER_RESOURCE;
        D3D11_SUBRESOURCE_DATA data{LuoBlueNoise64,64,0};
        ComPtr<ID3D11Texture2D> texture;
        ComPtr<ID3D11ShaderResourceView> view;
        Check(device->CreateTexture2D(&desc,&data,&texture),"Create dither noise");
        Check(device->CreateShaderResourceView(texture.Get(),nullptr,&view),"Create dither noise view");
        ditherNoise=std::move(view);
    }
    ColorBuffer MakeColor(UINT w, UINT h, bool floating, UINT samples = 1, bool fullPrecision = false) {
        ColorBuffer b; b.width = w; b.height = h;
        D3D11_TEXTURE2D_DESC d{}; d.Width = w; d.Height = h; d.MipLevels = 1; d.ArraySize = 1;
        d.Format = floating ? (fullPrecision ? DXGI_FORMAT_R32G32B32A32_FLOAT : DXGI_FORMAT_R16G16B16A16_FLOAT) : DXGI_FORMAT_R8G8B8A8_TYPELESS;
        d.SampleDesc.Count = samples; d.Usage = D3D11_USAGE_DEFAULT;
        d.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        Check(device->CreateTexture2D(&d, nullptr, &b.texture), "Create color texture");
        D3D11_RENDER_TARGET_VIEW_DESC r{}; r.ViewDimension = samples > 1 ? D3D11_RTV_DIMENSION_TEXTURE2DMS : D3D11_RTV_DIMENSION_TEXTURE2D;
        r.Format = floating ? (fullPrecision ? DXGI_FORMAT_R32G32B32A32_FLOAT : DXGI_FORMAT_R16G16B16A16_FLOAT) : DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;
        Check(device->CreateRenderTargetView(b.texture.Get(), &r, &b.rtv), "Create color RTV");
        D3D11_SHADER_RESOURCE_VIEW_DESC s{}; s.ViewDimension = samples > 1 ? D3D11_SRV_DIMENSION_TEXTURE2DMS : D3D11_SRV_DIMENSION_TEXTURE2D;
        if (samples == 1) s.Texture2D.MipLevels = 1; s.Format = r.Format;
        Check(device->CreateShaderResourceView(b.texture.Get(), &s, &b.srv), "Create color SRV");
        return b;
    }
    DepthBuffer MakeDepth(UINT w, UINT h, bool shadowMap, UINT samples = 1) {
        DepthBuffer b;
        D3D11_TEXTURE2D_DESC d{}; d.Width = w; d.Height = h; d.MipLevels = 1; d.ArraySize = 1;
        d.Format = shadowMap ? DXGI_FORMAT_R32_TYPELESS : DXGI_FORMAT_R24G8_TYPELESS;
        d.SampleDesc.Count = samples; d.Usage = D3D11_USAGE_DEFAULT;
        d.BindFlags = D3D11_BIND_DEPTH_STENCIL | D3D11_BIND_SHADER_RESOURCE;
        Check(device->CreateTexture2D(&d, nullptr, &b.texture), "Create depth texture");
        D3D11_DEPTH_STENCIL_VIEW_DESC v{}; v.ViewDimension = samples > 1 ? D3D11_DSV_DIMENSION_TEXTURE2DMS : D3D11_DSV_DIMENSION_TEXTURE2D;
        v.Format = shadowMap ? DXGI_FORMAT_D32_FLOAT : DXGI_FORMAT_D24_UNORM_S8_UINT;
        Check(device->CreateDepthStencilView(b.texture.Get(), &v, &b.dsv), "Create depth DSV");
        D3D11_SHADER_RESOURCE_VIEW_DESC s{}; s.ViewDimension = samples > 1 ? D3D11_SRV_DIMENSION_TEXTURE2DMS : D3D11_SRV_DIMENSION_TEXTURE2D;
        if (samples == 1) s.Texture2D.MipLevels = 1; s.Format = shadowMap ? DXGI_FORMAT_R32_FLOAT : DXGI_FORMAT_R24_UNORM_X8_TYPELESS;
        Check(device->CreateShaderResourceView(b.texture.Get(), &s, &b.srv), "Create depth SRV");
        return b;
    }
    ComPtr<ID3D11ShaderResourceView> MakeSmaaLookup(const unsigned char* bytes, UINT w, UINT h, UINT pitch, DXGI_FORMAT format) {
        D3D11_TEXTURE2D_DESC d{}; d.Width=w; d.Height=h; d.MipLevels=1; d.ArraySize=1;
        d.Format=format; d.SampleDesc.Count=1; d.Usage=D3D11_USAGE_IMMUTABLE;
        d.BindFlags=D3D11_BIND_SHADER_RESOURCE;
        D3D11_SUBRESOURCE_DATA data{}; data.pSysMem=bytes; data.SysMemPitch=pitch;
        ComPtr<ID3D11Texture2D> texture; ComPtr<ID3D11ShaderResourceView> view;
        Check(device->CreateTexture2D(&d,&data,&texture),"Create SMAA lookup");
        Check(device->CreateShaderResourceView(texture.Get(),nullptr,&view),"Create SMAA lookup view");
        return view;
    }
    ColorBuffer MakeScalar(UINT w, UINT h, DXGI_FORMAT format=DXGI_FORMAT_R16_FLOAT, UINT samples=1) {
        ColorBuffer b; b.width = w; b.height = h;
        D3D11_TEXTURE2D_DESC d{}; d.Width = w; d.Height = h; d.MipLevels = 1; d.ArraySize = 1;
        d.Format = format; d.SampleDesc.Count = samples; d.Usage = D3D11_USAGE_DEFAULT;
        d.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        Check(device->CreateTexture2D(&d, nullptr, &b.texture), "Create scalar texture");
        Check(device->CreateRenderTargetView(b.texture.Get(), nullptr, &b.rtv), "Create scalar RTV");
        Check(device->CreateShaderResourceView(b.texture.Get(), nullptr, &b.srv), "Create scalar SRV");
        return b;
    }
    void Backbuffer(UINT w, UINT h) {
        Target t; t.width = w; t.height = h; t.color.width = w; t.color.height = h;
        Check(swap->GetBuffer(0, IID_PPV_ARGS(&t.color.texture)), "Get swap-chain buffer");
        D3D11_RENDER_TARGET_VIEW_DESC r{}; r.ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2D;
        r.Format = DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;
        Check(device->CreateRenderTargetView(t.color.texture.Get(), &r, &t.color.rtv), "Create backbuffer RTV");
        t.depth = MakeDepth(w, h, false); back = std::move(t);
    }
    ComPtr<ID3D11Buffer> ConstantBuffer(UINT size) {
        D3D11_BUFFER_DESC d{}; d.ByteWidth = size; d.Usage = D3D11_USAGE_DEFAULT; d.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
        ComPtr<ID3D11Buffer> b; Check(device->CreateBuffer(&d, nullptr, &b), "Create constant buffer"); return b;
    }
    ComPtr<ID3D11VertexShader> VertexShader(const std::filesystem::path& file, const char* entry) {
        auto code = Compile(file, entry, "vs_5_0"); ComPtr<ID3D11VertexShader> s;
        Check(device->CreateVertexShader(code->GetBufferPointer(), code->GetBufferSize(), nullptr, &s), entry); return s;
    }
    ComPtr<ID3D11PixelShader> PixelShader(const std::filesystem::path& file, const char* entry) {
        auto code = Compile(file, entry, "ps_5_0"); ComPtr<ID3D11PixelShader> s;
        Check(device->CreatePixelShader(code->GetBufferPointer(), code->GetBufferSize(), nullptr, &s), entry); return s;
    }
    ComPtr<ID3D11ComputeShader> ComputeShader(const std::filesystem::path& file, const char* entry) {
        auto code = Compile(file, entry, "cs_5_0"); ComPtr<ID3D11ComputeShader> s;
        Check(device->CreateComputeShader(code->GetBufferPointer(), code->GetBufferSize(), nullptr, &s), entry); return s;
    }
    void InitGpuParticles(const std::filesystem::path& file) {
        particleEmitCs=ComputeShader(file,"CS_Emit");
        particleResetCs=ComputeShader(file,"CS_ResetNextCount");
        particleDispatchArgsCs=ComputeShader(file,"CS_BuildDispatchArgs");
        particleBuildFreeArgsCs=ComputeShader(file,"CS_BuildFreeArgs");
        particleCommitFreeCs=ComputeShader(file,"CS_CommitFree");
        particleUpdateCs=ComputeShader(file,"CS_Update");
        particleDrawArgsCs=ComputeShader(file,"CS_BuildDrawArgs");
        particleCullCs=ComputeShader(file,"CS_CullParticles");
        particleSortCs=ComputeShader(file,"CS_SortVisibleParticles");
        particleSortSentinelsCs=ComputeShader(file,"CS_FillParticleSortSentinels");
        particleResetViewCountCs=ComputeShader(file,"CS_ResetViewCount");
        particleViewDrawArgsCs=ComputeShader(file,"CS_BuildViewDrawArgs");
        gpuParticleVs=VertexShader(file,"VSGpuParticle"); gpuParticlePs=PixelShader(file,"PSGpuParticle");
        gpuParticleReactivePs=PixelShader(file,"PSGpuParticleReactive");
        constexpr UINT capacity=LUO_MAX_GPU_PARTICLES;
        auto structured=[&](UINT count,UINT stride,const void* initial,const char* label,
                            ComPtr<ID3D11Buffer>& buffer,
                            ComPtr<ID3D11ShaderResourceView>* srv,
                            ComPtr<ID3D11UnorderedAccessView>* uav,bool dynamic=false) {
            D3D11_BUFFER_DESC d{}; d.ByteWidth=count*stride;
            d.Usage=dynamic ? D3D11_USAGE_DYNAMIC : D3D11_USAGE_DEFAULT;
            d.BindFlags=D3D11_BIND_SHADER_RESOURCE|(uav ? D3D11_BIND_UNORDERED_ACCESS : 0);
            d.CPUAccessFlags=dynamic ? D3D11_CPU_ACCESS_WRITE : 0;
            d.MiscFlags=D3D11_RESOURCE_MISC_BUFFER_STRUCTURED; d.StructureByteStride=stride;
            D3D11_SUBRESOURCE_DATA data{}; data.pSysMem=initial;
            Check(device->CreateBuffer(&d,initial ? &data : nullptr,&buffer),label);
            if(srv) Check(device->CreateShaderResourceView(buffer.Get(),nullptr,srv->GetAddressOf()),"Create particle SRV");
            if(uav) Check(device->CreateUnorderedAccessView(buffer.Get(),nullptr,uav->GetAddressOf()),"Create particle UAV");
        };
        std::vector<uint32_t> freeSlots(capacity);
        for(uint32_t i=0;i<capacity;++i) freeSlots[i]=capacity-1-i;
        structured(capacity,sizeof(uint32_t),freeSlots.data(),"Create GPU particle free-list",gpuParticleFreeSlots,nullptr,&gpuParticleFreeUav);
        structured(capacity,sizeof(GpuParticle),nullptr,"Create GPU particle pool",gpuParticlePool,&gpuParticlePoolSrv,&gpuParticlePoolUav);
        for(UINT i=0;i<2;++i)
            structured(capacity,sizeof(uint32_t),nullptr,"Create GPU particle active slots",gpuParticleActive[i],&gpuParticleActiveSrv[i],&gpuParticleActiveUav[i]);
        std::array<uint32_t,LUO_GPU_PARTICLE_COUNTERS+LUO_MAX_GPU_PARTICLE_EMITTERS> countData{};
        countData[0]=capacity;
        structured(static_cast<uint32_t>(countData.size()),sizeof(uint32_t),countData.data(),
            "Create GPU particle counters",gpuParticleCounts,nullptr,&gpuParticleCountsUav);
        structured(capacity,sizeof(uint32_t),nullptr,"Create GPU particle pending free list",gpuParticlePendingFree,nullptr,&gpuParticlePendingFreeUav);
        structured(LUO_MAX_GPU_PARTICLE_EMIT_REQUESTS,sizeof(LuoGpuParticleEmitRequest),nullptr,
            "Create GPU particle emit requests",gpuParticleEmitRequests,&gpuParticleEmitSrv,nullptr,true);
        structured(32,sizeof(uint32_t),nullptr,"Create GPU particle emitter filter",gpuParticleEmitterFilter,&gpuParticleEmitterFilterSrv,nullptr,true);
        std::vector<LuoGpuParticleEmitterDefinition> definitions(LUO_MAX_GPU_PARTICLE_EMITTERS);
        for(auto& def:definitions) {
            def.subEmitterId=UINT32_MAX; def.lutCount=LUO_PARTICLE_LUT_SAMPLES;
            def.lifetimeMin=def.lifetimeMax=1; def.maxSizeScale=1; def.maxParticles=LUO_MAX_GPU_PARTICLES;
            for(UINT i=0;i<LUO_PARTICLE_LUT_SAMPLES;++i) { def.sizeLut[i]=1; def.colorLut[i]={1,1,1,1}; }
        }
        structured(LUO_MAX_GPU_PARTICLE_EMITTERS,sizeof(LuoGpuParticleEmitterDefinition),definitions.data(),
            "Create GPU particle emitter definitions",gpuParticleEmitterDefinitions,&gpuParticleEmitterDefinitionsSrv,nullptr);
        gpuParticleSimBuffer=ConstantBuffer(sizeof(ParticleSimGpu));
        D3D11_BUFFER_DESC args{}; args.ByteWidth=16; args.Usage=D3D11_USAGE_DEFAULT;
        args.BindFlags=D3D11_BIND_UNORDERED_ACCESS;
        args.MiscFlags=D3D11_RESOURCE_MISC_DRAWINDIRECT_ARGS|D3D11_RESOURCE_MISC_BUFFER_ALLOW_RAW_VIEWS;
        uint32_t emptyArgs[4]={6,0,0,0}; D3D11_SUBRESOURCE_DATA init{}; init.pSysMem=emptyArgs;
        Check(device->CreateBuffer(&args,&init,&gpuParticleDrawArgs),"Create GPU particle indirect args");
        D3D11_UNORDERED_ACCESS_VIEW_DESC ud{}; ud.Format=DXGI_FORMAT_R32_TYPELESS;
        ud.ViewDimension=D3D11_UAV_DIMENSION_BUFFER; ud.Buffer.NumElements=4; ud.Buffer.Flags=D3D11_BUFFER_UAV_FLAG_RAW;
        Check(device->CreateUnorderedAccessView(gpuParticleDrawArgs.Get(),&ud,&gpuParticleDrawArgsUav),"Create GPU particle args UAV");
    }
    void ClearParticleComputeBindings() {
        ID3D11UnorderedAccessView* noUav[6]{};
        ID3D11ShaderResourceView* noSrv[6]{};
        context->CSSetUnorderedAccessViews(0,6,noUav,nullptr);
        context->CSSetShaderResources(0,6,noSrv);
        context->CSSetShader(nullptr,nullptr,0);
    }
    void StepGpuParticles(float dt,LuoVec3 gravity,float drag) {
        Idle();
        if(!Finite(dt) || dt<0 || !Finite(gravity) || !Finite(drag) || drag<0)
            Fail("Invalid GPU particle step");
        Unbind(); ClearParticleComputeBindings();
        ParticleSimGpu sim{}; sim.deltaTime=dt; sim.drag=drag;
        sim.requestCount=gpuEmitRequestCount; sim.currentCountIndex=gpuParticleCurrent ? 2u : 1u;
        sim.nextCountIndex=gpuParticleCurrent ? 1u : 2u; sim.capacity=LUO_MAX_GPU_PARTICLES;
        sim.gravity[0]=gravity.x; sim.gravity[1]=gravity.y; sim.gravity[2]=gravity.z;
        if(gpuEmitRequestCount) {
            D3D11_MAPPED_SUBRESOURCE mapped{};
            Check(context->Map(gpuParticleEmitRequests.Get(),0,D3D11_MAP_WRITE_DISCARD,0,&mapped),"Map GPU particle requests");
            std::memcpy(mapped.pData,gpuEmitRequests.data(),gpuEmitRequestCount*sizeof(LuoGpuParticleEmitRequest));
            context->Unmap(gpuParticleEmitRequests.Get(),0);
            context->UpdateSubresource(gpuParticleSimBuffer.Get(),0,nullptr,&sim,0,0);
            ID3D11Buffer* cb=gpuParticleSimBuffer.Get(); context->CSSetConstantBuffers(0,1,&cb);
            ID3D11UnorderedAccessView* uavs[]={gpuParticleCountsUav.Get(),gpuParticleFreeUav.Get(),
                gpuParticlePoolUav.Get(),gpuParticleActiveUav[gpuParticleCurrent].Get(),nullptr};
            context->CSSetUnorderedAccessViews(0,5,uavs,nullptr);
            ID3D11ShaderResourceView* srvs[6]={gpuParticleEmitSrv.Get(),nullptr,nullptr,nullptr,nullptr,
                gpuParticleEmitterDefinitionsSrv.Get()};
            context->CSSetShaderResources(0,6,srvs); context->CSSetShader(particleEmitCs.Get(),nullptr,0);
            context->Dispatch((gpuEmitRequestCount+63)/64,1,1);
            ClearParticleComputeBindings();
        }
        sim.requestCount=0;
        context->UpdateSubresource(gpuParticleSimBuffer.Get(),0,nullptr,&sim,0,0);
        ID3D11Buffer* cb=gpuParticleSimBuffer.Get(); context->CSSetConstantBuffers(0,1,&cb);
        ID3D11UnorderedAccessView* countUav=gpuParticleCountsUav.Get();
        context->CSSetUnorderedAccessViews(0,1,&countUav,nullptr);
        context->CSSetShader(particleResetCs.Get(),nullptr,0); context->Dispatch(1,1,1);
        ClearParticleComputeBindings();

        ID3D11UnorderedAccessView* argsUav=gpuParticleDrawArgsUav.Get();
        ID3D11UnorderedAccessView* buildUavs[5]={gpuParticleCountsUav.Get(),nullptr,nullptr,nullptr,argsUav};
        context->CSSetUnorderedAccessViews(0,5,buildUavs,nullptr);
        context->CSSetConstantBuffers(0,1,&cb); context->CSSetShader(particleDispatchArgsCs.Get(),nullptr,0);
        context->Dispatch(1,1,1); ClearParticleComputeBindings();

        ID3D11UnorderedAccessView* updateUavs[]={gpuParticleCountsUav.Get(),gpuParticleFreeUav.Get(),
            gpuParticlePoolUav.Get(),gpuParticleActiveUav[1-gpuParticleCurrent].Get(),nullptr,
            gpuParticlePendingFreeUav.Get()};
        context->CSSetUnorderedAccessViews(0,6,updateUavs,nullptr);
        ID3D11ShaderResourceView* activeIn[6]={nullptr,gpuParticleActiveSrv[gpuParticleCurrent].Get(),
            nullptr,nullptr,nullptr,gpuParticleEmitterDefinitionsSrv.Get()};
        context->CSSetShaderResources(0,6,activeIn); context->CSSetConstantBuffers(0,1,&cb);
        context->CSSetShader(particleUpdateCs.Get(),nullptr,0);
        context->DispatchIndirect(gpuParticleDrawArgs.Get(),0); ClearParticleComputeBindings();

        ID3D11UnorderedAccessView* freeArgsUavs[5]={gpuParticleCountsUav.Get(),nullptr,nullptr,nullptr,argsUav};
        context->CSSetUnorderedAccessViews(0,5,freeArgsUavs,nullptr);
        context->CSSetConstantBuffers(0,1,&cb);
        context->CSSetShader(particleBuildFreeArgsCs.Get(),nullptr,0);
        context->Dispatch(1,1,1); ClearParticleComputeBindings();

        ID3D11UnorderedAccessView* commitUavs[6]={gpuParticleCountsUav.Get(),gpuParticleFreeUav.Get(),
            nullptr,nullptr,nullptr,gpuParticlePendingFreeUav.Get()};
        context->CSSetUnorderedAccessViews(0,6,commitUavs,nullptr);
        context->CSSetConstantBuffers(0,1,&cb); context->CSSetShader(particleCommitFreeCs.Get(),nullptr,0);
        context->DispatchIndirect(gpuParticleDrawArgs.Get(),0); ClearParticleComputeBindings();

        sim.currentCountIndex=sim.nextCountIndex;
        context->UpdateSubresource(gpuParticleSimBuffer.Get(),0,nullptr,&sim,0,0);
        ID3D11UnorderedAccessView* drawUavs[5]={gpuParticleCountsUav.Get(),nullptr,nullptr,nullptr,argsUav};
        context->CSSetUnorderedAccessViews(0,5,drawUavs,nullptr);
        context->CSSetConstantBuffers(0,1,&cb); context->CSSetShader(particleDrawArgsCs.Get(),nullptr,0);
        context->Dispatch(1,1,1); ClearParticleComputeBindings();
        gpuParticleCurrent=1-gpuParticleCurrent; gpuEmitRequestCount=0;
    }
    void CullGpuParticles(const HiZPyramid& hiz,const LuoGpuParticleDraw* filters,UINT filterCount) {
        if(!filterCount || filterCount>32 || !hiz.srv) Fail("Invalid GPU particle cull batch");
        ClearParticleComputeBindings();
        D3D11_MAPPED_SUBRESOURCE mapped{};
        Check(context->Map(gpuParticleEmitterFilter.Get(),0,D3D11_MAP_WRITE_DISCARD,0,&mapped),"Map GPU particle filter");
        auto* ids=static_cast<uint32_t*>(mapped.pData);
        for(UINT i=0;i<filterCount;++i) ids[i]=filters[i].emitterId;
        context->Unmap(gpuParticleEmitterFilter.Get(),0);
        ParticleSimGpu sim{}; sim.currentCountIndex=gpuParticleCurrent ? 2u : 1u;
        sim.nextCountIndex=gpuParticleCurrent ? 1u : 2u; sim.capacity=LUO_MAX_GPU_PARTICLES;
        sim.hizWidth=hiz.width; sim.hizHeight=hiz.height; sim.hizMipCount=hiz.mips;
        sim.emitterFilterCount=filterCount; sim.depthBias=.00025f;
        sim.simPad[0]=filters[0].output==2 ? 2u : filters[0].output==1
            ? (filters[0].meshPrimitive==1 ? 1152u : 36u) :
            filters[0].output==0 && filters[0].planarPrimitive==0 ? 3u :
            filters[0].output==0 && filters[0].planarPrimitive==2 ? 24u : 6u;
        const uint32_t viewVertexCount=sim.simPad[0];
        context->UpdateSubresource(gpuParticleSimBuffer.Get(),0,nullptr,&sim,0,0);
        ParticleGpu camera{}; camera.viewProjection=frame.viewProjection;
        camera.right=filters[0].right; camera.up=filters[0].up; camera.clip=clipPlane;
        camera.cameraPosition=frame.cameraPosition;
        camera.invScreenSize[0]=1.f/hiz.width; camera.invScreenSize[1]=1.f/hiz.height;
        camera.outputMode=filters[0].output; camera.subpixelAA=filters[0].subpixelAA;
        context->UpdateSubresource(particleBuffer.Get(),0,nullptr,&camera,0,0);
        ID3D11Buffer* simCb=gpuParticleSimBuffer.Get(); ID3D11Buffer* cameraCb=particleBuffer.Get();
        context->CSSetConstantBuffers(0,1,&simCb); context->CSSetConstantBuffers(7,1,&cameraCb);
        ID3D11UnorderedAccessView* countUav=gpuParticleCountsUav.Get();
        context->CSSetUnorderedAccessViews(0,1,&countUav,nullptr);
        context->CSSetShader(particleResetViewCountCs.Get(),nullptr,0); context->Dispatch(1,1,1);
        ClearParticleComputeBindings();

        ID3D11UnorderedAccessView* argsUav=gpuParticleDrawArgsUav.Get();
        ID3D11UnorderedAccessView* buildUavs[5]={gpuParticleCountsUav.Get(),nullptr,nullptr,nullptr,argsUav};
        context->CSSetUnorderedAccessViews(0,5,buildUavs,nullptr);
        context->CSSetConstantBuffers(0,1,&simCb); context->CSSetShader(particleDispatchArgsCs.Get(),nullptr,0);
        context->Dispatch(1,1,1); ClearParticleComputeBindings();

        ID3D11UnorderedAccessView* cullUavs[5]={gpuParticleCountsUav.Get(),nullptr,nullptr,
            gpuParticleActiveUav[1-gpuParticleCurrent].Get(),nullptr};
        context->CSSetUnorderedAccessViews(0,5,cullUavs,nullptr);
        ID3D11ShaderResourceView* cullSrvs[6]={nullptr,gpuParticleActiveSrv[gpuParticleCurrent].Get(),
            gpuParticlePoolSrv.Get(),hiz.srv.Get(),gpuParticleEmitterFilterSrv.Get(),
            gpuParticleEmitterDefinitionsSrv.Get()};
        context->CSSetShaderResources(0,6,cullSrvs);
        context->CSSetConstantBuffers(0,1,&simCb); context->CSSetConstantBuffers(7,1,&cameraCb);
        context->CSSetShader(particleCullCs.Get(),nullptr,0);
        context->DispatchIndirect(gpuParticleDrawArgs.Get(),0); ClearParticleComputeBindings();

        if(filters[0].sortFlags&1u) {
            uint32_t maximumVisible=0;
            std::array<uint64_t,(LUO_MAX_GPU_PARTICLE_EMITTERS+63u)/64u> seenEmitters{};
            for(UINT i=0;i<filterCount;++i) {
                uint32_t id=filters[i].emitterId;
                uint64_t mask=uint64_t{1}<<(id&63u);
                auto& word=seenEmitters[id>>6u];
                if((word&mask)==0) {
                    word|=mask;
                    maximumVisible=std::min<uint32_t>(LUO_MAX_GPU_PARTICLES,
                        maximumVisible+gpuParticleEmitterMaxParticles[id]);
                }
            }
            uint32_t sortCapacity=1;
            while(sortCapacity<maximumVisible && sortCapacity<LUO_MAX_GPU_PARTICLES) sortCapacity<<=1;
            if(sortCapacity>1) {
                const UINT groups=(sortCapacity+63u)/64u;
                sim.capacity=sortCapacity; sim.simPad[0]=sortCapacity;
                sim.simPad[1]=filters[0].sortFlags;
                context->UpdateSubresource(gpuParticleSimBuffer.Get(),0,nullptr,&sim,0,0);
                ID3D11UnorderedAccessView* sentinelUavs[4]={gpuParticleCountsUav.Get(),nullptr,nullptr,
                    gpuParticleActiveUav[1-gpuParticleCurrent].Get()};
                context->CSSetUnorderedAccessViews(0,4,sentinelUavs,nullptr);
                context->CSSetConstantBuffers(0,1,&simCb);
                context->CSSetShader(particleSortSentinelsCs.Get(),nullptr,0);
                context->Dispatch(groups,1,1); ClearParticleComputeBindings();

                ID3D11UnorderedAccessView* sortUavs[4]={gpuParticleCountsUav.Get(),nullptr,nullptr,
                    gpuParticleActiveUav[1-gpuParticleCurrent].Get()};
                ID3D11ShaderResourceView* sortSrvs[6]={nullptr,nullptr,gpuParticlePoolSrv.Get(),nullptr,nullptr,
                    gpuParticleEmitterDefinitionsSrv.Get()};
                context->CSSetUnorderedAccessViews(0,4,sortUavs,nullptr);
                context->CSSetShaderResources(0,6,sortSrvs);
                context->CSSetConstantBuffers(7,1,&cameraCb);
                context->CSSetShader(particleSortCs.Get(),nullptr,0);
                for(uint32_t width=2;width<=sortCapacity;width<<=1) {
                    for(uint32_t stride=width>>1;stride>0;stride>>=1) {
                        sim.nextCountIndex=stride; sim.simPad[0]=width; sim.simPad[1]=filters[0].sortFlags;
                        context->UpdateSubresource(gpuParticleSimBuffer.Get(),0,nullptr,&sim,0,0);
                        context->CSSetConstantBuffers(0,1,&simCb);
                        context->Dispatch(groups,1,1);
                    }
                }
                ClearParticleComputeBindings();
            }
        }

        sim.nextCountIndex=gpuParticleCurrent ? 1u : 2u;
        sim.capacity=LUO_MAX_GPU_PARTICLES; sim.simPad[0]=viewVertexCount; sim.simPad[1]=0;
        context->UpdateSubresource(gpuParticleSimBuffer.Get(),0,nullptr,&sim,0,0);

        ID3D11UnorderedAccessView* viewArgsUavs[5]={gpuParticleCountsUav.Get(),nullptr,nullptr,nullptr,argsUav};
        context->CSSetUnorderedAccessViews(0,5,viewArgsUavs,nullptr);
        context->CSSetConstantBuffers(0,1,&simCb); context->CSSetShader(particleViewDrawArgsCs.Get(),nullptr,0);
        context->Dispatch(1,1,1); ClearParticleComputeBindings();
    }
    void ConfigureGpuParticleEmitter(uint32_t emitterId,const LuoGpuParticleEmitterDefinition& d) {
        Idle();
        bool finiteTransform=true;
        for(float value:d.emitterTransform.m) finiteTransform=finiteTransform && Finite(value);
        auto finiteHalfRange=[](uint32_t packed) {
            return (packed&0x7c00u)!=0x7c00u && ((packed>>16)&0x7c00u)!=0x7c00u;
        };
        if(emitterId>=LUO_MAX_GPU_PARTICLE_EMITTERS || d.shape>LUO_PARTICLE_SHAPE_CURVE || d.space>1 ||
           d.materialMode>2 || d.meshPrimitive>1 || !Finite(d.alphaPower) || d.alphaPower<=0 ||
           !Finite(d.alphaScale) || d.alphaScale<0 ||
           !Finite(d.portalRadius) || d.portalRadius<=0 || !Finite(d.distortionThickness) || d.distortionThickness<0 ||
           !Finite(d.displacementAngle) || !Finite(d.distortionIntensity) || d.distortionIntensity<0 ||
           !Finite(d.noiseIntensity) || d.noiseIntensity<0 || !Finite(d.noiseTime) ||
           !Finite(d.alphaClipThreshold) || d.alphaClipThreshold<0 || d.alphaClipThreshold>1 ||
           !d.atlasColumns || !d.atlasRows || uint64_t(d.atlasColumns)*d.atlasRows>65536 ||
           d.flipbookMode>3 || !Finite(d.flipbookFrameRate) || d.flipbookFrameRate<0 ||
           !Finite(d.maxOutputExtent) || d.maxOutputExtent<0 ||
           !d.maxParticles || d.maxParticles>LUO_MAX_GPU_PARTICLES ||
           d.reserved0>4 || !Finite(d.reserved2[0]) || d.reserved2[0]<0 || d.reserved2[0]>3 ||
            d.subEmitterTrigger>LUO_PARTICLE_SUB_DISTANCE || (d.flags&~0x1fffffu)!=0 ||
            ((d.flags>>6)&3u)>2u || ((d.flags>>8)&7u)>4u || ((d.flags>>11)&3u)>2u ||
            ((d.flags>>13)&7u)>4u || ((d.flags>>16)&3u)>2u ||
           (d.subEmitterId!=UINT32_MAX && d.subEmitterId>=LUO_MAX_GPU_PARTICLE_EMITTERS) ||
           (d.subEmitterTrigger!=LUO_PARTICLE_SUB_NONE && d.subEmitterId==UINT32_MAX) ||
           d.subEmitterCount>LUO_MAX_GPU_PARTICLES || !d.lutCount || d.lutCount>LUO_PARTICLE_LUT_SAMPLES ||
           d.forceFieldCount>LUO_MAX_PARTICLE_FORCE_FIELDS ||
           !Finite(d.shapeExtents) || d.shapeExtents.x<0 || d.shapeExtents.y<0 || d.shapeExtents.z<0 ||
           !Finite(d.shapeGridCounts) || d.shapeGridCounts.x<1 || d.shapeGridCounts.y<1 || d.shapeGridCounts.z<1 ||
           d.shapeGridCounts.x>65535 || d.shapeGridCounts.y>65535 || d.shapeGridCounts.z>65535 ||
           d.shapeGridCounts.x!=std::round(d.shapeGridCounts.x) || d.shapeGridCounts.y!=std::round(d.shapeGridCounts.y) ||
           d.shapeGridCounts.z!=std::round(d.shapeGridCounts.z) ||
           (d.shape==LUO_PARTICLE_SHAPE_SEQUENTIAL_GRID &&
            double(d.shapeGridCounts.x)*d.shapeGridCounts.y*d.shapeGridCounts.z>double(LUO_MAX_GPU_PARTICLES)) ||
           (d.shape==LUO_PARTICLE_SHAPE_SEQUENTIAL_CIRCLE &&
            (d.shapeExtents.x<=0 || d.shapeGridCounts.x<1 || !Finite(d.sequentialCircleNormal) ||
             !Finite(d.sequentialCircleUp) ||
             d.sequentialCircleNormal.x*d.sequentialCircleNormal.x+d.sequentialCircleNormal.y*d.sequentialCircleNormal.y+
                 d.sequentialCircleNormal.z*d.sequentialCircleNormal.z<1e-12f ||
             d.sequentialCircleUp.x*d.sequentialCircleUp.x+d.sequentialCircleUp.y*d.sequentialCircleUp.y+
                 d.sequentialCircleUp.z*d.sequentialCircleUp.z<1e-12f ||
             (d.sequentialCircleNormal.y*d.sequentialCircleUp.z-d.sequentialCircleNormal.z*d.sequentialCircleUp.y)*
                 (d.sequentialCircleNormal.y*d.sequentialCircleUp.z-d.sequentialCircleNormal.z*d.sequentialCircleUp.y)+
             (d.sequentialCircleNormal.z*d.sequentialCircleUp.x-d.sequentialCircleNormal.x*d.sequentialCircleUp.z)*
                 (d.sequentialCircleNormal.z*d.sequentialCircleUp.x-d.sequentialCircleNormal.x*d.sequentialCircleUp.z)+
             (d.sequentialCircleNormal.x*d.sequentialCircleUp.y-d.sequentialCircleNormal.y*d.sequentialCircleUp.x)*
                 (d.sequentialCircleNormal.x*d.sequentialCircleUp.y-d.sequentialCircleNormal.y*d.sequentialCircleUp.x)<1e-12f)) ||
           !Finite(d.coneAngle) || d.coneAngle<0 || d.coneAngle>3.141592653589793f ||
           !Finite(d.speedMin) || !Finite(d.speedMax) || d.speedMin<0 || d.speedMax<d.speedMin ||
           !Finite(d.lifetimeMin) || !Finite(d.lifetimeMax) || d.lifetimeMin<=0 || d.lifetimeMax<d.lifetimeMin ||
           !Finite(d.rotationMinRadians) || !Finite(d.rotationMaxRadians) || d.rotationMaxRadians<d.rotationMinRadians ||
           !Finite(d.angularSpeedMinRadians) || !Finite(d.angularSpeedMaxRadians) ||
           d.angularSpeedMaxRadians<d.angularSpeedMinRadians ||
           !Finite(d.velocityDivergence) || d.velocityDivergence<0 || d.velocityDivergence>3.141592653589793f ||
           !Finite(d.drag) || d.drag<0 || !Finite(d.turbulenceIntensity) || d.turbulenceIntensity<0 ||
           !Finite(d.turbulenceFrequency) || d.turbulenceFrequency<0 || !Finite(d.subEmitterTime) ||
           d.subEmitterTime<0 ||
           (d.subEmitterTrigger==LUO_PARTICLE_SUB_RATE || d.subEmitterTrigger==LUO_PARTICLE_SUB_DISTANCE
                ? d.subEmitterTime<=0 || d.subEmitterTime>100000
                : d.subEmitterTime>1) || !Finite(d.collisionBounce) || d.collisionBounce<0 ||
           d.collisionBounce>1 || !Finite(d.gravity) || !Finite(d.force) || !Finite(d.velocityOverLife) || !finiteTransform ||
           !Finite(d.reserved1) || d.reserved1<0 || !Finite(d.reserved2[1]) || !Finite(d.reserved2[2]) ||
           d.reserved2[1]<0 || d.reserved2[2]<d.reserved2[1] ||
            !Finite(d.collisionPlane) || !Finite(d.maxSizeScale) || d.maxSizeScale<0 ||
            !Finite(d.curveSpeedMin) || !Finite(d.curveSpeedMax) || d.curveSpeedMin>d.curveSpeedMax ||
            (((d.flags>>8)&7u)==1u && d.curveSpeedMin>=d.curveSpeedMax) ||
            (((d.flags>>13)&7u)==1u && d.curveSpeedMin>=d.curveSpeedMax) ||
            !Finite(d.sizeSampleTime) || !Finite(d.colorSampleTime) ||
           !Finite(d.initialVelocityMin) || !Finite(d.initialVelocityMax) ||
           ((d.flags&LUO_PARTICLE_EMITTER_VELOCITY_VECTOR_RANGE)!=0 &&
            (d.initialVelocityMin.x>d.initialVelocityMax.x || d.initialVelocityMin.y>d.initialVelocityMax.y ||
             d.initialVelocityMin.z>d.initialVelocityMax.z)) ||
           !Finite(d.orbitCenter) || !Finite(d.orbitAxis) || !Finite(d.orbitAngularSpeedRadians) ||
           !Finite(d.orbitRandomnessMin) || !Finite(d.orbitRandomnessMax) ||
           d.orbitRandomnessMin<0 || d.orbitRandomnessMax<d.orbitRandomnessMin ||
           !Finite(d.flipbookInitialFrameMin) || !Finite(d.flipbookInitialFrameMax) ||
           d.flipbookInitialFrameMin<0 || d.flipbookInitialFrameMax<d.flipbookInitialFrameMin ||
           d.flipbookInitialFrameMax>=float(d.atlasColumns)*float(d.atlasRows) ||
           !Finite(d.shapeCurveIndexDivisor) || d.shapeCurveIndexDivisor<=0 ||
           !Finite(d.shapeRotationCurveInputMax) || d.shapeRotationCurveInputMax<=0 || !Finite(d.shapeRotationScale) ||
           !Finite(d.orbitDistanceCurveMax) || d.orbitDistanceCurveMax<0 ||
            !Finite(d.shapeRotationCenter) || !Finite(d.shapeRotationAxis) || !Finite(d.shapeScale) ||
            !Finite(d.portalDepthFadeDistance) || d.portalDepthFadeDistance<=0 ||
           !finiteHalfRange(d.shapeOffsetPackedX) || !finiteHalfRange(d.shapeOffsetPackedY) ||
           !finiteHalfRange(d.shapeOffsetPackedZ) ||
           !Finite(d.cameraFadeFadedDistance) || d.cameraFadeFadedDistance<0 ||
           !Finite(d.cameraFadeVisibleDistance) || d.cameraFadeVisibleDistance<=d.cameraFadeFadedDistance ||
           d.cameraFadeMode>3 || d.cameraFadeCullWhenFaded>1 ||
           (d.shape==LUO_PARTICLE_SHAPE_CURVE && d.shapeRotationScale!=0 &&
            d.shapeRotationAxis.x*d.shapeRotationAxis.x+d.shapeRotationAxis.y*d.shapeRotationAxis.y+
                d.shapeRotationAxis.z*d.shapeRotationAxis.z<1e-12f) ||
           (d.orbitDistanceCurveMax>0 && d.orbitAxis.x*d.orbitAxis.x+d.orbitAxis.y*d.orbitAxis.y+
                d.orbitAxis.z*d.orbitAxis.z<1e-12f) ||
           (std::abs(d.orbitAngularSpeedRadians)>1e-8f &&
            d.orbitAxis.x*d.orbitAxis.x+d.orbitAxis.y*d.orbitAxis.y+d.orbitAxis.z*d.orbitAxis.z<1e-12f))
            Fail("Invalid GPU particle emitter definition");
        for(UINT i=0;i<d.forceFieldCount;++i) {
            const auto& f=d.forceFields[i];
            if(f.type>LUO_PARTICLE_FORCE_VORTEX || !Finite(f.strength) || !Finite(f.radius) || f.radius<0 ||
               !Finite(f.position) || !Finite(f.direction) ||
               ((f.type==LUO_PARTICLE_FORCE_DIRECTIONAL || f.type==LUO_PARTICLE_FORCE_VORTEX) &&
                f.direction.x*f.direction.x+f.direction.y*f.direction.y+f.direction.z*f.direction.z<1e-12f))
                Fail("Invalid GPU particle force field");
        }
        for(UINT i=0;i<d.lutCount;++i) {
            const auto& c=d.colorLut[i];
            const auto& m=d.colorMultiplyLut[i];
            if(!Finite(d.sizeLut[i]) || std::abs(d.sizeLut[i])>65504 ||
               !Finite(c) || std::abs(c.x)>65504 || std::abs(c.y)>65504 || std::abs(c.z)>65504 ||
               std::abs(c.w)>65504 || !Finite(m) || m.x<0 || m.y<0 || m.z<0 ||
               m.x>65504 || m.y>65504 || m.z>65504 || m.w<0 || m.w>1)
                Fail("Invalid GPU particle LUT");
        }
        UINT left=emitterId*sizeof(LuoGpuParticleEmitterDefinition);
        D3D11_BOX box{left,0,0,left+sizeof(LuoGpuParticleEmitterDefinition),1,1};
        context->UpdateSubresource(gpuParticleEmitterDefinitions.Get(),0,&box,&d,0,0);
        gpuParticlePortalMaterials[emitterId]=d.materialMode==2;
        gpuParticleEmitterMaxParticles[emitterId]=d.maxParticles;
    }
    explicit Renderer(HWND hwnd, int width, int height, const wchar_t* shaderPath) : window(hwnd) {
        if (!IsWindow(hwnd) || GetWindowThreadProcessId(hwnd, nullptr) != thread || !SizeOk(width, height) || !shaderPath || !*shaderPath)
            Fail("Invalid window, size or shader path");
        DXGI_SWAP_CHAIN_DESC sc{}; sc.BufferDesc.Width = UINT(width); sc.BufferDesc.Height = UINT(height);
        sc.BufferDesc.Format = DXGI_FORMAT_R8G8B8A8_UNORM; sc.SampleDesc.Count = 1;
        sc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT; sc.BufferCount = 2;
        sc.OutputWindow = hwnd; sc.Windowed = TRUE; sc.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;
        D3D_FEATURE_LEVEL feature = D3D_FEATURE_LEVEL_11_0, obtained{};
        UINT flags = D3D11_CREATE_DEVICE_BGRA_SUPPORT;
        HRESULT hr = D3D11CreateDeviceAndSwapChain(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, flags,
            &feature, 1, D3D11_SDK_VERSION, &sc, &swap, &device, &obtained, &context);
        if (FAILED(hr)) {
            swap.Reset(); device.Reset(); context.Reset();
            hr = D3D11CreateDeviceAndSwapChain(nullptr, D3D_DRIVER_TYPE_WARP, nullptr, flags,
                &feature, 1, D3D11_SDK_VERSION, &sc, &swap, &device, &obtained, &context);
        }
        Check(hr, "Create D3D11 device and swap chain");
        ComPtr<IDXGIFactory> factory;
        ComPtr<IDXGIDevice> dxgiDevice; ComPtr<IDXGIAdapter> adapter;
        if (SUCCEEDED(device.As(&dxgiDevice)) && SUCCEEDED(dxgiDevice->GetAdapter(&adapter)) &&
            SUCCEEDED(adapter->GetParent(IID_PPV_ARGS(&factory))))
            factory->MakeWindowAssociation(hwnd, DXGI_MWA_NO_ALT_ENTER);
        Backbuffer(UINT(width), UINT(height));

        std::filesystem::path lit(shaderPath);
        if (std::filesystem::is_directory(lit)) lit /= L"Lit.hlsl";
        const auto postFile = lit.parent_path() / L"Post.hlsl";
        const auto decalFile = lit.parent_path() / L"Decal.hlsl";
        const auto aoFile = lit.parent_path() / L"SSAO.hlsl";
        const auto occlusionFile = lit.parent_path() / L"Occlusion.hlsl";
        const auto skyFile = lit.parent_path() / L"Sky.hlsl";
        const auto environmentFile = lit.parent_path() / L"Environment.hlsl";
        const auto spriteFile = lit.parent_path() / L"Sprite.hlsl";
        spriteVs = VertexShader(spriteFile,"VSMain"); spritePs = PixelShader(spriteFile,"PSMain");
        const auto portalFile = lit.parent_path() / L"PortalAperture.hlsl";
        portalVs = VertexShader(portalFile, "VSFull");
        portalCompositePs = PixelShader(portalFile, "PSComposite");
        portalDepthPs = PixelShader(portalFile, "PSClearDepth");
        portalNearCapPs = PixelShader(portalFile, "PSNearPlaneCap");
        portalOverlapPs = PixelShader(portalFile, "PSOverlap");
        portalDepthFixPs = PixelShader(portalFile, "PSDepthFixCap");
        portalFringePs = PixelShader(lit.parent_path() / L"PortalFringe.hlsl", "PSMain");
        const auto recursivePortalFile = lit.parent_path() / L"RecursivePortalMask.hlsl";
        recursivePortalVs = VertexShader(recursivePortalFile, "VSMain");
        recursivePortalPs = PixelShader(recursivePortalFile, "PSMain");
        const auto particleFile=lit.parent_path()/L"Particles.hlsl";
        auto particleCode=Compile(particleFile,"VSMain","vs_5_0");
        Check(device->CreateVertexShader(particleCode->GetBufferPointer(),particleCode->GetBufferSize(),nullptr,&particleVs),"Particle VS");
        D3D11_INPUT_ELEMENT_DESC particleElements[] = {
            {"POSITION",0,DXGI_FORMAT_R32G32B32A32_FLOAT,0,0,D3D11_INPUT_PER_INSTANCE_DATA,1},
            {"TEXCOORD",0,DXGI_FORMAT_R32G32B32A32_FLOAT,0,16,D3D11_INPUT_PER_INSTANCE_DATA,1},
            {"COLOR",0,DXGI_FORMAT_R32G32B32A32_FLOAT,0,32,D3D11_INPUT_PER_INSTANCE_DATA,1},
            {"TEXCOORD",1,DXGI_FORMAT_R32G32B32A32_FLOAT,0,48,D3D11_INPUT_PER_INSTANCE_DATA,1}
        };
        Check(device->CreateInputLayout(particleElements,4,particleCode->GetBufferPointer(),particleCode->GetBufferSize(),&particleLayout),"Particle layout");
        particlePs=PixelShader(particleFile,"PSMain");
        particleReactivePs=PixelShader(particleFile,"PSReactive");
        auto vsCode = Compile(lit, "VSMain", "vs_5_0");
        Check(device->CreateVertexShader(vsCode->GetBufferPointer(), vsCode->GetBufferSize(), nullptr, &vs), "VSMain");
        D3D11_INPUT_ELEMENT_DESC elements[] = {
            { "POSITION", 0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 0, D3D11_INPUT_PER_VERTEX_DATA, 0 },
            { "NORMAL", 0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 12, D3D11_INPUT_PER_VERTEX_DATA, 0 },
            { "TEXCOORD", 0, DXGI_FORMAT_R32G32_FLOAT, 0, 24, D3D11_INPUT_PER_VERTEX_DATA, 0 }
        };
        static_assert(sizeof(LuoVertex) == 32 && offsetof(LuoVertex, normal) == 12 && offsetof(LuoVertex, u) == 24);
        Check(device->CreateInputLayout(elements, 3, vsCode->GetBufferPointer(), vsCode->GetBufferSize(), &layout), "Create input layout");
        auto skinCode = Compile(lit, "VSSkinned", "vs_5_0");
        Check(device->CreateVertexShader(skinCode->GetBufferPointer(),skinCode->GetBufferSize(),nullptr,&skinVs),"VSSkinned");
        D3D11_INPUT_ELEMENT_DESC skinElements[] = {
            elements[0], elements[1], elements[2],
            { "BLENDINDICES", 0, DXGI_FORMAT_R32G32B32A32_UINT, 0, 32, D3D11_INPUT_PER_VERTEX_DATA, 0 },
            { "BLENDWEIGHT", 0, DXGI_FORMAT_R32G32B32A32_FLOAT, 0, 48, D3D11_INPUT_PER_VERTEX_DATA, 0 }
        };
        Check(device->CreateInputLayout(skinElements,5,skinCode->GetBufferPointer(),skinCode->GetBufferSize(),&skinLayout),"Create skin layout");
        skinShadowVs = VertexShader(lit,"VSShadowSkinned");
        auto lightmapCode = Compile(lit,"VSLightmapped","vs_5_0");
        Check(device->CreateVertexShader(lightmapCode->GetBufferPointer(),lightmapCode->GetBufferSize(),nullptr,&lightmapVs),"VSLightmapped");
        D3D11_INPUT_ELEMENT_DESC lightmapElements[] = { elements[0],elements[1],elements[2],
            { "TEXCOORD", 1, DXGI_FORMAT_R32G32_FLOAT, 0, 32, D3D11_INPUT_PER_VERTEX_DATA, 0 } };
        Check(device->CreateInputLayout(lightmapElements,4,lightmapCode->GetBufferPointer(),lightmapCode->GetBufferSize(),&lightmapLayout),"Create lightmap layout");
        shadowVs = VertexShader(lit, "VSShadow"); ps = PixelShader(lit, "PSMain");
        shadowPs = PixelShader(lit, "PSShadow");
        depthVs = VertexShader(lit, "VSDepth"); depthSkinVs = VertexShader(lit, "VSDepthSkinned");
        depthLightmapVs = VertexShader(lit, "VSDepthLightmapped");
        occlusionCopyPs = PixelShader(occlusionFile, "PSCopyDepth");
        occlusionReducePs = PixelShader(occlusionFile, "PSReduceHiZ");
        occlusionCs = ComputeShader(occlusionFile, "CSTest");
        normalsPs = PixelShader(lit, "PSNormals"); surfacePs = PixelShader(lit, "PSSurfaceEffect");
        aoPs = PixelShader(aoFile, "PSOcclusion"); aoBlurPs = PixelShader(aoFile, "PSBlur");
        depthResolvePs = PixelShader(aoFile, "PSResolveDepth");
        skyPs = PixelShader(skyFile, "PSMain");
        diffuseEnvPs = PixelShader(environmentFile, "PSDiffuse");
        specularEnvPs = PixelShader(environmentFile, "PSSpecular");
        postVs = VertexShader(postFile, "VSFull"); downsamplePs = PixelShader(postFile, "PSDownsample");
        extractPs = PixelShader(postFile, "PSExtract");
        blurHPs = PixelShader(postFile, "PSBlurH"); blurVPs = PixelShader(postFile, "PSBlurV");
        compositePs = PixelShader(postFile, "PSComposite");
        fxaaPs = PixelShader(postFile, "PSFxaa");
        ditherOnlyPs = PixelShader(postFile, "PSDitherOnly");
        const auto smaaFile=lit.parent_path()/L"SmaaPass.hlsl";
        smaaGammaPs=PixelShader(smaaFile,"PSGamma"); smaaEdgesPs=PixelShader(smaaFile,"PSEdges");
        smaaWeightsPs=PixelShader(smaaFile,"PSWeights"); smaaBlendPs=PixelShader(smaaFile,"PSNeighborhood");
        smaaArea=MakeSmaaLookup(areaTexBytes,AREATEX_WIDTH,AREATEX_HEIGHT,AREATEX_PITCH,DXGI_FORMAT_R8G8_UNORM);
        smaaSearch=MakeSmaaLookup(searchTexBytes,SEARCHTEX_WIDTH,SEARCHTEX_HEIGHT,SEARCHTEX_PITCH,DXGI_FORMAT_R8_UNORM);
        upscalePs = PixelShader(postFile, "PSUpscale");
        const auto upscaleFile=lit.parent_path()/L"Upscale.hlsl";
        easuPs=PixelShader(upscaleFile,"PSEasu"); rcasPs=PixelShader(upscaleFile,"PSRcas");
        urpPrefilterPs = PixelShader(postFile, "PSUrpPrefilter");
        urpHorizontalPs = PixelShader(postFile, "PSUrpHorizontal");
        urpVerticalPs = PixelShader(postFile, "PSUrpVertical");
        urpUpsamplePs = PixelShader(postFile, "PSUrpUpsample");
        decalVs = VertexShader(decalFile, "VSFull"); decalPs = PixelShader(decalFile, "PSDecal");
        decalReactivePs=PixelShader(decalFile,"PSReactive");
        temporalVs=VertexShader(lit,"VSTemporal"); temporalLightmapVs=VertexShader(lit,"VSTemporalLightmapped");
        temporalSkinVs=VertexShader(lit,"VSTemporalSkinned");
        reactivePs=PixelShader(lit,"PSReactive");
        const auto gbufferFile=lit.parent_path()/L"GBuffer.hlsl";
        gbufferPs=PixelShader(gbufferFile,"PSGBuffer"); gbufferTemporalPs=PixelShader(gbufferFile,"PSGBufferTemporal");
        deferredPs=PixelShader(gbufferFile,"PSDeferred"); deferredMsPs=PixelShader(gbufferFile,"PSDeferredMS");
        const auto temporalFile=lit.parent_path()/L"Temporal.hlsl";
        temporalResolvePs=PixelShader(temporalFile,"PSResolve"); temporalDepthPs=PixelShader(temporalFile,"PSDepth");
        temporalUpscalePs=PixelShader(temporalFile,"PSUpscale"); temporalUpscaleDepthPs=PixelShader(temporalFile,"PSUpscaleDepth");

        frameBuffer = ConstantBuffer(sizeof(FrameGpu)); objectBuffer = ConstantBuffer(sizeof(ObjectGpu));
        upscaleBuffer=ConstantBuffer(16);
        deferredViewBuffer=ConstantBuffer(sizeof(LuoMat4));
        temporalDrawBuffer=ConstantBuffer(sizeof(TemporalDrawGpu));
        temporalResolveBuffer=ConstantBuffer(sizeof(TemporalResolveGpu));
        previousBonesBuffer=ConstantBuffer(sizeof(LuoMat4)*MaxSkinBones);
        postBuffer = ConstantBuffer(sizeof(PostGpu)); decalBuffer = ConstantBuffer(sizeof(DecalGpu));
        spriteBuffer = ConstantBuffer(sizeof(SpriteGpu)); surfaceBuffer = ConstantBuffer(sizeof(LuoSurfaceEffect));
        particleBuffer = ConstantBuffer(sizeof(ParticleGpu));
        InitGpuParticles(lit.parent_path()/L"ParticleSim.hlsl");
        aoBuffer = ConstantBuffer(sizeof(AoGpu));
        occlusionConstants = ConstantBuffer(sizeof(OcclusionGpu));
        localLightsBuffer = ConstantBuffer(sizeof(LocalLightsGpu));
        skyBuffer = ConstantBuffer(sizeof(SkyGpu));
        environmentBuffer = ConstantBuffer(sizeof(EnvironmentGpu));
        ambientProbeBuffer = ConstantBuffer(sizeof(AmbientProbeGpu));
        environmentBuildBuffer = ConstantBuffer(sizeof(EnvironmentBuildGpu));
        for (int sh = 0; sh != 2; ++sh) for (int two = 0; two != 2; ++two) for (int mirror = 0; mirror != 2; ++mirror) {
            D3D11_RASTERIZER_DESC r{}; r.FillMode = D3D11_FILL_SOLID;
            r.CullMode = two ? D3D11_CULL_NONE : D3D11_CULL_BACK; r.FrontCounterClockwise = mirror;
            r.DepthClipEnable = TRUE; r.MultisampleEnable = TRUE;
            if (sh) { r.DepthBias = 1000; r.SlopeScaledDepthBias = 1.5f; }
            Check(device->CreateRasterizerState(&r, &raster[sh][two][mirror]), "Create rasterizer");
        }
        D3D11_RASTERIZER_DESC spriteRaster{};
        spriteRaster.FillMode=D3D11_FILL_SOLID; spriteRaster.CullMode=D3D11_CULL_NONE;
        spriteRaster.DepthClipEnable=TRUE; spriteRaster.ScissorEnable=TRUE;
        Check(device->CreateRasterizerState(&spriteRaster,&spriteScissorRaster),"Create sprite scissor rasterizer");
        D3D11_DEPTH_STENCIL_DESC d{}; d.DepthEnable = TRUE; d.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ALL;
        d.DepthFunc = D3D11_COMPARISON_LESS_EQUAL;
        Check(device->CreateDepthStencilState(&d, &depthWrite), "Create depth write state");
        d.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ZERO;
        Check(device->CreateDepthStencilState(&d, &depthRead), "Create depth read state");
        d.DepthEnable = FALSE;
        Check(device->CreateDepthStencilState(&d, &noDepth), "Create no-depth state");
        D3D11_RASTERIZER_DESC markRast{};
        markRast.FillMode = D3D11_FILL_SOLID;
        markRast.CullMode = D3D11_CULL_BACK;
        markRast.DepthClipEnable = TRUE;
        markRast.DepthBias = -1;
        markRast.SlopeScaledDepthBias = -1.f;
        Check(device->CreateRasterizerState(&markRast, &portalMarkRaster), "Create portal mark rasterizer");
        for (int winding = 0; winding < 2; ++winding) {
            D3D11_RASTERIZER_DESC recursiveMaskRast = markRast;
            recursiveMaskRast.FrontCounterClockwise = winding != 0;
            recursiveMaskRast.MultisampleEnable = TRUE;
            Check(device->CreateRasterizerState(&recursiveMaskRast, &portalRecursiveMaskRaster[winding]),
                "Create recursive portal mask rasterizer");
        }
        {
            D3D11_BUFFER_DESC cbd{};
            cbd.Usage = D3D11_USAGE_DEFAULT;
            cbd.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
            // PortalNearCapGpu also carries Unity's _OverlapColor after the
            // four portal vectors. Keep the native buffer at the full HLSL ABI
            // size so PSOverlap does not read past its constant buffer.
            cbd.ByteWidth = sizeof(LuoMat4) * 2 + sizeof(LuoVec4) * 5;
            Check(device->CreateBuffer(&cbd, nullptr, &portalCapBuffer), "Create portal cap constant buffer");
        }
        for (int p = 0; p < 2; ++p) {
            UINT8 bit = p == 0 ? 4 : 8;
            D3D11_DEPTH_STENCIL_DESC mark{};
            mark.DepthEnable = TRUE; mark.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ZERO;
            mark.DepthFunc = D3D11_COMPARISON_LESS_EQUAL;
            mark.StencilEnable = TRUE; mark.StencilReadMask = 12; mark.StencilWriteMask = bit;
            mark.FrontFace.StencilFailOp = D3D11_STENCIL_OP_KEEP;
            mark.FrontFace.StencilDepthFailOp = D3D11_STENCIL_OP_KEEP;
            mark.FrontFace.StencilPassOp = D3D11_STENCIL_OP_REPLACE;
            mark.FrontFace.StencilFunc = D3D11_COMPARISON_ALWAYS;
            mark.BackFace = mark.FrontFace;
            Check(device->CreateDepthStencilState(&mark, &portalMark[p]), "Create portal stencil mark");

            D3D11_DEPTH_STENCIL_DESC cap = mark;
            cap.DepthEnable = FALSE;
            cap.DepthFunc = D3D11_COMPARISON_ALWAYS;
            Check(device->CreateDepthStencilState(&cap, &portalNearCap[p]), "Create portal near-cap stencil");

            D3D11_DEPTH_STENCIL_DESC clr{};
            clr.DepthEnable = TRUE; clr.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ALL;
            clr.DepthFunc = D3D11_COMPARISON_ALWAYS;
            clr.StencilEnable = TRUE; clr.StencilReadMask = bit; clr.StencilWriteMask = 0;
            clr.FrontFace.StencilFailOp = D3D11_STENCIL_OP_KEEP;
            clr.FrontFace.StencilDepthFailOp = D3D11_STENCIL_OP_KEEP;
            clr.FrontFace.StencilPassOp = D3D11_STENCIL_OP_KEEP;
            clr.FrontFace.StencilFunc = D3D11_COMPARISON_EQUAL;
            clr.BackFace = clr.FrontFace;
            Check(device->CreateDepthStencilState(&clr, &portalDepthClear[p]), "Create portal depth clear");
            Check(device->CreateDepthStencilState(&clr, &portalDepthRestore[p]), "Create portal depth restore");

            D3D11_DEPTH_STENCIL_DESC test = clr;
            test.DepthEnable = FALSE;
            test.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ZERO;
            test.StencilReadMask = 12;
            Check(device->CreateDepthStencilState(&test, &portalTest[p]), "Create portal stencil test");

            // Unity PortalApertureRendererFeature.cs:189-196: when fully coincident, the front
            // portal composites with its own stencil ref (mask = bit), not the 12 overlap mask.
            D3D11_DEPTH_STENCIL_DESC fullView = test;
            fullView.StencilReadMask = bit;
            Check(device->CreateDepthStencilState(&fullView, &portalCompositeFull[p]), "Create portal full-overlap composite state");

        }
        {
            D3D11_DEPTH_STENCIL_DESC clearBits{};
            clearBits.DepthEnable = FALSE;
            clearBits.StencilEnable = TRUE; clearBits.StencilReadMask = 12; clearBits.StencilWriteMask = 12;
            clearBits.FrontFace.StencilFailOp = D3D11_STENCIL_OP_KEEP;
            clearBits.FrontFace.StencilDepthFailOp = D3D11_STENCIL_OP_KEEP;
            clearBits.FrontFace.StencilPassOp = D3D11_STENCIL_OP_REPLACE;
            clearBits.FrontFace.StencilFunc = D3D11_COMPARISON_ALWAYS;
            clearBits.BackFace = clearBits.FrontFace;
            Check(device->CreateDepthStencilState(&clearBits, &portalStencilClear), "Create portal stencil clear");
            D3D11_DEPTH_STENCIL_DESC overlap = clearBits;
            overlap.StencilWriteMask = 0;
            overlap.FrontFace.StencilPassOp = D3D11_STENCIL_OP_KEEP;
            overlap.FrontFace.StencilFunc = D3D11_COMPARISON_EQUAL;
            overlap.BackFace = overlap.FrontFace;
            Check(device->CreateDepthStencilState(&overlap, &portalOverlap), "Create portal overlap stencil");
        }
        D3D11_BLEND_DESC blendOff{};
        blendOff.RenderTarget[0].RenderTargetWriteMask = 0;
        Check(device->CreateBlendState(&blendOff, &noColor), "Create portal mark blend");
        d.DepthEnable = TRUE; d.DepthWriteMask = D3D11_DEPTH_WRITE_MASK_ALL; d.DepthFunc = D3D11_COMPARISON_ALWAYS;
        Check(device->CreateDepthStencilState(&d, &depthAlways), "Create depth resolve state");
        D3D11_BLEND_DESC b{}; auto& rt = b.RenderTarget[0]; rt.BlendEnable = TRUE;
        rt.SrcBlend = D3D11_BLEND_SRC_ALPHA; rt.DestBlend = D3D11_BLEND_INV_SRC_ALPHA; rt.BlendOp = D3D11_BLEND_OP_ADD;
        rt.SrcBlendAlpha = D3D11_BLEND_ONE; rt.DestBlendAlpha = D3D11_BLEND_INV_SRC_ALPHA;
        rt.BlendOpAlpha = D3D11_BLEND_OP_ADD; rt.RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL;
        Check(device->CreateBlendState(&b, &alphaBlend), "Create alpha blend state");
        rt.SrcBlend = D3D11_BLEND_ONE;
        Check(device->CreateBlendState(&b, &premultipliedBlend), "Create premultiplied blend state");
        rt.SrcBlend=D3D11_BLEND_SRC_ALPHA; rt.DestBlend=D3D11_BLEND_ONE;
        rt.DestBlendAlpha=D3D11_BLEND_ONE;
        Check(device->CreateBlendState(&b,&additiveBlend),"Create additive particle blend state");
        D3D11_SAMPLER_DESC s{}; s.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR;
        s.AddressU = s.AddressV = s.AddressW = D3D11_TEXTURE_ADDRESS_WRAP; s.MaxLOD = D3D11_FLOAT32_MAX;
        Check(device->CreateSamplerState(&s, &materialSampler), "Create material sampler");
        s.Filter=D3D11_FILTER_MIN_MAG_MIP_POINT;
        Check(device->CreateSamplerState(&s,&materialPointSampler),"Create point material sampler");
        s.Filter=D3D11_FILTER_MIN_MAG_LINEAR_MIP_POINT;
        Check(device->CreateSamplerState(&s,&materialBilinearSampler),"Create bilinear material sampler");
        s.Filter=D3D11_FILTER_MIN_MAG_MIP_LINEAR;
        s.AddressU = s.AddressV = s.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
        Check(device->CreateSamplerState(&s, &clampSampler), "Create clamp sampler");
        s.Filter=D3D11_FILTER_MIN_MAG_MIP_POINT;
        Check(device->CreateSamplerState(&s,&pointClampSampler),"Create point clamp sampler");
        s.Filter=D3D11_FILTER_MIN_MAG_MIP_LINEAR;
        s.AddressU = D3D11_TEXTURE_ADDRESS_WRAP;
        Check(device->CreateSamplerState(&s, &skySampler), "Create sky sampler");
        s.Filter = D3D11_FILTER_COMPARISON_MIN_MAG_LINEAR_MIP_POINT;
        s.AddressU = s.AddressV = s.AddressW = D3D11_TEXTURE_ADDRESS_BORDER;
        s.ComparisonFunc = D3D11_COMPARISON_LESS_EQUAL;
        for (float& v : s.BorderColor) v = 1;
        Check(device->CreateSamplerState(&s, &shadowSampler), "Create shadow sampler");
        shadow = MakeDepth(shadowSize, shadowSize, true);
    }
    ~Renderer() {
        if (context) { context->ClearState(); context->Flush(); }
    }
    static uint32_t Next(uint32_t& value) {
        if (!value) Fail("Renderer handle space exhausted");
        return value++;
    }
    ID3D11ShaderResourceView* ImageView(uint32_t id) {
        if (!id) return nullptr;
        auto i = images.find(id); if (i != images.end()) return i->second.srv.Get();
        auto t = targets.find(id); if (t != targets.end()) return t->second.color.srv.Get();
        Fail("Unknown texture or target handle");
    }
    void LogPortalColorProbe(ID3D11RenderTargetView* view, const char* label) {
        if (!view || !(frame.portalOverlapFlags & 0x80000000u) ||
            std::getenv("LUO_PORTAL_OVERLAP_DIAGNOSTICS") == nullptr) return;
        ComPtr<ID3D11RenderTargetView> previousColor;
        ComPtr<ID3D11DepthStencilView> previousDepth;
        context->OMGetRenderTargets(1, previousColor.GetAddressOf(), previousDepth.GetAddressOf());
        ComPtr<ID3D11Resource> resource;
        view->GetResource(&resource);
        ComPtr<ID3D11Texture2D> texture;
        if (SUCCEEDED(resource.As(&texture))) {
            D3D11_TEXTURE2D_DESC desc{};
            texture->GetDesc(&desc);
            if (desc.SampleDesc.Count == 1) {
                D3D11_TEXTURE2D_DESC stagingDesc = desc;
                stagingDesc.Usage = D3D11_USAGE_STAGING;
                stagingDesc.BindFlags = 0;
                stagingDesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
                stagingDesc.MiscFlags = 0;
                ComPtr<ID3D11Texture2D> staging;
                if (SUCCEEDED(device->CreateTexture2D(&stagingDesc, nullptr, &staging))) {
                    context->OMSetRenderTargets(0, nullptr, nullptr);
                    context->CopyResource(staging.Get(), texture.Get());
                    D3D11_MAPPED_SUBRESOURCE mapped{};
                    if (SUCCEEDED(context->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped))) {
                        UINT bytesPerPixel = desc.Format == DXGI_FORMAT_R32G32B32A32_FLOAT ? 16u :
                            desc.Format == DXGI_FORMAT_R16G16B16A16_FLOAT ? 8u : 4u;
                        UINT y = desc.Height / 2u - 60u;
                        UINT xs[] = {desc.Width / 2u - 40u, desc.Width / 2u + 40u};
                        const auto* bytes = static_cast<const uint8_t*>(mapped.pData);
                        std::fprintf(stderr, "PortalColorProbe %s target=%u format=%u pixels=", label,
                            frame.target, static_cast<unsigned>(desc.Format));
                        for (int i = 0; i < 2; ++i) {
                            const auto* pixel = bytes + static_cast<size_t>(y) * mapped.RowPitch + static_cast<size_t>(xs[i]) * bytesPerPixel;
                            std::fprintf(stderr, "%s(%u,%u)=", i ? "/" : "", xs[i], y);
                            for (UINT b = 0; b < bytesPerPixel; ++b) std::fprintf(stderr, "%02X", pixel[b]);
                        }
                        const UINT sampleX = std::min(desc.Width - 1u, desc.Width * 5535u / 10000u);
                        const UINT sampleY[] = {370u, 740u, 1110u, 1480u, 1850u, 2220u, 2590u, 6850u, 7400u, 7770u, 8140u};
                        std::fprintf(stderr, " apertureX=%u values=", sampleX);
                        for (size_t probe = 0; probe < std::size(sampleY); ++probe) {
                            const UINT yProbe = std::min(desc.Height - 1u, desc.Height * sampleY[probe] / 10000u);
                            const auto* pixel = bytes + static_cast<size_t>(yProbe) * mapped.RowPitch + static_cast<size_t>(sampleX) * bytesPerPixel;
                            std::fprintf(stderr, "%s%u:", probe ? "," : "", yProbe);
                            for (UINT b = 0; b < bytesPerPixel; ++b) std::fprintf(stderr, "%02X", pixel[b]);
                        }
                        const UINT endpointX = std::min(desc.Width - 1u, (desc.Width * 31u + 32u) / 64u);
                        const UINT endpointY[] = {
                            std::min(desc.Height - 1u, (desc.Height * 5u + 18u) / 36u),
                            std::min(desc.Height - 1u, (desc.Height * 85u + 54u) / 108u)
                        };
                        std::fprintf(stderr, " endpointROI x=%u samples=", endpointX);
                        for (size_t probe = 0; probe < std::size(endpointY); ++probe) {
                            const auto* pixel = bytes + static_cast<size_t>(endpointY[probe]) * mapped.RowPitch +
                                static_cast<size_t>(endpointX) * bytesPerPixel;
                            std::fprintf(stderr, "%s%u:", probe ? "," : "", endpointY[probe]);
                            for (UINT b = 0; b < bytesPerPixel; ++b) std::fprintf(stderr, "%02X", pixel[b]);
                        }
                        const UINT overlapProbeX = std::min(desc.Width - 1u, (desc.Width * 950u + 960u) / 1920u);
                        const UINT overlapProbeY = std::min(desc.Height - 1u, (desc.Height * 514u + 540u) / 1080u);
                        const auto* overlapPixel = bytes + static_cast<size_t>(overlapProbeY) * mapped.RowPitch +
                            static_cast<size_t>(overlapProbeX) * bytesPerPixel;
                        std::fprintf(stderr, " centralOverlapPixel(%u,%u)=", overlapProbeX, overlapProbeY);
                        for (UINT b = 0; b < bytesPerPixel; ++b) std::fprintf(stderr, "%02X", overlapPixel[b]);
                        std::fprintf(stderr, "\n");
                        context->Unmap(staging.Get(), 0);
                    }
                }
            }
        }
        ID3D11RenderTargetView* restoreColor = view;
        context->OMSetRenderTargets(1, &restoreColor, previousDepth.Get());
    }
    Target& TargetFor(uint32_t id) {
        if (!id) return back;
        auto i = targets.find(id); if (i == targets.end()) Fail("Unknown render target");
        return i->second;
    }
    Mesh& MeshFor(uint32_t id) {
        auto i = meshes.find(id); if (i == meshes.end()) Fail("Unknown mesh handle");
        return i->second;
    }
    void CheckFeedback(uint32_t texture, const char* message = "Cannot sample the current render target") {
        if (texture && texture == frame.target) { feedbackRejected = true; Fail(message); }
    }
    void Validate(const LuoDraw& d) {
        if (!ValidDraw(d)) Fail("Invalid draw data: flags=" + std::to_string(d.material.flags) +
            " metallic=" + std::to_string(d.material.metallic) +
            " smoothness=" + std::to_string(d.material.smoothness) +
            " alphaCutoff=" + std::to_string(d.material.alphaCutoff));
        MeshFor(d.mesh);
        const uint32_t ids[] = { d.material.baseTexture, d.material.normalTexture, d.material.metalSmoothTexture,
            d.material.occlusionTexture, d.material.emissionTexture };
        for (uint32_t id : ids) {
            CheckFeedback(id);
            ImageView(id);
        }
    }
    void Resize(int w, int h) {
        Idle(); if (!SizeOk(w, h)) Fail("Invalid resize dimensions");
        if (back.width == UINT(w) && back.height == UINT(h)) return;
        Unbind(); temporalHistories.erase(0); gbuffers.erase(0); occlusionHistories.erase(0); context->Flush(); back = {};
        HRESULT hr = swap->ResizeBuffers(0, UINT(w), UINT(h), DXGI_FORMAT_UNKNOWN, 0);
        if (FAILED(hr)) {
            DXGI_SWAP_CHAIN_DESC d{};
            if (SUCCEEDED(swap->GetDesc(&d))) Backbuffer(d.BufferDesc.Width, d.BufferDesc.Height);
            Check(hr, "Resize swap-chain buffers");
        }
        Backbuffer(UINT(w), UINT(h));
    }
    uint32_t CreateMesh(const LuoVertex* v, int nv, const uint32_t* ix, int ni) {
        Idle();
        if (!v || !ix || nv <= 0 || ni <= 0 || ni % 3 ||
            uint64_t(nv) * sizeof(LuoVertex) > UINT_MAX || uint64_t(ni) * sizeof(uint32_t) > UINT_MAX)
            Fail("Invalid mesh data");
        Mesh m; m.min = m.max = v[0].position;
        for (int n = 0; n < nv; ++n) {
            if (!Finite(v[n].position) || !Finite(v[n].normal) || !Finite(v[n].u) || !Finite(v[n].v))
                Fail("Non-finite vertex");
            auto p = v[n].position;
            m.min = { std::min(m.min.x,p.x), std::min(m.min.y,p.y), std::min(m.min.z,p.z) };
            m.max = { std::max(m.max.x,p.x), std::max(m.max.y,p.y), std::max(m.max.z,p.z) };
        }
        for (int n = 0; n < ni; ++n) if (ix[n] >= uint32_t(nv)) Fail("Mesh index out of range");
        D3D11_BUFFER_DESC d{}; d.Usage = D3D11_USAGE_IMMUTABLE; d.BindFlags = D3D11_BIND_VERTEX_BUFFER;
        d.ByteWidth = UINT(size_t(nv) * sizeof(LuoVertex));
        D3D11_SUBRESOURCE_DATA data{}; data.pSysMem = v;
        Check(device->CreateBuffer(&d, &data, &m.vertices), "Create vertex buffer");
        d.BindFlags = D3D11_BIND_INDEX_BUFFER; d.ByteWidth = UINT(size_t(ni) * sizeof(uint32_t)); data.pSysMem = ix;
        Check(device->CreateBuffer(&d, &data, &m.indices), "Create index buffer");
        m.indexCount = UINT(ni); auto id = Next(nextMesh); meshes.emplace(id, std::move(m)); return id;
    }
    uint32_t CreateLightmappedMesh(const LuoLightmappedVertex* v, int nv, const uint32_t* ix, int ni) {
        Idle();
        if (!v || nv <= 0 || uint64_t(nv)*sizeof(LuoLightmappedVertex)>UINT_MAX) Fail("Invalid lightmapped vertices");
        std::vector<LuoVertex> base; base.reserve(nv);
        for (int i=0;i<nv;++i) {
            if (!Finite(v[i].lightU) || !Finite(v[i].lightV)) Fail("Invalid lightmap UV");
            base.push_back(v[i].vertex);
        }
        uint32_t id = CreateMesh(base.data(),nv,ix,ni);
        try {
            auto& mesh = MeshFor(id);
            D3D11_BUFFER_DESC d{}; d.Usage = D3D11_USAGE_IMMUTABLE; d.BindFlags = D3D11_BIND_VERTEX_BUFFER;
            d.ByteWidth = UINT(size_t(nv)*sizeof(LuoLightmappedVertex));
            D3D11_SUBRESOURCE_DATA data{}; data.pSysMem = v;
            ComPtr<ID3D11Buffer> buffer;
            Check(device->CreateBuffer(&d,&data,&buffer),"Create lightmapped vertex buffer");
            mesh.vertices = std::move(buffer); mesh.lightmapped = true;
        } catch (...) { meshes.erase(id); throw; }
        return id;
    }
    void ValidateLightmap(const LuoDraw& d, const LuoLightmapBinding& b) {
        if (!MeshFor(d.mesh).lightmapped || !b.colorTexture || !images.count(b.colorTexture) ||
            (b.directionTexture && !images.count(b.directionTexture)) || !Finite(b.scaleOffset) ||
            !Finite(b.multiplier) || b.multiplier <= 0 || (b.encoding != 0 && b.encoding != 1))
            Fail("Invalid lightmap binding");
    }
    uint32_t CreateSkinnedMesh(const LuoSkinnedVertex* v, int nv, const uint32_t* ix, int ni, int nb) {
        Idle();
        if (!v || !ix || nv <= 0 || ni <= 0 || ni%3 || nb <= 0 || nb > MaxSkinBones ||
            uint64_t(nv)*sizeof(LuoSkinnedVertex)>UINT_MAX || uint64_t(ni)*sizeof(uint32_t)>UINT_MAX)
            Fail("Invalid skinned mesh data");
        Mesh m; m.boneCount = UINT(nb); m.boneBounds.resize(nb);
        std::vector<LuoSkinnedVertex> vertices(v,v+nv);
        auto include = [](LuoVec3& lo,LuoVec3& hi,LuoVec3 p) {
            lo = {std::min(lo.x,p.x),std::min(lo.y,p.y),std::min(lo.z,p.z)};
            hi = {std::max(hi.x,p.x),std::max(hi.y,p.y),std::max(hi.z,p.z)};
        };
        m.min = m.max = v[0].vertex.position;
        for (auto& a : vertices) {
            const auto& p = a.vertex;
            if (!Finite(p.position) || !Finite(p.normal) || !Finite(p.u) || !Finite(p.v)) Fail("Invalid skin vertex");
            double sum = 0;
            for (float w : a.weights) { if (!Finite(w) || w < 0) Fail("Invalid skin weight"); sum += w; }
            if (sum <= 1e-8) Fail("Skin vertex has no weight");
            include(m.min,m.max,p.position);
            for (int j=0;j<4;++j) {
                a.weights[j] = float(a.weights[j]/sum);
                if (a.weights[j] == 0) { a.joints[j] = 0; continue; }
                if (a.joints[j] >= UINT(nb)) Fail("Skin joint index out of range");
                auto& b = m.boneBounds[a.joints[j]];
                if (!b.valid) { b.min = b.max = p.position; b.valid = true; }
                else include(b.min,b.max,p.position);
            }
        }
        for (int i=0;i<ni;++i) if (ix[i]>=UINT(nv)) Fail("Mesh index out of range");
        D3D11_BUFFER_DESC d{}; d.Usage = D3D11_USAGE_IMMUTABLE; d.BindFlags = D3D11_BIND_VERTEX_BUFFER;
        d.ByteWidth = UINT(size_t(nv)*sizeof(LuoSkinnedVertex)); D3D11_SUBRESOURCE_DATA data{}; data.pSysMem = vertices.data();
        Check(device->CreateBuffer(&d,&data,&m.vertices),"Create skin vertex buffer");
        d.BindFlags = D3D11_BIND_INDEX_BUFFER; d.ByteWidth = UINT(size_t(ni)*sizeof(uint32_t)); data.pSysMem = ix;
        Check(device->CreateBuffer(&d,&data,&m.indices),"Create skin index buffer");
        m.bones = ConstantBuffer(sizeof(SkinGpu));
        SkinGpu gpu{}; LuoMat4 identity = StoreMatrix(XMMatrixIdentity());
        m.pose.resize(nb,identity);
        for (int i=0;i<nb;++i) gpu.matrices[i] = gpu.normals[i] = identity;
        context->UpdateSubresource(m.bones.Get(),0,nullptr,&gpu,0,0);
        m.indexCount = UINT(ni); auto id = Next(nextMesh); meshes.emplace(id,std::move(m)); return id;
    }
    void SetSkinPose(uint32_t id, const LuoMat4* bones, int count) {
        Idle(); auto it = meshes.find(id);
        if (it == meshes.end() || !it->second.boneCount || !bones || count != int(it->second.boneCount))
            Fail("Invalid skin pose or mesh");
        auto& m = it->second; SkinGpu gpu{};
        bool any = false; LuoVec3 lo{}, hi{};
        for (int i=0;i<count;++i) {
            const auto& a = bones[i];
            if (!Finite(a) || std::abs(a.m[3])>1e-5f || std::abs(a.m[7])>1e-5f ||
                std::abs(a.m[11])>1e-5f || std::abs(a.m[15]-1)>1e-5f) Fail("Skin matrices must be finite and affine");
            XMMATRIX matrix = Matrix(a); XMVECTOR det; XMMATRIX inverse = XMMatrixInverse(&det,matrix);
            if (std::abs(XMVectorGetX(det))<1e-10f) Fail("Singular skin matrix");
            gpu.matrices[i] = a; gpu.normals[i] = StoreMatrix(XMMatrixTranspose(inverse));
            if (!Finite(gpu.normals[i])) Fail("Invalid skin normal matrix");
            const auto& b = m.boneBounds[i]; if (!b.valid) continue;
            for (int corner=0;corner<8;++corner) {
                LuoVec3 p{(corner&1)?b.max.x:b.min.x,(corner&2)?b.max.y:b.min.y,(corner&4)?b.max.z:b.min.z};
                p = StoreVector(XMVector3TransformCoord(Vector(p),matrix));
                if (!Finite(p)) Fail("Skin bounds overflow");
                if (!any) { lo=hi=p; any=true; }
                else {
                    lo = {std::min(lo.x,p.x),std::min(lo.y,p.y),std::min(lo.z,p.z)};
                    hi = {std::max(hi.x,p.x),std::max(hi.y,p.y),std::max(hi.z,p.z)};
                }
            }
        }
        context->UpdateSubresource(m.bones.Get(),0,nullptr,&gpu,0,0);
        m.pose.assign(bones,bones+count);
        if (any) { m.min=lo; m.max=hi; }
    }
    uint32_t CreateImage(int w, int h, const void* pixels, DXGI_FORMAT format, UINT bytesPerPixel, bool mutableImage=false) {
        Idle(); if (!SizeOk(w,h) || !pixels) Fail("Invalid texture data");
        D3D11_TEXTURE2D_DESC d{}; d.Width = UINT(w); d.Height = UINT(h); d.MipLevels = 1; d.ArraySize = 1;
        d.Format = format;
        UINT support = 0;
        bool mipmaps = !mutableImage && (w > 1 || h > 1) && SUCCEEDED(device->CheckFormatSupport(d.Format, &support)) &&
            (support & D3D11_FORMAT_SUPPORT_MIP_AUTOGEN);
        d.SampleDesc.Count = 1; d.Usage = (mipmaps || mutableImage) ? D3D11_USAGE_DEFAULT : D3D11_USAGE_IMMUTABLE;
        d.BindFlags = D3D11_BIND_SHADER_RESOURCE | (mipmaps ? D3D11_BIND_RENDER_TARGET : 0);
        if (mipmaps) { d.MipLevels = 0; d.MiscFlags = D3D11_RESOURCE_MISC_GENERATE_MIPS; }
        D3D11_SUBRESOURCE_DATA data{}; data.pSysMem = pixels; data.SysMemPitch = UINT(w) * bytesPerPixel;
        ComPtr<ID3D11Texture2D> texture; Image image;
        Check(device->CreateTexture2D(&d, mipmaps ? nullptr : &data, &texture), "Create image texture");
        if (mipmaps) context->UpdateSubresource(texture.Get(), 0, nullptr, pixels, data.SysMemPitch, 0);
        Check(device->CreateShaderResourceView(texture.Get(), nullptr, &image.srv), "Create image SRV");
        if (mipmaps) context->GenerateMips(image.srv.Get());
        if (mutableImage) { image.mutableTexture=texture; image.width=UINT(w); image.height=UINT(h); }
        auto id = Next(nextImage); images.emplace(id, std::move(image)); return id;
    }
    uint32_t CreateTarget(int w, int h) {
        Idle(); if (!SizeOk(w,h)) Fail("Invalid target size");
        Target t; t.width = UINT(w); t.height = UINT(h);
        t.color = MakeColor(t.width, t.height, false); t.depth = MakeDepth(t.width, t.height, false);
        const float black[] = { 0, 0, 0, 1 };
        context->ClearRenderTargetView(t.color.rtv.Get(), black);
        context->ClearDepthStencilView(t.depth.dsv.Get(), D3D11_CLEAR_DEPTH | D3D11_CLEAR_STENCIL, 1, 0);
        auto id = Next(nextImage); targets.emplace(id, std::move(t)); return id;
    }
    void CopyTarget(uint32_t source, uint32_t destination) {
        Idle();
        auto& src = TargetFor(source); auto& dst = TargetFor(destination);
        if (src.width != dst.width || src.height != dst.height) Fail("Target copy size mismatch");
        Unbind();
        context->CopyResource(dst.color.texture.Get(), src.color.texture.Get());
    }
    void Viewport(UINT w, UINT h) {
        D3D11_VIEWPORT v{}; v.Width = float(w); v.Height = float(h); v.MinDepth = 0; v.MaxDepth = 1;
        context->RSSetViewports(1, &v);
    }
    void SetFrame(const LuoFrame& f, const LuoMat4& light, bool shadows, LuoVec4 plane, bool screenAo = false) {
        FrameGpu gpu{}; gpu.viewProjection = f.viewProjection; gpu.cameraPosition = f.cameraPosition;
        gpu.lightDirection = f.lightDirection;
        if (gpu.lightDirection.x == 0 && gpu.lightDirection.y == 0 && gpu.lightDirection.z == 0)
            gpu.lightDirection = { 0,-1,0 };
        gpu.lightIntensity = f.lightIntensity; gpu.lightColor = f.lightColor; gpu.ambient = f.ambient;
        gpu.screenOcclusion = screenAo ? 1.f : 0.f;
        gpu.environmentEnabled = environment.texture ? 1.f : 0.f;
        gpu.shadowEnabled = shadows ? 1.f : 0.f; gpu.lightViewProjection = light; gpu.clipPlane = plane;
        gpu.targetWidth = float(sceneWidth); gpu.targetHeight = float(sceneHeight);
        gpu.targetPad[0] = 1.f / float(shadowSize);
        context->UpdateSubresource(frameBuffer.Get(), 0, nullptr, &gpu, 0, 0);
        ID3D11Buffer* cb = frameBuffer.Get();
        context->VSSetConstantBuffers(0, 1, &cb); context->PSSetConstantBuffers(0, 1, &cb);
        context->UpdateSubresource(localLightsBuffer.Get(), 0, nullptr, &localLights, 0, 0);
        cb = localLightsBuffer.Get(); context->PSSetConstantBuffers(2, 1, &cb);
        EnvironmentGpu env{environment.tint,environment.intensity,environment.rotationRadians,{}};
        context->UpdateSubresource(environmentBuffer.Get(),0,nullptr,&env,0,0);
        cb = environmentBuffer.Get(); context->PSSetConstantBuffers(3,1,&cb);
        context->UpdateSubresource(ambientProbeBuffer.Get(),0,nullptr,&ambientProbe,0,0);
        cb = ambientProbeBuffer.Get(); context->PSSetConstantBuffers(5,1,&cb);
        ID3D11ShaderResourceView* envViews[] = { diffuseEnvironment.srv.Get(), specularEnvironment.srv.Get() };
        context->PSSetShaderResources(7,2,envViews);
        ID3D11SamplerState* envSampler = skySampler.Get(); context->PSSetSamplers(2,1,&envSampler);
    }
    void SetObject(const LuoDraw& d, const LuoLightmapBinding* lightmap) {
        const auto& m = d.material; ObjectGpu g{};
        g.world = d.world; g.normalMatrix = d.normalMatrix; g.baseColor = m.baseColor;
        g.metallic = m.metallic; g.smoothness = m.smoothness; g.alphaCutoff = m.alphaCutoff;
        g.normalStrength = m.normalStrength; g.emission = m.emission; g.occlusionStrength = m.occlusionStrength;
        g.materialFlags = m.flags;
        g.textureFlags = (m.baseTexture ? 1u : 0u) | (m.normalTexture ? 2u : 0u) |
            (m.metalSmoothTexture ? 4u : 0u) | (m.occlusionTexture ? 8u : 0u) | (m.emissionTexture ? 16u : 0u);
        if (m.flags & PortalFringe) g.pad[0] = frame.timeSeconds;
        if (lightmap && lightmap->colorTexture) {
            g.lightmapScaleOffset = lightmap->scaleOffset; g.lightmapEnabled = 1;
            g.directionalLightmap = lightmap->directionTexture ? 1 : 0;
            g.lightmapEncoding = uint32_t(lightmap->encoding); g.lightmapMultiplier = lightmap->multiplier;
        }
        context->UpdateSubresource(objectBuffer.Get(), 0, nullptr, &g, 0, 0);
        ID3D11Buffer* cb = objectBuffer.Get();
        context->VSSetConstantBuffers(1, 1, &cb); context->PSSetConstantBuffers(1, 1, &cb);
    }
    void BindMesh(const LuoDraw& d, bool shadowPass, const LuoLightmapBinding* lightmap) {
        auto& mesh = MeshFor(d.mesh);
        context->IASetInputLayout(mesh.boneCount ? skinLayout.Get() : mesh.lightmapped ? lightmapLayout.Get() : layout.Get());
        context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11Buffer* vb = mesh.vertices.Get(); UINT stride = mesh.boneCount ? sizeof(LuoSkinnedVertex) : mesh.lightmapped ? sizeof(LuoLightmappedVertex) : sizeof(LuoVertex), offset = 0;
        if (mesh.boneCount) { ID3D11Buffer* bones = mesh.bones.Get(); context->VSSetConstantBuffers(4,1,&bones); }
        context->IASetVertexBuffers(0, 1, &vb, &stride, &offset);
        context->IASetIndexBuffer(mesh.indices.Get(), DXGI_FORMAT_R32_UINT, 0);
        // Render-target projection flips Y to match Unity's RT convention,
        // which reverses screen-space triangle winding. Compensate only for
        // the rasterizer's front-face selection; vertex normals stay intact.
        const bool reverseWinding = Mirrored(d.world) != (frame.target != 0);
        context->RSSetState(raster[shadowPass ? 1 : 0][(d.material.flags & DoubleSided) ? 1 : 0][reverseWinding ? 1 : 0].Get());
        SetObject(d,lightmap);
    }
    ID3D11SamplerState* MaterialSampler(uint32_t texture) {
        auto image=images.find(texture);
        if (image!=images.end() && image->second.filter==0) return materialPointSampler.Get();
        UINT level=image==images.end() ? 1 : std::min(image->second.anisotropy,materialAnisotropy);
        if (level<=1) return image!=images.end() && image->second.filter==1
            ? materialBilinearSampler.Get() : materialSampler.Get();
        auto& sampler=anisotropicSamplers[level];
        if (!sampler) {
            D3D11_SAMPLER_DESC s{}; s.Filter=D3D11_FILTER_ANISOTROPIC;
            s.AddressU=s.AddressV=s.AddressW=D3D11_TEXTURE_ADDRESS_WRAP;
            s.MaxAnisotropy=level; s.MaxLOD=D3D11_FLOAT32_MAX;
            Check(device->CreateSamplerState(&s,&sampler),"Create material anisotropy sampler");
        }
        return sampler.Get();
    }
    void BindMaterial(const LuoMaterial& m, bool shadowPass, const LuoLightmapBinding* lightmap) {
        ID3D11ShaderResourceView* views[7] = {
            ImageView(m.baseTexture), ImageView(m.normalTexture), ImageView(m.metalSmoothTexture),
            ImageView(m.occlusionTexture), ImageView(m.emissionTexture), shadowPass ? nullptr : shadow.srv.Get(),
            (!shadowPass && aoReady) ? aoRaw.srv.Get() : nullptr
        };
        context->PSSetShaderResources(0, 7, views);
        ID3D11ShaderResourceView* baked[] = {
            !shadowPass && lightmap ? ImageView(lightmap->colorTexture) : nullptr,
            !shadowPass && lightmap ? ImageView(lightmap->directionTexture) : nullptr };
        context->PSSetShaderResources(9,2,baked);
        ID3D11SamplerState* bakedSampler = clampSampler.Get(); context->PSSetSamplers(3,1,&bakedSampler);
        ID3D11SamplerState* samplers[] = {
            MaterialSampler(m.baseTexture),
            shadowSampler.Get()
        };
        context->PSSetSamplers(0, 2, samplers);
        ID3D11SamplerState* detail[] = { MaterialSampler(m.normalTexture), MaterialSampler(m.metalSmoothTexture),
            MaterialSampler(m.occlusionTexture), MaterialSampler(m.emissionTexture) };
        context->PSSetSamplers(4,4,detail);
    }
    void DrawTemporal(const RenderDraw& d,const TemporalHistory& history) {
        auto& mesh=MeshFor(d.mesh);
        auto old=history.objects.find(d.trackingId);
        bool valid=history.valid && d.trackingId && old!=history.objects.end() && old->second.mesh==d.mesh
            && old->second.pose.size()==mesh.pose.size();
        TemporalDrawGpu data{};
        data.previousWorldViewProjection=valid
            ? StoreMatrix(Matrix(old->second.world)*Matrix(history.previousViewProjection))
            : StoreMatrix(XMMatrixIdentity());
        data.invX=1.f/sceneWidth; data.invY=1.f/sceneHeight; data.valid=valid ? 1.f : 0.f;
        context->UpdateSubresource(temporalDrawBuffer.Get(),0,nullptr,&data,0,0);
        ID3D11Buffer* cb=temporalDrawBuffer.Get();
        context->VSSetConstantBuffers(6,1,&cb); context->PSSetConstantBuffers(6,1,&cb);
        if(mesh.boneCount) {
            std::array<LuoMat4,MaxSkinBones> bones{};
            if(valid) std::copy(old->second.pose.begin(),old->second.pose.end(),bones.begin());
            context->UpdateSubresource(previousBonesBuffer.Get(),0,nullptr,bones.data(),0,0);
            cb=previousBonesBuffer.Get(); context->VSSetConstantBuffers(7,1,&cb);
        }
        BindMesh(d,false,&d.lightmap);
        context->VSSetShader(mesh.boneCount ? temporalSkinVs.Get() : mesh.lightmapped ? temporalLightmapVs.Get() : temporalVs.Get(),nullptr,0);
        context->PSSetShader(gbufferTemporalPs.Get(),nullptr,0);
        BindMaterial(d.material,false,&d.lightmap); context->DrawIndexed(mesh.indexCount,0,0);
    }
    void DrawGBuffer(const RenderDraw& d) {
        auto& mesh=MeshFor(d.mesh);
        BindMesh(d,false,&d.lightmap);
        context->VSSetShader(mesh.boneCount ? skinVs.Get() : mesh.lightmapped ? lightmapVs.Get() : vs.Get(),nullptr,0);
        context->PSSetShader(gbufferPs.Get(),nullptr,0);
        BindMaterial(d.material,false,&d.lightmap); context->DrawIndexed(mesh.indexCount,0,0);
    }
    GBufferSet& EnsureGBuffer(uint32_t target,UINT w,UINT h,UINT samples) {
        auto& set=gbuffers[target];
        // Spatial edge detection amplifies small quantization errors in surface attributes.
        bool fullPrecision=(fxaaEnabled || smaaEnabled) && !(upscaleMode==2 && target==0);
        if(set.buffers[0].width==w && set.buffers[0].height==h && set.samples==samples && set.fullPrecision==fullPrecision) return set;
        Unbind(); set={};
        GBufferSet next; next.samples=samples; next.fullPrecision=fullPrecision;
        for(int i=0;i<3;++i) next.buffers[i]=MakeColor(w,h,true,samples,fullPrecision);
        // MSAA needs the pixel-center depth used by the geometry shader.
        if(samples>1) next.buffers[3]=MakeScalar(w,h,DXGI_FORMAT_R32_FLOAT,samples);
        set=std::move(next); return set;
    }
    void DeferredPass(const GBufferSet& set,ID3D11RenderTargetView* color,const DepthBuffer& depth,UINT w,UINT h,bool multisample,
                      const LuoMat4& light,bool shadows) {
        XMVECTOR det; XMMATRIX inverse=XMMatrixInverse(&det,Matrix(frame.viewProjection));
        if(std::abs(XMVectorGetX(det))<1e-10f) Fail("Deferred rendering requires an invertible projection");
        LuoMat4 inv=StoreMatrix(inverse);
        Unbind(); context->OMSetRenderTargets(1,&color,nullptr); Viewport(w,h);
        Fullscreen(postVs.Get(),multisample ? deferredMsPs.Get() : deferredPs.Get());
        context->OMSetBlendState(nullptr,nullptr,0xffffffff);
        SetFrame(frame,light,shadows,clipPlane,aoReady);
        LuoMaterial empty{}; BindMaterial(empty,false,nullptr);
        context->UpdateSubresource(deferredViewBuffer.Get(),0,nullptr,&inv,0,0);
        ID3D11Buffer* cb=deferredViewBuffer.Get(); context->PSSetConstantBuffers(8,1,&cb);
        const auto& gbuffer=set.buffers;
        ID3D11ShaderResourceView* views[]={gbuffer[0].srv.Get(),gbuffer[1].srv.Get(),gbuffer[2].srv.Get(),multisample ? gbuffer[3].srv.Get() : depth.srv.Get()};
        context->PSSetShaderResources(multisample ? 15 : 11,4,views);
        context->Draw(3,0); Unbind();
    }
    void DrawReactive(const LuoDraw& d) {
        auto& mesh=MeshFor(d.mesh);
        BindMesh(d,false,nullptr);
        context->VSSetShader(mesh.boneCount ? skinVs.Get() : mesh.lightmapped ? lightmapVs.Get() : vs.Get(),nullptr,0);
        context->PSSetShader(reactivePs.Get(),nullptr,0);
        BindMaterial(d.material,false,nullptr); context->DrawIndexed(mesh.indexCount,0,0);
    }
    TemporalHistory& EnsureTemporal(uint32_t target,UINT w,UINT h,UINT ow,UINT oh) {
        auto& history=temporalHistories[target];
        if(history.width!=w || history.height!=h || history.outputWidth!=ow || history.outputHeight!=oh) {
            TemporalHistory next; next.width=w; next.height=h; next.outputWidth=ow; next.outputHeight=oh;
            for(int i=0;i<2;++i) { next.color[i]=MakeColor(ow,oh,true); next.depth[i]=MakeScalar(ow,oh,DXGI_FORMAT_R32_FLOAT); }
            next.motion=MakeColor(w,h,true); history=std::move(next);
        }
        return history;
    }
    void CopyTemporalDepth(Target& target,TemporalHistory& history,bool multisample) {
        if(multisample) ResolveDepth(target);
        Unbind(); ID3D11RenderTargetView* output=history.depth[1-history.read].rtv.Get();
        context->OMSetRenderTargets(1,&output,nullptr); Viewport(history.outputWidth,history.outputHeight);
        bool upscale=history.width!=history.outputWidth || history.height!=history.outputHeight;
        if(upscale) {
            TemporalResolveGpu g{}; g.jitter[0]=history.jitter[0]; g.jitter[1]=history.jitter[1];
            context->UpdateSubresource(temporalResolveBuffer.Get(),0,nullptr,&g,0,0);
            ID3D11Buffer* cb=temporalResolveBuffer.Get(); context->PSSetConstantBuffers(0,1,&cb);
        }
        Fullscreen(postVs.Get(),upscale ? temporalUpscaleDepthPs.Get() : temporalDepthPs.Get());
        context->OMSetBlendState(nullptr,nullptr,0xffffffff);
        ID3D11ShaderResourceView* depth=target.depth.srv.Get(); context->PSSetShaderResources(3,1,&depth);
        context->Draw(3,0); Unbind();
    }
    void DrawMesh(const LuoDraw& d, bool shadowPass, bool normalsPass = false, const LuoLightmapBinding* lightmap = nullptr, const LuoSurfaceEffect* surface = nullptr) {
        BindMesh(d, shadowPass, lightmap);
        bool skinned = MeshFor(d.mesh).boneCount != 0;
        if (shadowPass) {
            context->VSSetShader(skinned ? skinShadowVs.Get() : shadowVs.Get(), nullptr, 0);
            context->PSSetShader((d.material.flags & AlphaClip) ? shadowPs.Get() : nullptr, nullptr, 0);
        } else {
            context->VSSetShader(skinned ? skinVs.Get() : MeshFor(d.mesh).lightmapped ? lightmapVs.Get() : vs.Get(), nullptr, 0);
            context->PSSetShader(normalsPass ? normalsPs.Get() : surface ? surfacePs.Get() : ps.Get(), nullptr, 0);
            if (surface) {
                context->UpdateSubresource(surfaceBuffer.Get(),0,nullptr,surface,0,0);
                ID3D11Buffer* cb=surfaceBuffer.Get(); context->PSSetConstantBuffers(6,1,&cb);
            }
        }
        BindMaterial(d.material, shadowPass, lightmap); context->DrawIndexed(MeshFor(d.mesh).indexCount, 0, 0);
    }
    void DrawRecursivePortalMask(const RenderDraw& d) {
        BindMesh(d, false, &d.lightmap);
        // RecursivePortalMask.mat used by the Unity portal prefabs resolves to
        // Portals/PortalMask: Cull Back with Offset -1, -1. Match that mask's
        // raster state while preserving the render-target Y-flip winding.
        const bool reverseWinding = Mirrored(d.world) != (frame.target != 0);
        context->RSSetState(portalRecursiveMaskRaster[reverseWinding ? 1 : 0].Get());
        context->VSSetShader(recursivePortalVs.Get(), nullptr, 0);
        context->PSSetShader(recursivePortalPs.Get(), nullptr, 0);
        BindMaterial(d.material, false, &d.lightmap);
        context->DrawIndexed(MeshFor(d.mesh).indexCount, 0, 0);
    }
    void DrawDepth(const RenderDraw& d) {
        BindMesh(d, false, &d.lightmap);
        bool skinned = MeshFor(d.mesh).boneCount != 0;
        context->VSSetShader(skinned ? depthSkinVs.Get() : MeshFor(d.mesh).lightmapped ? depthLightmapVs.Get() : depthVs.Get(), nullptr, 0);
        context->PSSetShader((d.material.flags & AlphaClip) ? shadowPs.Get() : nullptr, nullptr, 0);
        BindMaterial(d.material, false, &d.lightmap); context->DrawIndexed(MeshFor(d.mesh).indexCount, 0, 0);
    }
    bool OpaqueOccluder(const RenderDraw& d) const {
        if (d.material.flags & PortalFringe) return false;
        if (d.material.flags & ScreenTexture) return false;
        return !(d.material.flags & Transparent) || (d.material.flags & AlphaClip);
    }
    bool DrawIsVisible(size_t i) const { return i < drawVisible.size() && drawVisible[i]; }
    void WorldBounds(const RenderDraw& d, LuoVec3& lo, LuoVec3& hi) {
        const auto& mesh = MeshFor(d.mesh); const auto world = Matrix(d.world);
        XMVECTOR mn = XMVectorReplicate(FLT_MAX), mx = XMVectorReplicate(-FLT_MAX);
        for (int i = 0; i < 8; ++i) {
            XMVECTOR p = XMVectorSet((i&1) ? mesh.max.x : mesh.min.x,
                (i&2) ? mesh.max.y : mesh.min.y, (i&4) ? mesh.max.z : mesh.min.z, 1);
            p = XMVector3TransformCoord(p, world); mn = XMVectorMin(mn, p); mx = XMVectorMax(mx, p);
        }
        lo = StoreVector(mn); hi = StoreVector(mx);
    }
    bool PortalCameraBehindSurface(const LuoDraw& d) const {
        // Unity Portal.ApplyPortalBackfaceFilter disables the aperture renderer
        // when dot(-portal.transform.forward, camera - portal.position) <= 0.
        // PortalMeshRotation maps the aperture mesh's local +Z to portal.forward,
        // so the equivalent hidden side is local +Z dot cameraDelta >= 0.
        XMMATRIX world = Matrix(d.world);
        XMVECTOR normal = XMVector3Normalize(XMVector3TransformNormal(
            XMVectorSet(0.f, 0.f, 1.f, 0.f), world));
        XMVECTOR root = XMVectorSet(d.world.m[12], d.world.m[13], d.world.m[14], 1.f);
        float cameraSide = XMVectorGetX(XMVector3Dot(
            normal, Vector(frame.cameraPosition) - root));
        return cameraSide >= 0.f;
    }
    bool FrustumVisible(LuoVec3 lo, LuoVec3 hi, bool includeNearPlane = true) const {
        const float* m = frame.viewProjection.m;
        const float planes[6][4] = {
            { m[0]+m[3], m[4]+m[7], m[8]+m[11], m[12]+m[15] },
            { m[3]-m[0], m[7]-m[4], m[11]-m[8], m[15]-m[12] },
            { m[1]+m[3], m[5]+m[7], m[9]+m[11], m[13]+m[15] },
            { m[3]-m[1], m[7]-m[5], m[11]-m[9], m[15]-m[13] },
            { m[2], m[6], m[10], m[14] },
            { m[3]-m[2], m[7]-m[6], m[11]-m[10], m[15]-m[14] }
        };
        for (int plane = 0; plane < 6; ++plane) {
            // Portal composites can still need their analytic near cap when
            // the aperture itself is closer than the camera near plane.
            if (!includeNearPlane && plane == 4) continue;
            const auto& p = planes[plane];
            float x = p[0] >= 0 ? hi.x : lo.x, y = p[1] >= 0 ? hi.y : lo.y, z = p[2] >= 0 ? hi.z : lo.z;
            if (p[0]*x + p[1]*y + p[2]*z + p[3] < 0) return false;
        }
        return true;
    }
    UINT HiZMipCount(UINT w, UINT h) const {
        UINT mips = 1;
        while (w > 1 || h > 1) { w = std::max(1u, w / 2); h = std::max(1u, h / 2); ++mips; }
        return mips;
    }
    HiZPyramid MakeHiZ(UINT w, UINT h) {
        HiZPyramid z; z.width = w; z.height = h; z.mips = HiZMipCount(w, h);
        D3D11_TEXTURE2D_DESC d{}; d.Width = w; d.Height = h; d.MipLevels = z.mips; d.ArraySize = 1;
        d.Format = DXGI_FORMAT_R32_FLOAT; d.SampleDesc.Count = 1; d.Usage = D3D11_USAGE_DEFAULT;
        d.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        Check(device->CreateTexture2D(&d, nullptr, &z.texture), "Create HiZ texture");
        Check(device->CreateShaderResourceView(z.texture.Get(), nullptr, &z.srv), "Create HiZ SRV");
        z.rtvs.resize(z.mips); z.mipSrvs.resize(z.mips);
        for (UINT i = 0; i < z.mips; ++i) {
            D3D11_RENDER_TARGET_VIEW_DESC r{}; r.Format = d.Format; r.ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2D; r.Texture2D.MipSlice = i;
            Check(device->CreateRenderTargetView(z.texture.Get(), &r, &z.rtvs[i]), "Create HiZ RTV");
            D3D11_SHADER_RESOURCE_VIEW_DESC s{}; s.Format = d.Format; s.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D;
            s.Texture2D.MostDetailedMip = i; s.Texture2D.MipLevels = 1;
            Check(device->CreateShaderResourceView(z.texture.Get(), &s, &z.mipSrvs[i]), "Create HiZ mip SRV");
        }
        return z;
    }
    OcclusionHistory& EnsureOcclusion(uint32_t target, UINT w, UINT h) {
        auto& history = occlusionHistories[target];
        if (history.hiz.width == w && history.hiz.height == h && history.hiz.texture) return history;
        Unbind(); OcclusionHistory next; next.hiz = MakeHiZ(w, h); next.depth = MakeDepth(w, h, false);
        history = std::move(next); return history;
    }
    void EnsureOcclusionCapacity(UINT count) {
        if (count <= occlusionCapacity && occlusionItems) return;
        UINT cap = std::max(64u, occlusionCapacity);
        while (cap < count) cap *= 2;
        occlusionItems.Reset(); occlusionItemsSrv.Reset(); occlusionVisible.Reset(); occlusionVisibleUav.Reset(); occlusionStaging.Reset();
        D3D11_BUFFER_DESC d{}; d.ByteWidth = cap * sizeof(OcclusionItem); d.Usage = D3D11_USAGE_DYNAMIC;
        d.BindFlags = D3D11_BIND_SHADER_RESOURCE; d.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
        d.MiscFlags = D3D11_RESOURCE_MISC_BUFFER_STRUCTURED; d.StructureByteStride = sizeof(OcclusionItem);
        Check(device->CreateBuffer(&d, nullptr, &occlusionItems), "Create occlusion items");
        D3D11_SHADER_RESOURCE_VIEW_DESC s{}; s.Format = DXGI_FORMAT_UNKNOWN; s.ViewDimension = D3D11_SRV_DIMENSION_BUFFER;
        s.Buffer.NumElements = cap;
        Check(device->CreateShaderResourceView(occlusionItems.Get(), &s, &occlusionItemsSrv), "Create occlusion items SRV");
        d.Usage = D3D11_USAGE_DEFAULT; d.BindFlags = D3D11_BIND_UNORDERED_ACCESS; d.CPUAccessFlags = 0;
        d.ByteWidth = cap * sizeof(uint32_t); d.StructureByteStride = sizeof(uint32_t);
        Check(device->CreateBuffer(&d, nullptr, &occlusionVisible), "Create occlusion visibility");
        D3D11_UNORDERED_ACCESS_VIEW_DESC u{}; u.Format = DXGI_FORMAT_UNKNOWN; u.ViewDimension = D3D11_UAV_DIMENSION_BUFFER;
        u.Buffer.NumElements = cap;
        Check(device->CreateUnorderedAccessView(occlusionVisible.Get(), &u, &occlusionVisibleUav), "Create occlusion visibility UAV");
        d.Usage = D3D11_USAGE_STAGING; d.BindFlags = 0; d.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        Check(device->CreateBuffer(&d, nullptr, &occlusionStaging), "Create occlusion staging");
        occlusionCapacity = cap;
    }
    void BuildHiZ(OcclusionHistory& history) {
        Unbind();
        Viewport(history.hiz.width, history.hiz.height);
        ID3D11RenderTargetView* mip0 = history.hiz.rtvs[0].Get();
        context->OMSetRenderTargets(1, &mip0, nullptr);
        Fullscreen(postVs.Get(), occlusionCopyPs.Get());
        context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
        ID3D11ShaderResourceView* depth = history.depth.srv.Get();
        context->PSSetShaderResources(0, 1, &depth); context->Draw(3, 0);
        UINT w = history.hiz.width, h = history.hiz.height;
        for (UINT mip = 1; mip < history.hiz.mips; ++mip) {
            Unbind();
            w = std::max(1u, w / 2); h = std::max(1u, h / 2); Viewport(w, h);
            ID3D11RenderTargetView* rtv = history.hiz.rtvs[mip].Get();
            context->OMSetRenderTargets(1, &rtv, nullptr);
            Fullscreen(postVs.Get(), occlusionReducePs.Get());
            context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
            ID3D11ShaderResourceView* src = history.hiz.mipSrvs[mip - 1].Get();
            context->PSSetShaderResources(0, 1, &src); context->Draw(3, 0);
        }
        Unbind();
    }
    void TestOcclusion(const HiZPyramid& hiz, const LuoMat4& viewProjection, const std::vector<OcclusionItem>& items, std::vector<uint8_t>& visible) {
        visible.assign(items.size(), 1);
        if (items.empty()) return;
        EnsureOcclusionCapacity(UINT(items.size()));
        D3D11_MAPPED_SUBRESOURCE mapped{};
        Check(context->Map(occlusionItems.Get(), 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped), "Map occlusion items");
        std::memcpy(mapped.pData, items.data(), items.size() * sizeof(OcclusionItem));
        context->Unmap(occlusionItems.Get(), 0);
        OcclusionGpu gpu{}; gpu.viewProjection = viewProjection; gpu.count = UINT(items.size());
        gpu.mipCount = hiz.mips; gpu.width = hiz.width; gpu.height = hiz.height;
        context->UpdateSubresource(occlusionConstants.Get(), 0, nullptr, &gpu, 0, 0);
        Unbind();
        ID3D11Buffer* cb = occlusionConstants.Get(); context->CSSetConstantBuffers(0, 1, &cb);
        ID3D11ShaderResourceView* srvs[] = { nullptr, hiz.srv.Get(), occlusionItemsSrv.Get() };
        context->CSSetShaderResources(0, 3, srvs);
        ID3D11UnorderedAccessView* uav = occlusionVisibleUav.Get();
        context->CSSetUnorderedAccessViews(0, 1, &uav, nullptr);
        context->CSSetShader(occlusionCs.Get(), nullptr, 0);
        context->Dispatch((UINT(items.size()) + 63) / 64, 1, 1);
        ID3D11UnorderedAccessView* noUav = nullptr; ID3D11ShaderResourceView* empty[3]{};
        context->CSSetUnorderedAccessViews(0, 1, &noUav, nullptr);
        context->CSSetShaderResources(0, 3, empty); context->CSSetShader(nullptr, nullptr, 0);
        context->CopyResource(occlusionStaging.Get(), occlusionVisible.Get());
        Check(context->Map(occlusionStaging.Get(), 0, D3D11_MAP_READ, 0, &mapped), "Map occlusion visibility");
        const auto* flags = static_cast<const uint32_t*>(mapped.pData);
        for (size_t i = 0; i < items.size(); ++i) visible[i] = flags[i] ? 1 : 0;
        context->Unmap(occlusionStaging.Get(), 0);
    }
    void DepthPrepass(OcclusionHistory& history, const std::vector<size_t>& indices, bool clear) {
        Unbind();
        context->OMSetRenderTargets(0, nullptr, history.depth.dsv.Get());
        Viewport(history.hiz.width, history.hiz.height);
        if (clear) context->ClearDepthStencilView(history.depth.dsv.Get(), D3D11_CLEAR_DEPTH | D3D11_CLEAR_STENCIL, 1, 0);
        context->OMSetDepthStencilState(depthWrite.Get(), 0); context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
        SetFrame(frame, StoreMatrix(XMMatrixIdentity()), false, clipPlane);
        for (size_t i : indices) DrawDepth(draws[i]);
        Unbind();
    }
    void BuildVisibility(uint32_t targetId, UINT width, UINT height) {
        drawVisible.assign(draws.size(), 0);
        const bool useOcclusion = (frame.flags & LUO_FRAME_DISABLE_OCCLUSION_CULLING) == 0;
        std::vector<size_t> opaque, transparent;
        std::vector<OcclusionItem> opaqueItems, transparentItems;
        for (size_t i = 0; i < draws.size(); ++i) {
            const auto& d = draws[i];
            if (d.material.flags & ScreenTexture) {
                if (d.material.flags & PortalGunStencil) {
                    if (PortalCameraBehindSurface(d)) continue;
                    LuoVec3 lo{}, hi{};
                    WorldBounds(d, lo, hi);
                    // The normal mesh path clips a portal outside the camera
                    // view. PortalPass also draws a fullscreen near cap, so
                    // retain near-plane straddling apertures but reject a
                    // portal that is behind the camera after a turn in place.
                    if (!FrustumVisible(lo, hi, false)) continue;
                }
                drawVisible[i] = 1;
                continue;
            }
            LuoVec3 lo{}, hi{}; WorldBounds(d, lo, hi);
            if (!FrustumVisible(lo, hi)) continue;
            if (d.material.flags & PortalFringe) {
                // These live aperture child renderers sit only millimeters in front of their host wall.
                // Unity keeps them visible; the coarse main-view Hi-Z test otherwise hides both layers.
                drawVisible[i] = 1;
                continue;
            }
            OcclusionItem item{ lo, 0, hi, 0 };
            if (OpaqueOccluder(d)) { opaque.push_back(i); opaqueItems.push_back(item); }
            else { transparent.push_back(i); transparentItems.push_back(item); }
        }
        auto& history = EnsureOcclusion(targetId, width, height);
        if (!useOcclusion) {
            // Unity portal cameras disable occlusion culling. Keep the depth prepass
            // for depth-tested particles, but submit every frustum-visible scene draw.
            DepthPrepass(history, opaque, true);
            for (size_t i : opaque) drawVisible[i] = 1;
            for (size_t i : transparent) drawVisible[i] = 1;
            std::vector<QueuedParticle> kept; kept.reserve(particles.size());
            for (const auto& particle : particles)
                if (ParticleInView(particle.particle)) kept.push_back(particle);
            particles.swap(kept);
            history.valid = false;
            return;
        }
        float dx = frame.cameraPosition.x - history.camera.x, dy = frame.cameraPosition.y - history.camera.y, dz = frame.cameraPosition.z - history.camera.z;
        if (history.valid && dx * dx + dy * dy + dz * dz > 4.f) history.valid = false;
        std::vector<size_t> early = opaque, late;
        if (history.valid && !opaque.empty()) {
            std::vector<uint8_t> phase1;
            TestOcclusion(history.hiz, history.viewProjection, opaqueItems, phase1);
            early.clear();
            for (size_t n = 0; n < opaque.size(); ++n) {
                if (phase1[n]) early.push_back(opaque[n]);
                else late.push_back(n);
            }
        }
        if (!early.empty() || !opaque.empty()) {
            DepthPrepass(history, early, true);
            BuildHiZ(history);
            if (!late.empty()) {
                std::vector<OcclusionItem> lateItems; lateItems.reserve(late.size());
                for (size_t n : late) lateItems.push_back(opaqueItems[n]);
                std::vector<uint8_t> phase2;
                TestOcclusion(history.hiz, frame.viewProjection, lateItems, phase2);
                std::vector<size_t> recovered;
                for (size_t n = 0; n < late.size(); ++n) if (phase2[n]) recovered.push_back(opaque[late[n]]);
                if (!recovered.empty()) { DepthPrepass(history, recovered, false); BuildHiZ(history); }
                early.insert(early.end(), recovered.begin(), recovered.end());
            }
            for (size_t i : early) drawVisible[i] = 1;
        } else if (history.depth.dsv) {
            Unbind();
            context->ClearDepthStencilView(history.depth.dsv.Get(), D3D11_CLEAR_DEPTH, 1, 0);
            BuildHiZ(history);
        }
        if (!transparent.empty()) {
            if (opaque.empty() && !history.valid) for (size_t i : transparent) drawVisible[i] = 1;
            else {
                std::vector<uint8_t> shown;
                TestOcclusion(history.hiz, frame.viewProjection, transparentItems, shown);
                for (size_t n = 0; n < transparent.size(); ++n) drawVisible[transparent[n]] = shown[n];
            }
        }
        CullOccludedParticles(history);
        history.viewProjection = frame.viewProjection; history.camera = frame.cameraPosition; history.valid = true;
    }
    float ParticleRadius(const LuoParticle& p) const {
        return .5f * std::sqrt(p.sizeX * p.sizeX + p.sizeY * p.sizeY) + .02f;
    }
    bool ParticleInView(const LuoParticle& p) const {
        float radius = ParticleRadius(p);
        LuoVec3 lo{ p.position.x - radius, p.position.y - radius, p.position.z - radius };
        LuoVec3 hi{ p.position.x + radius, p.position.y + radius, p.position.z + radius };
        if (!FrustumVisible(lo, hi)) return false;
        float plane = clipPlane.x * clipPlane.x + clipPlane.y * clipPlane.y + clipPlane.z * clipPlane.z;
        if (plane > 1e-12f) {
            float d = clipPlane.x * p.position.x + clipPlane.y * p.position.y + clipPlane.z * p.position.z + clipPlane.w;
            if (d + radius < 0) return false;
        }
        return true;
    }
    void CullOccludedParticles(OcclusionHistory& history) {
        if (particles.empty() || !history.hiz.srv) return;
        std::vector<OcclusionItem> items; items.reserve(particles.size());
        for (const auto& q : particles) {
            float radius = ParticleRadius(q.particle);
            items.push_back({
                { q.particle.position.x - radius, q.particle.position.y - radius, q.particle.position.z - radius }, 0,
                { q.particle.position.x + radius, q.particle.position.y + radius, q.particle.position.z + radius }, 0
            });
        }
        std::vector<uint8_t> shown;
        TestOcclusion(history.hiz, frame.viewProjection, items, shown);
        std::vector<QueuedParticle> kept; kept.reserve(particles.size());
        for (size_t i = 0; i < particles.size(); ++i) if (shown[i]) kept.push_back(particles[i]);
        particles.swap(kept);
    }

    LuoMat4 ShadowMatrix(bool& enabled) {
        enabled = false;
        LuoMat4 identity = StoreMatrix(XMMatrixIdentity());
        if (frame.lightIntensity <= 0 || XMVectorGetX(XMVector3LengthSq(Vector(frame.lightDirection))) < 1e-10f)
            return identity;
        XMVECTOR lo = XMVectorReplicate(FLT_MAX), hi = XMVectorReplicate(-FLT_MAX);
        bool found = false;
        for (const auto& d : draws) {
            if ((d.material.flags & (LUO_RENDER_NO_SHADOW | ScreenTexture)) || ((d.material.flags & Transparent) && !(d.material.flags & AlphaClip))) continue;
            const auto& mesh = MeshFor(d.mesh); const auto world = Matrix(d.world);
            for (int i = 0; i < 8; ++i) {
                XMVECTOR p = XMVectorSet((i&1) ? mesh.max.x : mesh.min.x,
                    (i&2) ? mesh.max.y : mesh.min.y, (i&4) ? mesh.max.z : mesh.min.z, 1);
                p = XMVector3TransformCoord(p, world); lo = XMVectorMin(lo,p); hi = XMVectorMax(hi,p);
            }
            found = true;
        }
        if (!found) return identity;
        XMVECTOR center = (lo + hi) * .5f;
        float radius = std::max(1.f, XMVectorGetX(XMVector3Length(hi - center)) * 1.05f);
        XMVECTOR dir = XMVector3Normalize(Vector(frame.lightDirection));
        XMVECTOR up = std::abs(XMVectorGetY(dir)) > .98f ? XMVectorSet(1,0,0,0) : XMVectorSet(0,1,0,0);
        XMVECTOR eye = center - dir * (2 * radius);
        XMMATRIX view = XMMatrixLookToLH(eye, dir, up);
        XMVECTOR c = XMVector3TransformCoord(center, view);
        float x = XMVectorGetX(c), y = XMVectorGetY(c), texel = 2 * radius / shadowSize;
        x = std::floor(x / texel + .5f) * texel; y = std::floor(y / texel + .5f) * texel;
        XMMATRIX proj = XMMatrixOrthographicOffCenterLH(x-radius,x+radius,y-radius,y+radius,
            std::max(.01f,.8f*radius),3.2f*radius);
        enabled = true; return StoreMatrix(view * proj);
    }
    float Distance(const LuoDraw& d) {
        const auto& m = MeshFor(d.mesh);
        XMVECTOR p = (Vector(m.min) + Vector(m.max)) * .5f;
        p = XMVector3TransformCoord(p, Matrix(d.world));
        XMVECTOR clip = XMVector4Transform(XMVectorSetW(p,1), Matrix(frame.viewProjection));
        float w = XMVectorGetW(clip);
        return std::abs(w) > 1e-6f ? XMVectorGetZ(clip) / w : -FLT_MAX;
    }
    void ShadowPass(const LuoMat4& light) {
        Unbind(); Viewport(shadowSize, shadowSize);
        context->OMSetRenderTargets(0, nullptr, shadow.dsv.Get());
        context->ClearDepthStencilView(shadow.dsv.Get(), D3D11_CLEAR_DEPTH, 1, 0);
        context->OMSetDepthStencilState(depthWrite.Get(), 0); context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
        // Portal clip planes must not cull shadow casters; Unity builds shadow maps from unclipped geometry.
        SetFrame(frame, light, false, {0,0,0,0});
        for (const auto& d : draws)
            if (!(d.material.flags & (LUO_RENDER_NO_SHADOW | ScreenTexture)) && (!(d.material.flags & Transparent) || (d.material.flags & AlphaClip))) DrawMesh(d, true);
        Unbind();
    }
    struct PortalNearCapGpu {
        LuoMat4 invViewProjection;
        LuoMat4 viewProjection;
        LuoVec4 portalCenter; // xyz = center, w = offset
        LuoVec4 portalNormal; // xyz = normal, w = clampToAperture
        LuoVec4 portalRight;  // xyz = unit right, w = halfWidth
        LuoVec4 portalUp;     // xyz = unit up, w = halfHeight
        LuoVec4 overlapColor; // Unity _OverlapColor (stencil=12 composite / fallback)
    };
    bool BuildPortalNearCapParams(const LuoDraw& d, PortalNearCapGpu& out, bool depthFix) {
        out.overlapColor = frame.portalOverlapColor;
        if (d.material.flags & PortalGunStencil)
            out.overlapColor = d.material.baseColor;
        const auto& m = MeshFor(d.mesh);
        XMMATRIX world = Matrix(d.world);
        XMVECTOR det;
        XMMATRIX inv = XMMatrixInverse(&det, world);
        if (std::abs(XMVectorGetX(det)) < 1e-12f) return false;
        XMVECTOR camWorld = Vector(frame.cameraPosition);
        XMVECTOR camLocal = XMVector3TransformCoord(camWorld, inv);
        XMVECTOR clamped = XMVectorClamp(camLocal, Vector(m.min), Vector(m.max));
        constexpr float hu = 52.493438f;
        XMVECTOR localCenter = (Vector(m.min) + Vector(m.max)) * 0.5f;
        XMVECTOR portalForward = XMVector3Normalize(
            XMVector3TransformNormal(XMVectorSet(0, 0, 1, 0), world));
        // PortalMeshRotation makes mesh +Z equal Unity portal.forward, while
        // GetPortalPlaneNormal returns -portal.forward (the outward normal).
        XMVECTOR frontNormal = XMVectorNegate(portalForward);
        XMVECTOR portalRoot = XMVector3TransformCoord(XMVectorSet(0.f, 0.f, 0.f, 1.f), world);
        XMVECTOR center = XMVector3TransformCoord(localCenter, world);
        XMVECTOR rightVec = XMVector3TransformNormal(XMVectorSet(1, 0, 0, 0), world);
        XMVECTOR upVec = XMVector3TransformNormal(XMVectorSet(0, 1, 0, 0), world);
        XMVECTOR normalVec = frontNormal;
        // Unity GetPortalApertureCorners uses renderer localBounds, no extra pad.
        float halfW = (m.max.x - m.min.x) * 0.5f * XMVectorGetX(XMVector3Length(rightVec));
        float halfH = (m.max.y - m.min.y) * 0.5f * XMVectorGetX(XMVector3Length(upVec));
        float apertureHalfHeight = halfH;
        rightVec = XMVector3Normalize(rightVec);
        upVec = XMVector3Normalize(upVec);

        float camSideDist = XMVectorGetX(XMVector3Dot(normalVec, camWorld - portalRoot));
        // Unity TryBuildPortalNearPlaneCap: behind-plane and half-height gates only for depthFix.
        if (depthFix) {
            if (camSideDist < -0.01905f) return false;
            float centerDist = XMVectorGetX(XMVector3Length(camWorld - portalRoot));
            if (centerDist >= apertureHalfHeight) return false;
        }
        float offset = depthFix
            ? 0.275f / hu
            : std::clamp(camSideDist, 0.02f / hu, 0.251f / hu) + (0.04f / hu);
        XMVECTOR closestLocal = XMVectorSet(
            XMVectorGetX(clamped), XMVectorGetY(clamped), XMVectorGetZ(localCenter), 1.f);
        XMVECTOR closestWorld = XMVector3TransformCoord(closestLocal, world);
        closestWorld = XMVectorAdd(closestWorld, XMVectorScale(normalVec, offset));
        float dist = XMVectorGetX(XMVector3Length(camWorld - closestWorld));

        XMVECTOR vpDet;
        XMMATRIX vp = Matrix(frame.viewProjection);
        XMMATRIX invVp = XMMatrixInverse(&vpDet, vp);
        if (std::abs(XMVectorGetX(vpDet)) < 1e-12f) return false;
        // Unity BuildRegularPortalNearPlaneCap first clips the four aperture
        // corners against the camera near plane. If every corner is farther
        // than that plane, it does not draw a cap at all. Without this gate,
        // the fullscreen shader below turns every distant portal into a
        // rectangular overlay over nearer opaque walls.
        XMVECTOR nearH = XMVector4Transform(XMVectorSet(0.f, 0.f, 0.f, 1.f), invVp);
        float nearW = XMVectorGetW(nearH);
        if (std::abs(nearW) < 1e-6f) return false;
        XMVECTOR nearWorld = XMVectorScale(nearH, 1.f / nearW);
        XMVECTOR cameraForward = XMVector3Normalize(nearWorld - camWorld);
        float nearPlaneDepth = XMVectorGetX(XMVector3Length(nearWorld - camWorld)) + 0.005715f;
        float maxNearPlaneDistance = -FLT_MAX;
        for (float rightSign : { -1.f, 1.f }) {
            for (float upSign : { -1.f, 1.f }) {
                XMVECTOR corner = XMVectorAdd(center,
                    XMVectorAdd(XMVectorScale(rightVec, rightSign * halfW),
                        XMVectorScale(upVec, upSign * halfH)));
                corner = XMVectorAdd(corner, XMVectorScale(normalVec, offset));
                float cornerDepth = XMVectorGetX(XMVector3Dot(cameraForward, corner - camWorld));
                maxNearPlaneDistance = std::max(maxNearPlaneDistance, nearPlaneDepth - cornerDepth);
            }
        }
        if (maxNearPlaneDistance < 0.f) return false;
        out.invViewProjection = StoreMatrix(invVp);
        out.viewProjection = StoreMatrix(vp);
        XMFLOAT3 c{}, n{}, r{}, u{};
        XMStoreFloat3(&c, portalRoot); XMStoreFloat3(&n, normalVec);
        XMStoreFloat3(&r, rightVec); XMStoreFloat3(&u, upVec);
        out.portalCenter = { c.x, c.y, c.z, offset };
        out.portalNormal = { n.x, n.y, n.z, dist < 0.00762f ? 0.f : 1.f };
        out.portalRight = { r.x, r.y, r.z, halfW };
        out.portalUp = { u.x, u.y, u.z, halfH };
        return true;
    }
    static int PortalSlot(const LuoDraw& d) { return (d.material.flags & PortalSlot1) ? 1 : 0; }
    static int PortalCompositeBatch(const LuoDraw& d) {
        const uint32_t f = d.material.flags;
        if (!(f & PortalGunStencil)) return -1;
        return static_cast<int>(((f & PortalBatchBit0) ? 1 : 0) | ((f & PortalBatchBit1) ? 2 : 0) |
            ((f & PortalBatchBit2) ? 4 : 0) | ((f & PortalBatchBit3) ? 8 : 0));
    }
    void DrawPortalFringe(const RenderDraw& d, ID3D11RenderTargetView* color,
        ID3D11DepthStencilView* depth, const LuoMat4& light, bool shadows) {
        // Portal effects use Unity's transparent render queue and are drawn
        // after PortalApertureRendererFeature, in their portal-specific order.
        context->OMSetRenderTargets(1, &color, depth);
        SetFrame(frame, light, shadows, clipPlane, aoReady);
        const bool white = d.material.emission.x > 1e-4f || d.material.emission.y > 1e-4f || d.material.emission.z > 1e-4f;
        context->OMSetBlendState(white ? premultipliedBlend.Get() : alphaBlend.Get(), nullptr, 0xffffffff);
        context->OMSetDepthStencilState(depthRead.Get(), 0);
        BindMesh(d, false, nullptr);
        context->RSSetState(raster[0][1][0].Get());
        context->VSSetShader(vs.Get(), nullptr, 0);
        context->PSSetShader(portalFringePs.Get(), nullptr, 0);
        BindMaterial(d.material, false, nullptr);
        context->DrawIndexed(MeshFor(d.mesh).indexCount, 0, 0);
        context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
        context->OMSetDepthStencilState(depthRead.Get(), 0);
    }
    void CompositePortalDraw(size_t drawIndex, bool portalStencilPair, bool fullyCoincident, int frontSlot,
        ID3D11RenderTargetView* color, ID3D11DepthStencilView* depth, bool shadows, const LuoMat4& light,
        bool depthFixCap) {
        int slot = PortalSlot(draws[drawIndex]);
        UINT ref = slot == 0 ? 4 : 8;
        const auto& d = draws[drawIndex];
        BindMesh(d, false, nullptr);
        context->RSSetState(portalMarkRaster.Get());
        context->VSSetShader(vs.Get(), nullptr, 0);
        context->PSSetShader(nullptr, nullptr, 0);
        context->OMSetDepthStencilState(portalMark[slot].Get(), ref);
        context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
        context->DrawIndexed(MeshFor(d.mesh).indexCount, 0, 0);
        PortalNearCapGpu capGpu{};
        if (BuildPortalNearCapParams(d, capGpu, false)) {
            context->UpdateSubresource(portalCapBuffer.Get(), 0, nullptr, &capGpu, 0, 0);
            ID3D11Buffer* cb = portalCapBuffer.Get();
            context->PSSetConstantBuffers(0, 1, &cb);
            Fullscreen(portalVs.Get(), portalNearCapPs.Get());
            context->OMSetRenderTargets(1, &color, depth);
            context->OMSetDepthStencilState(portalNearCap[slot].Get(), ref);
            context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
            context->Draw(3, 0);
            SetFrame(frame, light, shadows, clipPlane, aoReady);
        }
        Fullscreen(portalVs.Get(), portalDepthPs.Get());
        context->OMSetRenderTargets(1, &color, depth);
        context->OMSetDepthStencilState(portalDepthClear[slot].Get(), ref);
        context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
        context->Draw(3, 0);
        if (portalStencilPair && fullyCoincident && slot != frontSlot) {
            SetFrame(frame, light, shadows, clipPlane, aoReady);
            return;
        }
        PortalNearCapGpu compositeGpu{};
        const int compositeBatch = PortalCompositeBatch(d);
        compositeGpu.overlapColor = portalStencilPair && compositeBatch != 0
            ? d.material.baseColor
            : frame.portalOverlapColor;
        context->UpdateSubresource(portalCapBuffer.Get(), 0, nullptr, &compositeGpu, 0, 0);
        ID3D11Buffer* portalCb = portalCapBuffer.Get();
        ID3D11ShaderResourceView* view = ImageView(d.material.baseTexture);
        context->PSSetShaderResources(0, 1, &view);
        ID3D11SamplerState* sampler = clampSampler.Get();
        context->PSSetSamplers(0, 1, &sampler);
        Fullscreen(portalVs.Get(), portalCompositePs.Get());
        context->PSSetConstantBuffers(0, 1, &portalCb);
        context->OMSetRenderTargets(1, &color, depth);
        context->OMSetDepthStencilState(
            (portalStencilPair && fullyCoincident) ? portalCompositeFull[slot].Get() : portalTest[slot].Get(), ref);
        context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
        context->Draw(3, 0);
        Unbind();
        context->OMSetRenderTargets(1, &color, depth);
        SetFrame(frame, light, shadows, clipPlane, aoReady);
        BindMesh(d, false, nullptr);
        context->VSSetShader(vs.Get(), nullptr, 0);
        context->PSSetShader(nullptr, nullptr, 0);
        context->OMSetDepthStencilState(portalDepthRestore[slot].Get(), ref);
        context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
        context->DrawIndexed(MeshFor(d.mesh).indexCount, 0, 0);
        if (depthFixCap && BuildPortalNearCapParams(d, capGpu, true)) {
            context->UpdateSubresource(portalCapBuffer.Get(), 0, nullptr, &capGpu, 0, 0);
            ID3D11Buffer* cb = portalCapBuffer.Get();
            context->PSSetConstantBuffers(0, 1, &cb);
            Fullscreen(portalVs.Get(), portalDepthFixPs.Get());
            context->OMSetRenderTargets(1, &color, depth);
            context->OMSetDepthStencilState(portalDepthRestore[slot].Get(), ref);
            context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
            context->Draw(3, 0);
            SetFrame(frame, light, shadows, clipPlane, aoReady);
        }
    }
    void PortalPass(ID3D11RenderTargetView* color, ID3D11DepthStencilView* depth, bool shadows, const LuoMat4& light) {
        std::unordered_map<int, std::vector<size_t>> batches;
        const bool diagnosticPortalPass = frame.target == 0 &&
            (frame.portalOverlapFlags & 0x80000000u) != 0 &&
            std::getenv("LUO_PORTAL_OVERLAP_DIAGNOSTICS") != nullptr;
        size_t diagnosticScreenCandidates = 0;
        size_t diagnosticScreenVisible = 0;
        for (size_t i = 0; i < draws.size(); ++i) {
            if (!(draws[i].material.flags & ScreenTexture)) continue;
            ++diagnosticScreenCandidates;
            if (!DrawIsVisible(i)) continue;
            ++diagnosticScreenVisible;
            if (diagnosticPortalPass) {
                const uint32_t texture = draws[i].material.baseTexture;
                std::fprintf(stderr, "PortalPassSurface index=%zu slot=%d flags=0x%08X texture=%u source=%s\n",
                    i, PortalSlot(draws[i]), draws[i].material.flags, texture,
                    targets.contains(texture) ? "target" : images.contains(texture) ? "image" : "missing");
            }
            int batch = PortalCompositeBatch(draws[i]);
            if (batch < 0) continue;
            batches[batch].push_back(i);
        }
        if (diagnosticPortalPass)
            std::fprintf(stderr, "PortalPassEntry target=0 draws=%zu screenCandidates=%zu screenVisible=%zu batches=%zu\n",
                draws.size(), diagnosticScreenCandidates, diagnosticScreenVisible, batches.size());
        // Unity Portal.vfx stays enabled when the aperture Renderer is off (solo portal / vfx <= 1.2).
        if (batches.empty()) {
            context->OMSetRenderTargets(1, &color, depth);
            SetFrame(frame, light, shadows, clipPlane, aoReady);
            context->OMSetDepthStencilState(portalStencilClear.Get(), 0);
            context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
            context->Draw(3, 0);
            return;
        }
        auto runPairComposite = [&](std::vector<size_t>& portalIndices, int batchId) {
            if (portalIndices.empty()) return;
            const uint32_t overlapShift = static_cast<uint32_t>(batchId) * 2u;
            const uint32_t pairOverlapFlags = (frame.portalOverlapFlags >> overlapShift) & 3u;
            const bool fullyCoincident = (pairOverlapFlags & 1u) != 0;
            const int frontSlot = static_cast<int>((pairOverlapFlags >> 1) & 1u);
            static bool loggedPortalMainPair = false;
            const bool diagnosticFrame = (frame.portalOverlapFlags & 0x80000000u) != 0;
            const bool logPortalMainPair = !loggedPortalMainPair && frame.target == 0 &&
                !portalIndices.empty() && diagnosticFrame &&
                std::getenv("LUO_PORTAL_OVERLAP_DIAGNOSTICS") != nullptr;
            if (logPortalMainPair) {
                const uint32_t diagnosticPortalFlags = frame.portalOverlapFlags & 0x7fffffffu;
                std::fprintf(stderr, "PortalPass target=0 batch=%d flags=0x%08X pairFlags=0x%X fullyCoincident=%d frontSlot=%d before=",
                    batchId, diagnosticPortalFlags, pairOverlapFlags, fullyCoincident ? 1 : 0, frontSlot);
                for (size_t index : portalIndices) {
                    const uint32_t texture = draws[index].material.baseTexture;
                    auto target = targets.find(texture);
                    auto image = images.find(texture);
                    const auto& mesh = MeshFor(draws[index].mesh);
                    std::fprintf(stderr, "%s%d:index%zu:mesh%u/%u:tex%u:mat%08X:source=%s",
                        index == portalIndices.front() ? "" : ",", PortalSlot(draws[index]), index,
                        draws[index].mesh, mesh.indexCount, texture, draws[index].material.flags,
                        image != images.end() ? "image" : target != targets.end() ? "target" : "missing");
                    if (target != targets.end()) {
                        auto& source = target->second.color;
                        std::fprintf(stderr, "(%ux%u)", source.width, source.height);
                        if (source.texture) {
                            D3D11_TEXTURE2D_DESC desc{};
                            source.texture->GetDesc(&desc);
                            D3D11_TEXTURE2D_DESC stagingDesc = desc;
                            stagingDesc.Usage = D3D11_USAGE_STAGING;
                            stagingDesc.BindFlags = 0;
                            stagingDesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
                            stagingDesc.MiscFlags = 0;
                            ComPtr<ID3D11Texture2D> staging;
                            HRESULT createHr = device->CreateTexture2D(&stagingDesc, nullptr, &staging);
                            if (SUCCEEDED(createHr) && stagingDesc.SampleDesc.Count == 1) {
                                Unbind();
                                context->CopyResource(staging.Get(), source.texture.Get());
                                D3D11_MAPPED_SUBRESOURCE mapped{};
                                HRESULT mapHr = context->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped);
                                if (SUCCEEDED(mapHr)) {
                                    UINT bytesPerPixel = desc.Format == DXGI_FORMAT_R32G32B32A32_FLOAT ? 16u :
                                        desc.Format == DXGI_FORMAT_R16G16B16A16_FLOAT ? 8u : 4u;
                                    std::fprintf(stderr, " samples=");
                                    const UINT xs[] = {source.width / 4u, source.width / 2u, (source.width * 3u) / 4u};
                                    const UINT ys[] = {source.height / 2u, source.height / 2u, source.height / 2u};
                                    for (int sample = 0; sample < 3; ++sample) {
                                        const auto* pixel = static_cast<const uint8_t*>(mapped.pData) +
                                            static_cast<size_t>(ys[sample]) * mapped.RowPitch + static_cast<size_t>(xs[sample]) * bytesPerPixel;
                                        std::fprintf(stderr, "%s%02X%02X%02X%02X%02X%02X%02X%02X",
                                            sample ? "/" : "", pixel[0], pixel[1], pixel[2], pixel[3],
                                            pixel[4], pixel[5], pixel[6], pixel[7]);
                                    }
                                    const UINT apertureProbeY[] = {40u, 80u, 120u, 160u, 200u, 240u, 280u, 740u, 800u, 840u, 880u};
                                    const UINT apertureProbeX = std::min(source.width - 1u,
                                        (source.width * 1062u + 960u) / 1920u);
                                    std::fprintf(stderr, " apertureX=%u values=", apertureProbeX);
                                    for (size_t probe = 0; probe < std::size(apertureProbeY); ++probe) {
                                        const UINT probeY = std::min(source.height - 1u,
                                            (source.height * apertureProbeY[probe] + 540u) / 1080u);
                                        const auto* pixel = static_cast<const uint8_t*>(mapped.pData) +
                                            static_cast<size_t>(probeY) * mapped.RowPitch + static_cast<size_t>(apertureProbeX) * bytesPerPixel;
                                        std::fprintf(stderr, "%s%u:", probe ? "," : "", probeY);
                                        for (UINT b = 0; b < bytesPerPixel; ++b) std::fprintf(stderr, "%02X", pixel[b]);
                                    }
                                    context->Unmap(staging.Get(), 0);
                                } else std::fprintf(stderr, " mapHr=0x%08X", static_cast<unsigned>(mapHr));
                            } else std::fprintf(stderr, " stagingHr=0x%08X", static_cast<unsigned>(createHr));
                        }
                    }
                }
            }
            if (portalIndices.size() == 1) {
                context->OMSetRenderTargets(1, &color, depth);
                SetFrame(frame, light, shadows, clipPlane, aoReady);
                context->OMSetDepthStencilState(portalStencilClear.Get(), 0);
                context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
                context->Draw(3, 0);
                CompositePortalDraw(portalIndices[0], true, false, 0, color, depth, shadows, light, true);
                return;
            }
            // PortalViews.GetFrontPortalIndex evaluates the live portal roots
            // with Unity's depth/facing tolerances and stable tie-break. Use
            // that slot directly: the draw mesh is deliberately offset from
            // the portal root and must not be used to recompute render order.
            std::stable_sort(portalIndices.begin(), portalIndices.end(), [&](size_t a, size_t b) {
                const int slotA = PortalSlot(draws[a]);
                const int slotB = PortalSlot(draws[b]);
                if (slotA == slotB) return false;
                return slotA != frontSlot;
            });
            if (logPortalMainPair) {
                std::fprintf(stderr, " after=");
                for (size_t index : portalIndices)
                    std::fprintf(stderr, "%s%d:index%zu:tex%u:mat%08X", index == portalIndices.front() ? "" : ",",
                        PortalSlot(draws[index]), index, draws[index].material.baseTexture,
                        draws[index].material.flags);
                std::fprintf(stderr, "\n");
                loggedPortalMainPair = true;
            }
            context->OMSetRenderTargets(1, &color, depth);
            SetFrame(frame, light, shadows, clipPlane, aoReady);
            context->OMSetDepthStencilState(portalStencilClear.Get(), 0);
            context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
            context->Draw(3, 0);
            for (size_t k = 0; k < portalIndices.size(); ++k) {
                int slot = PortalSlot(draws[portalIndices[k]]);
                UINT ref = slot == 0 ? 4 : 8;
                const auto& d = draws[portalIndices[k]];
                BindMesh(d, false, nullptr);
                context->RSSetState(portalMarkRaster.Get());
                context->VSSetShader(vs.Get(), nullptr, 0);
                context->PSSetShader(nullptr, nullptr, 0);
                context->OMSetDepthStencilState(portalMark[slot].Get(), ref);
                context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
                context->DrawIndexed(MeshFor(d.mesh).indexCount, 0, 0);
                PortalNearCapGpu capGpu{};
                if (BuildPortalNearCapParams(d, capGpu, false)) {
                    context->UpdateSubresource(portalCapBuffer.Get(), 0, nullptr, &capGpu, 0, 0);
                    ID3D11Buffer* cb = portalCapBuffer.Get();
                    context->PSSetConstantBuffers(0, 1, &cb);
                    Fullscreen(portalVs.Get(), portalNearCapPs.Get());
                    context->OMSetRenderTargets(1, &color, depth);
                    context->OMSetDepthStencilState(portalNearCap[slot].Get(), ref);
                    context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
                    context->Draw(3, 0);
                    SetFrame(frame, light, shadows, clipPlane, aoReady);
                }
            }
            if (logPortalMainPair) {
                ComPtr<ID3D11Resource> depthResource;
                depth->GetResource(&depthResource);
                ComPtr<ID3D11Texture2D> depthTexture;
                if (SUCCEEDED(depthResource.As(&depthTexture))) {
                    D3D11_TEXTURE2D_DESC depthDesc{};
                    depthTexture->GetDesc(&depthDesc);
                    D3D11_TEXTURE2D_DESC stagingDesc = depthDesc;
                    stagingDesc.Usage = D3D11_USAGE_STAGING;
                    stagingDesc.BindFlags = 0;
                    stagingDesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
                    stagingDesc.MiscFlags = 0;
                    ComPtr<ID3D11Texture2D> staging;
                    HRESULT createHr = device->CreateTexture2D(&stagingDesc, nullptr, &staging);
                    if (SUCCEEDED(createHr) && depthDesc.SampleDesc.Count == 1) {
                        context->OMSetRenderTargets(0, nullptr, nullptr);
                        context->CopyResource(staging.Get(), depthTexture.Get());
                        D3D11_MAPPED_SUBRESOURCE mapped{};
                        HRESULT mapHr = context->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped);
                        if (SUCCEEDED(mapHr)) {
                            const UINT x = depthDesc.Width / 2u;
                            const UINT y = depthDesc.Height / 2u - 60u;
                            const UINT xs[] = {x - 40u, x + 40u};
                            const auto* bytes = static_cast<const uint8_t*>(mapped.pData);
                            std::fprintf(stderr, "PortalStencilProbe format=%u size=%ux%u samples=%u pixels=",
                                static_cast<unsigned>(depthDesc.Format), depthDesc.Width, depthDesc.Height,
                                depthDesc.SampleDesc.Count);
                            for (int i = 0; i < 2; ++i) {
                                const auto* pixel = bytes + static_cast<size_t>(y) * mapped.RowPitch + static_cast<size_t>(xs[i]) * 4u;
                                std::fprintf(stderr, "%s(%u,%u)=0x%02X:%02X%02X%02X",
                                    i ? "/" : "", xs[i], y, pixel[3], pixel[0], pixel[1], pixel[2]);
                            }
                            const UINT apertureProbeY[] = {40u, 80u, 120u, 160u, 200u, 240u, 280u, 740u, 800u, 840u, 880u};
                            std::fprintf(stderr, " apertureX=%u stencil=", depthDesc.Width / 2u + 102u);
                            for (size_t probe = 0; probe < std::size(apertureProbeY); ++probe) {
                                const UINT probeX = std::min(depthDesc.Width - 1u, depthDesc.Width / 2u + 102u);
                                const UINT probeY = std::min(depthDesc.Height - 1u, apertureProbeY[probe]);
                                const auto* pixel = bytes + static_cast<size_t>(probeY) * mapped.RowPitch + static_cast<size_t>(probeX) * 4u;
                                std::fprintf(stderr, "%s%u:0x%02X", probe ? "," : "", probeY, pixel[3]);
                            }
                            const UINT centerProbeX[] = {depthDesc.Width / 2u - 40u, depthDesc.Width / 2u + 40u};
                            std::fprintf(stderr, " centerStencilX=%u/%u values=",
                                centerProbeX[0], centerProbeX[1]);
                            for (size_t probe = 0; probe < std::size(apertureProbeY); ++probe) {
                                const UINT probeY = std::min(depthDesc.Height - 1u, apertureProbeY[probe]);
                                std::fprintf(stderr, "%s%u:", probe ? "," : "", probeY);
                                for (int column = 0; column < 2; ++column) {
                                    const auto* pixel = bytes + static_cast<size_t>(probeY) * mapped.RowPitch +
                                        static_cast<size_t>(centerProbeX[column]) * 4u;
                                    std::fprintf(stderr, "%s0x%02X", column ? "/" : "", pixel[3]);
                                }
                            }
                            const UINT endpointX = std::min(depthDesc.Width - 1u, (depthDesc.Width * 31u + 32u) / 64u);
                            const UINT endpointY[] = {
                                std::min(depthDesc.Height - 1u, (depthDesc.Height * 5u + 18u) / 36u),
                                std::min(depthDesc.Height - 1u, (depthDesc.Height * 85u + 54u) / 108u)
                            };
                            std::fprintf(stderr, " endpointROI stencil x=%u samples=", endpointX);
                            for (size_t probe = 0; probe < std::size(endpointY); ++probe) {
                                const auto* pixel = bytes + static_cast<size_t>(endpointY[probe]) * mapped.RowPitch +
                                    static_cast<size_t>(endpointX) * 4u;
                                std::fprintf(stderr, "%s%u:0x%02X", probe ? "," : "", endpointY[probe], pixel[3]);
                            }
                            const UINT overlapProbeX = std::min(depthDesc.Width - 1u,
                                (depthDesc.Width * 950u + 960u) / 1920u);
                            const UINT overlapProbeY = std::min(depthDesc.Height - 1u,
                                (depthDesc.Height * 514u + 540u) / 1080u);
                            const auto* overlapPixel = bytes + static_cast<size_t>(overlapProbeY) * mapped.RowPitch +
                                static_cast<size_t>(overlapProbeX) * 4u;
                            std::fprintf(stderr, " centralOverlapStencil(%u,%u)=0x%02X",
                                overlapProbeX, overlapProbeY, overlapPixel[3]);
                            for (size_t index : portalIndices) {
                                const auto& portalDraw = draws[index];
                                XMVECTOR worldCenter = XMVectorSet(portalDraw.world.m[12] + 1.0f,
                                    portalDraw.world.m[13], portalDraw.world.m[14], 1.0f);
                                XMFLOAT4 clip{};
                                XMStoreFloat4(&clip, XMVector4Transform(worldCenter, Matrix(frame.viewProjection)));
                                if (clip.w > 1e-6f) {
                                    UINT sx = static_cast<UINT>(std::clamp((clip.x / clip.w * .5f + .5f) * depthDesc.Width,
                                        0.f, float(depthDesc.Width - 1)));
                                    UINT sy = static_cast<UINT>(std::clamp((.5f - clip.y / clip.w * .5f) * depthDesc.Height,
                                        0.f, float(depthDesc.Height - 1)));
                                    const auto* pixel = bytes + static_cast<size_t>(sy) * mapped.RowPitch + static_cast<size_t>(sx) * 4u;
                                    uint32_t rawDepth = uint32_t(pixel[0]) | (uint32_t(pixel[1]) << 8) | (uint32_t(pixel[2]) << 16);
                                    std::fprintf(stderr, " PortalMaskDepth slot%d screen=(%u,%u) z=%.8f scene=%.8f stencil=0x%02X",
                                        PortalSlot(portalDraw), sx, sy, clip.z / clip.w,
                                        float(rawDepth) / 16777215.f, pixel[3]);
                                }
                            }
                            size_t stencilCounts[16]{};
                            for (UINT row = 0; row < depthDesc.Height; ++row) {
                                const auto* rowBytes = bytes + static_cast<size_t>(row) * mapped.RowPitch;
                                for (UINT column = 0; column < depthDesc.Width; ++column)
                                    ++stencilCounts[rowBytes[static_cast<size_t>(column) * 4u + 3u] & 0x0fu];
                            }
                            std::fprintf(stderr, " stencilCounts(0/4/8/12)=%zu/%zu/%zu/%zu",
                                stencilCounts[0], stencilCounts[4], stencilCounts[8], stencilCounts[12]);
                            std::fprintf(stderr, "\n");
                            context->Unmap(staging.Get(), 0);
                        } else std::fprintf(stderr, "PortalStencilProbe mapHr=0x%08X\n", static_cast<unsigned>(mapHr));
                    } else std::fprintf(stderr, "PortalStencilProbe stagingHr=0x%08X samples=%u\n",
                        static_cast<unsigned>(createHr), depthDesc.SampleDesc.Count);
                }
            }
            for (size_t k = 0; k < portalIndices.size(); ++k) {
                int slot = PortalSlot(draws[portalIndices[k]]);
                UINT ref = slot == 0 ? 4 : 8;
                Fullscreen(portalVs.Get(), portalDepthPs.Get());
                context->OMSetRenderTargets(1, &color, depth);
                context->OMSetDepthStencilState(portalDepthClear[slot].Get(), ref);
                context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
                context->Draw(3, 0);
            }
            PortalNearCapGpu compositeGpu{};
            // Batch zero carries the per-frame Unity _OverlapColor selected by
            // GetMostRecentlyPlacedPortalColor. Do not derive it from the
            // first item in portalIndices: that list is sorted far-to-near,
            // which is unrelated to placement order. Additional authored
            // portal pairs keep their pair-specific color on the surface.
            compositeGpu.overlapColor = batchId == 0
                ? frame.portalOverlapColor
                : draws[portalIndices[0]].material.baseColor;
            context->UpdateSubresource(portalCapBuffer.Get(), 0, nullptr, &compositeGpu, 0, 0);
            ID3D11Buffer* portalCb = portalCapBuffer.Get();
            for (size_t k = 0; k < portalIndices.size(); ++k) {
                int slot = PortalSlot(draws[portalIndices[k]]);
                if (fullyCoincident && slot != frontSlot) continue;
                UINT ref = slot == 0 ? 4 : 8;
                ID3D11ShaderResourceView* view = ImageView(draws[portalIndices[k]].material.baseTexture);
                context->PSSetShaderResources(0, 1, &view);
                ID3D11SamplerState* sampler = clampSampler.Get();
                context->PSSetSamplers(0, 1, &sampler);
                Fullscreen(portalVs.Get(), portalCompositePs.Get());
                context->PSSetConstantBuffers(0, 1, &portalCb);
                context->OMSetRenderTargets(1, &color, depth);
                context->OMSetDepthStencilState(
                    fullyCoincident ? portalCompositeFull[slot].Get() : portalTest[slot].Get(), ref);
                context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
                context->Draw(3, 0);
                Unbind();
            }
            if (logPortalMainPair) {
                ComPtr<ID3D11Resource> colorResource;
                color->GetResource(&colorResource);
                ComPtr<ID3D11Texture2D> colorTexture;
                if (SUCCEEDED(colorResource.As(&colorTexture))) {
                    D3D11_TEXTURE2D_DESC colorDesc{};
                    colorTexture->GetDesc(&colorDesc);
                    D3D11_TEXTURE2D_DESC stagingDesc = colorDesc;
                    stagingDesc.Usage = D3D11_USAGE_STAGING;
                    stagingDesc.BindFlags = 0;
                    stagingDesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
                    stagingDesc.MiscFlags = 0;
                    ComPtr<ID3D11Texture2D> staging;
                    HRESULT createHr = device->CreateTexture2D(&stagingDesc, nullptr, &staging);
                    if (SUCCEEDED(createHr) && colorDesc.SampleDesc.Count == 1) {
                        context->OMSetRenderTargets(0, nullptr, nullptr);
                        context->CopyResource(staging.Get(), colorTexture.Get());
                        D3D11_MAPPED_SUBRESOURCE mapped{};
                        HRESULT mapHr = context->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped);
                        if (SUCCEEDED(mapHr)) {
                            UINT bytesPerPixel = colorDesc.Format == DXGI_FORMAT_R32G32B32A32_FLOAT ? 16u :
                                colorDesc.Format == DXGI_FORMAT_R16G16B16A16_FLOAT ? 8u : 4u;
                            const UINT y = colorDesc.Height / 2u - 60u;
                            const UINT xs[] = {colorDesc.Width / 2u - 40u, colorDesc.Width / 2u + 40u};
                            const auto* bytes = static_cast<const uint8_t*>(mapped.pData);
                            std::fprintf(stderr, "PortalColorProbe afterComposite format=%u size=%ux%u pixels=",
                                static_cast<unsigned>(colorDesc.Format), colorDesc.Width, colorDesc.Height);
                            for (int i = 0; i < 2; ++i) {
                                const auto* pixel = bytes + static_cast<size_t>(y) * mapped.RowPitch + static_cast<size_t>(xs[i]) * bytesPerPixel;
                                std::fprintf(stderr, "%s(%u,%u)=", i ? "/" : "", xs[i], y);
                                for (UINT b = 0; b < bytesPerPixel; ++b) std::fprintf(stderr, "%02X", pixel[b]);
                            }
                            const UINT apertureProbeY[] = {40u, 80u, 120u, 160u, 200u, 240u, 280u, 740u, 800u, 840u, 880u};
                            const UINT apertureProbeX = std::min(colorDesc.Width - 1u, colorDesc.Width / 2u + 102u);
                            std::fprintf(stderr, " apertureX=%u values=", apertureProbeX);
                            for (size_t probe = 0; probe < std::size(apertureProbeY); ++probe) {
                                const UINT probeY = std::min(colorDesc.Height - 1u, apertureProbeY[probe]);
                                const auto* pixel = bytes + static_cast<size_t>(probeY) * mapped.RowPitch + static_cast<size_t>(apertureProbeX) * bytesPerPixel;
                                std::fprintf(stderr, "%s%u:", probe ? "," : "", probeY);
                                for (UINT b = 0; b < bytesPerPixel; ++b) std::fprintf(stderr, "%02X", pixel[b]);
                            }
                            const UINT endpointX = std::min(colorDesc.Width - 1u, (colorDesc.Width * 31u + 32u) / 64u);
                            const UINT endpointY[] = {
                                std::min(colorDesc.Height - 1u, (colorDesc.Height * 5u + 18u) / 36u),
                                std::min(colorDesc.Height - 1u, (colorDesc.Height * 85u + 54u) / 108u)
                            };
                            std::fprintf(stderr, " endpointROI x=%u samples=", endpointX);
                            for (size_t probe = 0; probe < std::size(endpointY); ++probe) {
                                const auto* pixel = bytes + static_cast<size_t>(endpointY[probe]) * mapped.RowPitch +
                                    static_cast<size_t>(endpointX) * bytesPerPixel;
                                std::fprintf(stderr, "%s%u:", probe ? "," : "", endpointY[probe]);
                                for (UINT b = 0; b < bytesPerPixel; ++b) std::fprintf(stderr, "%02X", pixel[b]);
                            }
                            std::fprintf(stderr, "\n");
                            context->Unmap(staging.Get(), 0);
                        } else std::fprintf(stderr, "PortalColorProbe mapHr=0x%08X\n", static_cast<unsigned>(mapHr));
                    } else std::fprintf(stderr, "PortalColorProbe stagingHr=0x%08X samples=%u\n",
                        static_cast<unsigned>(createHr), colorDesc.SampleDesc.Count);
                }
            }
            if (portalIndices.size() >= 2 && !fullyCoincident) {
                Fullscreen(portalVs.Get(), portalOverlapPs.Get());
                context->PSSetConstantBuffers(0, 1, &portalCb);
                context->OMSetRenderTargets(1, &color, depth);
                context->OMSetDepthStencilState(portalOverlap.Get(), 12);
                context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
                context->Draw(3, 0);
            }
            context->OMSetRenderTargets(1, &color, depth);
            SetFrame(frame, light, shadows, clipPlane, aoReady);
            // portalIndices is ordered far-to-near: the non-front portal is
            // first, followed by the camera-side front portal. Unity restores
            // aperture depth in the same order, so the nearer plane remains
            // in pixels where the two apertures overlap.
            for (size_t k = 0; k < portalIndices.size(); ++k) {
                int slot = PortalSlot(draws[portalIndices[k]]);
                // Unity PortalApertureRendererFeature.cs:327-344 skips depth
                // restoration for the non-front portal when fully coincident.
                if (fullyCoincident && slot != frontSlot) continue;
                UINT ref = slot == 0 ? 4 : 8;
                const auto& d = draws[portalIndices[k]];
                BindMesh(d, false, nullptr);
                context->VSSetShader(vs.Get(), nullptr, 0);
                context->PSSetShader(nullptr, nullptr, 0);
                context->OMSetDepthStencilState(portalDepthRestore[slot].Get(), ref);
                context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
                context->DrawIndexed(MeshFor(d.mesh).indexCount, 0, 0);
                PortalNearCapGpu capGpu{};
                if (BuildPortalNearCapParams(d, capGpu, true)) {
                    context->UpdateSubresource(portalCapBuffer.Get(), 0, nullptr, &capGpu, 0, 0);
                    ID3D11Buffer* cb = portalCapBuffer.Get();
                    context->PSSetConstantBuffers(0, 1, &cb);
                    Fullscreen(portalVs.Get(), portalDepthFixPs.Get());
                    context->OMSetRenderTargets(1, &color, depth);
                    context->OMSetDepthStencilState(portalDepthRestore[slot].Get(), ref);
                    context->OMSetBlendState(noColor.Get(), nullptr, 0xffffffff);
                    context->Draw(3, 0);
                    SetFrame(frame, light, shadows, clipPlane, aoReady);
                }
            }
        };
        std::vector<int> batchOrder;
        batchOrder.reserve(batches.size());
        for (auto& entry : batches) batchOrder.push_back(entry.first);
        std::sort(batchOrder.begin(), batchOrder.end());
        for (int batchId : batchOrder) {
            if (frame.portalOverlapFlags & 0x80000000u) {
                std::fprintf(stderr, "PortalBatchProbe batch=%d count=%zu draws=", batchId, batches[batchId].size());
                for (size_t index : batches[batchId])
                    std::fprintf(stderr, "%s(slot%d,mesh%u,tex%u,flags%08X)", index == batches[batchId].front() ? "" : ",",
                        PortalSlot(draws[index]), draws[index].mesh, draws[index].material.baseTexture, draws[index].material.flags);
                std::fprintf(stderr, "\n");
            }
            runPairComposite(batches[batchId], batchId);
            if (frame.portalOverlapFlags & 0x80000000u) {
                char label[48]{};
                std::snprintf(label, sizeof(label), "afterBatch%d", batchId);
                LogPortalColorProbe(color, label);
            }
        }
        LogPortalColorProbe(color, "afterPortalPass");
    }
    void Fullscreen(ID3D11VertexShader* vertex, ID3D11PixelShader* pixel) {
        context->IASetInputLayout(nullptr); context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        context->VSSetShader(vertex, nullptr, 0); context->PSSetShader(pixel, nullptr, 0);
        context->RSSetState(raster[0][1][0].Get()); context->OMSetDepthStencilState(noDepth.Get(), 0);
    }
    EnvironmentMap MakeEnvironmentMap(UINT width, UINT height, UINT mips) {
        EnvironmentMap m;
        D3D11_TEXTURE2D_DESC d{}; d.Width = width; d.Height = height; d.MipLevels = mips; d.ArraySize = 1;
        d.Format = DXGI_FORMAT_R32G32B32A32_FLOAT; d.SampleDesc.Count = 1; d.Usage = D3D11_USAGE_DEFAULT;
        d.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        Check(device->CreateTexture2D(&d,nullptr,&m.texture),"Create environment map");
        Check(device->CreateShaderResourceView(m.texture.Get(),nullptr,&m.srv),"Create environment SRV");
        for (UINT i=0;i<mips;++i) {
            D3D11_RENDER_TARGET_VIEW_DESC v{}; v.Format = d.Format; v.ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2D;
            v.Texture2D.MipSlice = i;
            Check(device->CreateRenderTargetView(m.texture.Get(),&v,&m.rtvs[i]),"Create environment RTV");
        }
        return m;
    }
    void BuildEnvironment(uint32_t source) {
        auto diffuse = MakeEnvironmentMap(32,16,1);
        auto specular = MakeEnvironmentMap(256,128,EnvironmentMips);
        ID3D11ShaderResourceView* image = ImageView(source);
        ID3D11SamplerState* sampler = skySampler.Get();
        auto run = [&](EnvironmentMap& map, UINT w, UINT h, UINT level, ID3D11PixelShader* shader, float roughness) {
            Unbind(); ID3D11RenderTargetView* out = map.rtvs[level].Get();
            context->OMSetRenderTargets(1,&out,nullptr); Viewport(std::max(1u,w>>level),std::max(1u,h>>level));
            Fullscreen(postVs.Get(),shader); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
            EnvironmentBuildGpu g{}; g.roughness = roughness;
            context->UpdateSubresource(environmentBuildBuffer.Get(),0,nullptr,&g,0,0);
            ID3D11Buffer* cb = environmentBuildBuffer.Get(); context->PSSetConstantBuffers(0,1,&cb);
            context->PSSetShaderResources(0,1,&image); context->PSSetSamplers(0,1,&sampler); context->Draw(3,0);
        };
        run(diffuse,32,16,0,diffuseEnvPs.Get(),1);
        for (UINT i=0;i<EnvironmentMips;++i)
            run(specular,256,128,i,specularEnvPs.Get(),float(i)/float(EnvironmentMips-1));
        Unbind(); diffuseEnvironment = std::move(diffuse); specularEnvironment = std::move(specular);
    }
    void SkyPass(UINT width, UINT height, ID3D11RenderTargetView* color) {
        XMVECTOR det; XMMATRIX inverse = XMMatrixInverse(&det, Matrix(frame.viewProjection));
        if (std::abs(XMVectorGetX(det)) < 1e-10f) Fail("Skybox requires an invertible view-projection");
        SkyGpu g{}; g.inverseViewProjection = StoreMatrix(inverse); g.tint = sky.tint;
        g.exposure = sky.exposure; g.rotation = sky.rotationRadians;
        Unbind(); context->OMSetRenderTargets(1,&color,nullptr); Viewport(width,height);
        Fullscreen(postVs.Get(),skyPs.Get()); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
        context->UpdateSubresource(skyBuffer.Get(),0,nullptr,&g,0,0);
        ID3D11Buffer* cb = skyBuffer.Get(); context->PSSetConstantBuffers(0,1,&cb);
        ID3D11ShaderResourceView* texture = ImageView(sky.texture);
        ID3D11SamplerState* sampler = skySampler.Get();
        context->PSSetShaderResources(0,1,&texture); context->PSSetSamplers(0,1,&sampler);
        context->Draw(3,0); Unbind();
    }
    void BackgroundPass(UINT width,UINT height,ID3D11RenderTargetView* color) {
        if (!hasCameraBackground) return;
        const auto& s=cameraBackground;
        Unbind(); context->OMSetRenderTargets(1,&color,nullptr); Viewport(width,height);
        context->OMSetDepthStencilState(noDepth.Get(),0); context->OMSetBlendState(alphaBlend.Get(),nullptr,0xffffffff);
        context->RSSetState(raster[0][1][0].Get());
        context->IASetInputLayout(nullptr); context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        context->VSSetShader(spriteVs.Get(),nullptr,0); context->PSSetShader(spritePs.Get(),nullptr,0);
        ID3D11Buffer* cb=spriteBuffer.Get(); context->VSSetConstantBuffers(0,1,&cb); context->PSSetConstantBuffers(0,1,&cb);
        SpriteGpu g{}; g.rect=s.rect; g.uv=s.uv; g.color=s.color; g.textured=1;
        g.rotationRadians=s.rotationRadians; g.targetWidth=static_cast<float>(width);
        g.targetHeight=static_cast<float>(height); g.opacity={1,1,1,1};
        context->UpdateSubresource(spriteBuffer.Get(),0,nullptr,&g,0,0);
        ID3D11ShaderResourceView* texture=ImageView(s.texture); ID3D11SamplerState* sampler=clampSampler.Get();
        context->PSSetShaderResources(0,1,&texture); context->PSSetSamplers(0,1,&sampler); context->Draw(6,0);
        Unbind();
    }
    void DecalPass(Target& target, ID3D11RenderTargetView* color,bool reactive=false) {
        if (decals.empty()) return;
        XMVECTOR det; XMMATRIX inverse = XMMatrixInverse(&det, Matrix(frame.viewProjection));
        if (std::abs(XMVectorGetX(det)) < 1e-10f) Fail("Decals require an invertible view-projection matrix");
        LuoMat4 inv = StoreMatrix(inverse);
        Unbind(); context->OMSetRenderTargets(1, &color, nullptr); Viewport(target.width, target.height);
        Fullscreen(decalVs.Get(), reactive ? decalReactivePs.Get() : decalPs.Get());
        context->OMSetBlendState(reactive ? nullptr : alphaBlend.Get(), nullptr, 0xffffffff);
        ID3D11SamplerState* sampler = clampSampler.Get(); context->PSSetSamplers(0, 1, &sampler);
        ID3D11Buffer* cb = decalBuffer.Get(); context->PSSetConstantBuffers(0, 1, &cb);
        for (const auto& decal : decals) {
            XMVECTOR lo = XMVectorReplicate(FLT_MAX), hi = XMVectorReplicate(-FLT_MAX);
            XMMATRIX localToWorld = XMMatrixInverse(nullptr, Matrix(decal.worldToLocal));
            for (int i = 0; i < 8; ++i) {
                XMVECTOR p = XMVectorSet((i&1) ? .5f : -.5f, (i&2) ? .5f : -.5f, (i&4) ? .5f : -.5f, 1);
                p = XMVector3TransformCoord(p, localToWorld); lo = XMVectorMin(lo, p); hi = XMVectorMax(hi, p);
            }
            if (!FrustumVisible(StoreVector(lo), StoreVector(hi))) continue;
            DecalGpu g{}; g.inverseViewProjection = inv; g.worldToLocal = decal.worldToLocal;
            g.color = decal.color; g.hasTexture = decal.texture ? 1 : 0;
            context->UpdateSubresource(decalBuffer.Get(), 0, nullptr, &g, 0, 0);
            ID3D11ShaderResourceView* views[] = { target.depth.srv.Get(), ImageView(decal.texture) };
            context->PSSetShaderResources(0, 2, views); context->Draw(3, 0);
        }
        Unbind();
    }
    void AmbientPass(Target& target, const LuoMat4& light) {
        if (!aoEnabled) return;
        XMVECTOR det; XMMATRIX inverse = XMMatrixInverse(&det, Matrix(frame.viewProjection));
        if (std::abs(XMVectorGetX(det)) < 1e-10f) Fail("Ambient occlusion requires an invertible view-projection");
        if (normalBuffer.width != target.width || normalBuffer.height != target.height) {
            Unbind();
            auto normal = MakeColor(target.width,target.height,true); auto depth = MakeDepth(target.width,target.height,false);
            auto raw = MakeScalar(target.width,target.height); auto temp = MakeScalar(target.width,target.height);
            normalBuffer = std::move(normal); aoDepth = std::move(depth); aoRaw = std::move(raw); aoTemp = std::move(temp);
        }
        Unbind(); ID3D11RenderTargetView* normal = normalBuffer.rtv.Get();
        context->OMSetRenderTargets(1,&normal,aoDepth.dsv.Get()); Viewport(target.width,target.height);
        const float clear[4]{}; context->ClearRenderTargetView(normal,clear);
        context->ClearDepthStencilView(aoDepth.dsv.Get(),D3D11_CLEAR_DEPTH | D3D11_CLEAR_STENCIL,1,0);
        context->OMSetDepthStencilState(depthWrite.Get(),0); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
        SetFrame(frame,light,false,clipPlane);
        for (size_t i = 0; i < draws.size(); ++i)
            if (DrawIsVisible(i) && (!(draws[i].material.flags & Transparent) || (draws[i].material.flags & AlphaClip))) DrawMesh(draws[i],false,true);
        auto run = [&](ColorBuffer& output, ID3D11PixelShader* shader, ID3D11ShaderResourceView* source, float dx, float dy) {
            Unbind(); ID3D11RenderTargetView* rtv = output.rtv.Get();
            context->OMSetRenderTargets(1,&rtv,nullptr); Viewport(target.width,target.height);
            Fullscreen(postVs.Get(),shader); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
            AoGpu g{}; g.viewProjection = frame.viewProjection; g.inverseViewProjection = StoreMatrix(inverse);
            g.cameraPosition = frame.cameraPosition; g.radius = aoSettings.radius; g.intensity = aoSettings.intensity;
            g.bias = aoSettings.bias; g.samples = uint32_t(aoSettings.samples);
            g.texelX = 1.f/target.width; g.texelY = 1.f/target.height; g.directionX = dx; g.directionY = dy;
            context->UpdateSubresource(aoBuffer.Get(),0,nullptr,&g,0,0);
            ID3D11Buffer* cb = aoBuffer.Get(); context->PSSetConstantBuffers(0,1,&cb);
            ID3D11ShaderResourceView* views[] = { aoDepth.srv.Get(),normalBuffer.srv.Get(),source };
            context->PSSetShaderResources(0,3,views); context->Draw(3,0);
        };
        run(aoRaw,aoPs.Get(),nullptr,0,0);
        run(aoTemp,aoBlurPs.Get(),aoRaw.srv.Get(),1,0);
        run(aoRaw,aoBlurPs.Get(),aoTemp.srv.Get(),0,1);
        Unbind(); aoReady = true;
    }
    void ResolveDepth(Target& target) {
        Unbind(); context->OMSetRenderTargets(0,nullptr,target.depth.dsv.Get()); Viewport(target.width,target.height);
        Fullscreen(postVs.Get(),depthResolvePs.Get());
        context->OMSetDepthStencilState(depthAlways.Get(),0);
        ID3D11ShaderResourceView* depth = msDepth.srv.Get(); context->PSSetShaderResources(3,1,&depth);
        context->Draw(3,0); Unbind();
    }
    void PostPass(Target& target,TemporalHistory* temporal,Target& output) {
        const LuoPostSettings settings = postEnabled ? post : LuoPostSettings{0,0,1,0,0};
        // URP exposes the threshold in gamma space and filters in linear HDR.
        float threshold = settings.bloomThreshold;
        if (bloomFilter == 1) {
            double t = threshold;
            threshold = float(std::min(65472.0, t <= .04045 ? t/12.92 : std::pow((t+.055)/1.055, 2.4)));
        }
        auto run = [&](ColorBuffer* output, ID3D11RenderTargetView* final, UINT w, UINT h,
                       ID3D11PixelShader* shader, ID3D11ShaderResourceView* input,
                       ID3D11ShaderResourceView* bloom, float tx, float ty) {
            Unbind(); ID3D11RenderTargetView* rtv = output ? output->rtv.Get() : final;
            context->OMSetRenderTargets(1, &rtv, nullptr); Viewport(w,h);
            Fullscreen(postVs.Get(), shader); context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
            PostGpu g{ tx,ty,settings.exposure,settings.bloomIntensity,threshold,settings.vignette,settings.toneMapping,
                ditheringEnabled ? 1 : 0, (fxaaEnabled || smaaEnabled || taaEnabled || temporal) ? 1 : 0, (ditherFrame*17u)&63u, (ditherFrame*29u)&63u, bloomScatter };
            context->UpdateSubresource(postBuffer.Get(), 0, nullptr, &g, 0, 0);
            ID3D11Buffer* cb = postBuffer.Get(); context->PSSetConstantBuffers(0,1,&cb);
            ID3D11ShaderResourceView* views[] = { input, bloom, ditheringEnabled ? ditherNoise.Get() : nullptr };
            context->PSSetShaderResources(0,3,views);
            ID3D11SamplerState* sampler = clampSampler.Get(); context->PSSetSamplers(0,1,&sampler);
            context->Draw(3,0);
        };
        UINT hw = std::max(1u,target.width/2), hh = std::max(1u,target.height/2);
        UINT bw = std::max(1u,target.width/4), bh = std::max(1u,target.height/4);
        ID3D11ShaderResourceView* bloomResult = nullptr;
        if (settings.bloomIntensity > 0 && bloomFilter == 1) {
            // Match the default URP Gaussian pyramid: half resolution, at most six levels.
            int count = 1;
            for (UINT n=std::max(hw,hh); n>=8 && count<6; n>>=1) ++count;
            UINT w=hw, h=hh;
            for (int i=0; i<count; ++i) {
                if (urpBloomDown[i].width != w || urpBloomDown[i].height != h) {
                    Unbind();
                    urpBloomDown[i] = MakeColor(w,h,true);
                    urpBloomUp[i] = MakeColor(w,h,true);
                }
                w=std::max(1u,w/2); h=std::max(1u,h/2);
            }
            run(&urpBloomDown[0],nullptr,hw,hh,urpPrefilterPs.Get(),hdr.srv.Get(),nullptr,
                1.f/target.width,1.f/target.height);
            for (int i=1; i<count; ++i) {
                const auto& src=urpBloomDown[i-1];
                auto& tmp=urpBloomUp[i]; auto& dst=urpBloomDown[i];
                run(&tmp,nullptr,tmp.width,tmp.height,urpHorizontalPs.Get(),src.srv.Get(),nullptr,
                    1.f/src.width,1.f/src.height);
                run(&dst,nullptr,dst.width,dst.height,urpVerticalPs.Get(),tmp.srv.Get(),nullptr,
                    1.f/tmp.width,1.f/tmp.height);
            }
            for (int i=count-2; i>=0; --i) {
                auto& dst=urpBloomUp[i]; const auto& high=urpBloomDown[i];
                const auto& low=(i==count-2) ? urpBloomDown[i+1] : urpBloomUp[i+1];
                run(&dst,nullptr,dst.width,dst.height,urpUpsamplePs.Get(),high.srv.Get(),low.srv.Get(),
                    1.f/high.width,1.f/high.height);
            }
            bloomResult=(count==1 ? urpBloomDown[0] : urpBloomUp[0]).srv.Get();
        } else if (settings.bloomIntensity > 0) {
            if (bloomHalf.width != hw || bloomHalf.height != hh) {
                Unbind(); bloomHalf = MakeColor(hw,hh,true);
            }
            if (bloomA.width != bw || bloomA.height != bh) {
                Unbind(); bloomA = MakeColor(bw,bh,true); bloomB = MakeColor(bw,bh,true);
            }
            run(&bloomHalf,nullptr,hw,hh,downsamplePs.Get(),hdr.srv.Get(),nullptr,1.f/target.width,1.f/target.height);
            run(&bloomA,nullptr,bw,bh,downsamplePs.Get(),bloomHalf.srv.Get(),nullptr,1.f/hw,1.f/hh);
            run(&bloomB,nullptr,bw,bh,extractPs.Get(),bloomA.srv.Get(),nullptr,1.f/bw,1.f/bh);
            float aspect = float(target.width)/float(target.height);
            for (int i=0;i<2;++i) {
                float spread = (1.f + i*.5f) * 1.5f / 512.f;
                run(&bloomA,nullptr,bw,bh,blurVPs.Get(),bloomB.srv.Get(),nullptr,0,spread);
                run(&bloomB,nullptr,bw,bh,blurHPs.Get(),bloomA.srv.Get(),nullptr,spread/aspect,0);
            }
            bloomResult=bloomB.srv.Get();
        }
        if (fxaaEnabled && !temporal) {
            if (postColor.width != target.width || postColor.height != target.height) {
                Unbind(); postColor = MakeColor(target.width,target.height,true);
            }
            run(&postColor,nullptr,target.width,target.height,compositePs.Get(),hdr.srv.Get(),
                bloomResult,1.f/target.width,1.f/target.height);
            run(nullptr,target.color.rtv.Get(),target.width,target.height,fxaaPs.Get(),postColor.srv.Get(),
                nullptr,1.f/target.width,1.f/target.height);
        } else if (smaaEnabled && !temporal) {
            const UINT w=target.width, h=target.height;
            auto ensure=[&](ColorBuffer& b) {
                if (b.width!=w || b.height!=h) { Unbind(); b=MakeColor(w,h,true); }
            };
            ensure(postColor); ensure(smaaGamma); ensure(smaaEdges); ensure(smaaWeights);
            if (ditheringEnabled) ensure(smaaResult);
            run(&postColor,nullptr,w,h,compositePs.Get(),hdr.srv.Get(),bloomResult,1.f/w,1.f/h);
            auto srun=[&](ID3D11RenderTargetView* output, ID3D11PixelShader* shader,
                          std::array<ID3D11ShaderResourceView*,5> views, bool clear) {
                Unbind(); if(clear) { const float zero[4]{}; context->ClearRenderTargetView(output,zero); }
                context->OMSetRenderTargets(1,&output,nullptr); Viewport(w,h);
                Fullscreen(postVs.Get(),shader); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
                const float metrics[]={1.f/w,1.f/h,float(w),float(h)};
                context->UpdateSubresource(upscaleBuffer.Get(),0,nullptr,metrics,0,0);
                ID3D11Buffer* cb=upscaleBuffer.Get(); context->PSSetConstantBuffers(0,1,&cb);
                context->PSSetShaderResources(0,UINT(views.size()),views.data());
                ID3D11SamplerState* samplers[]={clampSampler.Get(),pointClampSampler.Get()};
                context->PSSetSamplers(0,2,samplers); context->Draw(3,0);
            };
            srun(smaaGamma.rtv.Get(),smaaGammaPs.Get(),{postColor.srv.Get(),nullptr,nullptr,nullptr,nullptr},false);
            srun(smaaEdges.rtv.Get(),smaaEdgesPs.Get(),{smaaGamma.srv.Get(),nullptr,nullptr,nullptr,nullptr},true);
            srun(smaaWeights.rtv.Get(),smaaWeightsPs.Get(),
                {nullptr,smaaEdges.srv.Get(),smaaArea.Get(),smaaSearch.Get(),nullptr},true);
            srun(ditheringEnabled ? smaaResult.rtv.Get() : target.color.rtv.Get(),smaaBlendPs.Get(),
                {postColor.srv.Get(),nullptr,nullptr,nullptr,smaaWeights.srv.Get()},false);
            if (ditheringEnabled)
                run(nullptr,target.color.rtv.Get(),w,h,ditherOnlyPs.Get(),smaaResult.srv.Get(),nullptr,1.f/w,1.f/h);
        } else if (temporal) {
            UINT w=target.width,h=target.height;
            if(postColor.width!=w || postColor.height!=h) { Unbind(); postColor=MakeColor(w,h,true); }
            run(&postColor,nullptr,w,h,compositePs.Get(),hdr.srv.Get(),bloomResult,1.f/w,1.f/h);
            XMVECTOR det; XMMATRIX inv=XMMatrixInverse(&det,Matrix(frame.viewProjection));
            if(std::abs(XMVectorGetX(det))<1e-10f) Fail("Temporal antialiasing requires an invertible projection");
            TemporalResolveGpu g{StoreMatrix(inv),temporal->previousViewProjection,1.f/w,1.f/h,
                temporal->valid ? 1.f : 0.f,.9f,(hasCameraBackground || temporal->skyRevision != skyRevision) ? 1.f : 0.f,
                sky.texture ? 1.f : 0.f,{0,0},
                {temporal->jitter[0],temporal->jitter[1],temporal->previousJitter[0],temporal->previousJitter[1]}};
            context->UpdateSubresource(temporalResolveBuffer.Get(),0,nullptr,&g,0,0);
            Unbind(); UINT next=1-temporal->read;
            ID3D11RenderTargetView* dst=temporal->color[next].rtv.Get();
            context->OMSetRenderTargets(1,&dst,nullptr); Viewport(temporal->outputWidth,temporal->outputHeight);
            bool upscale=temporal->outputWidth!=w || temporal->outputHeight!=h;
            Fullscreen(postVs.Get(),upscale ? temporalUpscalePs.Get() : temporalResolvePs.Get()); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
            ID3D11Buffer* cb=temporalResolveBuffer.Get(); context->PSSetConstantBuffers(0,1,&cb);
            ID3D11ShaderResourceView* views[]={postColor.srv.Get(),temporal->color[temporal->read].srv.Get(),
                temporal->motion.srv.Get(),temporal->depth[next].srv.Get(),temporal->depth[temporal->read].srv.Get()};
            context->PSSetShaderResources(0,5,views);
            ID3D11SamplerState* sampler=clampSampler.Get(); context->PSSetSamplers(0,1,&sampler); context->Draw(3,0);
            Target& destination=upscale ? output : target;
            run(nullptr,destination.color.rtv.Get(),temporal->outputWidth,temporal->outputHeight,
                ditheringEnabled ? ditherOnlyPs.Get() : upscalePs.Get(),
                temporal->color[next].srv.Get(),nullptr,1.f/temporal->outputWidth,1.f/temporal->outputHeight);
        } else {
            run(nullptr,target.color.rtv.Get(),target.width,target.height,compositePs.Get(),hdr.srv.Get(),
                bloomResult,1.f/target.width,1.f/target.height);
        }
        Unbind();
        if (ditheringEnabled) ++ditherFrame;
    }
    float ParticleDepth(LuoVec3 p) const {
        XMVECTOR clip=XMVector4Transform(XMVectorSet(p.x,p.y,p.z,1),Matrix(frame.viewProjection));
        float w=XMVectorGetW(clip);
        float z=std::abs(w)>1e-6f ? XMVectorGetZ(clip)/w : -FLT_MAX;
        if (!Finite(z)) Fail("Invalid particle depth");
        return z;
    }
    void ParticlePass(const std::vector<const QueuedParticle*>& group,bool reactive=false) {
        if (group.empty()) return;
        UINT count=static_cast<UINT>(group.size());
        if (particleCapacity<count) {
            UINT capacity=1;
            while (capacity<count) capacity*=2;
            D3D11_BUFFER_DESC desc{};
            desc.ByteWidth=capacity*sizeof(LuoParticle);
            desc.Usage=D3D11_USAGE_DYNAMIC; desc.BindFlags=D3D11_BIND_VERTEX_BUFFER;
            desc.CPUAccessFlags=D3D11_CPU_ACCESS_WRITE;
            ComPtr<ID3D11Buffer> buffer;
            Check(device->CreateBuffer(&desc,nullptr,&buffer),"Create particle instances");
            particleInstances=std::move(buffer); particleCapacity=capacity;
        }
        D3D11_MAPPED_SUBRESOURCE mapped{};
        Check(context->Map(particleInstances.Get(),0,D3D11_MAP_WRITE_DISCARD,0,&mapped),"Map particle instances");
        auto* dst=static_cast<LuoParticle*>(mapped.pData);
        for (UINT i=0;i<count;++i) dst[i]=group[i]->particle;
        context->Unmap(particleInstances.Get(),0);
        const auto& first=*group.front();
        ParticleGpu constants{};
        constants.viewProjection=frame.viewProjection; constants.right=first.right; constants.up=first.up;
        constants.textured=first.texture ? 1u : 0u; constants.blendMode=uint32_t(first.blend); constants.clip=clipPlane;
        XMVECTOR inverseDeterminant; XMMATRIX inverseViewProjection=XMMatrixInverse(&inverseDeterminant,Matrix(frame.viewProjection));
        if(std::abs(XMVectorGetX(inverseDeterminant))<1e-10f) Fail("Particle rendering requires an invertible projection");
        constants.inverseViewProjection=StoreMatrix(inverseViewProjection);
        context->UpdateSubresource(particleBuffer.Get(),0,nullptr,&constants,0,0);
        ID3D11Buffer* cb=particleBuffer.Get();
        // Keep the scene frame and material constants intact for subsequent transparent meshes.
        context->VSSetConstantBuffers(7,1,&cb); context->PSSetConstantBuffers(7,1,&cb);
        context->IASetInputLayout(particleLayout.Get());
        context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11Buffer* vb=particleInstances.Get(); UINT stride=sizeof(LuoParticle),offset=0;
        context->IASetVertexBuffers(0,1,&vb,&stride,&offset);
        context->IASetIndexBuffer(nullptr,DXGI_FORMAT_UNKNOWN,0);
        context->RSSetState(raster[0][1][0].Get());
        context->VSSetShader(particleVs.Get(),nullptr,0); context->PSSetShader(reactive ? particleReactivePs.Get() : particlePs.Get(),nullptr,0);
        ID3D11ShaderResourceView* texture=ImageView(first.texture);
        ID3D11SamplerState* sampler=clampSampler.Get();
        context->PSSetShaderResources(0,1,&texture); context->PSSetSamplers(0,1,&sampler);
        context->OMSetBlendState(reactive ? nullptr : first.blend==LUO_PARTICLE_ADDITIVE ? additiveBlend.Get() : alphaBlend.Get(),nullptr,0xffffffff);
        context->DrawInstanced(6,count,0,0);
    }
    void GpuParticlePass(const LuoGpuParticleDraw& draw,ID3D11ShaderResourceView* sceneDepth,
        ID3D11ShaderResourceView* sceneColor,UINT width,UINT height,const LuoMat4& light,bool shadows,bool reactive=false) {
        ParticleGpu constants{}; constants.viewProjection=frame.viewProjection;
        constants.right=draw.right; constants.up=draw.up; constants.textured=draw.texture ? 1u : 0u;
        constants.normalTextured=draw.normalTexture ? 1u : 0u;
        constants.blendMode=uint32_t(draw.blend);
        constants.lineTargetOffset=draw.lineTargetOffset; constants.outputMode=draw.output;
        constants.meshPrimitive=draw.meshPrimitive;
        constants.alphaClipThreshold=draw.alphaClipThreshold;
        constants.planarPrimitive=draw.planarPrimitive;
        constants.planarCropFactor=draw.planarCropFactor;
        constants.alphaAnimationTime=draw.alphaAnimationTime;
        constants.alphaAnimationDuration=draw.alphaAnimationDuration;
        constants.alphaAnimationPeriod=draw.alphaAnimationPeriod;
        constants.alphaAnimationCurveCount=draw.alphaAnimationCurveCount;
        constants.alphaAnimationFlags=draw.alphaAnimationFlags;
        constants.normalBendingFactor=draw.normalBendingFactor;
        for(UINT i=0;i<64;++i) constants.alphaAnimationLut[i]=draw.alphaAnimationLut[i];
        constants.outputColor[0]=draw.outputColor.x; constants.outputColor[1]=draw.outputColor.y;
        constants.outputColor[2]=draw.outputColor.z;
        constants.litOutput=draw.litOutput;
        constants.lightDirection[0]=frame.lightDirection.x; constants.lightDirection[1]=frame.lightDirection.y;
        constants.lightDirection[2]=frame.lightDirection.z;
        if(constants.lightDirection[0]==0 && constants.lightDirection[1]==0 && constants.lightDirection[2]==0)
            constants.lightDirection[1]=-1;
        constants.lightIntensity=frame.lightIntensity;
        constants.lightColor[0]=frame.lightColor.x; constants.lightColor[1]=frame.lightColor.y;
        constants.lightColor[2]=frame.lightColor.z;
        constants.shadowEnabled=shadows ? 1.f : 0.f;
        constants.receiveShadows=draw.receiveShadows;
        constants.particleSizeScale=draw.sizeScale;
        constants.subpixelAA=draw.subpixelAA;
        constants.lineScaleWithParticleSize=draw.lineScaleWithParticleSize;
        constants.lineCentered=draw.lineCentered;
        constants.cameraPosition=frame.cameraPosition;
        constants.environmentEnabled=environment.texture ? 1u : 0u;
        constants.shadowTexelSize=1.f/std::max(shadowSize,1u);
        constants.lightViewProjection=light;
        constants.ambient[0]=frame.ambient.x; constants.ambient[1]=frame.ambient.y;
        constants.ambient[2]=frame.ambient.z;
        constants.clip=clipPlane;
        constants.invScreenSize[0]=1.f/width; constants.invScreenSize[1]=1.f/height;
        XMVECTOR inverseDeterminant; XMMATRIX inverseViewProjection=XMMatrixInverse(&inverseDeterminant,Matrix(frame.viewProjection));
        if(std::abs(XMVectorGetX(inverseDeterminant))<1e-10f) Fail("Particle rendering requires an invertible projection");
        constants.inverseViewProjection=StoreMatrix(inverseViewProjection);
        context->UpdateSubresource(particleBuffer.Get(),0,nullptr,&constants,0,0);
        ID3D11Buffer* cb=particleBuffer.Get(); context->VSSetConstantBuffers(7,1,&cb);
        context->PSSetConstantBuffers(7,1,&cb);
        ID3D11ShaderResourceView* particleSrvs[6]={gpuParticleActiveSrv[1-gpuParticleCurrent].Get(),
            gpuParticlePoolSrv.Get(),nullptr,nullptr,nullptr,gpuParticleEmitterDefinitionsSrv.Get()};
        context->VSSetShaderResources(0,6,particleSrvs);
        context->IASetInputLayout(nullptr);
        context->IASetPrimitiveTopology(draw.output==2 ? D3D11_PRIMITIVE_TOPOLOGY_LINELIST :
            D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        ID3D11Buffer* noVertex=nullptr; UINT zero=0; context->IASetVertexBuffers(0,1,&noVertex,&zero,&zero);
        context->IASetIndexBuffer(nullptr,DXGI_FORMAT_UNKNOWN,0);
        context->RSSetState(raster[0][1][0].Get());
        context->VSSetShader(gpuParticleVs.Get(),nullptr,0);
        context->PSSetShader(reactive ? gpuParticleReactivePs.Get() : gpuParticlePs.Get(),nullptr,0);
        ID3D11ShaderResourceView* pixelSrvs[6]={ImageView(draw.texture),sceneDepth,ImageView(draw.normalTexture),
            ImageView(draw.noiseTexture),sceneColor,draw.receiveShadows && shadows ? shadow.srv.Get() : nullptr};
        ID3D11SamplerState* particleSamplers[3]={clampSampler.Get(),materialSampler.Get(),shadowSampler.Get()};
        context->PSSetShaderResources(0,6,pixelSrvs); context->PSSetSamplers(0,3,particleSamplers);
        ID3D11Buffer* lightingBuffers[2]={localLightsBuffer.Get(),environmentBuffer.Get()};
        context->PSSetConstantBuffers(2,2,lightingBuffers);
        ID3D11Buffer* ambientProbe=ambientProbeBuffer.Get(); context->PSSetConstantBuffers(5,1,&ambientProbe);
        ID3D11ShaderResourceView* environmentViews[2]={diffuseEnvironment.srv.Get(),specularEnvironment.srv.Get()};
        context->PSSetShaderResources(7,2,environmentViews);
        ID3D11SamplerState* environmentSampler=skySampler.Get(); context->PSSetSamplers(3,1,&environmentSampler);
        ID3D11BlendState* blend=nullptr;
        if(!reactive) {
            if(draw.blend==LUO_PARTICLE_ADDITIVE) blend=additiveBlend.Get();
            else if(draw.blend==LUO_PARTICLE_PREMULTIPLIED) blend=premultipliedBlend.Get();
            else if(draw.blend==LUO_PARTICLE_ALPHA) blend=alphaBlend.Get();
        }
        context->OMSetDepthStencilState(!reactive && draw.blend==LUO_PARTICLE_OPAQUE ? depthWrite.Get() : depthRead.Get(),0);
        context->OMSetBlendState(blend,nullptr,0xffffffff);
        context->DrawInstancedIndirect(gpuParticleDrawArgs.Get(),0);
        ID3D11ShaderResourceView* empty[6]{}; context->VSSetShaderResources(0,6,empty);
        context->PSSetShaderResources(0,6,empty);
        if(!reactive) context->OMSetDepthStencilState(depthRead.Get(),0);
    }
    void QueueSprite(const LuoScreenSprite* sprite, const LuoVec4* opacity, const LuoVec4* clip=nullptr, bool mipmapped=false) {
        Active();
        if (!sprite || !opacity) Fail("Null screen sprite or opacity");
        const auto& s=*sprite; const auto& a=*opacity;
        if (!Finite(s.rect) || !Finite(s.uv) || !Finite(s.color) || s.rect.z<=0 || s.rect.w<=0 ||
            !Finite(s.rect.x+s.rect.z) || !Finite(s.rect.y+s.rect.w) ||
            !Finite(s.uv.x+s.uv.z) || !Finite(s.uv.y+s.uv.w) || !Finite(s.rotationRadians) ||
            s.color.x<0 || s.color.y<0 || s.color.z<0 || s.color.w<0 || s.color.w>1 ||
            !Finite(a) || a.x<0 || a.x>1 || a.y<0 || a.y>1 || a.z<0 || a.z>1 || a.w<0 || a.w>1)
            Fail("Invalid screen sprite");
        CheckFeedback(s.texture);
        if (s.texture && !images.contains(s.texture) && !targets.contains(s.texture))
            Fail("Screen sprite requires an image texture or render target");
        if (clip && (!Finite(*clip) || clip->z<=0 || clip->w<=0 ||
            !Finite(clip->x+clip->z) || !Finite(clip->y+clip->w))) Fail("Invalid screen clip");
        sprites.push_back({s,a,clip ? *clip : LuoVec4{},clip!=nullptr,mipmapped});
    }
    void SpritePass(Target& target) {
        if (sprites.empty()) return;
        Unbind();
        ID3D11RenderTargetView* color=target.color.rtv.Get();
        context->OMSetRenderTargets(1,&color,nullptr); Viewport(target.width,target.height);
        context->OMSetDepthStencilState(noDepth.Get(),0);
        context->OMSetBlendState(alphaBlend.Get(),nullptr,0xffffffff);
        context->RSSetState(spriteScissorRaster.Get());
        D3D11_RECT full{0,0,static_cast<LONG>(target.width),static_cast<LONG>(target.height)};
        context->RSSetScissorRects(1,&full);
        bool scissored=false;
        // A pixel is included when its center lies inside the half-open clip.
        auto edge=[](double value, UINT extent) -> LONG {
            return static_cast<LONG>(std::ceil(std::clamp(value,0.0,1.0)*extent-0.5));
        };
        context->IASetInputLayout(nullptr); context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        context->VSSetShader(spriteVs.Get(),nullptr,0); context->PSSetShader(spritePs.Get(),nullptr,0);
        ID3D11Buffer* buffer=spriteBuffer.Get();
        context->VSSetConstantBuffers(0,1,&buffer); context->PSSetConstantBuffers(0,1,&buffer);
        ID3D11SamplerState* sampler=clampSampler.Get(); context->PSSetSamplers(0,1,&sampler);
        for (const auto& command : sprites) {
            if (command.clipped) {
                const auto& c=command.clip;
                D3D11_RECT rect{edge(c.x,target.width),edge(c.y,target.height),
                    edge(double(c.x)+c.z,target.width),edge(double(c.y)+c.w,target.height)};
                if (rect.right<=rect.left || rect.bottom<=rect.top) continue;
                context->RSSetScissorRects(1,&rect); scissored=true;
            } else if (scissored) {
                context->RSSetScissorRects(1,&full); scissored=false;
            }
            const auto& sprite=command.sprite;
            SpriteGpu data{}; data.rect=sprite.rect; data.uv=sprite.uv; data.color=sprite.color;
            data.rotationRadians=sprite.rotationRadians;
            data.targetWidth=static_cast<float>(target.width);
            data.targetHeight=static_cast<float>(target.height);
            data.opacity=command.opacity;
            data.textured=sprite.texture ? (command.mipmapped ? 3u : 1u) : 0u;
            context->UpdateSubresource(spriteBuffer.Get(),0,nullptr,&data,0,0);
            ID3D11ShaderResourceView* image=sprite.texture ? ImageView(sprite.texture) : nullptr;
            context->PSSetShaderResources(0,1,&image); context->Draw(6,0);
        }
        context->RSSetState(raster[0][1][0].Get());
        Unbind();
    }
    void UpscalePass(const Target& source, Target& output) {
        auto draw=[&](ID3D11RenderTargetView* dest,ID3D11PixelShader* shader,ID3D11ShaderResourceView* image) {
            Unbind(); context->OMSetRenderTargets(1,&dest,nullptr); Viewport(output.width,output.height);
            Fullscreen(postVs.Get(),shader); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
            ID3D11SamplerState* sampler=clampSampler.Get();
            context->PSSetShaderResources(0,1,&image); context->PSSetSamplers(0,1,&sampler);
            context->Draw(3,0);
        };
        if (upscaleMode==1) {
            if (fsrIntermediate.width!=output.width || fsrIntermediate.height!=output.height) {
                Unbind(); fsrIntermediate=MakeColor(output.width,output.height,true);
            }
            float sizes[4]={float(source.width),float(source.height),float(output.width),float(output.height)};
            context->UpdateSubresource(upscaleBuffer.Get(),0,nullptr,sizes,0,0);
            ID3D11Buffer* cb=upscaleBuffer.Get(); context->PSSetConstantBuffers(0,1,&cb);
            draw(fsrIntermediate.rtv.Get(),easuPs.Get(),source.color.srv.Get());
            draw(output.color.rtv.Get(),rcasPs.Get(),fsrIntermediate.srv.Get());
        } else draw(output.color.rtv.Get(),upscalePs.Get(),source.color.srv.Get());
        Unbind();
    }
    void Execute() {
        Target& output = TargetFor(frame.target);
        bool scaled = frame.target == 0 && renderPercent < 100;
        if (scaled) {
            UINT w=std::max(1u,(output.width*renderPercent+50)/100);
            UINT h=std::max(1u,(output.height*renderPercent+50)/100);
            if (scaledScene.width!=w || scaledScene.height!=h) {
                Unbind(); Target next; next.width=w; next.height=h;
                next.color=MakeColor(w,h,false); next.depth=MakeDepth(w,h,false);
                scaledScene=std::move(next);
            }
        }
        Target& target = scaled ? scaledScene : output;
        sceneWidth=target.width; sceneHeight=target.height;
        struct RestoreProjection {
            LuoFrame& frame; LuoMat4 original;
            ~RestoreProjection() { frame.viewProjection=original; }
        } restore{frame,frame.viewProjection};
        TemporalHistory* temporal=nullptr;
        bool temporalUpscale=upscaleMode==2 && frame.target==0;
        bool temporalActive=taaEnabled || temporalUpscale;
        if(temporalActive) {
            temporal=&EnsureTemporal(frame.target,target.width,target.height,temporalUpscale ? output.width : target.width,
                temporalUpscale ? output.height : target.height);
            const float* jitter=TemporalJitter[temporal->sequence%8];
            temporal->jitter[0]=jitter[0]/target.width; temporal->jitter[1]=jitter[1]/target.height;
            float x=2*jitter[0]/target.width, y=-2*jitter[1]/target.height;
            for(int row=0;row<4;++row) {
                frame.viewProjection.m[row*4]+=x*restore.original.m[row*4+3];
                frame.viewProjection.m[row*4+1]+=y*restore.original.m[row*4+3];
            }
            if(sampleCount>1 && (temporalMsMotion.width!=target.width || temporalMsMotion.height!=target.height
                                  || temporalMsSamples!=sampleCount)) {
                Unbind(); temporalMsMotion=MakeColor(target.width,target.height,true,sampleCount); temporalMsSamples=sampleCount;
            }
        }
        aoReady = false;
        BuildVisibility(frame.target, target.width, target.height);
        if (frame.target == 0 && (frame.portalOverlapFlags & 0x80000000u) &&
            std::getenv("LUO_PORTAL_OVERLAP_DIAGNOSTICS") != nullptr) {
            size_t fringeCandidates = 0;
            for (size_t i = 0; i < draws.size(); ++i) {
                const auto& d = draws[i];
                if (!(d.material.flags & PortalFringe)) continue;
                std::fprintf(stderr,
                    "PortalFringeVisibility index=%zu mesh=%u flags=0x%08X visible=%d pos=(%.5f,%.5f,%.5f)\n",
                    i, d.mesh, d.material.flags, DrawIsVisible(i) ? 1 : 0,
                    d.world.m[12], d.world.m[13], d.world.m[14]);
                ++fringeCandidates;
            }
            std::fprintf(stderr, "PortalFringeVisibility totalDraws=%zu candidates=%zu\n", draws.size(), fringeCandidates);
            size_t nearOpaqueDraws = 0;
            for (size_t i = 0; i < draws.size(); ++i) {
                const auto& d = draws[i];
                if (d.material.flags & (PortalFringe | ScreenTexture | Transparent)) continue;
                const float dx = d.world.m[12] - frame.cameraPosition.x;
                const float dy = d.world.m[13] - frame.cameraPosition.y;
                const float dz = d.world.m[14] - frame.cameraPosition.z;
                if (dx * dx + dy * dy + dz * dz > 16.f) continue;
                std::fprintf(stderr, "PortalNearOpaqueDraw index=%zu mesh=%u flags=0x%08X visible=%d pos=(%.5f,%.5f,%.5f)\n",
                    i, d.mesh, d.material.flags, DrawIsVisible(i) ? 1 : 0, d.world.m[12], d.world.m[13], d.world.m[14]);
                ++nearOpaqueDraws;
            }
            std::fprintf(stderr, "PortalNearOpaqueDraw total=%zu\n", nearOpaqueDraws);
        }
        bool shadows; LuoMat4 light = ShadowMatrix(shadows);
        if (shadows) ShadowPass(light);
        AmbientPass(target,light);
        Unbind();
        bool multisample = sampleCount > 1;
        bool sampleParticleSceneColor=false;
        for(UINT i=0;i<gpuParticleDrawCount;++i)
            sampleParticleSceneColor=sampleParticleSceneColor || gpuParticlePortalMaterials[gpuParticleDraws[i].emitterId];
        if ((postEnabled || fxaaEnabled || smaaEnabled || temporalActive || ditheringEnabled || multisample ||
             sampleParticleSceneColor) && (hdr.width != target.width || hdr.height != target.height))
            hdr = MakeColor(target.width,target.height,true);
        if(sampleParticleSceneColor &&
           (gpuParticleSceneCopy.width!=target.width || gpuParticleSceneCopy.height!=target.height))
            gpuParticleSceneCopy=MakeColor(target.width,target.height,true);
        if (multisample && (msColor.width != target.width || msColor.height != target.height || msSampleCount != sampleCount)) {
            auto color = MakeColor(target.width,target.height,true,sampleCount);
            auto depth = MakeDepth(target.width,target.height,false,sampleCount);
            msColor = std::move(color); msDepth = std::move(depth); msSampleCount = sampleCount;
        }
        ID3D11RenderTargetView* color = multisample ? msColor.rtv.Get() :
            (postEnabled || fxaaEnabled || smaaEnabled || temporalActive || ditheringEnabled || sampleParticleSceneColor)
                ? hdr.rtv.Get() : target.color.rtv.Get();
        ID3D11DepthStencilView* depth = multisample ? msDepth.dsv.Get() : target.depth.dsv.Get();
        context->OMSetRenderTargets(1,&color,depth); Viewport(target.width,target.height);
        const float clear[] = { frame.clearColor.x,frame.clearColor.y,frame.clearColor.z,frame.clearColor.w };
        context->ClearRenderTargetView(color,clear);
        context->ClearDepthStencilView(depth,D3D11_CLEAR_DEPTH | D3D11_CLEAR_STENCIL,1,0);
        if (sky.texture) {
            SkyPass(target.width,target.height,color);
            context->OMSetRenderTargets(1,&color,depth); Viewport(target.width,target.height);
        }
        if (hasCameraBackground) {
            BackgroundPass(target.width,target.height,color);
            context->OMSetRenderTargets(1,&color,depth); Viewport(target.width,target.height);
        }
        const auto& gbuffer=EnsureGBuffer(frame.target,target.width,target.height,sampleCount).buffers;
        ID3D11RenderTargetView* motionTarget=nullptr;
        const float zero[4]{};
        ID3D11RenderTargetView* outputs[5]={gbuffer[0].rtv.Get(),gbuffer[1].rtv.Get(),gbuffer[2].rtv.Get(),gbuffer[3].rtv.Get(),nullptr};
        for(int i=0;i<3;++i) context->ClearRenderTargetView(outputs[i],zero);
        if(multisample) {
            const float farDepth[4]={1,1,1,1}; context->ClearRenderTargetView(outputs[3],farDepth);
        } else outputs[3]=nullptr;
        if(temporal) {
            motionTarget=multisample ? temporalMsMotion.rtv.Get() : temporal->motion.rtv.Get();
            context->ClearRenderTargetView(motionTarget,zero); outputs[4]=motionTarget;
        }
        context->OMSetRenderTargets(temporal ? 5 : multisample ? 4 : 3,outputs,depth);
        context->OMSetDepthStencilState(depthWrite.Get(),0); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
        SetFrame(frame,light,shadows,clipPlane,aoReady);
        struct TransparentItem { const RenderDraw* mesh; const QueuedParticle* particle; const LuoGpuParticleDraw* gpu; float depth; int sortingOrder = 0; };
        std::vector<TransparentItem> transparent;
        transparent.reserve(draws.size()+particles.size()+gpuParticleDrawCount);
        for (size_t i = 0; i < draws.size(); ++i) {
            if (!DrawIsVisible(i)) continue;
            const auto& d = draws[i];
            if (d.material.flags & PortalFringe) {
                const int sortingOrder = (d.material.flags & PortalFringeRenderBeforePartner) ? -1 :
                    (d.material.flags & PortalFringeRenderAfterPartner) ? 1 : 0;
                transparent.push_back({&d,nullptr,nullptr,Distance(d),sortingOrder});
                continue;
            }
            // Main and recursive portal masks are submitted after the opaque pass.
            if (d.material.flags & ScreenTexture) continue;
            if ((d.material.flags & Transparent) && !(d.material.flags & AlphaClip)) transparent.push_back({&d,nullptr,nullptr,Distance(d)});
            else if(temporal) DrawTemporal(d,*temporal);
            else DrawGBuffer(d);
        }
        DeferredPass(gbuffers.at(frame.target),color,multisample ? msDepth : target.depth,target.width,target.height,multisample,light,shadows);
        if(temporal) CopyTemporalDepth(target,*temporal,multisample);
        else if(multisample && !decals.empty()) ResolveDepth(target);
        context->OMSetRenderTargets(1,&color,depth); Viewport(target.width,target.height);
        SetFrame(frame,light,shadows,clipPlane,aoReady);
        DecalPass(target,color);
        if (!decals.empty()) {
            context->OMSetRenderTargets(1,&color,depth); Viewport(target.width,target.height);
            SetFrame(frame,light,shadows,clipPlane,aoReady);
        }
        // Unity PortalApertureRendererFeature only composites the main camera.
        // Recursive RTs use the PortalMask material: it samples the child RT
        // with LEqual depth testing and does not write depth.
        if (frame.target == 0) PortalPass(color, depth, shadows, light);
        else {
            context->OMSetRenderTargets(1, &color, depth);
            context->OMSetDepthStencilState(depthWrite.Get(), 0);
            context->OMSetBlendState(nullptr, nullptr, 0xffffffff);
            SetFrame(frame,light,shadows,clipPlane,aoReady);
            for (size_t i = 0; i < draws.size(); ++i) {
                if (!DrawIsVisible(i) || !(draws[i].material.flags & ScreenTexture)) continue;
                if (draws[i].material.flags & PortalRecursiveMask) {
                    context->OMSetDepthStencilState(depthRead.Get(), 0);
                    DrawRecursivePortalMask(draws[i]);
                } else {
                    context->OMSetDepthStencilState(depthWrite.Get(), 0);
                    DrawMesh(draws[i], false, false, &draws[i].lightmap);
                }
            }
        }
        for (const auto& p : particles) transparent.push_back({nullptr,&p,nullptr,p.depth});
        for (UINT i=0;i<gpuParticleDrawCount;++i)
            transparent.push_back({nullptr,nullptr,&gpuParticleDraws[i],gpuParticleDraws[i].sortDepth});
        std::stable_sort(transparent.begin(),transparent.end(),[](const TransparentItem& a,const TransparentItem& b) {
            bool opaqueA=a.gpu && a.gpu->blend==LUO_PARTICLE_OPAQUE;
            bool opaqueB=b.gpu && b.gpu->blend==LUO_PARTICLE_OPAQUE;
            if(opaqueA!=opaqueB) return opaqueA;
            // Unity CommonTransparent orders sorting layer/order before its
            // back-to-front distance key. Portal.SetPortalEffectRenderOrder
            // lowers the earlier portal's sortingOrder, so the later portal
            // remains on top even if its plane is farther from the camera.
            if(a.sortingOrder!=b.sortingOrder) return a.sortingOrder<b.sortingOrder;
            if(a.depth!=b.depth) return a.depth>b.depth;
            return false;
        });
        if (frame.target == 0 && (frame.portalOverlapFlags & 0x80000000u)) {
            std::fprintf(stderr, "PortalTransparentOrder target=0 items=%zu fringes=", transparent.size());
            bool firstFringe = true;
            for (size_t i = 0; i < transparent.size(); ++i) {
                const auto& item = transparent[i];
                if (!item.mesh || !(item.mesh->material.flags & PortalFringe)) continue;
                std::fprintf(stderr, "%s%zu:slot%d:sort%d:depth%.6f",
                    firstFringe ? "" : ",", i, PortalSlot(*item.mesh), item.sortingOrder, item.depth);
                firstFringe = false;
            }
            std::fprintf(stderr, "\n");
        }
        context->OMSetDepthStencilState(depthRead.Get(),0);
        std::vector<const QueuedParticle*> group;
        auto flushParticles=[&] { if (!group.empty()) { ParticlePass(group); group.clear(); } };
        auto drawGpuGroup=[&](size_t first,bool reactive) {
            std::array<LuoGpuParticleDraw,32> batch{};
            UINT count=0; size_t next=first;
            const auto& head=*transparent[first].gpu;
            while(next<transparent.size() && transparent[next].gpu && count<batch.size()) {
                const auto& candidate=*transparent[next].gpu;
                if(((head.sortFlags&16u)!=0u && candidate.emitterId!=head.emitterId) ||
                   candidate.texture!=head.texture || candidate.noiseTexture!=head.noiseTexture ||
                   candidate.normalTexture!=head.normalTexture ||
                   candidate.blend!=head.blend || candidate.output!=head.output ||
                   candidate.meshPrimitive!=head.meshPrimitive || !SameParticleAxes(candidate.right,head.right) ||
                   candidate.planarPrimitive!=head.planarPrimitive ||
                   std::abs(candidate.planarCropFactor-head.planarCropFactor)>1e-6f ||
                   std::abs(candidate.normalBendingFactor-head.normalBendingFactor)>1e-6f ||
                   !SameParticleAxes(candidate.up,head.up) ||
                   std::abs(candidate.lineTargetOffset.x-head.lineTargetOffset.x)>1e-6f ||
                   std::abs(candidate.lineTargetOffset.y-head.lineTargetOffset.y)>1e-6f ||
                   std::abs(candidate.lineTargetOffset.z-head.lineTargetOffset.z)>1e-6f ||
                   std::abs(candidate.alphaClipThreshold-head.alphaClipThreshold)>1e-6f ||
                   std::abs(candidate.alphaAnimationTime-head.alphaAnimationTime)>1e-6f ||
                   std::abs(candidate.alphaAnimationDuration-head.alphaAnimationDuration)>1e-6f ||
                   std::abs(candidate.alphaAnimationPeriod-head.alphaAnimationPeriod)>1e-6f ||
                   candidate.alphaAnimationCurveCount!=head.alphaAnimationCurveCount ||
                   candidate.alphaAnimationFlags!=head.alphaAnimationFlags ||
                   candidate.sortFlags!=head.sortFlags ||
                   !SameParticleAxes(candidate.outputColor,head.outputColor) ||
                   candidate.litOutput!=head.litOutput ||
                   candidate.receiveShadows!=head.receiveShadows ||
                   std::abs(candidate.sizeScale-head.sizeScale)>1e-6f ||
                   candidate.subpixelAA!=head.subpixelAA ||
                   candidate.lineScaleWithParticleSize!=head.lineScaleWithParticleSize ||
                   candidate.lineCentered!=head.lineCentered ||
                   !std::equal(std::begin(candidate.alphaAnimationLut),std::end(candidate.alphaAnimationLut),
                       std::begin(head.alphaAnimationLut))) break;
                batch[count++]=candidate; ++next;
            }
            if ((frame.flags & LUO_FRAME_DISABLE_OCCLUSION_CULLING) == 0)
                CullGpuParticles(occlusionHistories.at(frame.target).hiz,batch.data(),count);
            ID3D11ShaderResourceView* sceneColor=nullptr;
            if(!reactive) {
                bool samplesScene=false;
                for(UINT i=0;i<count;++i) samplesScene=samplesScene || gpuParticlePortalMaterials[batch[i].emitterId];
                if(samplesScene) {
                    context->OMSetRenderTargets(0,nullptr,nullptr);
                    if(multisample) context->ResolveSubresource(gpuParticleSceneCopy.texture.Get(),0,
                        msColor.texture.Get(),0,DXGI_FORMAT_R16G16B16A16_FLOAT);
                    else context->CopyResource(gpuParticleSceneCopy.texture.Get(),hdr.texture.Get());
                    context->OMSetRenderTargets(1,&color,depth);
                    sceneColor=gpuParticleSceneCopy.srv.Get();
                }
            }
            GpuParticlePass(head,occlusionHistories.at(frame.target).depth.srv.Get(),sceneColor,
                target.width,target.height,light,shadows,reactive);
            return next;
        };
        for (size_t itemIndex=0;itemIndex<transparent.size();) {
            const auto& item=transparent[itemIndex];
            if (item.gpu) {
                flushParticles();
                itemIndex=drawGpuGroup(itemIndex,false);
            } else if (item.particle) {
                const auto& p=*item.particle;
                if (!group.empty()) {
                    const auto& first=*group.front();
                    if (first.texture!=p.texture || first.blend!=p.blend ||
                        !SameParticleAxes(first.right,p.right) || !SameParticleAxes(first.up,p.up)) flushParticles();
                }
                group.push_back(&p);
            } else {
                flushParticles();
                const auto* d=item.mesh;
                if (d->material.flags & PortalFringe) DrawPortalFringe(*d,color,depth,light,shadows);
                else {
                    context->OMSetBlendState((d->material.flags & LuoPreserveTransparentSpecular) ? premultipliedBlend.Get() : alphaBlend.Get(),nullptr,0xffffffff);
                    DrawMesh(*d,false,false,&d->lightmap,d->surface.kind ? &d->surface : nullptr);
                }
            }
            if(!item.gpu) ++itemIndex;
        }
        flushParticles();
        if(temporal) {
            if(!decals.empty()) DecalPass(target,motionTarget,true);
            Unbind(); context->OMSetRenderTargets(1,&motionTarget,depth); Viewport(target.width,target.height);
            context->OMSetDepthStencilState(depthRead.Get(),0); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
            SetFrame(frame,light,shadows,clipPlane,aoReady);
            auto flushReactive=[&] { if(!group.empty()) { ParticlePass(group,true); group.clear(); } };
            for(size_t itemIndex=0;itemIndex<transparent.size();) {
                const auto& item=transparent[itemIndex];
                if(item.particle) {
                    const auto& p=*item.particle;
                    if(!group.empty()) {
                        const auto& first=*group.front();
                        if(first.texture!=p.texture || first.blend!=p.blend
                           || !SameParticleAxes(first.right,p.right) || !SameParticleAxes(first.up,p.up)) flushReactive();
                    }
                    group.push_back(&p);
                } else if(item.gpu) {
                    flushReactive(); itemIndex=drawGpuGroup(itemIndex,true); continue;
                } else if(item.mesh->material.flags & PortalFringe) { flushReactive(); }
                else { flushReactive(); DrawReactive(*item.mesh); }
                ++itemIndex;
            }
            flushReactive();
            context->OMSetRenderTargets(1,&color,depth); context->OMSetDepthStencilState(depthRead.Get(),0);
            SetFrame(frame,light,shadows,clipPlane,aoReady);
        }
        if (!overlays.empty()) {
            context->ClearDepthStencilView(depth,D3D11_CLEAR_DEPTH,1,0);
            const auto identity = StoreMatrix(XMMatrixIdentity());
            for (const auto& o : overlays) {
                SetFrame(o.view,identity,false,{});
                bool blend = (o.draw.material.flags & Transparent) && !(o.draw.material.flags & AlphaClip);
                context->OMSetDepthStencilState(blend ? depthRead.Get() : depthWrite.Get(),0);
                context->OMSetBlendState(blend ? ((o.draw.material.flags & LuoPreserveTransparentSpecular) ? premultipliedBlend.Get() : alphaBlend.Get()) : nullptr,nullptr,0xffffffff);
                DrawMesh(o.draw,false);
            }
        }
        if(temporal && !overlays.empty()) {
            context->OMSetRenderTargets(1,&motionTarget,depth);
            context->OMSetDepthStencilState(depthRead.Get(),0); context->OMSetBlendState(nullptr,nullptr,0xffffffff);
            const auto identity=StoreMatrix(XMMatrixIdentity());
            for(const auto& o:overlays) { SetFrame(o.view,identity,false,{}); DrawReactive(o.draw); }
        }
        LogPortalColorProbe(color, "afterTransparent");
        Unbind();
        if(temporal && multisample)
            context->ResolveSubresource(temporal->motion.texture.Get(),0,temporalMsMotion.texture.Get(),0,DXGI_FORMAT_R16G16B16A16_FLOAT);
        if (multisample) context->ResolveSubresource(hdr.texture.Get(),0,msColor.texture.Get(),0,DXGI_FORMAT_R16G16B16A16_FLOAT);
        if (postEnabled || fxaaEnabled || smaaEnabled || temporalActive || ditheringEnabled || multisample ||
            sampleParticleSceneColor) PostPass(target,temporal,output);
        LogPortalColorProbe(output.color.rtv.Get(), "afterPost");
        if(temporal) {
            std::unordered_map<uint32_t,TemporalObject> current;
            for(size_t i=0;i<draws.size();++i) {
                const auto& d=draws[i];
                if(!DrawIsVisible(i) || !d.trackingId || ((d.material.flags&Transparent) && !(d.material.flags&AlphaClip))) continue;
                auto& mesh=MeshFor(d.mesh);
                current.emplace(d.trackingId,TemporalObject{d.world,d.mesh,mesh.pose});
            }
            temporal->objects=std::move(current); temporal->previousViewProjection=frame.viewProjection;
            temporal->skyRevision=skyRevision;
            temporal->read=1-temporal->read; temporal->valid=true; temporal->sequence=(temporal->sequence+1)%8;
            temporal->previousJitter[0]=temporal->jitter[0]; temporal->previousJitter[1]=temporal->jitter[1];
        }
        if (scaled && !temporalUpscale) UpscalePass(target,output);
        SpritePass(output);
        aoReady = false;
    }
    std::string frameError;
};
Renderer& Get(void* p) { if (!p) Fail("Null renderer"); return *static_cast<Renderer*>(p); }
} // namespace

extern "C" {
void* LUO_CALL LuoRendererCreate(void* hwnd, int32_t width, int32_t height, const wchar_t* shaderPath) {
    return Safe<void*>(nullptr,[&]() -> void* { return new Renderer(static_cast<HWND>(hwnd),width,height,shaderPath); });
}
void LUO_CALL LuoRendererDestroy(void* renderer) {
    Safe<int>(0,[&] { if (renderer) { auto& r = Get(renderer); r.Thread(); delete &r; } return 1; });
}
int32_t LUO_CALL LuoRendererResize(void* renderer, int32_t width, int32_t height) {
    return Safe<int32_t>(0,[&] { Get(renderer).Resize(width,height); return 1; });
}
uint32_t LUO_CALL LuoRendererCreateMesh(void* renderer, const LuoVertex* vertices, int32_t vertexCount,
                                        const uint32_t* indices, int32_t indexCount) {
    return Safe<uint32_t>(0,[&] { return Get(renderer).CreateMesh(vertices,vertexCount,indices,indexCount); });
}
uint32_t LUO_CALL LuoRendererCreateLightmappedMesh(void* renderer, const LuoLightmappedVertex* vertices,
    int32_t vertexCount, const uint32_t* indices, int32_t indexCount) {
    return Safe<uint32_t>(0,[&] { return Get(renderer).CreateLightmappedMesh(vertices,vertexCount,indices,indexCount); });
}
int32_t LUO_CALL LuoRendererDrawLightmapped(void* renderer, const LuoDraw* draw, const LuoLightmapBinding* lightmap) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Active(); if (!draw || !lightmap) Fail("Null lightmapped draw");
        r.Validate(*draw); r.ValidateLightmap(*draw,*lightmap);
        RenderDraw queued{}; static_cast<LuoDraw&>(queued) = *draw; queued.lightmap = *lightmap;
        r.draws.push_back(queued); return 1;
    });
}
uint32_t LUO_CALL LuoRendererCreateSkinnedMesh(void* renderer, const LuoSkinnedVertex* vertices,
    int32_t vertexCount, const uint32_t* indices, int32_t indexCount, int32_t boneCount) {
    return Safe<uint32_t>(0,[&] { return Get(renderer).CreateSkinnedMesh(vertices,vertexCount,indices,indexCount,boneCount); });
}
int32_t LUO_CALL LuoRendererSetSkinPose(void* renderer, uint32_t mesh, const LuoMat4* bones, int32_t boneCount) {
    return Safe<int32_t>(0,[&] { Get(renderer).SetSkinPose(mesh,bones,boneCount); return 1; });
}
void LUO_CALL LuoRendererDestroyMesh(void* renderer, uint32_t mesh) {
    Safe<int>(0,[&] { auto& r = Get(renderer); r.Idle(); if (!r.meshes.erase(mesh)) Fail("Unknown mesh handle"); return 1; });
}
uint32_t LUO_CALL LuoRendererCreateTexture(void* renderer, int32_t width, int32_t height,
                                           const uint8_t* rgba, int32_t srgb) {
    return Safe<uint32_t>(0,[&] {
        return Get(renderer).CreateImage(width,height,rgba,srgb ? DXGI_FORMAT_R8G8B8A8_UNORM_SRGB : DXGI_FORMAT_R8G8B8A8_UNORM,4);
    });
}
uint32_t LUO_CALL LuoRendererCreateMutableTexture(void* renderer,int32_t width,int32_t height,const uint8_t* rgba,int32_t srgb) {
    return Safe<uint32_t>(0,[&] {
        if (srgb!=0 && srgb!=1) Fail("Invalid mutable texture color space");
        return Get(renderer).CreateImage(width,height,rgba,srgb ? DXGI_FORMAT_R8G8B8A8_UNORM_SRGB : DXGI_FORMAT_R8G8B8A8_UNORM,4,true);
    });
}
int32_t LUO_CALL LuoRendererUpdateMutableTexture(void* renderer,uint32_t texture,const uint8_t* rgba,size_t capacity) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle(); auto it=r.images.find(texture);
        if (it==r.images.end() || !it->second.mutableTexture || !rgba) Fail("Invalid mutable texture");
        auto& image=it->second; size_t required=size_t(image.width)*image.height*4;
        if (capacity<required) Fail("Mutable texture buffer is too small");
        r.Unbind(); r.context->UpdateSubresource(image.mutableTexture.Get(),0,nullptr,rgba,image.width*4,0); return 1;
    });
}
int32_t LUO_CALL LuoRendererSetCameraBackground(void* renderer,const LuoScreenSprite* background) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (!background) { r.hasCameraBackground=false; r.cameraBackground={}; return 1; }
        const auto& b=*background;
        if (!b.texture || !Finite(b.rect) || !Finite(b.uv) || !Finite(b.color) ||
            b.rect.z<=0 || b.rect.w<=0 || !Finite(b.rect.x+b.rect.z) || !Finite(b.rect.y+b.rect.w) ||
            !Finite(b.uv.x+b.uv.z) || !Finite(b.uv.y+b.uv.w) || b.color.x<0 || b.color.y<0 ||
            b.color.z<0 || b.color.w<0 || b.color.w>1) Fail("Invalid camera background");
        r.ImageView(b.texture); r.cameraBackground=b; r.hasCameraBackground=true; return 1;
    });
}
uint32_t LUO_CALL LuoRendererCreateExrTexture(void* renderer, const wchar_t* path) {
    return Safe<uint32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle(); auto image = ReadExr(path);
        return r.CreateImage(image.width,image.height,image.rgba.data(),DXGI_FORMAT_R32G32B32A32_FLOAT,16);
    });
}
uint32_t LUO_CALL LuoRendererCreateHdrTexture(void* renderer, int32_t width, int32_t height, const float* rgba) {
    return Safe<uint32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle();
        if (!SizeOk(width,height) || !rgba) Fail("Invalid HDR texture data");
        const size_t count = size_t(width) * size_t(height) * 4;
        for (size_t i=0;i<count;++i) if (!Finite(rgba[i]) || rgba[i] < 0) Fail("Invalid HDR texture value");
        return r.CreateImage(width,height,rgba,DXGI_FORMAT_R32G32B32A32_FLOAT,16);
    });
}
void LUO_CALL LuoRendererDestroyTexture(void* renderer, uint32_t texture) {
    Safe<int>(0,[&] { auto& r = Get(renderer); r.Idle(); if (!r.images.erase(texture)) Fail("Unknown texture handle"); if (r.sky.texture == texture) { r.sky = {}; ++r.skyRevision; }
        if (r.hasCameraBackground && r.cameraBackground.texture==texture) { r.hasCameraBackground=false; r.cameraBackground={}; }
        if (r.environment.texture == texture) {
            r.Unbind(); r.environment = {}; r.diffuseEnvironment = {}; r.specularEnvironment = {};
        }
        return 1; });
}
uint32_t LUO_CALL LuoRendererCreateTarget(void* renderer, int32_t width, int32_t height) {
    return Safe<uint32_t>(0,[&] { return Get(renderer).CreateTarget(width,height); });
}
int32_t LUO_CALL LuoRendererCopyTarget(void* renderer, uint32_t source, uint32_t destination) {
    return Safe<int32_t>(0, [&] { Get(renderer).CopyTarget(source, destination); return 1; });
}
void LUO_CALL LuoRendererDestroyTarget(void* renderer, uint32_t target) {
    Safe<int>(0,[&] { auto& r = Get(renderer); r.Idle(); if (!r.targets.erase(target)) Fail("Unknown target handle"); r.temporalHistories.erase(target); r.gbuffers.erase(target); r.occlusionHistories.erase(target);
        if (r.hasCameraBackground && r.cameraBackground.texture==target) { r.hasCameraBackground=false; r.cameraBackground={}; } return 1; });
}
int32_t LUO_CALL LuoRendererBegin(void* renderer, const LuoFrame* frame) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle();
        if (!frame || !ValidFrame(*frame)) Fail("Invalid frame");
        r.TargetFor(frame->target);
        if (r.hasCameraBackground && r.cameraBackground.texture==frame->target) Fail("Cannot sample the current background target");
        // A view rendered without TAA cannot reuse its old temporal frame.
        if(!r.taaEnabled && !(r.upscaleMode==2 && frame->target==0)) r.temporalHistories.erase(frame->target);
        r.frame = *frame; r.trackedIds.clear(); r.draws.clear(); r.decals.clear(); r.overlays.clear(); r.sprites.clear(); r.particles.clear(); r.gpuParticleDrawCount=0;
        r.frameError.clear(); r.feedbackRejected = false; r.active = true; return 1;
    });
}
int32_t LUO_CALL LuoRendererDrawScreenSprite(void* renderer, const LuoScreenSprite* sprite) {
    return Safe<int32_t>(0,[&] { LuoVec4 opacity{1,1,1,1}; Get(renderer).QueueSprite(sprite,&opacity); return 1; });
}
int32_t LUO_CALL LuoRendererDrawScreenSpriteGradient(void* renderer, const LuoScreenSprite* sprite, const LuoVec4* opacity) {
    return Safe<int32_t>(0,[&] { Get(renderer).QueueSprite(sprite,opacity); return 1; });
}
int32_t LUO_CALL LuoRendererDrawScreenSpriteClipped(void* renderer, const LuoScreenSprite* sprite,
    const LuoVec4* opacity, const LuoVec4* clip) {
    return Safe<int32_t>(0,[&] {
        if (!clip) Fail("Null screen clip");
        Get(renderer).QueueSprite(sprite,opacity,clip); return 1;
    });
}
int32_t LUO_CALL LuoRendererDrawScreenSpriteMipmapped(void* renderer, const LuoScreenSprite* sprite,
    const LuoVec4* opacity, const LuoVec4* clip, int32_t clipped) {
    return Safe<int32_t>(0,[&] {
        if ((clipped!=0 && clipped!=1) || (clipped && !clip)) Fail("Invalid screen clip flag");
        Get(renderer).QueueSprite(sprite,opacity,clipped ? clip : nullptr,true); return 1;
    });
}
int32_t LUO_CALL LuoRendererDrawParticles(void* renderer,const LuoParticle* particles,
    int32_t count,uint32_t texture,LuoVec3 right,LuoVec3 up,int32_t blend) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Active();
        if (count<0 || count>LUO_MAX_PARTICLES_PER_VIEW ||
            size_t(count)>size_t(LUO_MAX_PARTICLES_PER_VIEW)-r.particles.size() ||
            (count && !particles) || (blend!=LUO_PARTICLE_ALPHA && blend!=LUO_PARTICLE_ADDITIVE))
            Fail("Invalid particle batch");
        if (!count) return 1;
        if (!Finite(right) || !Finite(up)) Fail("Invalid particle axes");
        auto length=[](LuoVec3 v) { return v.x*v.x+v.y*v.y+v.z*v.z; };
        float dot=right.x*up.x+right.y*up.y+right.z*up.z;
        if (std::abs(length(right)-1)>.001f || std::abs(length(up)-1)>.001f || std::abs(dot)>.001f)
            Fail("Particle axes must be orthonormal");
        r.CheckFeedback(texture,"Cannot sample the current particle target");
        r.ImageView(texture);
        std::vector<QueuedParticle> next; next.reserve(count);
        for (int32_t i=0;i<count;++i) {
            const auto& p=particles[i];
            if (!Finite(p.position) || !Finite(p.rotation) || !Finite(p.sizeX) || !Finite(p.sizeY) ||
                p.sizeX<=0 || p.sizeY<=0 || !Finite(p.color) || !Finite(p.uv) ||
                p.color.x<0 || p.color.y<0 || p.color.z<0 || p.color.w<0 || p.color.w>1 ||
                (texture && (p.uv.z==0 || p.uv.w==0))) Fail("Invalid particle");
            if (!r.ParticleInView(p)) continue;
            next.push_back({p,right,up,texture,blend,r.ParticleDepth(p.position)});
        }
        r.particles.insert(r.particles.end(),next.begin(),next.end()); return 1;
    });
}
int32_t LUO_CALL LuoRendererEmitGpuParticles(void* renderer,const LuoGpuParticleEmitRequest* requests,int32_t count) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if(count<0 || (count && !requests) ||
           size_t(count)>LUO_MAX_GPU_PARTICLE_EMIT_REQUESTS-r.gpuEmitRequestCount)
            Fail("Invalid GPU particle emit requests");
        for(int32_t i=0;i<count;++i) {
            const auto& p=requests[i];
            if(!Finite(p.position) || !Finite(p.size) || p.size<=0 || !Finite(p.velocity) ||
               !Finite(p.lifetime) || p.lifetime<=0 || !Finite(p.color) ||
               p.color.x<0 || p.color.y<0 || p.color.z<0 || p.color.x>65504 || p.color.y>65504 ||
               p.color.z>65504 || p.color.w<0 || p.color.w>1 || !Finite(p.sizeY) || p.sizeY<=0 || p.sizeY>65504 ||
               !Finite(p.rotation) || !Finite(p.angularSpeed) || !p.count || p.count>LUO_MAX_GPU_PARTICLES ||
               p.emitterId>=LUO_MAX_GPU_PARTICLE_EMITTERS || !Finite(p.shapeRotation.x) ||
               !Finite(p.shapeRotation.y) || !Finite(p.shapeRotation.z) || !Finite(p.shapeRotation.w) ||
               std::abs(p.shapeRotation.x*p.shapeRotation.x+p.shapeRotation.y*p.shapeRotation.y+
                   p.shapeRotation.z*p.shapeRotation.z+p.shapeRotation.w*p.shapeRotation.w-1)>0.001f)
                Fail("Invalid GPU particle emit request");
            r.gpuEmitRequests[r.gpuEmitRequestCount++]=p;
        }
        return 1;
    });
}
int32_t LUO_CALL LuoRendererGpuParticleStep(void* renderer,float deltaTime,LuoVec3 gravity,float drag) {
    return Safe<int32_t>(0,[&] { Get(renderer).StepGpuParticles(deltaTime,gravity,drag); return 1; });
}
int32_t LUO_CALL LuoRendererConfigureGpuParticleEmitter(void* renderer,uint32_t emitterId,
    const LuoGpuParticleEmitterDefinition* definition) {
    return Safe<int32_t>(0,[&] {
        if(!definition) Fail("Null GPU particle emitter definition");
        Get(renderer).ConfigureGpuParticleEmitter(emitterId,*definition); return 1;
    });
}
int32_t LUO_CALL LuoRendererDrawGpuParticles(void* renderer,const LuoGpuParticleDraw* draw) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Active();
        if(!draw || r.gpuParticleDrawCount>=r.gpuParticleDraws.size() ||
           draw->blend<LUO_PARTICLE_ALPHA || draw->blend>LUO_PARTICLE_OPAQUE || draw->output>3 ||
           draw->meshPrimitive>1 || !Finite(draw->lineTargetOffset) ||
           draw->planarPrimitive>2 || draw->subpixelAA>1 || draw->lineScaleWithParticleSize>1 ||
           draw->lineCentered>1 || !Finite(draw->planarCropFactor) ||
           draw->planarCropFactor<0 || draw->planarCropFactor>1 ||
           !Finite(draw->normalBendingFactor) || draw->normalBendingFactor<0 || draw->normalBendingFactor>1 ||
           !Finite(draw->alphaClipThreshold) || draw->alphaClipThreshold<0 || draw->alphaClipThreshold>1 ||
           draw->alphaAnimationCurveCount>64 || draw->alphaAnimationFlags>3 ||
           (draw->sortFlags&~31u)!=0 ||
           ((draw->sortFlags&1u)!=0 && ((draw->sortFlags>>1)&3u)==3u) ||
           !Finite(draw->alphaAnimationTime) || !Finite(draw->alphaAnimationDuration) || draw->alphaAnimationDuration<0 ||
           !Finite(draw->alphaAnimationPeriod) || draw->alphaAnimationPeriod<0 ||
           !Finite(draw->outputColor) || draw->litOutput>1 || draw->receiveShadows>1 ||
           !Finite(draw->sizeScale) || draw->sizeScale<=0 ||
           (draw->alphaAnimationCurveCount>0 && draw->alphaAnimationDuration<=0) ||
           !Finite(draw->sortDepth) || !Finite(draw->right) || !Finite(draw->up) ||
           draw->emitterId>=LUO_MAX_GPU_PARTICLE_EMITTERS)
            Fail("Invalid GPU particle draw");
        for(uint32_t i=0;i<draw->alphaAnimationCurveCount;++i)
            if(!Finite(draw->alphaAnimationLut[i])) Fail("Invalid GPU particle output animation LUT");
        if(r.gpuParticlePortalMaterials[draw->emitterId] && !draw->noiseTexture)
            Fail("Portal distortion material requires a noise texture");
        auto length=[](LuoVec3 v) { return v.x*v.x+v.y*v.y+v.z*v.z; };
        float dot=draw->right.x*draw->up.x+draw->right.y*draw->up.y+draw->right.z*draw->up.z;
        if(std::abs(length(draw->right)-1)>.001f || std::abs(length(draw->up)-1)>.001f || std::abs(dot)>.001f)
            Fail("GPU particle axes must be orthonormal");
        r.CheckFeedback(draw->texture,"Cannot sample the current GPU particle target");
        r.CheckFeedback(draw->noiseTexture,"Cannot sample the current GPU particle target");
        r.CheckFeedback(draw->normalTexture,"Cannot sample the current GPU particle target");
        r.ImageView(draw->texture);
        r.ImageView(draw->noiseTexture);
        r.ImageView(draw->normalTexture);
        r.gpuParticleDraws[r.gpuParticleDrawCount++]=*draw; return 1;
    });
}
int32_t LUO_CALL LuoRendererDraw(void* renderer, const LuoDraw* draw) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Active(); if (!draw) Fail("Null draw");
        r.Validate(*draw); RenderDraw queued{}; static_cast<LuoDraw&>(queued) = *draw;
        r.draws.push_back(queued); return 1;
    });
}
int32_t LUO_CALL LuoRendererDrawTracked(void* renderer,const LuoDraw* draw,uint32_t id,
    const LuoLightmapBinding* lightmap,const LuoSurfaceEffect* surface) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Active();
        if(!id || r.trackedIds.contains(id) || (lightmap && surface)) Fail("Invalid temporal draw identity");
        int result=surface ? LuoRendererDrawSurfaceEffect(renderer,draw,surface) :
            lightmap ? LuoRendererDrawLightmapped(renderer,draw,lightmap) : LuoRendererDraw(renderer,draw);
        if(!result) return 0;
        r.trackedIds.insert(id); r.draws.back().trackingId=id; return 1;
    });
}
int32_t LUO_CALL LuoRendererResetTemporalHistory(void* renderer,uint32_t target) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle(); r.TargetFor(target); r.temporalHistories.erase(target); return 1;
    });
}
int32_t LUO_CALL LuoRendererDrawSurfaceEffect(void* renderer, const LuoDraw* draw, const LuoSurfaceEffect* effect) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Active();
        if (!draw || !effect || !Finite(effect->uvScaleOffset) || !Finite(effect->timeSeconds) ||
            effect->timeSeconds<0 || (effect->kind!=LUO_SURFACE_DISTORT && effect->kind!=LUO_SURFACE_GLITCH))
            Fail("Invalid surface effect");
        if (draw->material.flags & (ScreenTexture | LuoPreserveTransparentSpecular)) Fail("Surface effects require mesh UVs and straight alpha");
        r.Validate(*draw);
        RenderDraw queued{}; static_cast<LuoDraw&>(queued)=*draw;
        queued.material.flags=(queued.material.flags | Transparent | DoubleSided | LUO_RENDER_UNLIT | LUO_RENDER_NO_SHADOW) & ~AlphaClip;
        queued.surface=*effect; r.draws.push_back(queued); return 1;
    });
}
void LUO_CALL LuoRendererEnd(void* renderer) {
    Safe<int>(0,[&] {
        auto& r = Get(renderer); r.Active(); r.active = false;
        if (r.feedbackRejected) { r.feedbackRejected = false; return 1; }
        try { r.Execute(); }
        catch (const std::exception& e) { r.frameError = e.what(); r.temporalHistories.clear(); r.Unbind(); throw; }
        catch (...) { r.frameError = "Unknown frame error"; r.Unbind(); throw; }
        return 1;
    });
}
int32_t LUO_CALL LuoRendererReadMainPixels(void* renderer, uint8_t* rgba, size_t capacity) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (!r.frameError.empty()) Fail(r.frameError);
        auto& target=r.TargetFor(0);
        const size_t row=size_t(target.width)*4, required=row*target.height;
        if (!rgba || capacity<required) Fail("Main view readback buffer is too small");
        D3D11_TEXTURE2D_DESC desc{};
        target.color.texture->GetDesc(&desc);
        if (desc.Format!=DXGI_FORMAT_R8G8B8A8_UNORM || desc.SampleDesc.Count!=1)
            Fail("Main view readback requires an RGBA8 single-sample target");
        desc.Usage=D3D11_USAGE_STAGING; desc.BindFlags=0;
        desc.CPUAccessFlags=D3D11_CPU_ACCESS_READ; desc.MiscFlags=0;
        ComPtr<ID3D11Texture2D> staging;
        Check(r.device->CreateTexture2D(&desc,nullptr,&staging),"Create main view readback");
        r.Unbind();
        r.context->CopyResource(staging.Get(),target.color.texture.Get());
        D3D11_MAPPED_SUBRESOURCE mapped{};
        Check(r.context->Map(staging.Get(),0,D3D11_MAP_READ,0,&mapped),"Map main view readback");
        for (UINT y=0;y<target.height;++y)
            std::memcpy(rgba+size_t(y)*row,static_cast<const uint8_t*>(mapped.pData)+size_t(y)*mapped.RowPitch,row);
        r.context->Unmap(staging.Get(),0);
        return 1;
    });
}
int32_t LUO_CALL LuoRendererPresent(void* renderer, int32_t vsync) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle(); if (!r.frameError.empty()) Fail(r.frameError);
        Check(r.swap->Present(vsync ? 1 : 0,0),"Present"); return 1;
    });
}
int32_t LUO_CALL LuoRendererSetEnvironmentLighting(void* renderer, const LuoEnvironmentSettings* settings) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle();
        if (!settings) {
            r.Unbind(); r.environment = {}; r.diffuseEnvironment = {}; r.specularEnvironment = {}; return 1;
        }
        const auto& s = *settings;
        if (!s.texture || !r.images.contains(s.texture) || !Finite(s.rotationRadians) || !Finite(s.intensity) ||
            s.intensity < 0 || !Finite(s.tint) || s.tint.x < 0 || s.tint.y < 0 || s.tint.z < 0)
            Fail("Invalid environment lighting settings");
        if (r.environment.texture != s.texture) r.BuildEnvironment(s.texture);
        r.environment = s;
        r.environment.rotationRadians = float(std::remainder(double(s.rotationRadians),2.0*double(XM_PI)));
        return 1;
    });
}
int32_t LUO_CALL LuoRendererSetSkybox(void* renderer, const LuoSkyboxSettings* settings) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle();
        if (!settings) { if (r.sky.texture) { r.sky = {}; ++r.skyRevision; } return 1; }
        const auto& s = *settings;
        if (!s.texture || !r.images.contains(s.texture) || !Finite(s.rotationRadians) ||
            !Finite(s.exposure) || std::abs(s.exposure) > 20 || !Finite(s.tint) ||
            s.tint.x < 0 || s.tint.y < 0 || s.tint.z < 0) Fail("Invalid skybox settings");
        float rotation = float(std::remainder(double(s.rotationRadians), 2.0 * double(XM_PI)));
        if (r.sky.texture != s.texture || r.sky.rotationRadians != rotation || r.sky.exposure != s.exposure ||
            r.sky.tint.x != s.tint.x || r.sky.tint.y != s.tint.y || r.sky.tint.z != s.tint.z) ++r.skyRevision;
        r.sky = s; r.sky.rotationRadians = rotation;
        return 1;
    });
}
int32_t LUO_CALL LuoRendererSetAmbientProbe(void* renderer, const LuoVec3* coefficients, int32_t count) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle();
        if (!coefficients && count == 0) { r.ambientProbe = {}; return 1; }
        if (!coefficients || count != 9) Fail("Ambient probe requires nine RGB coefficients");
        AmbientProbeGpu probe{}; probe.enabled = 1;
        for (int i = 0; i < 9; ++i) {
            if (!Finite(coefficients[i])) Fail("Invalid ambient probe coefficient");
            const auto& c = coefficients[i];
            probe.coefficients[i] = {c.x,c.y,c.z,0};
        }
        r.ambientProbe = probe; return 1;
    });
}
int32_t LUO_CALL LuoRendererSetLocalLights(void* renderer, const LuoLocalLight* lights, int32_t count) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle();
        if (count < 0 || count > MaxLocalLights || (count && !lights)) Fail("Invalid local light count");
        LocalLightsGpu next{};
        for (int i = 0; i < count; ++i) {
            LuoLocalLight l = lights[i];
            if (!Finite(l.position) || !Finite(l.range) || l.range <= 0 || !Finite(l.color) ||
                l.color.x < 0 || l.color.y < 0 || l.color.z < 0 || !Finite(l.intensity) || l.intensity < 0 ||
                !Finite(l.direction) || !Finite(l.cosOuter) || !Finite(l.cosInner) || (l.type != 0 && l.type != 1))
                Fail("Invalid local light");
            if (l.type == 1) {
                double length = std::hypot(double(l.direction.x), double(l.direction.y), double(l.direction.z));
                if (length <= 1e-6 || l.cosOuter < 0 || l.cosInner > 1 || l.cosInner <= l.cosOuter)
                    Fail("Invalid spot light direction or cone");
                l.direction = {float(l.direction.x / length), float(l.direction.y / length), float(l.direction.z / length)};
            }
            l.pad[0] = l.pad[1] = 0;
            next.lights[i] = l;
        }
        next.count = uint32_t(count); r.localLights = next; return 1;
    });
}
uint32_t LUO_CALL LuoRendererGetSupportedSamples(void* renderer) {
    return Safe<uint32_t>(0,[&] {
        auto& r=Get(renderer); r.Thread();
        uint32_t mask=0;
        for (UINT samples : {1u,2u,4u,8u}) if (r.SupportsSamples(samples)) mask|=samples;
        return mask;
    });
}
int32_t LUO_CALL LuoRendererSetSamples(void* renderer, int32_t samples) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle();
        if (samples != 1 && samples != 2 && samples != 4 && samples != 8) Fail("Samples must be 1, 2, 4 or 8");
        if (!r.SupportsSamples(UINT(samples))) Fail("Requested MSAA is unsupported");
        if (r.sampleCount != UINT(samples)) {
            r.Unbind(); r.temporalHistories.clear(); r.gbuffers.clear(); r.msColor = {}; r.msDepth = {}; r.msSampleCount = 1; r.sampleCount = UINT(samples);
        }
        return 1;
    });
}
int32_t LUO_CALL LuoRendererSetUpscalingMode(void* renderer, int32_t mode) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (mode<0 || mode>2) Fail("Upscaling mode must be linear, FSR1 or temporal");
        if (r.upscaleMode!=UINT(mode)) {
            r.Unbind(); r.upscaleMode=UINT(mode); r.temporalHistories.erase(0);
            if (mode!=1) r.fsrIntermediate={};
        }
        return 1;
    });
}
int32_t LUO_CALL LuoRendererSetRenderScale(void* renderer, int32_t percent) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (percent<50 || percent>100) Fail("Render scale must be between 50 and 100 percent");
        if (r.renderPercent!=UINT(percent)) {
            r.Unbind(); r.temporalHistories.erase(0); r.gbuffers.erase(0); r.renderPercent=UINT(percent);
            if (percent==100) r.scaledScene={};
        }
        return 1;
    });
}
int32_t LUO_CALL LuoRendererSetShadowResolution(void* renderer, int32_t resolution) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (resolution!=1024 && resolution!=2048 && resolution!=4096)
            Fail("Shadow resolution must be 1024, 2048 or 4096");
        if (r.shadowSize!=UINT(resolution)) {
            auto next=r.MakeDepth(UINT(resolution),UINT(resolution),true);
            r.Unbind(); r.shadow=std::move(next); r.shadowSize=UINT(resolution);
        }
        return 1;
    });
}
int32_t LUO_CALL LuoRendererSetMaterialAnisotropy(void* renderer, int32_t maxAnisotropy) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (maxAnisotropy<1 || maxAnisotropy>D3D11_REQ_MAXANISOTROPY)
            Fail("Material anisotropy must be between 1 and 16");
        r.materialAnisotropy=UINT(maxAnisotropy); return 1;
    });
}
int32_t LUO_CALL LuoRendererSetTextureAnisotropy(void* renderer, uint32_t texture, int32_t anisotropy) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (anisotropy<1 || anisotropy>D3D11_REQ_MAXANISOTROPY)
            Fail("Texture anisotropy must be between 1 and 16");
        auto image=r.images.find(texture);
        if (image==r.images.end()) Fail("Unknown texture for anisotropy");
        image->second.anisotropy=UINT(anisotropy); return 1;
    });
}
int32_t LUO_CALL LuoRendererSetTextureFilter(void* renderer, uint32_t texture, int32_t filter) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (filter<0 || filter>2) Fail("Texture filter must be 0, 1 or 2");
        auto image=r.images.find(texture);
        if (image==r.images.end()) Fail("Unknown texture for filter");
        image->second.filter=filter; return 1;
    });
}
int32_t LUO_CALL LuoRendererSetAmbientOcclusion(void* renderer, const LuoAmbientOcclusionSettings* settings) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle();
        if (!settings) {
            r.Unbind(); r.aoEnabled = false; r.aoReady = false;
            r.normalBuffer = {}; r.aoDepth = {}; r.aoRaw = {}; r.aoTemp = {}; return 1;
        }
        const auto& s = *settings;
        if (!Finite(s.radius) || s.radius <= 0 || !Finite(s.intensity) || s.intensity < 0 ||
            !Finite(s.bias) || s.bias < 0 || s.bias >= s.radius || (s.samples != 8 && s.samples != 16 && s.samples != 32))
            Fail("Invalid ambient occlusion settings");
        r.aoSettings = s; r.aoEnabled = true; return 1;
    });
}
int32_t LUO_CALL LuoRendererSetClipPlane(void* renderer, LuoVec4 plane) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle(); if (!Finite(plane)) Fail("Invalid clip plane");
        if (plane.x == 0 && plane.y == 0 && plane.z == 0 && plane.w != 0) Fail("Clip plane requires a normal");
        r.clipPlane = plane; return 1;
    });
}
int32_t LUO_CALL LuoRendererSetDithering(void* renderer, int32_t enabled) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (enabled!=0 && enabled!=1) Fail("Invalid dithering setting");
        if (enabled) r.EnsureDitherNoise();
        if (enabled && !r.ditheringEnabled) r.ditherFrame=0;
        r.ditheringEnabled=enabled!=0; return 1;
    });
}
int32_t LUO_CALL LuoRendererSetFastApproximateAntialiasing(void* renderer, int32_t enabled) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (enabled!=0 && enabled!=1) Fail("Invalid FXAA setting");
        r.fxaaEnabled=enabled!=0; r.smaaEnabled=false; r.taaEnabled=false; return 1;
    });
}
int32_t LUO_CALL LuoRendererSetAntialiasingMode(void* renderer, int32_t mode) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (mode<0 || mode>3) Fail("Invalid antialiasing mode");
        r.fxaaEnabled=mode==1; r.smaaEnabled=mode==2; r.taaEnabled=mode==3; return 1;
    });
}
int32_t LUO_CALL LuoRendererSetBloomFilter(void* renderer, int32_t filter) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (filter!=0 && filter!=1) Fail("Invalid bloom filter");
        r.bloomFilter=filter; return 1;
    });
}
int32_t LUO_CALL LuoRendererSetBloomScatter(void* renderer, float scatter) {
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (!Finite(scatter) || scatter<0 || scatter>1) Fail("Invalid bloom scatter");
        r.bloomScatter=scatter; return 1;
    });
}
int32_t LUO_CALL LuoRendererSetPostProcess(void* renderer, const LuoPostSettings* settings) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Idle();
        if (!settings) { r.postEnabled = false; r.fxaaEnabled = false; r.smaaEnabled = false; r.taaEnabled=false; r.ditheringEnabled = false; r.bloomFilter = 0; return 1; }
        const auto& s = *settings;
        if (!Finite(s.exposure) || std::abs(s.exposure) > 20 || !Finite(s.bloomIntensity) || s.bloomIntensity < 0 ||
            !Finite(s.bloomThreshold) || s.bloomThreshold < 0 || !Finite(s.vignette) ||
            s.vignette < 0 || s.vignette > 1 || (s.toneMapping != 0 && s.toneMapping != 1))
            Fail("Invalid post-processing settings");
        r.post = s; r.postEnabled = true; return 1;
    });
}
int32_t LUO_CALL LuoRendererDrawDecal(void* renderer, const LuoDecal* decal) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Active();
        if (!decal || !Finite(decal->worldToLocal) || !Finite(decal->color)) Fail("Invalid decal");
        if (std::abs(XMVectorGetX(XMMatrixDeterminant(Matrix(decal->worldToLocal)))) < 1e-12f) Fail("Singular decal transform");
        r.CheckFeedback(decal->texture);
        r.ImageView(decal->texture); r.decals.push_back(*decal); return 1;
    });
}
int32_t LUO_CALL LuoRendererDrawOverlay(void* renderer, const LuoDraw* draw, const LuoFrame* view) {
    return Safe<int32_t>(0,[&] {
        auto& r = Get(renderer); r.Active();
        if (!draw || !view || !ValidFrame(*view)) Fail("Invalid overlay");
        r.Validate(*draw); r.overlays.push_back({ *draw,*view }); return 1;
    });
}
} // extern C


#include "renderer_video.inc"
