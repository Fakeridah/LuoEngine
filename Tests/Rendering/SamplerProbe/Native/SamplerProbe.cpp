#include <d3d11.h>
#include <d3dcompiler.h>
#include <wrl/client.h>
#include <array>
#include <cstdint>
#include <cstring>
#include <fstream>
#include <iomanip>
#include <iostream>
#include <stdexcept>
#include <string>

using Microsoft::WRL::ComPtr;

static void Check(HRESULT result, const char* operation) {
    if (FAILED(result)) throw std::runtime_error(std::string(operation) + " failed " + std::to_string(result));
}

static const char* ShaderSource = R"(
Texture2D tex : register(t0);
SamplerState samp : register(s0);
cbuffer Params : register(b0) { float lod; int method; float2 padding; };
float4 VS(uint id : SV_VertexID) : SV_Position {
    float2 uv = float2((id << 1) & 2, id & 2);
    return float4(uv * float2(2,-2) + float2(-1,1), 0, 1);
}
float4 PS(float4 position : SV_Position) : SV_Target {
    float2 uv = float2(0.5,0.5);
    if (method == 0) return tex.SampleLevel(samp, uv, lod);
    float scale = exp2(lod) * 0.25;
    return tex.SampleGrad(samp, uv, float2(scale * (method == 2 ? 4.0 : 1.0),0), float2(0,scale));
}
)";

static ComPtr<ID3DBlob> Compile(const char* entry, const char* profile) {
    ComPtr<ID3DBlob> code, errors;
    HRESULT result = D3DCompile(ShaderSource, strlen(ShaderSource), nullptr, nullptr, nullptr,
        entry, profile, D3DCOMPILE_ENABLE_STRICTNESS | D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &code, &errors);
    if (FAILED(result) && errors) std::cerr.write(static_cast<const char*>(errors->GetBufferPointer()), errors->GetBufferSize());
    Check(result, "D3DCompile");
    return code;
}

int main(int argc, char** argv) {
    try {
        if (argc != 2) throw std::runtime_error("Expected a new output JSON path.");
        std::ifstream existing(argv[1]);
        if (existing.good()) throw std::runtime_error("Output already exists.");
        ComPtr<ID3D11Device> device;
        ComPtr<ID3D11DeviceContext> context;
        D3D_FEATURE_LEVEL feature;
        Check(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, 0, nullptr, 0, D3D11_SDK_VERSION,
            &device, &feature, &context), "D3D11CreateDevice");
        ComPtr<IDXGIDevice> dxgiDevice;
        ComPtr<IDXGIAdapter> adapter;
        DXGI_ADAPTER_DESC adapterDesc{};
        Check(device.As(&dxgiDevice), "Query IDXGIDevice");
        Check(dxgiDevice->GetAdapter(&adapter), "GetAdapter");
        Check(adapter->GetDesc(&adapterDesc), "GetDesc");
        int nameLength=WideCharToMultiByte(CP_UTF8, 0, adapterDesc.Description, -1, nullptr, 0, nullptr, nullptr);
        if (nameLength <= 1) throw std::runtime_error("Cannot read adapter name.");
        std::string adapterName(static_cast<size_t>(nameLength), '\0');
        WideCharToMultiByte(CP_UTF8, 0, adapterDesc.Description, -1, adapterName.data(), nameLength, nullptr, nullptr);
        adapterName.pop_back();
        auto vsCode = Compile("VS", "vs_5_0"), psCode = Compile("PS", "ps_5_0");
        ComPtr<ID3D11VertexShader> vs;
        ComPtr<ID3D11PixelShader> ps;
        Check(device->CreateVertexShader(vsCode->GetBufferPointer(), vsCode->GetBufferSize(), nullptr, &vs), "CreateVertexShader");
        Check(device->CreatePixelShader(psCode->GetBufferPointer(), psCode->GetBufferSize(), nullptr, &ps), "CreatePixelShader");
        const std::array<uint32_t, 3> colors = { 0xff0000ffu, 0xff00ff00u, 0xffff0000u };
        std::array<uint32_t, 16> pixels0; pixels0.fill(colors[0]);
        std::array<uint32_t, 4> pixels1; pixels1.fill(colors[1]);
        std::array<D3D11_SUBRESOURCE_DATA, 3> data{};
        data[0].pSysMem=pixels0.data(); data[0].SysMemPitch=16;
        data[1].pSysMem=pixels1.data(); data[1].SysMemPitch=8;
        data[2].pSysMem=&colors[2]; data[2].SysMemPitch=4;
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width=desc.Height=4; desc.MipLevels=3; desc.ArraySize=1; desc.Format=DXGI_FORMAT_R8G8B8A8_UNORM;
        desc.SampleDesc.Count=1; desc.Usage=D3D11_USAGE_DEFAULT; desc.BindFlags=D3D11_BIND_SHADER_RESOURCE;
        ComPtr<ID3D11Texture2D> texture;
        ComPtr<ID3D11ShaderResourceView> view;
        Check(device->CreateTexture2D(&desc, data.data(), &texture), "CreateTexture2D");
        Check(device->CreateShaderResourceView(texture.Get(), nullptr, &view), "CreateShaderResourceView");
        desc.Width=desc.Height=desc.MipLevels=1; desc.BindFlags=D3D11_BIND_RENDER_TARGET;
        ComPtr<ID3D11Texture2D> target, staging;
        ComPtr<ID3D11RenderTargetView> rtv;
        Check(device->CreateTexture2D(&desc, nullptr, &target), "Create target");
        Check(device->CreateRenderTargetView(target.Get(), nullptr, &rtv), "CreateRenderTargetView");
        desc.BindFlags=0; desc.Usage=D3D11_USAGE_STAGING; desc.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
        Check(device->CreateTexture2D(&desc, nullptr, &staging), "Create staging");
        D3D11_BUFFER_DESC bufferDesc{};
        bufferDesc.ByteWidth=16; bufferDesc.Usage=D3D11_USAGE_DEFAULT; bufferDesc.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
        ComPtr<ID3D11Buffer> params;
        Check(device->CreateBuffer(&bufferDesc, nullptr, &params), "CreateBuffer");
        D3D11_VIEWPORT viewport{}; viewport.Width=viewport.Height=1; viewport.MaxDepth=1;
        context->RSSetViewports(1, &viewport);
        context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        context->VSSetShader(vs.Get(), nullptr, 0); context->PSSetShader(ps.Get(), nullptr, 0);
        ID3D11RenderTargetView* renderTarget=rtv.Get(); context->OMSetRenderTargets(1, &renderTarget, nullptr);
        ID3D11ShaderResourceView* resource=view.Get(); context->PSSetShaderResources(0, 1, &resource);
        ID3D11Buffer* constant=params.Get(); context->PSSetConstantBuffers(0, 1, &constant);
        struct Filter { const char* name; D3D11_FILTER filter; UINT anisotropy; };
        const Filter filters[] = {
            {"point",D3D11_FILTER_MIN_MAG_MIP_POINT,0},
            {"linear-mip-point",D3D11_FILTER_MIN_MAG_LINEAR_MIP_POINT,0},
            {"linear-mip-linear",D3D11_FILTER_MIN_MAG_MIP_LINEAR,0},
            {"aniso-1",D3D11_FILTER_ANISOTROPIC,1}, {"aniso-2",D3D11_FILTER_ANISOTROPIC,2},
            {"aniso-4",D3D11_FILTER_ANISOTROPIC,4}, {"aniso-8",D3D11_FILTER_ANISOTROPIC,8},
            {"aniso-16",D3D11_FILTER_ANISOTROPIC,16}
        };
        const char* methods[]={"level","grad-isotropic","grad-4-to-1"};
        const float lods[]={0,0.25f,0.75f,1,1.25f,1.75f,2};
        std::ofstream out(argv[1], std::ios::out | std::ios::binary);
        if (!out) throw std::runtime_error("Cannot create output.");
        out << "{\"featureLevel\":" << static_cast<unsigned>(feature) << ",\"device\":" << std::quoted(adapterName)
            << ",\"vendorId\":" << adapterDesc.VendorId << ",\"deviceId\":" << adapterDesc.DeviceId << ",\"samples\":[\n";
        bool first=true;
        for (const auto& filter : filters) {
            D3D11_SAMPLER_DESC samplerDesc{};
            samplerDesc.Filter=filter.filter;
            samplerDesc.AddressU=samplerDesc.AddressV=samplerDesc.AddressW=D3D11_TEXTURE_ADDRESS_WRAP;
            samplerDesc.MaxAnisotropy=filter.anisotropy; samplerDesc.MaxLOD=D3D11_FLOAT32_MAX;
            ComPtr<ID3D11SamplerState> sampler;
            Check(device->CreateSamplerState(&samplerDesc, &sampler), "CreateSamplerState");
            ID3D11SamplerState* state=sampler.Get(); context->PSSetSamplers(0, 1, &state);
            for (int method=0; method<3; ++method) for (float lod : lods) {
                struct Params { float lod; int method; float pad[2]; } values{lod,method,{0,0}};
                context->UpdateSubresource(params.Get(), 0, nullptr, &values, 0, 0);
                context->Draw(3, 0);
                context->CopyResource(staging.Get(), target.Get());
                D3D11_MAPPED_SUBRESOURCE mapped{};
                Check(context->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped), "Map");
                const auto* rgba=static_cast<const uint8_t*>(mapped.pData);
                if (!first) out << ",\n";
                first=false;
                out << "{\"filter\":\"" << filter.name << "\",\"method\":\"" << methods[method]
                    << "\",\"lod\":" << lod << ",\"rgba\":[" << unsigned(rgba[0]) << "," << unsigned(rgba[1])
                    << "," << unsigned(rgba[2]) << "," << unsigned(rgba[3]) << "]}";
                context->Unmap(staging.Get(), 0);
            }
        }
        out << "\n]}\n";
        if (!out) throw std::runtime_error("Output write failed.");
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << "\n";
        return 1;
    }
}
