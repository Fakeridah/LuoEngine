// Additional public-ABI checks in the same renderer session.
uint8_t skyPixels[8*2*4]{};
for(int y=0;y<2;++y) for(int x=0;x<8;++x) {
    int i=(y*8+x)*4; skyPixels[i]=(x>=2 && x<=5)?255:0;
    skyPixels[i+2]=(x>=2 && x<=5)?0:255; skyPixels[i+3]=255;
}
uint32_t skyTexture=LuoRendererCreateTexture(raw,8,2,skyPixels,1); Require(skyTexture!=0,"Sky texture");
LuoSkyboxSettings sky{skyTexture,0,0,{1,1,1},{}};
Require(LuoRendererSetSkybox(raw,&sky)==1,"Set sky");
LuoFrame skyFrame{}; skyFrame.viewProjection=Store(XMMatrixPerspectiveFovLH(XM_PI/3,4.f/3,.1f,100));
Begin(raw,skyFrame); Pixels forward=End(raw); save(L"sky-forward",forward);
skyFrame.viewProjection=Store(XMMatrixLookToLH(XMVectorSet(0,0,0,1),XMVectorSet(0,0,-1,0),XMVectorSet(0,1,0,0))
    *XMMatrixPerspectiveFovLH(XM_PI/3,4.f/3,.1f,100));
Begin(raw,skyFrame); Pixels turned=End(raw); save(L"sky-rotated",turned);
size_t center=(size_t(height/2)*width+width/2)*4;
Require(forward[center]>220 && forward[center+2]<30 && turned[center+2]>220 && turned[center]<30,"Sky follows camera");
Require(LuoRendererSetSkybox(raw,nullptr)==1,"Clear sky");
const LuoVertex cubeV[]={
    {{-1,-1,-1},{0,0,-1},0,1},{{-1,1,-1},{0,0,-1},0,0},{{1,1,-1},{0,0,-1},1,0},{{1,-1,-1},{0,0,-1},1,1},
    {{1,-1,1},{0,0,1},0,1},{{1,1,1},{0,0,1},0,0},{{-1,1,1},{0,0,1},1,0},{{-1,-1,1},{0,0,1},1,1},
    {{-1,-1,1},{-1,0,0},0,1},{{-1,1,1},{-1,0,0},0,0},{{-1,1,-1},{-1,0,0},1,0},{{-1,-1,-1},{-1,0,0},1,1},
    {{1,-1,-1},{1,0,0},0,1},{{1,1,-1},{1,0,0},0,0},{{1,1,1},{1,0,0},1,0},{{1,-1,1},{1,0,0},1,1},
    {{-1,1,-1},{0,1,0},0,1},{{-1,1,1},{0,1,0},0,0},{{1,1,1},{0,1,0},1,0},{{1,1,-1},{0,1,0},1,1},
    {{-1,-1,1},{0,-1,0},0,1},{{-1,-1,-1},{0,-1,0},0,0},{{1,-1,-1},{0,-1,0},1,0},{{1,-1,1},{0,-1,0},1,1}};
uint32_t cubeIx[36];
for(uint32_t face=0;face<6;++face) {
    uint32_t b=face*4,o=face*6; cubeIx[o]=b; cubeIx[o+1]=b+1; cubeIx[o+2]=b+2;
    cubeIx[o+3]=b; cubeIx[o+4]=b+2; cubeIx[o+5]=b+3;
}
uint32_t cube=LuoRendererCreateMesh(raw,cubeV,24,cubeIx,36); Require(cube!=0,"Cube mesh");
Require(LuoRendererSetLocalLights(raw,nullptr,0)==1,"Clear local lights");
LuoFrame scene{}; scene.cameraPosition={4,3,-6}; scene.lightDirection={.5f,-1,.4f}; scene.lightIntensity=3;
scene.lightColor={1,1,1}; scene.ambient={.1f,.1f,.1f}; scene.clearColor={.035f,.055f,.08f,1};
scene.viewProjection=Store(XMMatrixLookAtLH(XMVectorSet(4,3,-6,1),XMVectorSet(0,.3f,0,1),XMVectorSet(0,1,0,0))
    *XMMatrixPerspectiveFovLH(XM_PI/4,4.f/3,.1f,100));
LuoDraw floor=Quad(cube,{.32f,.36f,.4f,1},0);
floor.world=Store(XMMatrixScaling(5,.1f,5)*XMMatrixTranslation(0,-1.1f,0));
LuoDraw box=Quad(cube,{.12f,.45f,.8f,1},0);
box.world=Store(XMMatrixRotationY(.35f)*XMMatrixTranslation(-.8f,0,0)); box.normalMatrix=Store(XMMatrixRotationY(.35f));
LuoDraw small=Quad(cube,{.9f,.32f,.08f,1},0);
small.world=Store(XMMatrixScaling(.5f,.5f,.5f)*XMMatrixTranslation(1,-.5f,.5f));
auto sceneRender=[&](const LuoFrame& frame,const LuoDraw& middle,bool includeSmall) {
    Begin(raw,frame); Draw(raw,floor); Draw(raw,middle); if(includeSmall) Draw(raw,small); return End(raw);
};
Pixels shadow=sceneRender(scene,box,true); save(L"shadow-on",shadow);
LuoDraw noShadow=box; noShadow.material.flags|=LUO_RENDER_NO_SHADOW;
Pixels noShadowPixels=sceneRender(scene,noShadow,true); save(L"shadow-off",noShadowPixels);
size_t shadowCount=Darkened(noShadowPixels,shadow,60); Require(shadowCount>30,"Directional shadow response");
LuoFrame ambient=scene; ambient.lightIntensity=0; ambient.ambient={1,1,1};
floor.material.baseColor={.7f,.7f,.7f,1}; box.material.baseColor={.7f,.7f,.7f,1};
Pixels plainAo=sceneRender(ambient,box,false); save(L"contact-off",plainAo);
ao={1.2f,3,.01f,32}; Require(LuoRendererSetAmbientOcclusion(raw,&ao)==1,"Enable contact AO");
Pixels contact=sceneRender(ambient,box,false); save(L"contact-on",contact);
size_t contactCount=Darkened(plainAo,contact,24); Require(contactCount>30,"SSAO contact response");
std::cout << "Shadow pixels " << shadowCount << ", SSAO pixels " << contactCount << "\n";
