// Fixed scenes for measuring temporal reconstruction against full-resolution TAA.
#define wmain LegacyRenderingTestsMain
#include "RenderingTests.cpp"
#undef wmain

int wmain(int argc,wchar_t** argv) {
    if(argc!=3) return 2;
    try {
        Window window(640,480,false);
        void* raw=LuoRendererCreate(window.hwnd,640,480,argv[1]);
        Require(raw!=nullptr,"Create temporal upscale renderer");
        std::unique_ptr<void,decltype(&LuoRendererDestroy)> owner(raw,LuoRendererDestroy);
        auto& r=Get(raw);
        const LuoVertex v[]={
            {{-.8f,-.8f,0},{0,0,-1},0,1},{{-.8f,.8f,0},{0,0,-1},0,0},
            {{.8f,.8f,0},{0,0,-1},1,0},{{.8f,-.8f,0},{0,0,-1},1,1}};
        const uint32_t ix[]={0,1,2,0,2,3};
        uint32_t mesh=LuoRendererCreateMesh(raw,v,4,ix,6);
        Require(mesh!=0,"Create mesh");
        constexpr int n=256; std::vector<uint8_t> tex(n*n*4);
        for(int y=0;y<n;++y) for(int x=0;x<n;++x) {
            int i=(y*n+x)*4;
            float wave=std::sin(.38f*x+.12f*y)*std::cos(.22f*y-.07f*x);
            float checker=((x/5+y/7)&1) ? 1.f : -1.f;
            tex[i]=uint8_t(std::clamp(128+int(55*wave+35*checker),0,255));
            tex[i+1]=uint8_t(std::clamp(125+int(45*wave-30*checker),0,255));
            tex[i+2]=uint8_t(std::clamp(135+int(30*wave+25*checker),0,255)); tex[i+3]=255;
        }
        uint32_t texture=LuoRendererCreateTexture(raw,n,n,tex.data(),1);
        Require(texture!=0,"Create texture");
        LuoFrame f{}; f.viewProjection=StoreMatrix(XMMatrixPerspectiveFovLH(XM_PI/3,4.f/3,.1f,100));
        f.clearColor={.025f,.035f,.055f,1};
        auto make=[&](XMMATRIX m) {
            auto d=Quad(mesh,{1,1,1,1},2); d.world=StoreMatrix(m);
            d.normalMatrix=StoreMatrix(XMMatrixTranspose(XMMatrixInverse(nullptr,m)));
            d.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW|LUO_DOUBLE_SIDED;
            d.material.baseTexture=texture; return d;
        };
        auto render=[&](float move) {
            auto a=make(XMMatrixScaling(3.5f,2.5f,1)*XMMatrixRotationY(.25f)*XMMatrixTranslation(0,0,5));
            auto b=make(XMMatrixScaling(.9f,.7f,1)*XMMatrixRotationZ(.19f)*XMMatrixRotationY(-.3f)*XMMatrixTranslation(-.55f+move,.1f,2.7f));
            auto c=make(XMMatrixScaling(.45f,1.1f,1)*XMMatrixRotationZ(-.25f)*XMMatrixRotationY(.45f)*XMMatrixTranslation(.85f,0,3));
            Begin(raw,f);
            Require(LuoRendererDrawTracked(raw,&a,1,nullptr,nullptr)==1,"Track background");
            Require(LuoRendererDrawTracked(raw,&b,2,nullptr,nullptr)==1,"Track moving object");
            Require(LuoRendererDrawTracked(raw,&c,3,nullptr,nullptr)==1,"Track foreground");
            End(raw);
        };
        auto save=[&](const wchar_t* name) { auto p=std::filesystem::path(argv[2])/name; SaveBmp(Read(r,r.back),p.c_str()); };
        Require(LuoRendererSetRenderScale(raw,100)==1 && LuoRendererSetAntialiasingMode(raw,3)==1,"Reference settings");
        for(int i=0;i<32;++i) render(0); save(L"reference.bmp");
        for(int i=0;i<32;++i) render(.32f); save(L"reference-moved.bmp");
        Require(LuoRendererSetAntialiasingMode(raw,0)==1 && LuoRendererSetRenderScale(raw,50)==1,"Half resolution");
        Require(LuoRendererSetUpscalingMode(raw,0)==1,"Linear"); render(0); save(L"linear.bmp");
        Require(LuoRendererSetUpscalingMode(raw,1)==1,"FSR"); render(0); save(L"fsr.bmp");
        Require(LuoRendererSetUpscalingMode(raw,2)==1,"Temporal");
        render(0); save(L"temporal-first.bmp");
        for(int i=1;i<8;++i) render(0); save(L"temporal-8.bmp");
        for(int i=8;i<32;++i) render(0); save(L"temporal-32.bmp");
        render(.32f); save(L"temporal-moved-1.bmp");
        for(int i=1;i<32;++i) render(.32f); save(L"temporal-moved-32.bmp");
        Require(LuoRendererResetTemporalHistory(raw,0)==1,"Reset");
        render(.32f); save(L"temporal-moved-reset.bmp");
        std::cout<<"Temporal upscale captures complete.\n"; return 0;
    } catch(const std::exception& e) { std::cerr<<e.what()<<"\n"; return 1; }
}
