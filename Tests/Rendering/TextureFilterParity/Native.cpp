#include "CaptureNative.cpp"
#include <d3dcompiler.h>
#include <array>
#include <filesystem>
#include <fstream>
#include <iomanip>
#include <iostream>

static const char* Source=R"(
Texture2D tex : register(t0);
SamplerState samp : register(s0);
cbuffer Params : register(b0) { float2 uv; float lod; int method; };
float4 VS(uint id : SV_VertexID) : SV_Position {
    float2 v=float2((id<<1)&2,id&2);
    return float4(v*float2(2,-2)+float2(-1,1),0,1);
}
float4 PS(float4 p : SV_Position) : SV_Target {
    if (method==0) return tex.SampleLevel(samp,uv,lod);
    float scale=exp2(lod)*0.25;
    return tex.SampleGrad(samp,uv,float2(scale*(method==2?4.0:1.0),0),float2(0,scale));
}
)";
static void Require(bool condition,const char* message) {
    if(!condition) throw std::runtime_error(message);
}
static void Hr(HRESULT hr,const char* message) { if(FAILED(hr)) throw std::runtime_error(message); }
static ComPtr<ID3DBlob> Shader(const char* entry,const char* profile) {
    ComPtr<ID3DBlob> code,errors;
    HRESULT hr=D3DCompile(Source,strlen(Source),nullptr,nullptr,nullptr,entry,profile,
        D3DCOMPILE_ENABLE_STRICTNESS|D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&code,&errors);
    if(FAILED(hr) && errors) std::cerr.write((const char*)errors->GetBufferPointer(),errors->GetBufferSize());
    Hr(hr,"Shader compilation failed"); return code;
}

int wmain(int argc,wchar_t** argv) {
    HWND window=nullptr; void* renderer=nullptr;
    try {
        Require(argc==3,"Expected shader path and new output path");
        Require(!std::filesystem::exists(argv[2]),"Output exists");
        window=CreateWindowExW(0,L"STATIC",L"Filter parity",WS_POPUP,0,0,16,16,nullptr,nullptr,nullptr,nullptr);
        Require(window!=nullptr,"Window creation failed");
        renderer=LuoRendererCreate(window,16,16,argv[1]);
        Require(renderer!=nullptr,"Renderer creation failed");
        auto& r=Get(renderer);
        uint8_t dummy[64]{};
        uint32_t id=LuoRendererCreateTexture(renderer,4,4,dummy,0);
        Require(id!=0,"Texture creation failed");
        ComPtr<IDXGIDevice> dxgi; ComPtr<IDXGIAdapter> adapter; DXGI_ADAPTER_DESC ad{};
        Hr(r.device.As(&dxgi),"DXGI device"); Hr(dxgi->GetAdapter(&adapter),"Adapter");
        Hr(adapter->GetDesc(&ad),"Adapter description");
        int length=WideCharToMultiByte(CP_UTF8,0,ad.Description,-1,nullptr,0,nullptr,nullptr);
        Require(length>1,"Adapter name");
        std::string deviceName(size_t(length),'\0');
        WideCharToMultiByte(CP_UTF8,0,ad.Description,-1,deviceName.data(),length,nullptr,nullptr); deviceName.pop_back();
        auto vsCode=Shader("VS","vs_5_0"),psCode=Shader("PS","ps_5_0");
        ComPtr<ID3D11VertexShader> vs; ComPtr<ID3D11PixelShader> ps;
        Hr(r.device->CreateVertexShader(vsCode->GetBufferPointer(),vsCode->GetBufferSize(),nullptr,&vs),"Vertex shader");
        Hr(r.device->CreatePixelShader(psCode->GetBufferPointer(),psCode->GetBufferSize(),nullptr,&ps),"Pixel shader");
        std::array<std::vector<uint32_t>,3> pixels;
        std::array<D3D11_SUBRESOURCE_DATA,3> data{};
        for(int mip=0;mip<3;mip++) {
            int size=4>>mip; pixels[mip].resize(size*size);
            for(int y=0;y<size;y++) for(int x=0;x<size;x++) {
                uint32_t red=(x*61+y*17+mip*73)&255,green=(x*13+y*71+mip*43)&255,blue=(x*29+y*37+mip*97)&255;
                pixels[mip][y*size+x]=red|(green<<8)|(blue<<16)|0xff000000u;
            }
            data[mip].pSysMem=pixels[mip].data(); data[mip].SysMemPitch=size*4;
        }
        D3D11_TEXTURE2D_DESC desc{};
        desc.Width=desc.Height=4; desc.MipLevels=3; desc.ArraySize=1; desc.Format=DXGI_FORMAT_R8G8B8A8_UNORM;
        desc.SampleDesc.Count=1; desc.Usage=D3D11_USAGE_DEFAULT; desc.BindFlags=D3D11_BIND_SHADER_RESOURCE;
        ComPtr<ID3D11Texture2D> texture,target,staging;
        ComPtr<ID3D11ShaderResourceView> view; ComPtr<ID3D11RenderTargetView> rtv;
        Hr(r.device->CreateTexture2D(&desc,data.data(),&texture),"Synthetic texture");
        Hr(r.device->CreateShaderResourceView(texture.Get(),nullptr,&view),"Synthetic view");
        desc.Width=desc.Height=desc.MipLevels=1; desc.BindFlags=D3D11_BIND_RENDER_TARGET;
        Hr(r.device->CreateTexture2D(&desc,nullptr,&target),"Target");
        Hr(r.device->CreateRenderTargetView(target.Get(),nullptr,&rtv),"Target view");
        desc.BindFlags=0; desc.Usage=D3D11_USAGE_STAGING; desc.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
        Hr(r.device->CreateTexture2D(&desc,nullptr,&staging),"Staging");
        D3D11_BUFFER_DESC bd{}; bd.ByteWidth=16; bd.Usage=D3D11_USAGE_DEFAULT; bd.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
        ComPtr<ID3D11Buffer> params; Hr(r.device->CreateBuffer(&bd,nullptr,&params),"Constant buffer");
        r.context->ClearState();
        D3D11_VIEWPORT vp{}; vp.Width=vp.Height=vp.MaxDepth=1; r.context->RSSetViewports(1,&vp);
        r.context->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
        r.context->VSSetShader(vs.Get(),nullptr,0); r.context->PSSetShader(ps.Get(),nullptr,0);
        ID3D11RenderTargetView* rt=rtv.Get(); r.context->OMSetRenderTargets(1,&rt,nullptr);
        ID3D11ShaderResourceView* srv=view.Get(); r.context->PSSetShaderResources(0,1,&srv);
        ID3D11Buffer* cb=params.Get(); r.context->PSSetConstantBuffers(0,1,&cb);
        const float uv[][2]={{.125f,.125f},{.30f,.41f},{.6f,.7f},{1.15f,-.2f}};
        const float lods[]={0,.25f,.75f,1,1.25f,2};
        const char* qualities[]={"Disable","Enable"};
        const char* filters[]={"Point","Bilinear","Trilinear"};
        const char* methods[]={"level","grad-isotropic","grad-4-to-1"};
        std::ofstream out(std::filesystem::path(argv[2]),std::ios::binary);
        Require(bool(out),"Output open failed");
        out << "{\"device\":" << std::quoted(deviceName) << ",\"samples\":[\n";
        bool first=true;
        for(int q=0;q<2;q++) for(int f=0;f<3;f++) for(int aniso : {1,4}) {
            Require(LuoRendererSetMaterialAnisotropy(renderer,q?16:1)==1,"Set cap");
            Require(LuoRendererSetTextureFilter(renderer,id,f)==1,"Set filter");
            Require(LuoRendererSetTextureAnisotropy(renderer,id,aniso)==1,"Set anisotropy");
            ID3D11SamplerState* sampler=r.MaterialSampler(id);
            r.context->PSSetSamplers(0,1,&sampler);
            for(int m=0;m<3;m++) for(int u=0;u<4;u++) for(int l=0;l<6;l++) {
                struct Params { float u,v,lod; int method; } p{uv[u][0],uv[u][1],lods[l],m};
                r.context->UpdateSubresource(params.Get(),0,nullptr,&p,0,0);
                r.context->Draw(3,0); r.context->CopyResource(staging.Get(),target.Get());
                D3D11_MAPPED_SUBRESOURCE map{};
                Hr(r.context->Map(staging.Get(),0,D3D11_MAP_READ,0,&map),"Readback");
                const auto* c=(const uint8_t*)map.pData;
                if(!first) out << ",\n"; first=false;
                out << "{\"quality\":\"" << qualities[q] << "\",\"filter\":\"" << filters[f]
                    << "\",\"aniso\":" << aniso << ",\"method\":\"" << methods[m]
                    << "\",\"uv\":" << u << ",\"lod\":" << l << ",\"r\":" << unsigned(c[0])
                    << ",\"g\":" << unsigned(c[1]) << ",\"b\":" << unsigned(c[2]) << ",\"a\":" << unsigned(c[3]) << "}";
                r.context->Unmap(staging.Get(),0);
            }
        }
        out << "\n]}\n"; Require(bool(out),"Output write failed"); out.close();
        r.context->ClearState(); LuoRendererDestroy(renderer); renderer=nullptr;
        DestroyWindow(window); return 0;
    } catch(const std::exception& error) {
        std::cerr << error.what() << "\n";
        if(renderer) LuoRendererDestroy(renderer);
        if(window) DestroyWindow(window);
        return 1;
    }
}
