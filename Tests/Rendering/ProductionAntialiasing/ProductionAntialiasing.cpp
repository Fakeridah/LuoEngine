#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <DirectXMath.h>
#include "luo_api.h"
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

namespace {
constexpr int width=640, height=480;
void Require(bool ok, const char* message) {
    if (!ok) throw std::runtime_error(std::string(message)+": "+LuoLastError());
}
LuoMat4 Store(DirectX::FXMMATRIX matrix) {
    DirectX::XMFLOAT4X4 stored;
    DirectX::XMStoreFloat4x4(&stored,matrix);
    LuoMat4 result;
    std::memcpy(result.m,&stored,sizeof(result.m));
    return result;
}
struct Window {
    HWND handle{};
    Window() {
        WNDCLASSW cls{};
        cls.lpfnWndProc=DefWindowProcW;
        cls.hInstance=GetModuleHandleW(nullptr);
        cls.lpszClassName=L"LuoProductionAntialiasingWindow";
        Require(RegisterClassW(&cls)!=0,"Register window");
        handle=CreateWindowExW(0,cls.lpszClassName,L"Rendering test",WS_OVERLAPPEDWINDOW,
            CW_USEDEFAULT,CW_USEDEFAULT,width,height,nullptr,nullptr,cls.hInstance,nullptr);
        Require(handle!=nullptr,"Create hidden window");
    }
    ~Window() { if(handle) DestroyWindow(handle); }
};
using Pixels=std::vector<uint8_t>;
Pixels Render(void* renderer,const LuoFrame& frame,const LuoDraw* draw) {
    Require(LuoRendererBegin(renderer,&frame)==1,"Begin frame");
    if(draw) Require(LuoRendererDraw(renderer,draw)==1,"Draw geometry");
    LuoRendererEnd(renderer);
    Pixels pixels(size_t(width)*height*4);
    Require(LuoRendererReadMainPixels(renderer,pixels.data(),pixels.size())==1,"Read main view");
    return pixels;
}
size_t Changed(const Pixels& a,const Pixels& b) {
    size_t n=0;
    for(size_t i=0;i<a.size();i+=4) {
        int d=0;
        for(size_t c=0;c<3;++c) d=std::max(d,std::abs(int(a[i+c])-int(b[i+c])));
        if(d>8) ++n;
    }
    return n;
}
void Save(const std::filesystem::path& dir,const char* name,const Pixels& pixels) {
    std::ofstream file(dir/name,std::ios::binary);
    file.write(reinterpret_cast<const char*>(pixels.data()),std::streamsize(pixels.size()));
    Require(bool(file),"Save RGBA8 readback");
}
}

int wmain(int argc,wchar_t** argv) {
    if(argc!=3) { std::cerr << "Usage: test <shader directory> <output directory>\n"; return 2; }
    try {
        Window window;
        void* raw=LuoRendererCreate(window.handle,width,height,argv[1]);
        Require(raw!=nullptr,"Create renderer");
        std::unique_ptr<void,decltype(&LuoRendererDestroy)> renderer(raw,LuoRendererDestroy);
        const LuoVertex vertices[]={
            {{-.8f,-.8f,0},{0,0,-1},0,1},{{-.8f,.8f,0},{0,0,-1},0,0},
            {{.8f,.8f,0},{0,0,-1},1,0},{{.8f,-.8f,0},{0,0,-1},1,1}};
        const uint32_t indices[]={0,1,2,0,2,3};
        uint32_t mesh=LuoRendererCreateMesh(raw,vertices,4,indices,6);
        Require(mesh!=0,"Create mesh");
        LuoFrame frame{};
        frame.viewProjection=Store(DirectX::XMMatrixPerspectiveFovLH(DirectX::XM_PI/3,4.f/3,.1f,100));
        frame.lightDirection={0,0,1}; frame.lightColor={1,1,1}; frame.lightIntensity=2;
        frame.ambient={.1f,.1f,.1f}; frame.clearColor={.18f,.18f,.18f,1};
        LuoDraw draw{};
        draw.world=Store(DirectX::XMMatrixRotationZ(.37f)*DirectX::XMMatrixTranslation(0,0,2));
        draw.normalMatrix=Store(DirectX::XMMatrixIdentity());
        draw.mesh=mesh; draw.material.baseColor={1,1,1,1};
        draw.material.smoothness=.5f; draw.material.alphaCutoff=.5f;
        draw.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        LuoPostSettings post{0,0,1,0,0};
        Require(LuoRendererSetPostProcess(raw,&post)==1,"Enable identity post");
        Pixels flat[3],edge[3];
        const char* flatNames[]={"plain-flat.rgba","fxaa-flat.rgba","smaa-flat.rgba"};
        const char* edgeNames[]={"plain-edge.rgba","fxaa-edge.rgba","smaa-edge.rgba"};
        for(int mode=0;mode<3;++mode) {
            Require(LuoRendererSetAntialiasingMode(raw,mode)==1,"Set AA mode");
            flat[mode]=Render(raw,frame,nullptr);
            edge[mode]=Render(raw,frame,&draw);
            Save(argv[2],flatNames[mode],flat[mode]);
            Save(argv[2],edgeNames[mode],edge[mode]);
        }
        size_t fxaa=Changed(edge[0],edge[1]),smaa=Changed(edge[0],edge[2]),distinct=Changed(edge[1],edge[2]);
        std::cout << "{\"fxaaChangedPixels\":" << fxaa << ",\"smaaChangedPixels\":" << smaa
                  << ",\"filterDifferencePixels\":" << distinct << "}\n";
        Require(flat[0]==flat[1] && flat[0]==flat[2],"AA preserves flat color");
        Require(fxaa>100 && fxaa<5000 && smaa>100 && smaa<5000 && distinct>0,"AA filters distinct edges");
        Require(LuoRendererSetAntialiasingMode(raw,4)==0,"Reject invalid mode");
        Require(LuoRendererSetAntialiasingMode(raw,1)==1,"Switch to FXAA");
        Require(LuoRendererSetAntialiasingMode(raw,2)==1,"Switch to SMAA");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1,"Disable post");
        Require(Render(raw,frame,&draw)==edge[0],"Disabling post restores plain output");
        LuoRendererDestroyMesh(raw,mesh);
        return 0;
    } catch(const std::exception& e) { std::cerr << e.what() << '\n'; return 1; }
}
