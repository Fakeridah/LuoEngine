#ifndef NOMINMAX
#define NOMINMAX
#endif
// Test-only library. Intercept Present to optionally snapshot the main target before
// DXGI_SWAP_EFFECT_DISCARD makes its contents undefined.
#define LuoRendererPresent LuoRendererPresentWithoutCapture
#include "../../Engine/Native/src/renderer.cpp"
#undef LuoRendererPresent

static thread_local std::string captureError;
void LuoSetError(const char* text) { captureError = text ? text : ""; }
extern "C" LUO_API const char* LUO_CALL LuoLastError() { return captureError.c_str(); }

struct MainCapture {
    void* armed = nullptr;
    void* owner = nullptr;
    std::vector<uint8_t> pixels;
};
static thread_local MainCapture mainCapture;

static void CopyCapture(Renderer& r, Target& target, uint8_t* destination, size_t capacity)
{
    if (!destination) Fail("Capture requires a buffer");
    size_t row = size_t(target.width)*4, required = row*target.height;
    if (capacity < required) Fail("Capture buffer is too small");
    D3D11_TEXTURE2D_DESC desc{};
    target.color.texture->GetDesc(&desc);
    desc.Usage = D3D11_USAGE_STAGING;
    desc.BindFlags = 0; desc.CPUAccessFlags = D3D11_CPU_ACCESS_READ; desc.MiscFlags = 0;
    ComPtr<ID3D11Texture2D> staging;
    Check(r.device->CreateTexture2D(&desc,nullptr,&staging),"Create capture staging texture");
    r.Unbind();
    r.context->CopyResource(staging.Get(),target.color.texture.Get());
    D3D11_MAPPED_SUBRESOURCE mapped{};
    Check(r.context->Map(staging.Get(),0,D3D11_MAP_READ,0,&mapped),"Map capture");
    for (UINT y=0;y<target.height;++y)
        std::memcpy(destination+size_t(y)*row,static_cast<const uint8_t*>(mapped.pData)+size_t(y)*mapped.RowPitch,row);
    r.context->Unmap(staging.Get(),0);
}

extern "C" LUO_API int32_t LUO_CALL LuoCaptureArmMainReadback(void* renderer)
{
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        mainCapture.armed=renderer; mainCapture.owner=nullptr; mainCapture.pixels.clear();
        return 1;
    });
}

extern "C" LUO_API int32_t LUO_CALL LuoRendererPresent(void* renderer,int32_t vsync)
{
    if (mainCapture.armed==renderer && renderer) {
        mainCapture.armed=nullptr;
        int captured=Safe<int32_t>(0,[&] {
            auto& r=Get(renderer); r.Idle();
            auto& target=r.TargetFor(0);
            mainCapture.pixels.resize(size_t(target.width)*target.height*4);
            CopyCapture(r,target,mainCapture.pixels.data(),mainCapture.pixels.size());
            mainCapture.owner=renderer;
            return 1;
        });
        if (!captured) return 0;
    }
    return LuoRendererPresentWithoutCapture(renderer,vsync);
}

extern "C" LUO_API int32_t LUO_CALL LuoCaptureReadback(
    void* renderer, uint32_t targetId, uint8_t* destination, size_t capacity)
{
    return Safe<int32_t>(0,[&] {
        auto& r=Get(renderer); r.Idle();
        if (!targetId) {
            if (!destination || mainCapture.owner!=renderer || capacity<mainCapture.pixels.size())
                Fail("Main capture was not armed or the buffer is too small");
            std::memcpy(destination,mainCapture.pixels.data(),mainCapture.pixels.size());
            mainCapture.owner=nullptr;
        } else {
            CopyCapture(r,r.TargetFor(targetId),destination,capacity);
        }
        return 1;
    });
}

extern "C" LUO_API int32_t LUO_CALL LuoCaptureAdapterName(
    void* renderer, wchar_t* destination, size_t capacity)
{
    return Safe<int32_t>(0, [&] {
        auto& r=Get(renderer); r.Idle();
        if (!destination || capacity < 128) Fail("Adapter name buffer is too small");
        ComPtr<IDXGIDevice> device;
        ComPtr<IDXGIAdapter> adapter;
        DXGI_ADAPTER_DESC desc{};
        Check(r.device.As(&device),"Get capture DXGI device");
        Check(device->GetAdapter(&adapter),"Get capture adapter");
        Check(adapter->GetDesc(&desc),"Get capture adapter description");
        size_t i=0;
        while (i+1<capacity && i<128 && desc.Description[i]) {
            destination[i]=desc.Description[i]; ++i;
        }
        destination[i]=0;
        return 1;
    });
}
