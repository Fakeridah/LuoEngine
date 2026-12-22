// Standalone GPU readback tests. The renderer implementation is included to inspect
// its private render targets without adding a readback function to the public ABI.
#include "../../Engine/Native/src/renderer.cpp"
#include <iostream>
#include <fstream>
#include <functional>

static thread_local std::string testError;
void LuoSetError(const char* text) { testError = text ? text : ""; }

namespace {
void Require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(std::string(message) + ": " + testError);
}
LRESULT CALLBACK WindowProc(HWND hwnd, UINT msg, WPARAM w, LPARAM l) {
    return DefWindowProcW(hwnd,msg,w,l);
}
struct Window {
    HWND hwnd = nullptr;
    Window(int w, int h, bool show) {
        WNDCLASSW c{}; c.lpfnWndProc = WindowProc; c.hInstance = GetModuleHandleW(nullptr);
        c.lpszClassName = L"LuoRenderingTestWindow"; RegisterClassW(&c);
        hwnd = CreateWindowExW(0,c.lpszClassName,L"LuoEngine rendering test",WS_OVERLAPPEDWINDOW,
            CW_USEDEFAULT,CW_USEDEFAULT,w,h,nullptr,nullptr,c.hInstance,nullptr);
        Require(hwnd != nullptr,"Create window");
        if (show) { ShowWindow(hwnd,SW_SHOW); UpdateWindow(hwnd); }
    }
    ~Window() { if (hwnd) DestroyWindow(hwnd); }
};
struct Pixels {
    UINT w, h; std::vector<uint8_t> bytes;
    std::array<uint8_t,4> At(UINT x, UINT y) const {
        size_t i = (size_t(y)*w+x)*4; return {bytes[i],bytes[i+1],bytes[i+2],bytes[i+3]};
    }
};
Pixels Read(Renderer& r, Target& t) {
    D3D11_TEXTURE2D_DESC d{}; t.color.texture->GetDesc(&d);
    d.Usage = D3D11_USAGE_STAGING; d.BindFlags = 0; d.CPUAccessFlags = D3D11_CPU_ACCESS_READ; d.MiscFlags = 0;
    ComPtr<ID3D11Texture2D> stage;
    Check(r.device->CreateTexture2D(&d,nullptr,&stage),"Create readback");
    r.context->CopyResource(stage.Get(),t.color.texture.Get());
    D3D11_MAPPED_SUBRESOURCE map{}; Check(r.context->Map(stage.Get(),0,D3D11_MAP_READ,0,&map),"Map readback");
    Pixels p{d.Width,d.Height,std::vector<uint8_t>(size_t(d.Width)*d.Height*4)};
    for (UINT y=0;y<d.Height;++y)
        std::memcpy(p.bytes.data()+size_t(y)*d.Width*4,static_cast<uint8_t*>(map.pData)+size_t(y)*map.RowPitch,size_t(d.Width)*4);
    r.context->Unmap(stage.Get(),0); return p;
}
float HalfFloat(uint16_t bits) {
    int exponent=(bits>>10)&31, mantissa=bits&1023;
    float value=exponent==0 ? std::ldexp(float(mantissa),-24)
        : std::ldexp(1.f+float(mantissa)/1024.f,exponent-15);
    return (bits&0x8000) ? -value : value;
}
std::array<float,4> ReadMotion(Renderer& r,const ColorBuffer& image,UINT x,UINT y) {
    D3D11_TEXTURE2D_DESC d{}; image.texture->GetDesc(&d);
    Require(d.Format==DXGI_FORMAT_R16G16B16A16_FLOAT && x<d.Width && y<d.Height,"Motion dimensions");
    d.Usage=D3D11_USAGE_STAGING; d.BindFlags=0; d.CPUAccessFlags=D3D11_CPU_ACCESS_READ; d.MiscFlags=0;
    ComPtr<ID3D11Texture2D> stage; Check(r.device->CreateTexture2D(&d,nullptr,&stage),"Motion staging");
    r.context->CopyResource(stage.Get(),image.texture.Get());
    D3D11_MAPPED_SUBRESOURCE map{}; Check(r.context->Map(stage.Get(),0,D3D11_MAP_READ,0,&map),"Motion map");
    auto pixel=reinterpret_cast<const uint16_t*>(static_cast<const char*>(map.pData)+size_t(y)*map.RowPitch)+4*x;
    std::array<float,4> value{HalfFloat(pixel[0]),HalfFloat(pixel[1]),HalfFloat(pixel[2]),HalfFloat(pixel[3])};
    r.context->Unmap(stage.Get(),0); return value;
}
void SaveBmp(const Pixels& p, const wchar_t* path) {
    BITMAPFILEHEADER f{}; BITMAPINFOHEADER i{};
    i.biSize = sizeof(i); i.biWidth = LONG(p.w); i.biHeight = -LONG(p.h); i.biPlanes = 1;
    i.biBitCount = 32; i.biCompression = BI_RGB; i.biSizeImage = p.w*p.h*4;
    f.bfType = 0x4D42; f.bfOffBits = sizeof(f)+sizeof(i); f.bfSize = f.bfOffBits+i.biSizeImage;
    std::ofstream file(std::filesystem::path(path),std::ios::binary);
    file.write(reinterpret_cast<const char*>(&f),sizeof(f)); file.write(reinterpret_cast<const char*>(&i),sizeof(i));
    for (size_t n=0;n<p.bytes.size();n+=4) {
        char bgra[4] = {char(p.bytes[n+2]),char(p.bytes[n+1]),char(p.bytes[n]),char(p.bytes[n+3])};
        file.write(bgra,4);
    }
    Require(bool(file),"Write screenshot");
}
void CheckExrCodecs() {
    constexpr int w=64,h=37;
    std::vector<float> source(size_t(w)*h*4);
    for (int y=0;y<h;++y) for (int x=0;x<w;++x) {
        size_t i=(size_t(y)*w+x)*4;
        source[i]=(x%4+1)*.25f; source[i+1]=(y%4+1)*.125f; source[i+2]=.5f; source[i+3]=.75f;
    }
    for (int half : {0,1}) {
        unsigned char* zip=nullptr; const char* error=nullptr;
        int size=SaveEXRToMemory(source.data(),w,h,4,half,&zip,&error);
        std::unique_ptr<unsigned char,decltype(&std::free)> zipOwner(zip,&std::free);
        ExrCheck(size>0?TINYEXR_SUCCESS:size,error,"Write test EXR");
        EXRVersion version{}; Require(ParseEXRVersionFromMemory(&version,zip,size)==0,"Parse test EXR version");
        ExrHeaderGuard header; error=nullptr;
        int status=ParseEXRHeaderFromMemory(&header.header,&version,zip,size,&error); ExrCheck(status,error,"Parse test EXR header");
        EXRImage image; InitEXRImage(&image);
        error=nullptr; status=LoadEXRImageFromMemory(&image,&header.header,zip,size,&error); ExrCheck(status,error,"Read test EXR image");
        for (int compression : {TINYEXR_COMPRESSIONTYPE_NONE,TINYEXR_COMPRESSIONTYPE_ZIPS,TINYEXR_COMPRESSIONTYPE_ZIP,TINYEXR_COMPRESSIONTYPE_PIZ}) {
            header.header.compression_type=compression;
            unsigned char* encoded=nullptr; error=nullptr;
            size_t encodedSize=SaveEXRImageToMemory(&image,&header.header,&encoded,&error);
            std::unique_ptr<unsigned char,decltype(&std::free)> encodedOwner(encoded,&std::free);
            ExrCheck(encodedSize>0?TINYEXR_SUCCESS:-1,error,"Write compressed test EXR");
            auto decoded=DecodeExr(encoded,encodedSize);
            Require(decoded.width==w && decoded.height==h && decoded.rgba.size()==source.size(),"EXR dimensions");
            for (size_t i=0;i<source.size();++i)
                Require(std::abs(decoded.rgba[i]-source[i])<.0001f,"EXR channel and compression round trip");
        }
        FreeEXRImage(&image);
    }
    const unsigned char invalid[8]{};
    bool rejected=false; try { DecodeExr(invalid,sizeof(invalid)); } catch (const std::runtime_error&) { rejected=true; }
    Require(rejected,"Reject invalid EXR");
}
LuoMat4 Identity() { return StoreMatrix(XMMatrixIdentity()); }
LuoDraw Quad(uint32_t mesh, LuoVec4 color, float z) {
    LuoDraw d{}; d.world=StoreMatrix(XMMatrixTranslation(0,0,z)); d.normalMatrix=Identity();
    d.mesh=mesh; d.material.baseColor=color; d.material.smoothness=.5f; d.material.alphaCutoff=.5f;
    d.material.normalStrength=1; d.material.occlusionStrength=1; return d;
}
void Begin(void* r, const LuoFrame& f) { Require(LuoRendererBegin(r,&f)==1,"Begin"); }
void Draw(void* r, const LuoDraw& d) { Require(LuoRendererDraw(r,&d)==1,"Draw"); }
void End(void* r) { LuoRendererEnd(r); Require(testError.empty(),"End"); }
void PumpForDisplay(void* r, const LuoFrame& frame, const LuoDraw& floor, const LuoDraw& box, const LuoDraw& smallBox) {
    DWORD until = GetTickCount()+2500;
    while (GetTickCount()<until) {
        MSG msg; while (PeekMessageW(&msg,nullptr,0,0,PM_REMOVE)) { TranslateMessage(&msg); DispatchMessageW(&msg); }
        Begin(r,frame); Draw(r,floor); Draw(r,box); Draw(r,smallBox); End(r); Require(LuoRendererPresent(r,1)==1,"Present"); Sleep(8);
    }
}
}
int wmain(int argc, wchar_t** argv) {
    if (argc < 2) { std::cerr << "Usage: RenderingTests <Shaders directory> [screenshot.bmp] [--show]\n"; return 2; }
    bool show = false; const wchar_t* qualityPath = nullptr;
    for (int i=3;i<argc;++i) {
        if (std::wstring(argv[i])==L"--show") show=true;
        else if (std::wstring(argv[i])==L"--quality-capture" && i+1<argc) qualityPath=argv[++i];
        else { std::cerr << "Unknown test argument.\n"; return 2; }
    }
    try {
        CheckExrCodecs();
        Window window(640,480,show);
        Require(LuoRendererCreate(nullptr,1,1,argv[1]) == nullptr,"Invalid window must fail");
        void* raw = LuoRendererCreate(window.hwnd,640,480,argv[1]);
        Require(raw != nullptr,"Create renderer");
        std::unique_ptr<void,decltype(&LuoRendererDestroy)> owner(raw,LuoRendererDestroy);
        auto& r = Get(raw);
        ComPtr<IDXGIDevice> gd; ComPtr<IDXGIAdapter> adapter; DXGI_ADAPTER_DESC desc{};
        if (SUCCEEDED(r.device.As(&gd)) && SUCCEEDED(gd->GetAdapter(&adapter)) && SUCCEEDED(adapter->GetDesc(&desc)))
            std::wcout << L"Adapter: " << desc.Description << L"; render size 640x480\n";
        Require(LuoRendererResize(raw,800,600)==1,"Resize");
        Require(LuoRendererResize(raw,640,480)==1,"Resize back");
        const LuoVertex v[] = {
            {{-.8f,-.8f,0},{0,0,-1},0,1},{{-.8f,.8f,0},{0,0,-1},0,0},
            {{.8f,.8f,0},{0,0,-1},1,0},{{.8f,-.8f,0},{0,0,-1},1,1}
        };
        const uint32_t ix[] = {0,1,2,0,2,3};
        uint32_t mesh = LuoRendererCreateMesh(raw,v,4,ix,6); Require(mesh!=0,"Create mesh");
        Require(LuoRendererCreateMesh(raw,v,4,ix,5)==0,"Reject invalid indices");
        uint32_t target = LuoRendererCreateTarget(raw,320,240); Require(target!=0,"Create target");
        LuoFrame frame{}; frame.viewProjection = StoreMatrix(XMMatrixPerspectiveFovLH((XM_PI / 3),4.f/3,.1f,100));
        frame.lightDirection={0,0,1}; frame.lightColor={1,1,1}; frame.lightIntensity=2;
        frame.ambient={.1f,.1f,.1f}; frame.clearColor={.01f,.02f,.03f,1}; frame.target=target;
        // Capability queries do not change the active setting, including during a frame.
        uint32_t supported=LuoRendererGetSupportedSamples(raw);
        Require((supported&1) && !(supported&~15u),"Sample capability mask");
        for (int samples : {1,2,4,8}) {
            UINT before=r.sampleCount;
            int accepted=LuoRendererSetSamples(raw,samples);
            Require(bool(accepted)==bool(supported&uint32_t(samples)),"Sample capability agrees with setter");
            if (!accepted) Require(r.sampleCount==before,"Unsupported samples preserve state");
        }
        UINT chosen=r.sampleCount;
        Begin(raw,frame);
        Require(LuoRendererGetSupportedSamples(raw)==supported && r.sampleCount==chosen,"Read-only sample query");
        End(raw);
        Require(LuoRendererSetSamples(raw,3)==0 && r.sampleCount==chosen,"Invalid samples preserve state");
        Require(LuoRendererSetSamples(raw,1)==1,"Restore single sample");
        Require(LuoRendererGetSupportedSamples(nullptr)==0,"Reject null sample query");
        // A constant probe must match the existing ambient term exactly.
        LuoFrame probeFrame=frame; probeFrame.lightIntensity=0; probeFrame.ambient={.2f,.3f,.4f};
        LuoDraw probeQuad=Quad(mesh,{.3f,.5f,.7f,1},2); probeQuad.material.flags=LUO_RENDER_NO_SHADOW;
        Require(LuoRendererSetAmbientProbe(raw,nullptr,0)==1,"Clear ambient probe");
        Begin(raw,probeFrame); Draw(raw,probeQuad); End(raw);
        Pixels constantAmbient=Read(r,r.TargetFor(target));
        LuoVec3 coefficients[9]{}; coefficients[3]=probeFrame.ambient;
        Require(LuoRendererSetAmbientProbe(raw,coefficients,9)==1,"Set constant ambient probe");
        Require(LuoRendererSetAmbientProbe(raw,coefficients,8)==0,"Reject wrong probe size");
        Begin(raw,probeFrame);
        Require(LuoRendererSetAmbientProbe(raw,nullptr,0)==0,"Reject probe changes during frame");
        Draw(raw,probeQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).bytes==constantAmbient.bytes,"Constant probe matches ambient");
        coefficients[2]={.1f,0,0};
        Require(LuoRendererSetAmbientProbe(raw,coefficients,9)==1,"Set directional ambient probe");
        Begin(raw,probeFrame); Draw(raw,probeQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[0]<constantAmbient.At(160,120)[0],"Probe responds to normal");
        coefficients[0].x=std::numeric_limits<float>::quiet_NaN();
        Require(LuoRendererSetAmbientProbe(raw,coefficients,9)==0,"Reject non-finite probe");
        Require(LuoRendererSetAmbientProbe(raw,nullptr,0)==1,"Restore constant ambient");
        // FXAA preserves flat fields and filters a diagonal edge after compositing.
        LuoPostSettings fxaaPost{0,0,1,0,0};
        Require(LuoRendererSetPostProcess(raw,&fxaaPost)==1,"Enable identity post");
        Require(LuoRendererSetFastApproximateAntialiasing(raw,1)==1,"Enable FXAA");
        Require(LuoRendererSetFastApproximateAntialiasing(raw,2)==0 && r.fxaaEnabled,"Reject invalid FXAA");
        LuoFrame fxaaFrame=frame; fxaaFrame.clearColor={.18f,.18f,.18f,1};
        Begin(raw,fxaaFrame);
        Require(LuoRendererSetFastApproximateAntialiasing(raw,0)==0 && r.fxaaEnabled,"Reject FXAA during frame");
        End(raw);
        auto flatFxaa=Read(r,r.TargetFor(target));
        Require(LuoRendererSetFastApproximateAntialiasing(raw,0)==1,"Disable FXAA");
        Begin(raw,fxaaFrame); End(raw);
        auto flatPlain=Read(r,r.TargetFor(target));
        Require(flatFxaa.bytes==flatPlain.bytes,"FXAA preserves uniform colors");
        LuoDraw edge=Quad(mesh,{1,1,1,1},2); edge.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        edge.world=StoreMatrix(XMMatrixRotationZ(.37f)*XMMatrixTranslation(0,0,2));
        Begin(raw,fxaaFrame); Draw(raw,edge); End(raw);
        auto edgePlain=Read(r,r.TargetFor(target));
        Require(!r.gbuffers.at(target).fullPrecision,"Compact GBuffer without spatial AA");
        Require(LuoRendererSetFastApproximateAntialiasing(raw,1)==1,"Re-enable FXAA");
        Begin(raw,fxaaFrame); Draw(raw,edge); End(raw);
        auto edgeFxaa=Read(r,r.TargetFor(target));
        Require(r.gbuffers.at(target).fullPrecision,"Precise GBuffer for FXAA");
        size_t filteredEdge=0;
        for (size_t i=0;i<edgePlain.bytes.size();i+=4)
            if (std::abs(int(edgePlain.bytes[i])-int(edgeFxaa.bytes[i]))>8) ++filteredEdge;
        Require(filteredEdge>100 && filteredEdge<5000,"FXAA filters diagonal edges locally");
        if (supported&4) {
            Require(LuoRendererSetSamples(raw,4)==1,"Enable MSAA with FXAA");
            Begin(raw,fxaaFrame); Draw(raw,edge); End(raw);
            Require(Read(r,r.TargetFor(target)).At(160,120)[0]>200,"MSAA and FXAA render together");
            Require(LuoRendererSetSamples(raw,1)==1,"Restore samples after FXAA");
        }
        Require(LuoRendererSetAntialiasingMode(raw,2)==1 && r.smaaEnabled && !r.fxaaEnabled,"Enable SMAA");
        Require(LuoRendererSetAntialiasingMode(raw,4)==0 && r.smaaEnabled,"Reject invalid AA mode");
        Begin(raw,fxaaFrame);
        Require(LuoRendererSetAntialiasingMode(raw,0)==0 && r.smaaEnabled,"Reject AA change during frame");
        End(raw);
        auto flatSmaa=Read(r,r.TargetFor(target));
        Require(flatSmaa.bytes==flatPlain.bytes,"SMAA preserves uniform colors");
        Begin(raw,fxaaFrame); Draw(raw,edge); End(raw);
        auto edgeSmaa=Read(r,r.TargetFor(target));
        Require(r.gbuffers.at(target).fullPrecision,"Precise GBuffer for SMAA");
        size_t smaaChanged=0, differentFilters=0;
        for(size_t i=0;i<edgePlain.bytes.size();i+=4) {
            if(std::abs(int(edgePlain.bytes[i])-int(edgeSmaa.bytes[i]))>8) ++smaaChanged;
            if(std::abs(int(edgeFxaa.bytes[i])-int(edgeSmaa.bytes[i]))>8) ++differentFilters;
        }
        auto nonzero=[&](const ColorBuffer& image) {
            D3D11_TEXTURE2D_DESC d{}; image.texture->GetDesc(&d);
            d.Usage=D3D11_USAGE_STAGING; d.BindFlags=0; d.CPUAccessFlags=D3D11_CPU_ACCESS_READ; d.MiscFlags=0;
            ComPtr<ID3D11Texture2D> stage; Check(r.device->CreateTexture2D(&d,nullptr,&stage),"SMAA staging");
            r.context->CopyResource(stage.Get(),image.texture.Get());
            D3D11_MAPPED_SUBRESOURCE map{}; Check(r.context->Map(stage.Get(),0,D3D11_MAP_READ,0,&map),"SMAA map");
            size_t n=0;
            for(UINT y=0;y<d.Height;++y) {
                auto row=reinterpret_cast<const uint16_t*>(static_cast<const char*>(map.pData)+size_t(y)*map.RowPitch);
                for(UINT x=0;x<d.Width;++x) if((row[4*x]|row[4*x+1]|row[4*x+2]|row[4*x+3])!=0) ++n;
            }
            r.context->Unmap(stage.Get(),0); return n;
        };
        size_t edgePixels=nonzero(r.smaaEdges), weightPixels=nonzero(r.smaaWeights);
        std::cout << "SMAA changed " << smaaChanged << ", FXAA differences " << differentFilters
                  << ", edges " << edgePixels << ", weights " << weightPixels << "\n";
        Require(edgePixels>100 && weightPixels>100,"SMAA intermediate passes");
        Require(smaaChanged>100 && smaaChanged<5000,"SMAA filters diagonal edges locally");
        Require(differentFilters>0,"SMAA and FXAA produce distinct edges");
        Require(LuoRendererSetDithering(raw,1)==1,"SMAA dithering");
        Begin(raw,fxaaFrame); Draw(raw,edge); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[0]>200,"SMAA and dithering render together");
        Require(LuoRendererSetDithering(raw,0)==1,"Restore dithering");
        Require(LuoRendererSetAntialiasingMode(raw,1)==1 && r.fxaaEnabled && !r.smaaEnabled,"Switch to FXAA");
        Require(LuoRendererSetAntialiasingMode(raw,2)==1,"Re-enable SMAA");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1 && !r.smaaEnabled && !r.fxaaEnabled,"Disable post resets AA");
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Disable AA");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1 && !r.fxaaEnabled,"Disable post resets FXAA");
        // Temporal history is isolated per view and uses tracked transforms and poses.
        Require(LuoRendererSetAntialiasingMode(raw,3)==1 && r.taaEnabled,"Enable TAA");
        Begin(raw,fxaaFrame);
        Require(LuoRendererDrawTracked(raw,&edge,0,nullptr,nullptr)==0,"Reject zero temporal ID");
        Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"First tracked draw");
        Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==0,"Reject duplicate temporal ID");
        Draw(raw,Quad(mesh,{0,0,0,1},10)); // Clear the API error and exercise an untracked draw.
        End(raw);
        auto& history=r.temporalHistories.at(target);
        Require(history.valid && history.sequence==1 && history.objects.contains(42),"First temporal history");
        auto firstMotion=ReadMotion(r,history.motion,160,120);
        Require(firstMotion[3]<-.9f,"First frame rejects history");
        auto firstTaa=Read(r,r.TargetFor(target));
        LuoDraw taaMoved=edge; taaMoved.world=StoreMatrix(XMMatrixRotationZ(.37f)*XMMatrixTranslation(.2f,0,2));
        Begin(raw,fxaaFrame);
        Require(LuoRendererDrawTracked(raw,&taaMoved,42,nullptr,nullptr)==1,"Moving tracked draw");
        End(raw);
        auto moving=ReadMotion(r,history.motion,160,120);
        std::cout << "TAA moving UV " << moving[0] << ", " << moving[1] << ", depth " << moving[2]
                  << ", valid " << moving[3] << "\n";
        Require(moving[0]<-.01f && std::abs(moving[1])<.003f && moving[3]>.99f,"Tracked object motion");
        Require(history.sequence==2 && history.objects.contains(42),"Temporal history advances");
        Begin(raw,fxaaFrame); End(raw);
        Require(history.objects.empty(),"Removed objects leave history");
        Begin(raw,fxaaFrame);
        Require(LuoRendererDrawTracked(raw,&taaMoved,42,nullptr,nullptr)==1,"Reappearing object");
        End(raw);
        Require(ReadMotion(r,history.motion,160,120)[3]<-.9f,"Reappearing object rejects history");
        auto* firstGBuffer=r.gbuffers.at(target).buffers[0].texture.Get();
        uint32_t other=LuoRendererCreateTarget(raw,256,192); Require(other!=0,"Second temporal target");
        LuoFrame otherFrame=fxaaFrame; otherFrame.target=other;
        Begin(raw,otherFrame); Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"Other view draw"); End(raw);
        Require(r.temporalHistories.at(other).sequence==1 && history.sequence==4,"Independent view histories");
        Require(r.gbuffers.at(target).buffers[0].texture.Get()==firstGBuffer
            && r.gbuffers.at(other).buffers[0].width==256,"Per-target GBuffer reuse");
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Disable TAA on second view");
        Begin(raw,otherFrame); Draw(raw,edge); End(raw);
        Require(!r.temporalHistories.contains(other) && history.sequence==4,"Non-TAA view preserves other history");
        Require(LuoRendererSetAntialiasingMode(raw,3)==1,"Restore TAA on first view");
        Begin(raw,fxaaFrame); Require(LuoRendererDrawTracked(raw,&taaMoved,42,nullptr,nullptr)==1,"Resume first view"); End(raw);
        Require(history.sequence==5,"First view retains history across mode changes");
        LuoRendererDestroyTarget(raw,other);
        Require(!r.temporalHistories.contains(other) && !r.gbuffers.contains(other),"Destroy releases view resources");
        Require(LuoRendererResetTemporalHistory(raw,target)==1 && !r.temporalHistories.contains(target),"Reset temporal view");
        Begin(raw,fxaaFrame);
        Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"Reset tracked draw");
        End(raw);
        Require(Read(r,r.TargetFor(target)).bytes==firstTaa.bytes,"Reset reproduces first temporal frame");
        auto& resetHistory=r.temporalHistories.at(target);
        LuoDraw taaTransparent=Quad(mesh,{1,0,0,.5f},1.8f);
        taaTransparent.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW|LUO_TRANSPARENT;
        Begin(raw,fxaaFrame); Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"Opaque under transparency");
        Draw(raw,taaTransparent); End(raw);
        Require(ReadMotion(r,resetHistory.motion,160,120)[3]<-.9f,"Transparent pixels reject history");
        if(supported&4) {
            Require(LuoRendererSetSamples(raw,4)==1 && r.temporalHistories.empty() && r.gbuffers.empty(),"MSAA change invalidates resources");
            Begin(raw,fxaaFrame); Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"MSAA first draw"); End(raw);
            Begin(raw,fxaaFrame); Require(LuoRendererDrawTracked(raw,&taaMoved,42,nullptr,nullptr)==1,"MSAA moving draw"); End(raw);
            Require(ReadMotion(r,r.temporalHistories.at(target).motion,160,120)[0]<-.01f,"MSAA motion resolve");
            Require(LuoRendererSetSamples(raw,1)==1,"Restore temporal samples");
        }
        LuoSkinnedVertex skinV[4]{};
        for(int i=0;i<4;++i) { skinV[i].vertex=v[i]; skinV[i].weights[0]=1; }
        uint32_t skinMesh=LuoRendererCreateSkinnedMesh(raw,skinV,4,ix,6,1); Require(skinMesh!=0,"Temporal taaSkin mesh");
        LuoMat4 taaPose=Identity(); Require(LuoRendererSetSkinPose(raw,skinMesh,&taaPose,1)==1,"Initial taaSkin taaPose");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset for taaSkin test");
        LuoDraw taaSkin=edge; taaSkin.mesh=skinMesh;
        Begin(raw,fxaaFrame); Require(LuoRendererDrawTracked(raw,&taaSkin,71,nullptr,nullptr)==1,"First taaSkin draw"); End(raw);
        taaPose=StoreMatrix(XMMatrixTranslation(.2f,0,0));
        Require(LuoRendererSetSkinPose(raw,skinMesh,&taaPose,1)==1,"Move taaSkin taaPose");
        Begin(raw,fxaaFrame); Require(LuoRendererDrawTracked(raw,&taaSkin,71,nullptr,nullptr)==1,"Moving taaSkin draw"); End(raw);
        auto skinMotion=ReadMotion(r,r.temporalHistories.at(target).motion,160,120);
        std::cout << "TAA skinned UV " << skinMotion[0] << ", valid " << skinMotion[3] << "\n";
        Require(skinMotion[0]<-.01f && skinMotion[3]>.99f,"Previous taaSkin taaPose motion");
        LuoRendererDestroyMesh(raw,skinMesh);
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Disable TAA");
        Begin(raw,fxaaFrame); Draw(raw,edge); End(raw);
        Require(r.temporalHistories.empty(),"Non-TAA frame releases history");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1,"Restore post after TAA");
        // Dithering affects only the final 8-bit output and advances between frames.
        Require(LuoRendererSetPostProcess(raw,&fxaaPost)==1,"Enable post for dithering");
        Require(LuoRendererSetDithering(raw,1)==1,"Enable dithering");
        Require(LuoRendererSetDithering(raw,2)==0 && r.ditheringEnabled,"Reject invalid dithering");
        Begin(raw,fxaaFrame);
        Require(LuoRendererSetDithering(raw,0)==0 && r.ditheringEnabled,"Reject dithering during frame");
        End(raw);
        auto ditherA=Read(r,r.TargetFor(target));
        Begin(raw,fxaaFrame); End(raw);
        auto ditherB=Read(r,r.TargetFor(target));
        size_t ditherChanged=0, temporalChanged=0;
        double average=0;
        for (size_t i=0;i<ditherA.bytes.size();i+=4) {
            int value=ditherA.bytes[i];
            Require(std::abs(value-int(flatPlain.bytes[i]))<=1,"Dithering stays within one code value");
            Require(ditherA.bytes[i]==ditherA.bytes[i+1] && ditherA.bytes[i]==ditherA.bytes[i+2],"Dither is achromatic");
            Require(ditherA.bytes[i+3]==flatPlain.bytes[i+3],"Dither preserves alpha");
            if (value!=flatPlain.bytes[i]) ++ditherChanged;
            if (value!=ditherB.bytes[i]) ++temporalChanged;
            average+=value;
        }
        average/=double(ditherA.bytes.size()/4);
        double ideal=(1.055*std::pow(.18,1.0/2.4)-.055)*255.0;
        Require(std::abs(average-ideal)<.10,"Dither preserves fractional sRGB mean");
        Require(ditherChanged>1000 && temporalChanged>1000 && std::abs(average-double(flatPlain.bytes[0]))<.65,
            "Dither changes quantization without large bias");
        Require(LuoRendererSetFastApproximateAntialiasing(raw,1)==1,"Enable FXAA with dithering");
        Begin(raw,fxaaFrame); Draw(raw,edge); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[0]>200,"FXAA and dithering render together");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1 && !r.ditheringEnabled && !r.fxaaEnabled,
            "Disable post resets dithering and FXAA");
        // At normal incidence the URP metallic workflow has a closed-form
        // diffuse and compact GGX response. Read back the sRGB target.
        auto srgbByte=[](float x) {
            x=std::clamp(x,0.f,1.f);
            float s=x<=.0031308f ? 12.92f*x : 1.055f*std::pow(x,1.f/2.4f)-.055f;
            return int(std::round(255*s));
        };
        LuoFrame brdfFrame=frame;
        brdfFrame.ambient={0,0,0}; brdfFrame.lightIntensity=1;
        LuoDraw brdfQuad=Quad(mesh,{.2f,.4f,.6f,1},2);
        brdfQuad.material.flags=LUO_RENDER_NO_SHADOW;
        Begin(raw,brdfFrame); Draw(raw,brdfQuad); End(raw);
        auto dielectric=Read(r,r.TargetFor(target)).At(160,120);
        float specAtNormal=.0625f/(.06251f*.06251f*3);
        const float baseChannels[]={.2f,.4f,.6f};
        for (int c=0;c<3;++c)
            Require(std::abs(int(dielectric[c])-srgbByte(.96f*baseChannels[c]+.04f*specAtNormal))<=3,
                "URP dielectric normal-incidence response");
        brdfQuad.material.metallic=1; brdfFrame.lightIntensity=.1f;
        Begin(raw,brdfFrame); Draw(raw,brdfQuad); End(raw);
        auto metal=Read(r,r.TargetFor(target)).At(160,120);
        for (int c=0;c<3;++c)
            Require(std::abs(int(metal[c])-srgbByte(baseChannels[c]*specAtNormal*.1f))<=3,
                "URP metallic normal-incidence response");
        // Desktop float shading retains the narrow, high-energy glossy lobe.
        brdfFrame.viewProjection=Identity(); brdfFrame.cameraPosition={0,0,-10000};
        brdfFrame.lightIntensity=.0001f;
        brdfQuad=Quad(mesh,{.5f,.5f,.5f,1},.5f);
        brdfQuad.material.flags=LUO_RENDER_NO_SHADOW;
        brdfQuad.material.metallic=1; brdfQuad.material.smoothness=1;
        Begin(raw,brdfFrame); Draw(raw,brdfQuad); End(raw);
        auto glossy=Read(r,r.TargetFor(target)).At(160,120);
        float minA2=.00006103515625f, d=minA2-1+1.00001f;
        float glossySpec=minA2/(d*d*(4*.0078125f+2));
        Require(std::abs(int(glossy[0])-srgbByte(.5f*glossySpec*.0001f))<=4,
            "URP desktop glossy response");
        LuoDraw green = Quad(mesh,{0,1,0,1},2), red = Quad(mesh,{1,0,0,1},3);
        LuoSkinnedVertex skinVertices[4]{};
        for (int i=0;i<4;++i) {
            skinVertices[i].vertex=v[i]; skinVertices[i].joints[0]=0; skinVertices[i].joints[1]=1;
            skinVertices[i].weights[0]=.25f; skinVertices[i].weights[1]=.75f;
        }
        uint32_t skin=LuoRendererCreateSkinnedMesh(raw,skinVertices,4,ix,6,2);
        Require(skin!=0,"Create skinned mesh");
        LuoDraw skinQuad=Quad(skin,{0,1,0,1},2);
        skinQuad.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        LuoFrame skinFrame=frame; skinFrame.clearColor={0,0,0,1};
        Begin(raw,skinFrame); Draw(raw,skinQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[1]>240,"Bind pose");
        LuoMat4 pose[2]={Identity(),StoreMatrix(XMMatrixTranslation(1.2f,0,0))};
        Require(LuoRendererSetSkinPose(raw,skin,pose,2)==1,"Set blended skin pose");
        Begin(raw,skinFrame); Draw(raw,skinQuad); End(raw);
        auto moved=Read(r,r.TargetFor(target));
        Require(moved.At(160,120)[1]<5 && moved.At(250,120)[1]>240,"Weighted skin deformation");
        Require(LuoRendererSetSkinPose(raw,skin,pose,1)==0,"Reject wrong bone count");
        LuoMat4 singular[2]{};
        Require(LuoRendererSetSkinPose(raw,skin,singular,2)==0,"Reject invalid pose");
        Begin(raw,skinFrame); Draw(raw,skinQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).At(250,120)[1]>240,"Invalid pose preserves previous pose");
        LuoRendererDestroyMesh(raw,skin);
        LuoLightmappedVertex lmVertices[4]{};
        for (int i=0;i<4;++i) { lmVertices[i].vertex=v[i]; lmVertices[i].lightU=.25f; lmVertices[i].lightV=.75f; }
        uint32_t lmMesh=LuoRendererCreateLightmappedMesh(raw,lmVertices,4,ix,6);
        Require(lmMesh!=0,"Create lightmapped mesh");
        const float atlas[] = {1,0,0,1, 1,0,0,1, 0,0,1,1, 0,0,1,1};
        const float darkDir[] = {.5f,.5f,1,1};
        const float rgbm[] = {1,0,0,.25f};
        uint32_t atlasTex=LuoRendererCreateHdrTexture(raw,2,2,atlas);
        uint32_t dirTex=LuoRendererCreateHdrTexture(raw,1,1,darkDir);
        uint32_t rgbmTex=LuoRendererCreateHdrTexture(raw,1,1,rgbm);
        Require(atlasTex && dirTex && rgbmTex,"Create lightmap textures");
        LuoLightmapBinding binding{atlasTex,0,{1,1,0,0},1,0};
        LuoDraw lmQuad=Quad(lmMesh,{1,1,1,1},2);
        lmQuad.material.flags=LUO_RENDER_NO_SHADOW;
        LuoFrame lmFrame=frame; lmFrame.lightIntensity=0; lmFrame.ambient={.5f,.5f,.5f}; lmFrame.clearColor={0,0,0,1};
        Begin(raw,lmFrame); Require(LuoRendererDrawLightmapped(raw,&lmQuad,&binding)==1,"Draw lightmap"); End(raw);
        auto lmPixel=Read(r,r.TargetFor(target)).At(160,120);
        Require(lmPixel[0]>240 && lmPixel[1]<10 && lmPixel[2]<10,"Lightmap UV2 top row");
        binding.scaleOffset.z=0; binding.scaleOffset.w=-.5f;
        Begin(raw,lmFrame); Require(LuoRendererDrawLightmapped(raw,&lmQuad,&binding)==1,"Draw atlas offset"); End(raw);
        lmPixel=Read(r,r.TargetFor(target)).At(160,120);
        Require(lmPixel[2]>240 && lmPixel[0]<10,"Lightmap atlas transform");
        binding.directionTexture=dirTex;
        Begin(raw,lmFrame); Require(LuoRendererDrawLightmapped(raw,&lmQuad,&binding)==1,"Draw directional lightmap"); End(raw);
        lmPixel=Read(r,r.TargetFor(target)).At(160,120);
        Require(lmPixel[0]<10 && lmPixel[1]<10 && lmPixel[2]<10,"Directional lightmap normal response");
        binding={rgbmTex,0,{1,1,0,0},4,1};
        Begin(raw,lmFrame); Require(LuoRendererDrawLightmapped(raw,&lmQuad,&binding)==1,"Draw RGBM"); End(raw);
        lmPixel=Read(r,r.TargetFor(target)).At(160,120);
        Require(lmPixel[0]>240 && lmPixel[1]<10,"RGBM decode");
        Begin(raw,lmFrame);
        binding.encoding=7; Require(LuoRendererDrawLightmapped(raw,&lmQuad,&binding)==0,"Reject lightmap encoding");
        binding.encoding=0; binding.colorTexture=0; Require(LuoRendererDrawLightmapped(raw,&lmQuad,&binding)==0,"Reject missing lightmap");
        binding.colorTexture=atlasTex;
        LuoDraw plainQuad=Quad(mesh,{1,1,1,1},2);
        Require(LuoRendererDrawLightmapped(raw,&plainQuad,&binding)==0,"Reject missing UV2");
        End(raw);
        LuoRendererDestroyMesh(raw,lmMesh);
        LuoRendererDestroyTexture(raw,atlasTex); LuoRendererDestroyTexture(raw,dirTex); LuoRendererDestroyTexture(raw,rgbmTex);

        uint32_t screenSource=LuoRendererCreateTarget(raw,256,128);
        uint32_t wideTarget=LuoRendererCreateTarget(raw,400,180);
        Require(screenSource && wideTarget,"Create screen projection targets");
        LuoFrame sourceFrame=frame; sourceFrame.target=screenSource; sourceFrame.viewProjection=Identity();
        sourceFrame.clearColor={1,0,0,1}; sourceFrame.lightIntensity=0;
        LuoDraw blue=Quad(mesh,{0,0,1,1},0);
        blue.world=StoreMatrix(XMMatrixScaling(.5f,2,1)*XMMatrixTranslation(.5f,0,.5f));
        blue.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        Begin(raw,sourceFrame); Draw(raw,blue); End(raw);
        LuoDraw surface=Quad(mesh,{1,1,1,1},0);
        surface.world=StoreMatrix(XMMatrixScaling(.5f,1,1)*XMMatrixTranslation(.6f,0,.5f));
        surface.material.baseTexture=screenSource;
        surface.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW|ScreenTexture;
        LuoDraw foreground=Quad(mesh,{0,1,0,1},0);
        foreground.world=StoreMatrix(XMMatrixScaling(.1f,.2f,1)*XMMatrixTranslation(.3f,0,.1f));
        foreground.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        for (uint32_t dst : {target,0u,wideTarget}) {
            LuoFrame view=frame; view.target=dst; view.viewProjection=Identity(); view.clearColor={0,0,0,1}; view.lightIntensity=0;
            auto& output=r.TargetFor(dst); UINT x=UINT(output.width*.65f), y=output.height/2;
            Begin(raw,view); Draw(raw,surface); End(raw);
            auto projected=Read(r,output).At(x,y);
            Require(projected[2]>220 && projected[0]<30,"Screen projection uses view coordinates");
            LuoDraw uvSurface=surface; uvSurface.material.flags &= ~ScreenTexture;
            Begin(raw,view); Draw(raw,uvSurface); End(raw);
            auto ordinary=Read(r,output).At(x,y);
            Require(ordinary[0]>220 && ordinary[2]<30,"Ordinary textures retain mesh UV");
            Begin(raw,view); Draw(raw,surface); Draw(raw,foreground); End(raw);
            auto occluded=Read(r,output).At(x,y);
            Require(occluded[1]>220 && occluded[2]<30,"Screen projection respects depth");
        }
        const uint8_t alphaPixels[]={255,255,255,0, 255,255,255,0, 255,255,255,0, 255,255,255,255};
        uint32_t alphaTex=LuoRendererCreateTexture(raw,4,1,alphaPixels,0);
        Require(alphaTex!=0,"Create screen alpha texture");
        LuoDraw clippedScreen=surface; clippedScreen.material.baseTexture=alphaTex;
        clippedScreen.material.flags |= LUO_ALPHA_CLIP;
        clippedScreen.material.alphaCutoff=.5f;
        LuoFrame clippedFrame=frame; clippedFrame.target=target; clippedFrame.viewProjection=Identity();
        clippedFrame.clearColor={0,0,0,1}; clippedFrame.lightIntensity=0;
        LuoAmbientOcclusionSettings screenAo{.5f,1,.01f,16};
        Require(LuoRendererSetAmbientOcclusion(raw,&screenAo)==1,"Enable screen projection SSAO");
        if (!LuoRendererSetSamples(raw,4)) Require(testError=="Requested MSAA is unsupported","Screen MSAA");
        Begin(raw,clippedFrame); Draw(raw,clippedScreen); End(raw);
        auto clipping=Read(r,r.TargetFor(target));
        Require(clipping.At(256,120)[0]>220 && clipping.At(205,120)[0]<30,"Screen alpha clipping");
        Require(LuoRendererSetSamples(raw,1)==1,"Restore screen projection samples");
        Require(LuoRendererSetAmbientOcclusion(raw,nullptr)==1,"Restore screen projection SSAO");
        LuoRendererDestroyTexture(raw,alphaTex);
        LuoDraw noSource=surface; noSource.material.baseTexture=0;
        LuoFrame screenFrame=frame; screenFrame.target=target;
        Begin(raw,screenFrame); Require(LuoRendererDraw(raw,&noSource)==0,"Reject screen projection without texture"); End(raw);
        Begin(raw,sourceFrame); Require(LuoRendererDraw(raw,&surface)==0,"Reject screen target feedback"); End(raw);
        LuoRendererDestroyTarget(raw,wideTarget); LuoRendererDestroyTarget(raw,screenSource);
        Require(LuoRendererSetSamples(raw,3)==0,"Reject invalid sample count");
        LuoFrame edgeFrame=frame; edgeFrame.clearColor={0,0,0,1};
        LuoDraw white=Quad(mesh,{1,1,1,1},2);
        white.material.flags=uint32_t(LUO_RENDER_UNLIT)|uint32_t(LUO_RENDER_NO_SHADOW);
        Begin(raw,edgeFrame); Draw(raw,white); End(raw);
        auto single=Read(r,r.TargetFor(target));
        bool msaa4=LuoRendererSetSamples(raw,4)==1;
        if (msaa4) {
            Begin(raw,edgeFrame); Draw(raw,white); End(raw);
            auto multi=Read(r,r.TargetFor(target));
            size_t singleEdges=0, multiEdges=0;
            for (size_t i=0;i<single.bytes.size();i+=4) {
                if (single.bytes[i]>0 && single.bytes[i]<255) ++singleEdges;
                if (multi.bytes[i]>0 && multi.bytes[i]<255) ++multiEdges;
            }
            Require(multiEdges>singleEdges+50,"MSAA edge coverage");
        } else {
            Require(testError=="Requested MSAA is unsupported","Enable 4x MSAA");
            std::cout << "4x MSAA unsupported; MSAA checks skipped.\n";
        }
        Require(LuoRendererSetSamples(raw,1)==1,"Disable MSAA");
        Begin(raw,frame); Draw(raw,green); Draw(raw,red); End(raw);
        auto image = Read(r,r.TargetFor(target)); auto center = image.At(160,120), corner = image.At(5,5);
        Require(center[1] > center[0]+40 && center[1] > corner[1]+20,"Depth and lit shading");

        Require(LuoRendererSetClipPlane(raw,{1,0,0,0})==1,"Set clip plane");
        Begin(raw,frame); Draw(raw,green); End(raw);
        image = Read(r,r.TargetFor(target));
        Require(image.At(135,120)[1] < image.At(185,120)[1]-30,"World clipping");
        Require(LuoRendererSetClipPlane(raw,{0,0,0,0})==1,"Clear clip plane");

        const uint8_t texel[] = {255,0,0,255};
        uint32_t tex = LuoRendererCreateTexture(raw,1,1,texel,1); Require(tex!=0,"Create texture");
        LuoDraw textured=Quad(mesh,{1,1,1,1},2); textured.material.baseTexture=tex;
        textured.material.flags=LUO_RENDER_UNLIT | LUO_RENDER_NO_SHADOW;
        Begin(raw,frame); Draw(raw,textured); End(raw); image=Read(r,r.TargetFor(target)); center=image.At(160,120);
        Require(center[0]>240 && center[1]<10,"sRGB texture and unlit");

        LuoDraw transparent=Quad(mesh,{1,0,0,.5f},1.5f);
        transparent.material.flags=uint32_t(LUO_TRANSPARENT)|uint32_t(LUO_RENDER_UNLIT)|uint32_t(LUO_RENDER_NO_SHADOW);
        Begin(raw,frame); Draw(raw,green); Draw(raw,transparent); End(raw);
        center=Read(r,r.TargetFor(target)).At(160,120);
        Require(center[0]>80 && center[1]>80,"Alpha blending");
        LuoDraw clipped=Quad(mesh,{1,0,0,.1f},1.5f);
        clipped.material.flags=uint32_t(LUO_ALPHA_CLIP)|uint32_t(LUO_RENDER_UNLIT)|uint32_t(LUO_RENDER_NO_SHADOW);
        Begin(raw,frame); Draw(raw,green); Draw(raw,clipped); End(raw);
        center=Read(r,r.TargetFor(target)).At(160,120);
        Require(center[1]>center[0]+40,"Alpha clipping");
        LuoDecal decal{}; decal.worldToLocal=StoreMatrix(XMMatrixTranslation(0,0,-2)*XMMatrixScaling(1,1,2));
        decal.color={1,0,0,1};
        Begin(raw,frame); Draw(raw,green); Require(LuoRendererDrawDecal(raw,&decal)==1,"Queue decal"); End(raw);
        image=Read(r,r.TargetFor(target)); center=image.At(160,120);
        Require(center[0]>240 && center[1]<10,"Projected decal");

        uint8_t skyPixels[8*2*4]{};
        for (int y=0;y<2;++y) for (int x=0;x<8;++x) {
            int i=(y*8+x)*4; skyPixels[i]=(x>=2 && x<=5)?255:0;
            skyPixels[i+2]=(x>=2 && x<=5)?0:255; skyPixels[i+3]=255;
        }
        uint32_t skyTexture=LuoRendererCreateTexture(raw,8,2,skyPixels,1);
        Require(skyTexture!=0,"Create sky texture");
        LuoSkyboxSettings sky{skyTexture,0,0,{1,1,1},{}};
        Require(LuoRendererSetSkybox(raw,&sky)==1,"Set skybox");
        Begin(raw,frame); End(raw);
        auto skyRed=Read(r,r.TargetFor(target)).At(160,120);
        Require(skyRed[0]>220 && skyRed[2]<30,"Skybox forward direction");
        LuoFrame turned=frame;
        turned.cameraPosition={4,2,-3};
        turned.viewProjection=StoreMatrix(XMMatrixLookToLH(XMVectorSet(4,2,-3,1),XMVectorSet(0,0,-1,0),
            XMVectorSet(0,1,0,0))*XMMatrixPerspectiveFovLH(XM_PI / 3,4.f/3,.1f,100));
        Begin(raw,turned); End(raw);
        auto skyTurned=Read(r,r.TargetFor(target)).At(160,120);
        Require(skyTurned[2]>220 && skyTurned[0]<30,"Skybox follows camera rotation");
        sky.exposure=-1; sky.tint={.5f,1,1};
        Require(LuoRendererSetSkybox(raw,&sky)==1,"Skybox tint and exposure");
        Begin(raw,frame); End(raw);
        auto skyDim=Read(r,r.TargetFor(target)).At(160,120);
        Require(skyDim[0]>120 && skyDim[0]<155,"Skybox linear tint and exposure");
        sky.exposure=0; sky.tint={1,1,1};
        sky.rotationRadians=XM_PI;
        Require(LuoRendererSetSkybox(raw,&sky)==1,"Rotate skybox");
        if (msaa4) Require(LuoRendererSetSamples(raw,4)==1,"Skybox MSAA");
        LuoPostSettings skyPost{0,0,1,0,0};
        Require(LuoRendererSetPostProcess(raw,&skyPost)==1,"Skybox post");
        Begin(raw,frame); Draw(raw,green); End(raw);
        auto skyBlue=Read(r,r.TargetFor(target)).At(5,5);
        Require(skyBlue[2]>220 && skyBlue[0]<30,"Rotated skybox with post and MSAA");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1,"Disable skybox post");
        Require(LuoRendererSetSamples(raw,1)==1,"Disable skybox MSAA");
        sky.exposure=21;
        Require(LuoRendererSetSkybox(raw,&sky)==0,"Reject invalid skybox");
        // Sky radiance is at infinity. Translating a camera with fixed orientation
        // must not introduce parallax in the temporal history.
        constexpr int skyW=256,skyH=128;
        std::vector<uint8_t> detailSky(skyW*skyH*4);
        for(int y=0;y<skyH;++y) for(int x=0;x<skyW;++x) {
            float wave=std::sin(2*XM_PI*11*x/skyW)*std::cos(2*XM_PI*5*y/skyH);
            int i=(y*skyW+x)*4;
            detailSky[i]=uint8_t(128+90*wave); detailSky[i+1]=uint8_t(128-70*wave);
            detailSky[i+2]=uint8_t(110+60*wave); detailSky[i+3]=255;
        }
        uint32_t detailTexture=LuoRendererCreateTexture(raw,skyW,skyH,detailSky.data(),1);
        Require(detailTexture!=0,"Create detailed sky");
        LuoSkyboxSettings detailSettings{detailTexture,0,0,{1,1,1},{}};
        Require(LuoRendererSetSkybox(raw,&detailSettings)==1,"Set detailed sky");
        auto skyFrame=[&](float x,float yaw=0,bool mainView=false) {
            LuoFrame f=frame; if(mainView) f.target=0; f.cameraPosition={x,0,0};
            f.viewProjection=StoreMatrix(XMMatrixTranslation(-x,0,0)*XMMatrixRotationY(yaw)*XMMatrixPerspectiveFovLH(XM_PI/3,4.f/3,.1f,8));
            Begin(raw,f); End(raw);
        };
        auto skyDiff=[](const Pixels& a,const Pixels& b) {
            size_t count=0; int peak=0; double sum=0;
            for(size_t i=0;i<a.bytes.size();i+=4) {
                int d=0;
                for(int c=0;c<3;++c) { int v=std::abs(int(a.bytes[i+c])-int(b.bytes[i+c])); d=std::max(d,v); sum+=v; }
                if(d>8) ++count;
                peak=std::max(peak,d);
            }
            return std::tuple<size_t,int,double>{count,peak,sum/(a.w*a.h*3)};
        };
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Disable TAA for sky control");
        skyFrame(0); Pixels skyStatic=Read(r,r.TargetFor(target));
        skyFrame(2.1f); Pixels skyTranslated=Read(r,r.TargetFor(target));
        auto [baseCount,basePeak,baseMean]=skyDiff(skyStatic,skyTranslated);
        std::cout<<"Sky spatial translation: "<<baseCount<<" over 8, peak "<<basePeak<<", mean "<<baseMean<<"\n";
        Require(baseCount<10,"Sky spatial translation control");
        Require(LuoRendererSetAntialiasingMode(raw,3)==1,"Enable TAA for sky");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset static sky");
        for(int i=0;i<8;++i) skyFrame(0);
        Pixels skyTaaStatic=Read(r,r.TargetFor(target));
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset moving sky");
        for(int i=0;i<8;++i) skyFrame(i*.3f);
        Pixels skyTaaTranslated=Read(r,r.TargetFor(target));
        auto [taaCount,taaPeak,taaMean]=skyDiff(skyTaaStatic,skyTaaTranslated);
        std::cout<<"Sky TAA translation: "<<taaCount<<" over 8, peak "<<taaPeak<<", mean "<<taaMean<<"\n";
        Require(taaCount<10 && taaPeak<=2 && taaMean<.05,"Sky TAA must ignore camera translation");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset rotating sky");
        for(int i=0;i<8;++i) skyFrame(0,i*.035f);
        Pixels skyRotated=Read(r,r.TargetFor(target));
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset moving rotating sky");
        for(int i=0;i<8;++i) skyFrame(i*.3f,i*.035f);
        auto [rotCount,rotPeak,rotMean]=skyDiff(skyRotated,Read(r,r.TargetFor(target)));
        std::cout<<"Sky TAA rotation plus translation: "<<rotCount<<" over 8, peak "<<rotPeak<<", mean "<<rotMean<<"\n";
        Require(rotCount<10 && rotPeak<=2 && rotMean<.05,"Rotating sky TAA must ignore translation");
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Use temporal upscale without TAA");
        Require(LuoRendererSetUpscalingMode(raw,2)==1 && LuoRendererSetRenderScale(raw,50)==1,"Enable sky temporal upscale");
        Require(LuoRendererResetTemporalHistory(raw,0)==1,"Reset upscaled static sky");
        for(int i=0;i<8;++i) skyFrame(0,i*.035f,true);
        Pixels skyUpscaled=Read(r,r.back);
        Require(LuoRendererResetTemporalHistory(raw,0)==1,"Reset upscaled moving sky");
        for(int i=0;i<8;++i) skyFrame(i*.3f,i*.035f,true);
        auto [upCount,upPeak,upMean]=skyDiff(skyUpscaled,Read(r,r.back));
        std::cout<<"Sky upscale rotation plus translation: "<<upCount<<" over 8, peak "<<upPeak<<", mean "<<upMean<<"\n";
        Require(upCount<10 && upPeak<=2 && upMean<.05,"Upscaled sky must ignore translation");
        Require(LuoRendererSetUpscalingMode(raw,0)==1 && LuoRendererSetRenderScale(raw,100)==1,"Restore sky scaling");
        for(int variant=0;variant<3;++variant) {
            Require(LuoRendererSetSkybox(raw,&detailSettings)==1,"Restore sky settings");
            Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset sky variant");
            for(int i=0;i<8;++i) skyFrame(0);
            auto changedSettings=detailSettings;
            if(variant==0) changedSettings.exposure=-.5f;
            if(variant==1) changedSettings.tint={.7f,1,.9f};
            if(variant==2) changedSettings.texture=skyTexture;
            auto revision=r.skyRevision;
            Require(LuoRendererSetSkybox(raw,&changedSettings)==1 && r.skyRevision==revision+1,"Update sky revision");
            skyFrame(0); Pixels changed=Read(r,r.TargetFor(target));
            Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset sky variant reference");
            skyFrame(0);
            Require(changed.bytes==Read(r,r.TargetFor(target)).bytes,"Sky setting matches fresh history");
        }
        Require(LuoRendererSetSkybox(raw,&detailSettings)==1,"Restore detailed settings");
        // A changed sky must not reuse old background colors, while an identical
        // setting must preserve the accumulated history.
        Require(LuoRendererSetAntialiasingMode(raw,3)==1,"Enable sky change TAA");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset sky change reference");
        for(int i=0;i<8;++i) skyFrame(0);
        Require(LuoRendererSetSkybox(raw,&detailSettings)==1,"Repeat identical sky settings");
        skyFrame(0); Pixels sameSky=Read(r,r.TargetFor(target));
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset uninterrupted sky");
        for(int i=0;i<9;++i) skyFrame(0);
        Require(sameSky.bytes==Read(r,r.TargetFor(target)).bytes,"Identical sky preserves history");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset before sky change");
        for(int i=0;i<8;++i) skyFrame(0);
        Require(LuoRendererResetTemporalHistory(raw,0)==1,"Reset main sky before change");
        for(int i=0;i<8;++i) skyFrame(0,0,true);
        detailSettings.rotationRadians=.37f;
        Require(LuoRendererSetSkybox(raw,&detailSettings)==1,"Rotate sky settings");
        skyFrame(0); Pixels changedSky=Read(r,r.TargetFor(target));
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset changed sky");
        skyFrame(0); Pixels freshSky=Read(r,r.TargetFor(target));
        auto [changeCount,changePeak,changeMean]=skyDiff(changedSky,freshSky);
        std::cout<<"Sky setting change vs fresh: "<<changeCount<<" over 8, peak "<<changePeak<<", mean "<<changeMean<<"\n";
        Require(changePeak<=1 && changeMean<.01,"Changed sky rejects old background history");
        skyFrame(0,0,true); Pixels changedMainSky=Read(r,r.back);
        Require(LuoRendererResetTemporalHistory(raw,0)==1,"Reset changed main sky");
        skyFrame(0,0,true);
        Require(changedMainSky.bytes==Read(r,r.back).bytes,"Sky changes reach each view independently");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset geometry history");
        for(int i=0;i<2;++i) {
            Begin(raw,frame); Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"Track sky foreground"); End(raw);
        }
        detailSettings.tint={.8f,1,1};
        Require(LuoRendererSetSkybox(raw,&detailSettings)==1,"Change sky tint");
        Begin(raw,frame); Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"Track foreground after sky change"); End(raw);
        Require(r.temporalHistories.at(target).sequence==3
            && ReadMotion(r,r.temporalHistories.at(target).motion,160,120)[3]>.99f,"Sky change preserves geometry history");
        for(int i=0;i<8;++i) skyFrame(0);
        Require(LuoRendererSetSkybox(raw,nullptr)==1,"Disable sky");
        skyFrame(0); Pixels disabledSky=Read(r,r.TargetFor(target));
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset disabled sky");
        skyFrame(0);
        Require(disabledSky.bytes==Read(r,r.TargetFor(target)).bytes,"Disable sky rejects old background");
        Require(LuoRendererSetSkybox(raw,&detailSettings)==1,"Restore detailed sky");
        for(int i=0;i<8;++i) skyFrame(0);
        LuoRendererDestroyTexture(raw,detailTexture);
        skyFrame(0); Pixels destroyedSky=Read(r,r.TargetFor(target));
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset destroyed sky");
        skyFrame(0);
        Require(destroyedSky.bytes==Read(r,r.TargetFor(target)).bytes,"Destroy sky texture rejects old background");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset sky history");
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Restore sky AA");
        sky.exposure=0; sky.rotationRadians=XM_PI; sky.tint={1,1,1};
        Require(LuoRendererSetSkybox(raw,&sky)==1,"Restore original sky");
        LuoRendererDestroyTexture(raw,skyTexture);
        Begin(raw,frame); End(raw);
        auto clearSky=Read(r,r.TargetFor(target)).At(5,5);
        Require(clearSky[2]<100,"Destroying sky texture clears skybox");
        Require(LuoRendererSetSkybox(raw,nullptr)==1,"Disable skybox");
        const float hdrPixels[]={4,1,.25f,1, 4,1,.25f,1};
        uint32_t hdr=LuoRendererCreateHdrTexture(raw,2,1,hdrPixels);
        Require(hdr!=0,"Create HDR texture");
        const float invalidHdr[]={-1,0,0,1};
        Require(LuoRendererCreateHdrTexture(raw,1,1,invalidHdr)==0,"Reject negative HDR");
        LuoSkyboxSettings hdrSky{hdr,0,-2,{1,1,1},{}};
        Require(LuoRendererSetSkybox(raw,&hdrSky)==1,"Set HDR sky");
        Begin(raw,frame); End(raw);
        auto hdrSkyPixel=Read(r,r.TargetFor(target)).At(160,120);
        Require(hdrSkyPixel[0]>245 && hdrSkyPixel[1]>125 && hdrSkyPixel[1]<150 &&
            hdrSkyPixel[2]>60 && hdrSkyPixel[2]<85,"HDR sky preserves radiance before exposure");
        Require(LuoRendererSetSkybox(raw,nullptr)==1,"Disable HDR sky");
        // A solid-black camera with no scene geometry, as used by the approved
        // menu branch, remains black through the optional quality passes.
        LuoFrame menuFrame=frame; menuFrame.clearColor={0,0,0,1};
        auto requireBlackMenu=[&] {
            Begin(raw,menuFrame); End(raw);
            auto pixels=Read(r,r.TargetFor(target));
            for (size_t i=0;i<pixels.bytes.size();i+=4)
                Require(pixels.bytes[i]==0 && pixels.bytes[i+1]==0 && pixels.bytes[i+2]==0,
                    "Black menu camera");
        };
        requireBlackMenu();
        LuoPostSettings menuPost{0,.5f,.8f,.25f,1};
        LuoAmbientOcclusionSettings menuAo{.5f,1,.01f,16};
        Require(LuoRendererSetPostProcess(raw,&menuPost)==1,"Menu post");
        Require(LuoRendererSetAmbientOcclusion(raw,&menuAo)==1,"Menu SSAO");
        if (msaa4) Require(LuoRendererSetSamples(raw,4)==1,"Menu MSAA");
        requireBlackMenu();
        Require(LuoRendererSetSamples(raw,1)==1,"Restore menu MSAA");
        Require(LuoRendererSetAmbientOcclusion(raw,nullptr)==1,"Restore menu SSAO");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1,"Restore menu post");

        // Screen sprites use top-left coordinates and straight alpha after post-processing.
        const uint8_t spritePixels[]={255,0,0,255, 0,255,0,255, 0,0,255,255, 255,255,255,255};
        uint32_t spriteImage=LuoRendererCreateTexture(raw,2,2,spritePixels,1);
        Require(spriteImage!=0,"Create sprite texture");
        LuoScreenSprite sprite{{0,0,1,1},{0,0,1,1},{1,1,1,1},spriteImage};
        Require(LuoRendererDrawScreenSprite(raw,&sprite)==0,"Reject sprite outside frame");
        LuoFrame spriteFrame=frame; spriteFrame.clearColor={0,0,0,1};
        auto beforeSpriteFeedback=Read(r,r.TargetFor(target)).bytes;
        Begin(raw,spriteFrame);
        LuoScreenSprite invalidSprite=sprite; invalidSprite.rect.z=0;
        Require(LuoRendererDrawScreenSprite(raw,&invalidSprite)==0,"Reject empty sprite");
        invalidSprite=sprite; invalidSprite.color.w=2;
        Require(LuoRendererDrawScreenSprite(raw,&invalidSprite)==0,"Reject invalid sprite alpha");
        invalidSprite=sprite; invalidSprite.texture=target;
        Require(LuoRendererDrawScreenSprite(raw,&invalidSprite)==0,"Reject target as sprite image");
        End(raw);
        Require(Read(r,r.TargetFor(target)).bytes==beforeSpriteFeedback,"Rejected feedback preserves target");
        Begin(raw,spriteFrame);
        Require(LuoRendererDrawScreenSprite(raw,&sprite)==1,"Queue textured sprite");
        End(raw);
        auto spriteImagePixels=Read(r,r.TargetFor(target));
        auto redCorner=spriteImagePixels.At(80,60), greenCorner=spriteImagePixels.At(240,60);
        auto blueCorner=spriteImagePixels.At(80,180), whiteCorner=spriteImagePixels.At(240,180);
        Require(redCorner[0]>245 && redCorner[1]<15 && greenCorner[1]>245 && greenCorner[0]<15 &&
            blueCorner[2]>245 && blueCorner[0]<15 && whiteCorner[0]>245 && whiteCorner[1]>245 &&
            whiteCorner[2]>245,"Sprite UV orientation");
        LuoPostSettings spritePost{2,.5f,.2f,.6f,1};
        Require(LuoRendererSetPostProcess(raw,&spritePost)==1,"Sprite scene post");
        Require(LuoRendererSetAmbientOcclusion(raw,&menuAo)==1,"Sprite scene SSAO");
        if (msaa4) Require(LuoRendererSetSamples(raw,4)==1,"Sprite scene MSAA");
        spriteFrame.clearColor={0,0,1,1};
        LuoScreenSprite solid{{.25f,.25f,.5f,.5f},{0,0,1,1},{1,0,0,.5f},0};
        Begin(raw,spriteFrame);
        Require(LuoRendererDrawScreenSprite(raw,&solid)==1,"Queue solid sprite");
        End(raw);
        auto blend=Read(r,r.TargetFor(target));
        auto spriteCenter=blend.At(160,120);
        // The sprite is unaffected by exposure and tone mapping. The background
        // is post-processed, so test the red channel and the unoccluded outside.
        Require(std::abs(int(spriteCenter[0])-srgbByte(.5f))<=3 && spriteCenter[1]<3 &&
            blend.At(20,20)[0]<3,"Sprite after post and rectangle bounds");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1,"Restore sprite post");
        Require(LuoRendererSetAmbientOcclusion(raw,nullptr)==1,"Restore sprite SSAO");
        Require(LuoRendererSetSamples(raw,1)==1,"Restore sprite MSAA");
        sprite.uv={1,0,-1,1};
        Begin(raw,spriteFrame);
        Require(LuoRendererDrawScreenSprite(raw,&sprite)==1,"Queue flipped sprite");
        End(raw);
        auto flipped=Read(r,r.TargetFor(target)).At(79,59);
        Require(flipped[0]<15 && flipped[1]>245 && flipped[2]<15,"Horizontal sprite UV flip");
        solid.rect={0,0,1,1}; solid.color={1,0,0,.5f};
        Begin(raw,spriteFrame);
        Require(LuoRendererDrawScreenSprite(raw,&sprite)==1,"Queue first sprite");
        Require(LuoRendererDrawScreenSprite(raw,&solid)==1,"Queue second sprite");
        End(raw);
        auto layered=Read(r,r.TargetFor(target)).At(79,59);
        Require(std::abs(int(layered[0])-srgbByte(.5f))<=3 &&
            std::abs(int(layered[1])-srgbByte(.5f))<=3 && layered[2]<3,
            "Sprite order and straight alpha blending");
        LuoScreenSprite gradient{{0,0,1,1},{0,0,1,1},{1,1,1,1},0};
        LuoVec4 opacity{0,1,0,1}, badOpacity{0,1,2,1};
        spriteFrame.clearColor={0,0,0,1};
        Begin(raw,spriteFrame);
        Require(LuoRendererDrawScreenSpriteGradient(raw,&gradient,nullptr)==0,"Reject null sprite opacity");
        Require(LuoRendererDrawScreenSpriteGradient(raw,&gradient,&badOpacity)==0,"Reject invalid sprite opacity");
        Require(LuoRendererDrawScreenSpriteGradient(raw,&gradient,&opacity)==1,"Queue gradient sprite");
        End(raw);
        auto gradientPixels=Read(r,r.TargetFor(target));
        Require(std::abs(int(gradientPixels.At(79,59)[0])-srgbByte(79.5f/320))<=3 &&
            std::abs(int(gradientPixels.At(240,180)[0])-srgbByte(240.5f/320))<=3,
            "Horizontal sprite opacity gradient");
        opacity={0,1,1,0};
        Begin(raw,spriteFrame);
        Require(LuoRendererDrawScreenSpriteGradient(raw,&gradient,&opacity)==1,"Queue corner gradient");
        End(raw);
        auto cornerGradient=Read(r,r.TargetFor(target));
        Require(cornerGradient.At(160,120)[0]>250,"Triangle corner opacity");
        // Scissoring preserves the original triangle interpolation and UVs.
        LuoVec4 clip{.25f,.25f,.5f,.5f}, emptyClip{2,2,.5f,.5f}, invalidClip{0,0,0,1};
        Begin(raw,spriteFrame);
        Require(LuoRendererDrawScreenSpriteClipped(raw,&gradient,&opacity,nullptr)==0,"Reject null clip");
        Require(LuoRendererDrawScreenSpriteClipped(raw,&gradient,&opacity,&invalidClip)==0,"Reject empty clip");
        Require(LuoRendererDrawScreenSpriteClipped(raw,&gradient,&opacity,&emptyClip)==1,"Queue offscreen clip");
        Require(LuoRendererDrawScreenSpriteClipped(raw,&gradient,&opacity,&clip)==1,"Queue clipped gradient");
        End(raw);
        auto clippedGradient=Read(r,r.TargetFor(target));
        for (UINT y=0;y<240;++y) for (UINT x=0;x<320;++x) {
            auto actual=clippedGradient.At(x,y);
            if (x>=80 && x<240 && y>=60 && y<180)
                Require(actual==cornerGradient.At(x,y),"Clip preserves gradient interpolation");
            else Require(actual[0]==0 && actual[1]==0 && actual[2]==0,"Clip bounds");
        }
        LuoScreenSprite cornerSprite{{0,0,.1f,.1f},{0,0,1,1},{0,0,1,1},0};
        Begin(raw,spriteFrame);
        Require(LuoRendererDrawScreenSpriteClipped(raw,&sprite,&opacity,&clip)==1,"Queue clipped texture");
        Require(LuoRendererDrawScreenSprite(raw,&cornerSprite)==1,"Queue unscissored sprite");
        End(raw);
        auto restored=Read(r,r.TargetFor(target));
        Require(restored.At(10,10)[2]>250 && restored.At(70,70)[2]==0 &&
            restored.At(160,120)[0]>0,"Scissor reset and clipped texture");
        // UI textures with mipmaps disabled keep their base-level detail when minified.
        uint8_t uiPixels[16*16*4]{};
        for (int y=0;y<16;++y) for (int x=0;x<16;++x) {
            int p=(y*16+x)*4;
            uint8_t value=(x%4==1 || x%4==2) && (y%4==1 || y%4==2) ? 255 : 0;
            uiPixels[p]=uiPixels[p+1]=uiPixels[p+2]=value; uiPixels[p+3]=255;
        }
        uint32_t uiImage=LuoRendererCreateTexture(raw,16,16,uiPixels,1);
        Require(uiImage!=0,"Create minified UI texture");
        LuoScreenSprite minified{{100.f/320,100.f/240,4.f/320,4.f/240},{0,0,1,1},{1,1,1,1},uiImage};
        Begin(raw,spriteFrame);
        Require(LuoRendererDrawScreenSprite(raw,&minified)==1,"Queue minified UI texture");
        End(raw);
        Require(Read(r,r.TargetFor(target)).At(101,101)[0]>250,"UI sprite samples mip level zero");
        LuoRendererDestroyTexture(raw,uiImage);
        LuoRendererDestroyTexture(raw,spriteImage);


        LuoFrame envFrame=frame; envFrame.lightIntensity=0; envFrame.ambient={0,0,0};
        LuoDraw envQuad=Quad(mesh,{1,1,1,1},2);
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[0]<5,"No environment lighting by default");
        LuoEnvironmentSettings env{hdr,0,.5f,0,{1,1,1},0};
        Require(LuoRendererSetEnvironmentLighting(raw,&env)==1,"Build environment lighting");
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        auto envDiffuse=Read(r,r.TargetFor(target)).At(160,120);
        Require(envDiffuse[0]>225 && envDiffuse[1]>135 && envDiffuse[1]<225 &&
            envDiffuse[2]>35 && envDiffuse[2]<envDiffuse[1],"Diffuse environment lighting");
        LuoVec3 zeroProbe[9]{};
        Require(LuoRendererSetAmbientProbe(raw,zeroProbe,9)==1,"Set zero diffuse probe");
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        auto specOnly=Read(r,r.TargetFor(target)).At(160,120);
        Require(specOnly[0]>10 && specOnly[0]<160,"Probe replaces diffuse IBL and preserves specular");
        Require(LuoRendererSetAmbientProbe(raw,nullptr,0)==1,"Restore diffuse IBL");
        envQuad.material.metallic=1; envQuad.material.smoothness=1;
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        auto envSpec=Read(r,r.TargetFor(target)).At(160,120);
        Require(envSpec[0]>180 && envSpec[1]>70 && envSpec[2]>20,"Specular environment lighting");
        envQuad.material.baseColor={.5f,.5f,.5f,1}; envQuad.material.smoothness=.5f;
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        auto envRough=Read(r,r.TargetFor(target)).At(160,120);
        const float envChannels[]={4,1,.25f};
        for (int c=0;c<3;++c)
            Require(std::abs(int(envRough[c])-srgbByte(envChannels[c]*.5f*.5f/1.0625f))<=4,
                "URP environment roughness response");
        envQuad.material.baseColor={1,1,1,1}; envQuad.material.smoothness=1;
        env.tint={0,1,1}; env.intensity=.25f;
        Require(LuoRendererSetEnvironmentLighting(raw,&env)==1,"Update environment tint");
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        auto tinted=Read(r,r.TargetFor(target)).At(160,120);
        Require(tinted[0]<5 && tinted[1]>40,"Environment tint and intensity");
        env.intensity=-1;
        Require(LuoRendererSetEnvironmentLighting(raw,&env)==0,"Reject invalid environment");
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[1]>40,"Rejected environment preserves previous settings");
        LuoRendererDestroyTexture(raw,hdr);
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[1]<5,"Destroying environment source disables lighting");
        Require(LuoRendererSetEnvironmentLighting(raw,nullptr)==1,"Disable environment");
        uint8_t directionalPixels[16*8*4]{};
        for (int y=0;y<8;++y) for (int x=0;x<16;++x) {
            int i=(y*16+x)*4; bool redStripe=x>=4 && x<12;
            directionalPixels[i]=redStripe?255:0; directionalPixels[i+2]=redStripe?0:255; directionalPixels[i+3]=255;
        }
        uint32_t directional=LuoRendererCreateTexture(raw,16,8,directionalPixels,1);
        Require(directional!=0,"Create directional environment");
        env={directional,0,1,0,{1,1,1},0};
        Require(LuoRendererSetEnvironmentLighting(raw,&env)==1,"Build directional environment");
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        auto envBlue=Read(r,r.TargetFor(target)).At(160,120);
        Require(envBlue[2]>150 && envBlue[0]<40,"Specular environment direction");
        env.rotationRadians=XM_PI;
        Require(LuoRendererSetEnvironmentLighting(raw,&env)==1,"Rotate environment");
        Begin(raw,envFrame); Draw(raw,envQuad); End(raw);
        auto envRed=Read(r,r.TargetFor(target)).At(160,120);
        Require(envRed[0]>150 && envRed[2]<40,"Specular environment rotation");
        Require(LuoRendererSetEnvironmentLighting(raw,nullptr)==1,"Disable directional environment");
        LuoRendererDestroyTexture(raw,directional);
        LuoFrame localFrame=frame; localFrame.lightIntensity=0; localFrame.ambient={0,0,0};
        LuoDraw localQuad=Quad(mesh,{1,1,1,1},2);
        LuoLocalLight light{}; light.position={0,0,0}; light.range=4; light.color={1,0,0};
        light.intensity=3; light.direction={0,0,1}; light.cosOuter=.8f; light.cosInner=.95f;
        Require(LuoRendererSetLocalLights(raw,&light,1)==1,"Set point light");
        Begin(raw,localFrame); Draw(raw,localQuad); End(raw);
        auto pointPixel=Read(r,r.TargetFor(target)).At(160,120);
        Require(pointPixel[0]>40 && pointPixel[1]<5 && pointPixel[2]<5,"Point light color");
        LuoLocalLight pair[2]={light,light}; pair[1].color={0,1,0};
        Require(LuoRendererSetLocalLights(raw,pair,2)==1,"Set two point lights");
        Begin(raw,localFrame); Draw(raw,localQuad); End(raw);
        auto combined=Read(r,r.TargetFor(target)).At(160,120);
        Require(combined[0]>40 && combined[1]>40 && combined[2]<5,"Local lights accumulate");
        Require(LuoRendererSetLocalLights(raw,nullptr,1)==0,"Reject missing lights");
        Begin(raw,localFrame); Draw(raw,localQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[1]>40,"Rejected lights preserve prior state");
        light.type=1;
        Require(LuoRendererSetLocalLights(raw,&light,1)==1,"Set spot light");
        Begin(raw,localFrame); Draw(raw,localQuad); End(raw);
        auto spotPixel=Read(r,r.TargetFor(target)).At(160,120);
        Require(spotPixel[0]>40,"Spot light facing surface");
        light.direction={0,0,-1};
        Require(LuoRendererSetLocalLights(raw,&light,1)==1,"Reverse spot");
        Begin(raw,localFrame); Draw(raw,localQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[0]<5,"Spot cone exclusion");
        light.type=0; light.range=1;
        Require(LuoRendererSetLocalLights(raw,&light,1)==1,"Limit point range");
        Begin(raw,localFrame); Draw(raw,localQuad); End(raw);
        Require(Read(r,r.TargetFor(target)).At(160,120)[0]<5,"Point range exclusion");
        Require(LuoRendererSetLocalLights(raw,nullptr,1)==0,"Reject missing lights");
        Require(LuoRendererSetLocalLights(raw,nullptr,0)==1,"Clear local lights");
        LuoAmbientOcclusionSettings ao{.9f,2,.015f,16};
        if (msaa4) Require(LuoRendererSetSamples(raw,4)==1,"Enable MSAA for decal");
        Require(LuoRendererSetAmbientOcclusion(raw,&ao)==1,"Enable SSAO");
        LuoPostSettings identityPost{0,0,1,0,0};
        Require(LuoRendererSetPostProcess(raw,&identityPost)==1,"Enable identity post");
        Begin(raw,frame); Draw(raw,green); Require(LuoRendererDrawDecal(raw,&decal)==1,"Queue MSAA decal"); End(raw);
        center=Read(r,r.TargetFor(target)).At(160,120);
        Require(center[0]>230 && center[1]<15,"MSAA depth resolve, decal and post");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1,"Disable identity post");
        Require(LuoRendererSetAmbientOcclusion(raw,nullptr)==1,"Disable SSAO");
        Require(LuoRendererSetSamples(raw,1)==1,"Disable MSAA after decal");
        LuoDraw overlay=Quad(mesh,{0,0,1,1},4); overlay.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        Begin(raw,frame); Draw(raw,green); Require(LuoRendererDrawOverlay(raw,&overlay,&frame)==1,"Queue overlay"); End(raw);
        image=Read(r,r.TargetFor(target)); center=image.At(160,120);
        Require(center[2]>240 && center[0]<10,"Overlay depth reset");

        LuoPostSettings post{1, .5f, .2f, .1f, 1};
        Require(LuoRendererSetPostProcess(raw,&post)==1,"Enable post");
        Begin(raw,frame); Draw(raw,green); End(raw); image=Read(r,r.TargetFor(target));
        Require(image.At(160,120)[1]>60,"Post-processing");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1,"Disable post");

        // Per-channel extraction admits saturated blue, whose luminance is below the threshold.
        LuoFrame bloomFrame=frame; bloomFrame.clearColor={0,0,.8f,1};
        LuoPostSettings bloomSettings{0,0,.5f,0,0};
        Require(LuoRendererSetPostProcess(raw,&bloomSettings)==1,"Set bloom baseline");
        Begin(raw,bloomFrame); End(raw);
        auto noBloom=Read(r,r.TargetFor(target)).At(160,120);
        bloomSettings.bloomIntensity=.5f;
        Require(LuoRendererSetPostProcess(raw,&bloomSettings)==1,"Enable bloom");
        Begin(raw,bloomFrame); End(raw);
        auto withBloom=Read(r,r.TargetFor(target)).At(160,120);
        Require(withBloom[2]>noBloom[2]+12 && withBloom[0]<4 && withBloom[1]<4,"Per-channel bloom extraction");
        bloomFrame.clearColor.w=0;
        Begin(raw,bloomFrame); End(raw);
        auto maskedBloom=Read(r,r.TargetFor(target)).At(160,120);
        Require(std::abs(int(maskedBloom[2])-int(noBloom[2]))<=2,"Source alpha masks bloom");
        bloomFrame.clearColor.w=1; bloomSettings.bloomThreshold=1;
        Require(LuoRendererSetPostProcess(raw,&bloomSettings)==1,"Set bloom threshold");
        Begin(raw,bloomFrame); End(raw);
        auto highThreshold=Read(r,r.TargetFor(target)).At(160,120);
        Require(std::abs(int(highThreshold[2])-int(noBloom[2]))<=2,"Bloom threshold");
        // URP Gaussian uses a gamma-space threshold and ignores source alpha for an opaque camera.
        Require(LuoRendererSetBloomFilter(raw,2)==0,"Reject invalid bloom filter");
        Require(LuoRendererSetBloomFilter(raw,1)==1,"Select URP Gaussian");
        bloomFrame.clearColor={0,0,.8f,1}; bloomSettings={0,.5f,.9f,0,0};
        Require(LuoRendererSetPostProcess(raw,&bloomSettings)==1,"Set URP bloom");
        Begin(raw,bloomFrame); End(raw);
        auto urpBloom=Read(r,r.TargetFor(target)).At(160,120);
        Require(urpBloom[2]>noBloom[2]+4 && urpBloom[0]<3 && urpBloom[1]<3,"URP soft knee");
        bloomFrame.clearColor.w=0;
        Begin(raw,bloomFrame); End(raw);
        auto transparentUrp=Read(r,r.TargetFor(target)).At(160,120);
        Require(std::abs(int(transparentUrp[2])-int(urpBloom[2]))<=2,"URP opaque-camera alpha");
        bloomSettings.bloomThreshold=2;
        Require(LuoRendererSetPostProcess(raw,&bloomSettings)==1,"Set URP high threshold");
        Begin(raw,bloomFrame); End(raw);
        auto urpHigh=Read(r,r.TargetFor(target)).At(160,120);
        Require(std::abs(int(urpHigh[2])-int(noBloom[2]))<=2,"URP gamma threshold");
        bloomFrame.clearColor={0,0,0,1}; bloomSettings={0,0,.5f,0,0};
        LuoDraw bright=Quad(mesh,{1,0,0,1},2);
        bright.world=StoreMatrix(XMMatrixScaling(.22f,.22f,1)*XMMatrixTranslation(0,0,2));
        bright.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        Require(LuoRendererSetPostProcess(raw,&bloomSettings)==1,"URP spatial baseline");
        Begin(raw,bloomFrame); Draw(raw,bright); End(raw);
        auto unfiltered=Read(r,r.TargetFor(target));
        bloomSettings.bloomIntensity=1;
        Require(LuoRendererSetPostProcess(raw,&bloomSettings)==1,"URP spatial bloom");
        Begin(raw,bloomFrame); Draw(raw,bright); End(raw);
        auto spread=Read(r,r.TargetFor(target));
        bool outside=false;
        for (int x=130;x<142;++x)
            if (spread.At(x,120)[0]>unfiltered.At(x,120)[0]+3) outside=true;
        Require(outside,"URP pyramid spreads bright geometry");
        Require(LuoRendererSetPostProcess(raw,nullptr)==1,"Disable bloom");
        Require(r.bloomFilter==0,"Disabling post restores default bloom filter");
        Begin(raw,frame); Draw(raw,green); End(raw);

        frame.target=0; LuoDraw sample=Quad(mesh,{1,1,1,1},2); sample.material.baseTexture=target;
        sample.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        Begin(raw,frame); Draw(raw,sample); End(raw);
        image=Read(r,r.back); Require(image.At(320,240)[1]>60,"Sample offscreen target");
        frame.target=target; Begin(raw,frame);
        Require(LuoRendererDraw(raw,&sample)==0,"Reject target feedback"); End(raw);
        Require(LuoRendererPresent(raw,0)==1,"Present");

        // Lit geometry for a reproducible image of the rendered buffer.
        const LuoVertex cubeV[] = {
            {{-1,-1,-1},{0,0,-1},0,1},{{-1,1,-1},{0,0,-1},0,0},{{1,1,-1},{0,0,-1},1,0},{{1,-1,-1},{0,0,-1},1,1},
            {{1,-1,1},{0,0,1},0,1},{{1,1,1},{0,0,1},0,0},{{-1,1,1},{0,0,1},1,0},{{-1,-1,1},{0,0,1},1,1},
            {{-1,-1,1},{-1,0,0},0,1},{{-1,1,1},{-1,0,0},0,0},{{-1,1,-1},{-1,0,0},1,0},{{-1,-1,-1},{-1,0,0},1,1},
            {{1,-1,-1},{1,0,0},0,1},{{1,1,-1},{1,0,0},0,0},{{1,1,1},{1,0,0},1,0},{{1,-1,1},{1,0,0},1,1},
            {{-1,1,-1},{0,1,0},0,1},{{-1,1,1},{0,1,0},0,0},{{1,1,1},{0,1,0},1,0},{{1,1,-1},{0,1,0},1,1},
            {{-1,-1,1},{0,-1,0},0,1},{{-1,-1,-1},{0,-1,0},0,0},{{1,-1,-1},{0,-1,0},1,0},{{1,-1,1},{0,-1,0},1,1}
        };
        uint32_t cubeIx[36]; for (uint32_t face=0;face<6;++face) {
            uint32_t b=face*4, o=face*6; cubeIx[o]=b; cubeIx[o+1]=b+1; cubeIx[o+2]=b+2;
            cubeIx[o+3]=b; cubeIx[o+4]=b+2; cubeIx[o+5]=b+3;
        }
        uint32_t cube=LuoRendererCreateMesh(raw,cubeV,24,cubeIx,36); Require(cube!=0,"Create cube");
        frame.target=0;
        XMVECTOR eye=XMVectorSet(4,3,-6,1), at=XMVectorSet(0,.3f,0,1), up=XMVectorSet(0,1,0,0);
        frame.viewProjection=StoreMatrix(XMMatrixLookAtLH(eye,at,up)*XMMatrixPerspectiveFovLH(XM_PIDIV4,4.f/3,.1f,100));
        frame.cameraPosition={4,3,-6}; frame.lightDirection={.5f,-1,.4f}; frame.lightIntensity=3;
        frame.clearColor={.035f,.055f,.08f,1};
        LuoDraw floor=Quad(cube,{.32f,.36f,.4f,1},0);
        floor.world=StoreMatrix(XMMatrixScaling(5,.1f,5)*XMMatrixTranslation(0,-1.1f,0));
        LuoDraw box=Quad(cube,{.12f,.45f,.8f,1},0);
        box.world=StoreMatrix(XMMatrixRotationY(.35f)*XMMatrixTranslation(-.8f,0,0));
        box.normalMatrix=StoreMatrix(XMMatrixRotationY(.35f));
        box.material.metallic=.3f; box.material.smoothness=.65f;
        LuoDraw smallBox=Quad(cube,{.9f,.32f,.08f,1},0);
        smallBox.world=StoreMatrix(XMMatrixScaling(.5f,.5f,.5f)*XMMatrixTranslation(1,-.5f,.5f));
        LuoSkinnedVertex skinCubeV[24]{};
        for (int i=0;i<24;++i) { skinCubeV[i].vertex=cubeV[i]; skinCubeV[i].weights[0]=1; }
        uint32_t skinCube=LuoRendererCreateSkinnedMesh(raw,skinCubeV,24,cubeIx,36,1);
        Require(skinCube!=0,"Create skinned cube");
        LuoMat4 cubePose=StoreMatrix(XMMatrixTranslation(.35f,0,0));
        Require(LuoRendererSetSkinPose(raw,skinCube,&cubePose,1)==1,"Set cube pose");
        LuoDraw posedBox=box; posedBox.mesh=skinCube;
        LuoDraw staticBox=box; staticBox.world=StoreMatrix(Matrix(cubePose)*Matrix(box.world));
        LuoAmbientOcclusionSettings skinAo{1,2,.01f,16};
        Require(LuoRendererSetAmbientOcclusion(raw,&skinAo)==1,"Skinned SSAO");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,staticBox); End(raw);
        auto staticImage=Read(r,r.back);
        Begin(raw,frame); Draw(raw,floor); Draw(raw,posedBox); End(raw);
        auto posedImage=Read(r,r.back);
        size_t skinDiff=0;
        for (size_t i=0;i<staticImage.bytes.size();i+=4)
            if (std::abs(int(staticImage.bytes[i])-int(posedImage.bytes[i]))>12 ||
                std::abs(int(staticImage.bytes[i+1])-int(posedImage.bytes[i+1]))>12) ++skinDiff;
        Require(skinDiff<500,"Skinned shadow and normals match static geometry");
        Require(LuoRendererSetAmbientOcclusion(raw,nullptr)==1,"Disable skinned SSAO");
        LuoRendererDestroyMesh(raw,skinCube);
        LuoFrame aoFrame=frame; aoFrame.lightIntensity=0; aoFrame.ambient={1,1,1};
        LuoDraw aoFloor=floor, aoBox=box;
        aoFloor.material.baseColor={.7f,.7f,.7f,1}; aoBox.material.baseColor={.7f,.7f,.7f,1};
        Begin(raw,aoFrame); Draw(raw,aoFloor); Draw(raw,aoBox); End(raw);
        Pixels noAo=Read(r,r.back);
        ao={1.2f,3.f,.01f,32};
        Require(LuoRendererSetAmbientOcclusion(raw,&ao)==1,"Enable scene SSAO");
        Begin(raw,aoFrame); Draw(raw,aoFloor); Draw(raw,aoBox); End(raw);
        Pixels withAo=Read(r,r.back);
        size_t occluded=0;
        for (size_t i=0;i<noAo.bytes.size();i+=4)
            if (int(noAo.bytes[i])-int(withAo.bytes[i])>8) ++occluded;
        Require(occluded>30,"SSAO contact darkening");
        Require(LuoRendererSetAmbientOcclusion(raw,nullptr)==1,"Disable scene SSAO");
        LuoFrame directFrame=frame; directFrame.ambient={0,0,0};
        Begin(raw,directFrame); Draw(raw,floor); Draw(raw,box); End(raw);
        Pixels directOnly=Read(r,r.back);
        Require(LuoRendererSetAmbientOcclusion(raw,&ao)==1,"Enable direct-only SSAO");
        Begin(raw,directFrame); Draw(raw,floor); Draw(raw,box); End(raw);
        Pixels directWithAo=Read(r,r.back);
        Require(directOnly.bytes==directWithAo.bytes,"SSAO must preserve direct lighting");
        if (msaa4) Require(LuoRendererSetSamples(raw,4)==1,"Enable scene MSAA");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        if (qualityPath) SaveBmp(Read(r,r.back),qualityPath);
        Require(LuoRendererSetAmbientOcclusion(raw,nullptr)==1,"Disable direct-only SSAO");
        Require(LuoRendererSetSamples(raw,1)==1,"Disable scene MSAA");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        Pixels withShadow=Read(r,r.back);
        LuoDraw noShadowBox=box; noShadowBox.material.flags|=LUO_RENDER_NO_SHADOW;
        Begin(raw,frame); Draw(raw,floor); Draw(raw,noShadowBox); Draw(raw,smallBox); End(raw);
        Pixels withoutShadow=Read(r,r.back);
        size_t shadowPixels=0;
        for (size_t p=0;p<withShadow.bytes.size();p+=4)
            if (int(withoutShadow.bytes[p])+int(withoutShadow.bytes[p+1])+int(withoutShadow.bytes[p+2]) -
                int(withShadow.bytes[p])-int(withShadow.bytes[p+1])-int(withShadow.bytes[p+2])>60) ++shadowPixels;
        Require(shadowPixels>30,"Directional shadow");
        Require(LuoRendererSetShadowResolution(raw,1536)==0,"Reject invalid shadow resolution");
        Require(LuoRendererSetShadowResolution(raw,1024)==1,"Set 1024 shadow resolution");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        Pixels lowShadow=Read(r,r.back);
        Require(LuoRendererSetShadowResolution(raw,4096)==1,"Set 4096 shadow resolution");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        Pixels highShadow=Read(r,r.back);
        size_t shadowChanges=0;
        for (size_t p=0;p<lowShadow.bytes.size();p+=4)
            if (std::abs(int(lowShadow.bytes[p])-int(highShadow.bytes[p]))>8) ++shadowChanges;
        Require(shadowChanges>5,"Shadow resolution changes rendered edges");
        Require(LuoRendererSetShadowResolution(raw,2048)==1,"Restore 2048 shadow resolution");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        Require(Read(r,r.back).bytes==withShadow.bytes,"Restored shadow resolution");
        Require(LuoRendererSetRenderScale(raw,49)==0 && LuoRendererSetRenderScale(raw,101)==0,"Reject invalid render scale");
        LuoFrame offFrame=frame; offFrame.target=target;
        Begin(raw,offFrame); Draw(raw,floor); Draw(raw,box); End(raw);
        Pixels offFull=Read(r,r.TargetFor(target));
        Require(LuoRendererSetRenderScale(raw,50)==1,"Set 50 percent render scale");
        Begin(raw,offFrame); Draw(raw,floor); Draw(raw,box); End(raw);
        Require(Read(r,r.TargetFor(target)).bytes==offFull.bytes,"Offscreen target retains its own size");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        Pixels half=Read(r,r.back); size_t scaleChanges=0;
        for (size_t p=0;p<half.bytes.size();p+=4)
            if (std::abs(int(half.bytes[p])-int(withShadow.bytes[p]))>8) ++scaleChanges;
        Require(scaleChanges>100,"Render scale changes scene pixels");
        Require(LuoRendererSetUpscalingMode(raw,3)==0,"Reject invalid upscaling mode");
        Require(LuoRendererSetUpscalingMode(raw,1)==1,"Enable FSR1");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        Pixels fsr=Read(r,r.back); size_t fsrChanges=0;
        for (size_t p=0;p<half.bytes.size();p+=4)
            if (std::abs(int(half.bytes[p])-int(fsr.bytes[p]))>8) ++fsrChanges;
        Require(fsrChanges>100,"FSR1 changes spatial reconstruction");
        Require(LuoRendererSetUpscalingMode(raw,0)==1,"Restore linear upscaling");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        Require(Read(r,r.back).bytes==half.bytes,"Restored linear upscaling");
        // Temporal reconstruction keeps output-sized history and tracks input-sized motion.
        Require(LuoRendererSetUpscalingMode(raw,2)==1,"Enable temporal upscaling");
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Temporal upscaling provides its own AA");
        Begin(raw,frame);
        Require(LuoRendererDrawTracked(raw,&box,123,nullptr,nullptr)==1,"First temporal upscale draw");
        Draw(raw,floor); Draw(raw,smallBox); End(raw);
        auto& upscaleHistory=r.temporalHistories.at(0);
        Require(upscaleHistory.width==320 && upscaleHistory.height==240
            && upscaleHistory.outputWidth==640 && upscaleHistory.outputHeight==480
            && upscaleHistory.color[0].width==640 && upscaleHistory.depth[0].height==480
            && upscaleHistory.motion.width==320 && upscaleHistory.sequence==1,"Temporal upscale resource sizes");
        Pixels upscaleFirst=Read(r,r.back);
        for(int i=0;i<7;++i) {
            Begin(raw,frame);
            Require(LuoRendererDrawTracked(raw,&box,123,nullptr,nullptr)==1,"Stable temporal upscale draw");
            Draw(raw,floor); Draw(raw,smallBox); End(raw);
        }
        Pixels upscaleStable=Read(r,r.back); size_t temporalChanges=0;
        for(size_t p=0;p<upscaleFirst.bytes.size();p+=4)
            if(std::abs(int(upscaleFirst.bytes[p])-int(upscaleStable.bytes[p]))>3) ++temporalChanges;
        Require(temporalChanges>100 && upscaleHistory.sequence==0,"Temporal upscale accumulates samples");
        Require(LuoRendererResetTemporalHistory(raw,0)==1,"Reset temporal upscale");
        Begin(raw,frame);
        Require(LuoRendererDrawTracked(raw,&box,123,nullptr,nullptr)==1,"Repeat first temporal upscale");
        Draw(raw,floor); Draw(raw,smallBox); End(raw);
        Require(Read(r,r.back).bytes==upscaleFirst.bytes,"Temporal upscale reset is reproducible");
        Begin(raw,offFrame); Draw(raw,floor); Draw(raw,box); End(raw);
        Require(!r.temporalHistories.contains(target),"Temporal upscaling leaves offscreen views independent");
        Require(LuoRendererSetAntialiasingMode(raw,2)==1,"Enable SMAA for offscreen views");
        Begin(raw,frame);
        Require(LuoRendererDrawTracked(raw,&box,123,nullptr,nullptr)==1,"Temporal overrides spatial AA on main view");
        Draw(raw,floor); Draw(raw,smallBox); End(raw);
        Require(r.temporalHistories.at(0).sequence==2,"Temporal history survives spatial AA selection");
        Require(!r.gbuffers.at(0).fullPrecision,"Temporal upscale uses compact GBuffer");
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Restore AA off");
        LuoFrame upscaleFrame=fxaaFrame; upscaleFrame.target=0;
        Require(LuoRendererResetTemporalHistory(raw,0)==1,"Reset upscale motion");
        Begin(raw,upscaleFrame); Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"First upscale motion"); End(raw);
        Begin(raw,upscaleFrame); Require(LuoRendererDrawTracked(raw,&taaMoved,42,nullptr,nullptr)==1,"Move upscale motion"); End(raw);
        auto upscaleMotion=ReadMotion(r,r.temporalHistories.at(0).motion,160,120);
        Require(upscaleMotion[0]<-.01f && upscaleMotion[3]>.99f,"Temporal upscale motion");
        if(supported&4) {
            Require(LuoRendererSetSamples(raw,4)==1,"Temporal upscale MSAA");
            Begin(raw,upscaleFrame); Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"First MSAA upscale"); End(raw);
            Begin(raw,upscaleFrame); Require(LuoRendererDrawTracked(raw,&taaMoved,42,nullptr,nullptr)==1,"Moving MSAA upscale"); End(raw);
            Require(ReadMotion(r,r.temporalHistories.at(0).motion,160,120)[3]>.99f,"MSAA upscale motion");
            Require(LuoRendererSetSamples(raw,1)==1,"Restore upscale samples");
        }
        Require(LuoRendererSetUpscalingMode(raw,0)==1 && !r.temporalHistories.contains(0),"Switching upscalers releases history");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        Require(Read(r,r.back).bytes==half.bytes,"Restored spatial path after temporal upscaling");
        // Main-view render scale must not reset an independent offscreen TAA history.
        Require(LuoRendererSetAntialiasingMode(raw,3)==1,"Enable offscreen TAA");
        auto renderOffTaa=[&] {
            Begin(raw,fxaaFrame);
            Require(LuoRendererDrawTracked(raw,&edge,42,nullptr,nullptr)==1,"Draw offscreen TAA");
            End(raw);
        };
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset offscreen reference");
        for(int i=0;i<4;++i) renderOffTaa();
        Pixels offReference=Read(r,r.TargetFor(target));
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset offscreen replay");
        for(int i=0;i<3;++i) renderOffTaa();
        Begin(raw,frame);
        Require(LuoRendererDrawTracked(raw,&box,123,nullptr,nullptr)==1,"Draw main before scale change");
        End(raw);
        Require(r.temporalHistories.contains(0),"Main history exists before scale change");
        Require(LuoRendererSetRenderScale(raw,75)==1,"Change main render scale");
        Require(!r.temporalHistories.contains(0),"Main scale invalidates main history");
        Require(r.temporalHistories.contains(target) && r.temporalHistories.at(target).sequence==3,
            "Main scale preserves offscreen history");
        renderOffTaa();
        Require(Read(r,r.TargetFor(target)).bytes==offReference.bytes,"Offscreen TAA matches uninterrupted reference");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset offscreen positive control");
        renderOffTaa();
        Require(Read(r,r.TargetFor(target)).bytes!=offReference.bytes,"Offscreen reset changes TAA output");
        // Swap-chain resizing affects only the main view as well.
        Begin(raw,frame);
        Require(LuoRendererDrawTracked(raw,&box,123,nullptr,nullptr)==1,"Draw main before resize");
        End(raw);
        Require(r.temporalHistories.contains(0),"Main history exists before resize");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset offscreen resize replay");
        for(int i=0;i<3;++i) renderOffTaa();
        Require(LuoRendererResize(raw,800,600)==1,"Resize main view");
        Require(!r.temporalHistories.contains(0),"Resize invalidates main history");
        Require(r.temporalHistories.contains(target) && r.temporalHistories.at(target).sequence==3,
            "Resize preserves offscreen history");
        renderOffTaa();
        Require(Read(r,r.TargetFor(target)).bytes==offReference.bytes,"Offscreen TAA survives resize");
        Require(LuoRendererResize(raw,640,480)==1,"Restore main size");
        Require(LuoRendererSetRenderScale(raw,50)==1,"Restore main render scale");
        Require(LuoRendererSetAntialiasingMode(raw,0)==1,"Restore AA off after isolation test");
        LuoScreenSprite scaleUi{{.231f,.246f,.1f,.1f},{0,0,1,1},{0,1,0,1},0};
        Begin(raw,frame); Require(LuoRendererDrawScreenSprite(raw,&scaleUi)==1,"Queue full-resolution UI"); End(raw);
        Pixels halfUi=Read(r,r.back);
        Require(LuoRendererSetRenderScale(raw,100)==1,"Restore full render scale");
        Begin(raw,frame); Require(LuoRendererDrawScreenSprite(raw,&scaleUi)==1,"Queue full-resolution UI"); End(raw);
        Pixels fullUi=Read(r,r.back); size_t scaledUiPixels=0;
        for (size_t p=0;p<halfUi.bytes.size();p+=4) {
            bool a=halfUi.bytes[p]<10 && halfUi.bytes[p+1]>240 && halfUi.bytes[p+2]<10;
            bool b=fullUi.bytes[p]<10 && fullUi.bytes[p+1]>240 && fullUi.bytes[p+2]<10;
            Require(a==b,"Screen UI remains at output resolution"); if (a) ++scaledUiPixels;
        }
        Require(scaledUiPixels>100,"Full-resolution UI visible");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);
        Require(Read(r,r.back).bytes==withShadow.bytes,"Restored full resolution");
        Begin(raw,frame); Draw(raw,floor); Draw(raw,box); Draw(raw,smallBox); End(raw);        if (argc > 2) SaveBmp(Read(r,r.back),argv[2]);
        Require(LuoRendererPresent(raw,0)==1,"Present demo");
        if (show) PumpForDisplay(raw,frame,floor,box,smallBox);
        LuoRendererDestroyMesh(raw,cube); LuoRendererDestroyMesh(raw,mesh);
        LuoRendererDestroyTexture(raw,tex); LuoRendererDestroyTarget(raw,target);
        std::cout << "All rendering checks passed.\n"; return 0;
    } catch (const std::exception& e) { std::cerr << e.what() << "\n"; return 1; }
}
