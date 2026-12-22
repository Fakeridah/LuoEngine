// Fixed scenes for comparing deferred lighting with archived reference frames.
#define wmain LegacyRenderingTestsMain
#include "RenderingTests.cpp"
#undef wmain

int wmain(int argc,wchar_t** argv) {
    if(argc!=3) return 2;
    try {
        Window window(640,480,false);
        void* raw=LuoRendererCreate(window.hwnd,640,480,argv[1]);
        Require(raw!=nullptr,"Create parity renderer");
        std::unique_ptr<void,decltype(&LuoRendererDestroy)> owner(raw,LuoRendererDestroy);
        auto& r=Get(raw);
        const LuoVertex v[]={
            {{-.8f,-.8f,0},{0,0,-1},0,1},{{-.8f,.8f,0},{0,0,-1},0,0},
            {{.8f,.8f,0},{0,0,-1},1,0},{{.8f,-.8f,0},{0,0,-1},1,1}};
        const uint32_t ix[]={0,1,2,0,2,3};
        uint32_t mesh=LuoRendererCreateMesh(raw,v,4,ix,6);
        LuoLightmappedVertex lm[4]{}; LuoSkinnedVertex sk[4]{};
        for(int i=0;i<4;++i) {
            lm[i].vertex=v[i]; lm[i].lightU=v[i].u; lm[i].lightV=1-v[i].v;
            sk[i].vertex=v[i]; sk[i].weights[0]=1;
        }
        uint32_t lmMesh=LuoRendererCreateLightmappedMesh(raw,lm,4,ix,6);
        uint32_t skMesh=LuoRendererCreateSkinnedMesh(raw,sk,4,ix,6,1);
        Require(mesh && lmMesh && skMesh,"Create parity meshes");
        const uint8_t base[]={220,100,40,255, 40,160,210,255, 75,190,100,255, 200,190,60,255};
        const uint8_t normal[]={128,128,255,255, 180,128,240,255, 128,180,240,255, 100,130,250,255};
        const uint8_t metal[]={20,0,0,255, 160,0,0,180, 80,0,0,220, 220,0,0,130};
        const uint8_t ao[]={255,80,0,255, 255,180,0,255, 255,240,0,255, 255,120,0,255};
        uint32_t bt=LuoRendererCreateTexture(raw,2,2,base,1), nt=LuoRendererCreateTexture(raw,2,2,normal,0);
        uint32_t mt=LuoRendererCreateTexture(raw,2,2,metal,0), at=LuoRendererCreateTexture(raw,2,2,ao,0);
        Require(bt && nt && mt && at,"Create parity textures");
        uint32_t target=LuoRendererCreateTarget(raw,480,360); Require(target!=0,"Create parity target");
        LuoFrame f{}; f.target=target; f.cameraPosition={2,1,-4}; f.lightDirection={.4f,-.7f,1};
        f.lightColor={1,.92f,.8f}; f.lightIntensity=2.1f; f.ambient={.2f,.24f,.3f}; f.clearColor={.03f,.05f,.08f,1};
        f.viewProjection=StoreMatrix(XMMatrixLookAtLH(XMVectorSet(2,1,-4,1),XMVectorSet(0,0,2,1),XMVectorSet(0,1,0,0))
            *XMMatrixPerspectiveFovLH(XM_PIDIV4,4.f/3,.1f,100));
        LuoLocalLight lights[2]{};
        lights[0].position={-1,1,0}; lights[0].range=6; lights[0].color={.3f,.6f,1}; lights[0].intensity=4;
        lights[1].position={2,1,1}; lights[1].range=5; lights[1].color={1,.3f,.2f}; lights[1].intensity=3;
        Require(LuoRendererSetLocalLights(raw,lights,2)==1,"Local lights");
        LuoDraw d=Quad(mesh,{.8f,.7f,.6f,1},2);
        XMMATRIX world=XMMatrixScaling(1.2f,.8f,1)*XMMatrixRotationY(.35f)*XMMatrixTranslation(0,0,2);
        d.world=StoreMatrix(world); d.normalMatrix=StoreMatrix(XMMatrixTranspose(XMMatrixInverse(nullptr,world)));
        d.material.baseTexture=bt; d.material.normalTexture=nt; d.material.metalSmoothTexture=mt;
        d.material.occlusionTexture=at; d.material.emissionTexture=bt;
        d.material.emission={.05f,.03f,.02f}; d.material.smoothness=.7f;
        d.material.normalStrength=.8f; d.material.occlusionStrength=.8f;
        LuoDraw back=d; back.world=StoreMatrix(XMMatrixScaling(1.8f,1.3f,1)*XMMatrixRotationY(-.2f)*XMMatrixTranslation(0,0,3));
        back.normalMatrix=StoreMatrix(XMMatrixTranspose(XMMatrixInverse(nullptr,Matrix(back.world))));
        auto save=[&](const wchar_t* name) {
            auto path=std::filesystem::path(argv[2])/name;
            SaveBmp(Read(r,r.TargetFor(target)),path.c_str());
        };
        auto render=[&] { Begin(raw,f); Draw(raw,back); Draw(raw,d); End(raw); };
        render(); save(L"lit.bmp");
        LuoAmbientOcclusionSettings aoSettings{.7f,1,.01f,16};
        Require(LuoRendererSetAmbientOcclusion(raw,&aoSettings)==1,"AO"); render(); save(L"ao.bmp");
        Require(LuoRendererSetAmbientOcclusion(raw,nullptr)==1,"Disable AO");
        if(LuoRendererGetSupportedSamples(raw)&4) {
            Require(LuoRendererSetSamples(raw,4)==1,"MSAA"); render(); save(L"msaa.bmp");
            Require(LuoRendererSetSamples(raw,1)==1,"Disable MSAA");
        }
        LuoDraw unlit=d; unlit.material.flags=LUO_RENDER_UNLIT|LUO_RENDER_NO_SHADOW;
        Begin(raw,f); Draw(raw,back); Draw(raw,unlit); End(raw); save(L"unlit.bmp");
        LuoDraw glass=d; glass.material.flags=LUO_TRANSPARENT|LUO_DOUBLE_SIDED|LUO_RENDER_NO_SHADOW;
        glass.material.baseColor.w=.45f;
        Begin(raw,f); Draw(raw,back); Draw(raw,d); Draw(raw,glass); End(raw); save(L"transparent.bmp");
        LuoDraw lightmap=d; lightmap.mesh=lmMesh;
        LuoLightmapBinding binding{bt,nt,{1,1,0,0},1,0};
        Begin(raw,f); Draw(raw,back);
        Require(LuoRendererDrawLightmapped(raw,&lightmap,&binding)==1,"Lightmapped draw"); End(raw); save(L"lightmap.bmp");
        LuoDraw skin=d; skin.mesh=skMesh; LuoMat4 pose=StoreMatrix(XMMatrixTranslation(.15f,0,0));
        Require(LuoRendererSetSkinPose(raw,skMesh,&pose,1)==1,"Skin pose");
        Begin(raw,f); Draw(raw,back); Draw(raw,skin); End(raw); save(L"skin.bmp");
        LuoVec3 probe[9]{}; probe[3]={.25f,.15f,.12f}; probe[2]={.03f,.02f,.01f};
        Require(LuoRendererSetAmbientProbe(raw,probe,9)==1,"Probe"); render(); save(L"probe.bmp");
        Require(LuoRendererSetAmbientProbe(raw,nullptr,0)==1,"Clear probe");
        float environment[8*4*4];
        for(int i=0;i<8*4;++i) {
            environment[4*i]=.15f+float(i%8)*.09f; environment[4*i+1]=.2f+float(i/8)*.08f;
            environment[4*i+2]=.45f; environment[4*i+3]=1;
        }
        uint32_t env=LuoRendererCreateHdrTexture(raw,8,4,environment); Require(env!=0,"Environment texture");
        LuoEnvironmentSettings envSettings{}; envSettings.texture=env; envSettings.intensity=.8f; envSettings.tint={1,1,1};
        Require(LuoRendererSetEnvironmentLighting(raw,&envSettings)==1,"Environment"); render(); save(L"environment.bmp");
        Require(LuoRendererSetEnvironmentLighting(raw,nullptr)==1,"Clear environment");
        Require(LuoRendererSetClipPlane(raw,{1,0,0,0})==1,"Clip plane"); render(); save(L"clipped.bmp");
        Require(LuoRendererSetClipPlane(raw,{})==1,"Clear clip");
        const uint8_t cutout[]={255,255,255,0, 255,255,255,255, 255,255,255,255, 255,255,255,0};
        uint32_t alpha=LuoRendererCreateTexture(raw,2,2,cutout,1); Require(alpha!=0,"Cutout texture");
        LuoDraw masked=d; masked.material.baseTexture=alpha; masked.material.flags=LUO_ALPHA_CLIP|LUO_DOUBLE_SIDED;
        Begin(raw,f); Draw(raw,back); Draw(raw,masked); End(raw); save(L"cutout.bmp");
        LuoFrame ortho=f;
        ortho.viewProjection=StoreMatrix(XMMatrixLookAtLH(XMVectorSet(2,1,-4,1),XMVectorSet(0,0,2,1),XMVectorSet(0,1,0,0))
            *XMMatrixOrthographicLH(5,3.75f,.1f,100));
        Begin(raw,ortho); Draw(raw,back); Draw(raw,d); End(raw); save(L"orthographic.bmp");
        Require(LuoRendererSetAntialiasingMode(raw,3)==1,"TAA");
        Require(LuoRendererResetTemporalHistory(raw,target)==1,"Reset TAA");
        for(int i=0;i<5;++i) {
            Begin(raw,f); Require(LuoRendererDrawTracked(raw,&back,1,nullptr,nullptr)==1,"Track back");
            Require(LuoRendererDrawTracked(raw,&d,2,nullptr,nullptr)==1,"Track front"); End(raw);
        }
        save(L"temporal.bmp");
        std::cout << "Deferred parity captures complete.\n"; return 0;
    } catch(const std::exception& e) { std::cerr << e.what() << "\n"; return 1; }
}
