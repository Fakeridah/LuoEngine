#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <DirectXMath.h>
#include "luo_api.h"
#include "renderer_extensions.h"
#include "renderer_samples.h"
#include <algorithm>
#include <cmath>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <memory>
#include <stdexcept>
#include <string>
#include <vector>

using namespace DirectX;
namespace {
constexpr int width=480,height=360;
using Pixels=std::vector<uint8_t>;
void Require(bool ok,const char* message) {
    if(!ok) throw std::runtime_error(std::string(message)+": "+LuoLastError());
}
LuoMat4 Store(FXMMATRIX m) {
    XMFLOAT4X4 value; XMStoreFloat4x4(&value,m);
    LuoMat4 result; std::memcpy(result.m,&value,sizeof(result.m)); return result;
}
XMMATRIX Load(const LuoMat4& m) {
    XMFLOAT4X4 value; std::memcpy(&value,m.m,sizeof(m.m)); return XMLoadFloat4x4(&value);
}
struct Window {
    HWND handle{};
    Window() {
        WNDCLASSW cls{}; cls.lpfnWndProc=DefWindowProcW; cls.hInstance=GetModuleHandleW(nullptr);
        cls.lpszClassName=L"LuoProductionDeferredWindow";
        Require(RegisterClassW(&cls)!=0,"Register window");
        handle=CreateWindowExW(0,cls.lpszClassName,L"Rendering test",WS_OVERLAPPEDWINDOW,
            CW_USEDEFAULT,CW_USEDEFAULT,width,height,nullptr,nullptr,cls.hInstance,nullptr);
        Require(handle!=nullptr,"Create hidden window");
    }
    ~Window() { if(handle) DestroyWindow(handle); }
};
LuoDraw Quad(uint32_t mesh,LuoVec4 color,float z) {
    LuoDraw d{}; d.world=Store(XMMatrixTranslation(0,0,z)); d.normalMatrix=Store(XMMatrixIdentity());
    d.mesh=mesh; d.material.baseColor=color; d.material.smoothness=.5f; d.material.alphaCutoff=.5f;
    d.material.normalStrength=1; d.material.occlusionStrength=1; return d;
}
void Begin(void* r,const LuoFrame& f) { Require(LuoRendererBegin(r,&f)==1,"Begin"); }
void Draw(void* r,const LuoDraw& d) { Require(LuoRendererDraw(r,&d)==1,"Draw"); }
Pixels End(void* r) {
    LuoRendererEnd(r);
    Pixels p(size_t(width)*height*4);
    Require(LuoRendererReadMainPixels(r,p.data(),p.size())==1,"Read main view"); return p;
}
void Save(const std::filesystem::path& dir,const wchar_t* name,const Pixels& p) {
    std::ofstream file(dir/(std::wstring(name)+L".rgba"),std::ios::binary);
    file.write(reinterpret_cast<const char*>(p.data()),std::streamsize(p.size()));
    Require(bool(file),"Save readback");
}
size_t Darkened(const Pixels& before,const Pixels& after,int threshold) {
    size_t n=0;
    for(size_t i=0;i<before.size();i+=4) {
        int delta=0; for(int c=0;c<3;++c) delta+=int(before[i+c])-int(after[i+c]);
        if(delta>threshold) ++n;
    }
    return n;
}
}
int wmain(int argc,wchar_t** argv) {
    if(argc!=3) { std::cerr << "Usage: test <shaders> <output>\n"; return 2; }
    try {
        Window window;
        void* raw=LuoRendererCreate(window.handle,width,height,argv[1]); Require(raw!=nullptr,"Create renderer");
        std::unique_ptr<void,decltype(&LuoRendererDestroy)> owner(raw,LuoRendererDestroy);
        std::filesystem::path out(argv[2]);
        const LuoVertex v[]={
            {{-.8f,-.8f,0},{0,0,-1},0,1},{{-.8f,.8f,0},{0,0,-1},0,0},
            {{.8f,.8f,0},{0,0,-1},1,0},{{.8f,-.8f,0},{0,0,-1},1,1}};
        const uint32_t ix[]={0,1,2,0,2,3};
        uint32_t mesh=LuoRendererCreateMesh(raw,v,4,ix,6);
        LuoLightmappedVertex lm[4]{}; LuoSkinnedVertex sk[4]{};
        for(int i=0;i<4;++i) { lm[i].vertex=v[i]; lm[i].lightU=v[i].u; lm[i].lightV=1-v[i].v; sk[i].vertex=v[i]; sk[i].weights[0]=1; }
        uint32_t lmMesh=LuoRendererCreateLightmappedMesh(raw,lm,4,ix,6);
        uint32_t skMesh=LuoRendererCreateSkinnedMesh(raw,sk,4,ix,6,1);
        Require(mesh && lmMesh && skMesh,"Create meshes");
        const uint8_t base[]={220,100,40,255,40,160,210,255,75,190,100,255,200,190,60,255};
        const uint8_t normal[]={128,128,255,255,180,128,240,255,128,180,240,255,100,130,250,255};
        const uint8_t metal[]={20,0,0,255,160,0,0,180,80,0,0,220,220,0,0,130};
        const uint8_t aoTex[]={255,80,0,255,255,180,0,255,255,240,0,255,255,120,0,255};
        uint32_t bt=LuoRendererCreateTexture(raw,2,2,base,1), nt=LuoRendererCreateTexture(raw,2,2,normal,0);
        uint32_t mt=LuoRendererCreateTexture(raw,2,2,metal,0), at=LuoRendererCreateTexture(raw,2,2,aoTex,0);
        Require(bt && nt && mt && at,"Create textures");
        LuoFrame f{}; f.lightDirection={.4f,-.7f,1}; f.lightColor={1,.92f,.8f}; f.lightIntensity=2.1f;
        f.cameraPosition={2,1,-4}; f.ambient={.2f,.24f,.3f}; f.clearColor={.03f,.05f,.08f,1};
        f.viewProjection=Store(XMMatrixLookAtLH(XMVectorSet(2,1,-4,1),XMVectorSet(0,0,2,1),XMVectorSet(0,1,0,0))
            *XMMatrixPerspectiveFovLH(XM_PI/4,4.f/3,.1f,100));
        LuoLocalLight lights[2]{};
        lights[0].position={-1,1,0}; lights[0].range=6; lights[0].color={.3f,.6f,1}; lights[0].intensity=4;
        lights[1].position={2,1,1}; lights[1].range=5; lights[1].color={1,.3f,.2f}; lights[1].intensity=3;
        Require(LuoRendererSetLocalLights(raw,lights,2)==1,"Local lights");
        LuoDraw d=Quad(mesh,{.8f,.7f,.6f,1},2);
        XMMATRIX world=XMMatrixScaling(1.2f,.8f,1)*XMMatrixRotationY(.35f)*XMMatrixTranslation(0,0,2);
        d.world=Store(world); d.normalMatrix=Store(XMMatrixTranspose(XMMatrixInverse(nullptr,world)));
        d.material.baseTexture=bt; d.material.normalTexture=nt; d.material.metalSmoothTexture=mt;
        d.material.occlusionTexture=at; d.material.emissionTexture=bt; d.material.emission={.05f,.03f,.02f};
        d.material.smoothness=.7f; d.material.normalStrength=.8f; d.material.occlusionStrength=.8f;
        LuoDraw back=d; world=XMMatrixScaling(1.8f,1.3f,1)*XMMatrixRotationY(-.2f)*XMMatrixTranslation(0,0,3);
        back.world=Store(world); back.normalMatrix=Store(XMMatrixTranspose(XMMatrixInverse(nullptr,world)));
        auto render=[&] { Begin(raw,f); Draw(raw,back); Draw(raw,d); return End(raw); };
        auto save=[&](const wchar_t* name,const Pixels& p) { Save(out,name,p); };
        save(L"lit",render());
        LuoAmbientOcclusionSettings ao{.7f,1,.01f,16};
        Require(LuoRendererSetAmbientOcclusion(raw,&ao)==1,"Enable AO"); save(L"ao",render());
        Require(LuoRendererSetAmbientOcclusion(raw,nullptr)==1,"Disable AO");
        if(LuoRendererGetSupportedSamples(raw)&4) {
            Require(LuoRendererSetSamples(raw,4)==1,"Enable MSAA"); save(L"msaa",render());
            Require(LuoRendererSetSamples(raw,1)==1,"Disable MSAA");
        }
        LuoDraw unlit=d; unlit.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        Begin(raw,f); Draw(raw,back); Draw(raw,unlit); save(L"unlit",End(raw));
        LuoDraw glass=d; glass.material.flags=LUO_TRANSPARENT|LUO_DOUBLE_SIDED|LUO_RENDER_NO_SHADOW; glass.material.baseColor.w=.45f;
        Begin(raw,f); Draw(raw,back); Draw(raw,d); Draw(raw,glass); save(L"transparent",End(raw));
        LuoDraw lightmap=d; lightmap.mesh=lmMesh; LuoLightmapBinding binding{bt,nt,{1,1,0,0},1,0};
        Begin(raw,f); Draw(raw,back); Require(LuoRendererDrawLightmapped(raw,&lightmap,&binding)==1,"Lightmapped draw"); save(L"lightmap",End(raw));
        LuoDraw skin=d; skin.mesh=skMesh; LuoMat4 pose=Store(XMMatrixTranslation(.15f,0,0));
        Require(LuoRendererSetSkinPose(raw,skMesh,&pose,1)==1,"Skin pose");
        Begin(raw,f); Draw(raw,back); Draw(raw,skin); save(L"skin",End(raw));
        LuoVec3 probe[9]{}; probe[3]={.25f,.15f,.12f}; probe[2]={.03f,.02f,.01f};
        Require(LuoRendererSetAmbientProbe(raw,probe,9)==1,"Set probe"); save(L"probe",render());
        Require(LuoRendererSetAmbientProbe(raw,nullptr,0)==1,"Clear probe");
        float environment[8*4*4];
        for(int i=0;i<32;++i) { environment[4*i]=.15f+float(i%8)*.09f; environment[4*i+1]=.2f+float(i/8)*.08f; environment[4*i+2]=.45f; environment[4*i+3]=1; }
        uint32_t env=LuoRendererCreateHdrTexture(raw,8,4,environment); Require(env!=0,"Environment texture");
        LuoEnvironmentSettings envSettings{}; envSettings.texture=env; envSettings.intensity=.8f; envSettings.tint={1,1,1};
        Require(LuoRendererSetEnvironmentLighting(raw,&envSettings)==1,"Set environment"); save(L"environment",render());
        Require(LuoRendererSetEnvironmentLighting(raw,nullptr)==1,"Clear environment");
        Require(LuoRendererSetClipPlane(raw,{1,0,0,0})==1,"Set clip plane"); save(L"clipped",render());
        Require(LuoRendererSetClipPlane(raw,{})==1,"Clear clip plane");
        const uint8_t cutout[]={255,255,255,0, 255,255,255,255, 255,255,255,255, 255,255,255,0};
        uint32_t alpha=LuoRendererCreateTexture(raw,2,2,cutout,1); Require(alpha!=0,"Cutout texture");
        LuoDraw masked=d; masked.material.baseTexture=alpha; masked.material.flags=LUO_ALPHA_CLIP|LUO_DOUBLE_SIDED;
        Begin(raw,f); Draw(raw,back); Draw(raw,masked); save(L"cutout",End(raw));
        LuoFrame ortho=f; ortho.viewProjection=Store(XMMatrixLookAtLH(XMVectorSet(2,1,-4,1),XMVectorSet(0,0,2,1),XMVectorSet(0,1,0,0))
            *XMMatrixOrthographicLH(5,3.75f,.1f,100));
        Begin(raw,ortho); Draw(raw,back); Draw(raw,d); save(L"orthographic",End(raw));
        Require(LuoRendererSetAntialiasingMode(raw,3)==1,"Enable TAA");
        Require(LuoRendererResetTemporalHistory(raw,0)==1,"Reset TAA");
        Pixels temporal;
        for(int i=0;i<5;++i) { Begin(raw,f); Require(LuoRendererDrawTracked(raw,&back,1,nullptr,nullptr)==1,"Track back");
            Require(LuoRendererDrawTracked(raw,&d,2,nullptr,nullptr)==1,"Track front"); temporal=End(raw); }
        save(L"temporal",temporal);
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Disable TAA");
        #include "ProductionDeferredChecks.inc"
        std::cout << "Production Deferred captures complete.\n";
        return 0;
    } catch(const std::exception& e) { std::cerr << e.what() << '\n'; return 1; }
}
