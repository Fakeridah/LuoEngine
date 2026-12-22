// Test-only inspection of the sampler selected by the production renderer.
#include "CaptureNative.cpp"

extern "C" LUO_API int32_t LUO_CALL LuoTestGetMaterialSampler(void* renderer, uint32_t texture, uint32_t* maxAnisotropy)
{
    return Safe<int32_t>(-1,[&] {
        if (!maxAnisotropy) Fail("Missing sampler output");
        auto& r=Get(renderer); r.Idle();
        D3D11_SAMPLER_DESC desc{};
        r.MaterialSampler(texture)->GetDesc(&desc);
        *maxAnisotropy=desc.MaxAnisotropy;
        return static_cast<int32_t>(desc.Filter);
    });
}
