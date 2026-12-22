# 渲染接口交接

当前待合并事项见 [渲染契约合并清单](Rendering-Merge-Checklist.md)。

> 下文保留各轮最初接口说明。当前合并状态见合并清单及协调日志。公共声明以 Engine/Native/include/luo_api.h 为准。

## 已合并

首轮裁剪、后处理、贴花、叠加视图和材质标志已纳入 Engine/Native/include/luo_api.h。公共 ABI 和宿主由集成对话维护。渲染调用均在创建窗口的线程执行。

## 第二轮接口说明

原始请求涉及 `Engine/Native/src/renderer_extensions.h` 中的 LuoAmbientOcclusionSettings、LuoRendererSetSamples 和 LuoRendererSetAmbientOcclusion 纳入公共头文件。合并后可将私有头文件缩减为对 luo_api.h 的包含。原有结构布局保持不变。

| 扩展 | 用途与约定 |
| --- | --- |
| LuoRendererSetSamples(void*, int32_t) | 空闲时设置 1、2、4、8 个样本。默认 1。硬件不支持时返回 0 并保留原设置。 |
| LuoRendererSetAmbientOcclusion(void*, const LuoAmbientOcclusionSettings*) | 空闲时设置屏幕空间环境遮蔽。空指针关闭，radius 和 bias 使用世界单位，intensity 非负，samples 为 8、16 或 32。 |

扩展函数成功返回 1，失败返回 0，详情通过 LuoLastError 获取。LuoApiVersion 当前仍为 1。若需版本升级，请由集成对话统一处理加载方。

## 宿主接线

宿主可在窗口线程的帧间调用 Renderer.SetSamples(4) 和 Renderer.SetAmbientOcclusion(AmbientOcclusionSettings.Default)。关闭时调用 SetSamples(1) 和 SetAmbientOcclusion(null)。设备不支持所选样本数时，调用方可保留原设置并提示回退。

建议将设置接入现有图形设置适配层。游戏侧如需每关覆盖，可通过共享数据契约传递。Unity 各质量档的值和实际相机覆盖需要分别核对。当前实现不会自动读取 Unity 配置。

首轮的 RenderOptions 支持世界裁剪、贴花、独立相机叠加及无光照对象集合。传送门视图变换和可见性由游戏侧提供。离屏目标句柄可作为材质纹理使用，当前输出目标不可同时采样。先完成离屏 Begin、Draw、End，再绘制主目标并 Present。

## 实现与验证

MSAA 采用线性 HDR 颜色解析，贴花使用各样本最小深度。SSAO 使用不透明物体的单样本深度和世界法线，经双边模糊后调节 Lit 环境光项。边缘贴花与单样本 SSAO 的覆盖可能有差异。HLSL 随程序发布 Lit.hlsl、Post.hlsl、Decal.hlsl 和 SSAO.hlsl。

GPU 回读验证了 4× 边缘覆盖、接触遮蔽、直接光保持以及 MSAA、贴花、后处理组合。托管测试覆盖设置开关与错误参数。测试设备为 RTX 4070 Ti SUPER。详见 Tests/Rendering/README.md 和 QualityReference.png。

完整游戏画面、递归传送门与原 URP 的同机位比较尚未完成。局部光源阴影尚未实现。骨骼动画见第六轮。

## 第三轮局部光源接口说明

原始请求涉及 `Engine/Native/src/renderer_extensions.h` 中的 LuoLocalLight 和 LuoRendererSetLocalLights 纳入公共 ABI。合并后保留已有的质量接口声明，或一并合并并将私有头缩减为包含 luo_api.h。

每次传入 0 至 32 个光源。type 0 为点光，type 1 为聚光。position 和 range 使用世界单位，color 为线性 RGB，intensity 为线性强度。聚光 direction 指向光照传播方向，cosOuter 和 cosInner 为半角余弦，满足 0 ≤ cosOuter < cosInner ≤ 1。渲染器会归一化聚光方向。强度和颜色须非负。

宿主可在窗口线程帧间调用 Renderer.SetLocalLights。当前列表作用于所有视图，传空列表清除。光照使用距离平方衰减和范围平滑，局部光源暂无阴影。游戏数据和宿主转换需由集成对话协调。

## 第四轮天空贴图接口说明

原始请求涉及 `Engine/Native/src/renderer_extensions.h` 中的 LuoSkyboxSettings 和 LuoRendererSetSkybox 纳入公共 ABI。设置仅可在帧间调用，空指针关闭。texture 必须是通过 LuoRendererCreateTexture 创建的纹理。销毁该纹理会关闭天空背景。

宿主可调用 Renderer.SetSkybox(texture, rotationDegrees, exposure, tint, contentRoot)，传 null 关闭。图片使用经纬度投影，+Z 对应图像中心，+Y 对应顶部。rotationDegrees 为纹理经度偏移，exposure 为 EV，tint 为非负线性 RGB。托管解码支持常见 8 位图片及第五轮的 Radiance RGBE。

天空设置对后续所有视图生效。需要逐视图变化时，可在 RenderView 之间切换。发布时须包含 Sky.hlsl。天空背景不参与环境光计算，HDR 天空与基于图像的环境光照已在第五轮加入。

## 第五轮 HDR 与图像环境光照接口说明

原始请求的 LuoEnvironmentSettings、LuoRendererCreateHdrTexture 和 LuoRendererSetEnvironmentLighting 已纳入公共 ABI。HDR 上传使用紧密排列的线性 float RGBA。环境设置的 texture 必须是渲染器创建的纹理，空指针关闭。销毁源纹理会同时关闭引用它的环境光和天空。

托管可调用 Renderer.SetImageBasedLighting(texture, rotationDegrees, intensity, tint, contentRoot)。同一张 .hdr 可同时用于 SetSkybox。两者的旋转以纹理经度偏移为准。强度与线性色调均须非负。传 null 关闭环境光。图像加载支持 Radiance RGBE 的标准 Y 扫描线和 X 方向翻转，单图最多 33554432 像素。EXR、XYZE 和 X 扫描线布局尚不支持。

环境贴图首次设置会在窗口线程生成 32 × 16 漫反射图和 256 × 128 镜面图的 7 个级别，每次更换源纹理重新生成。Lit 将环境项与原有 Ambient 相加。宿主需明确配置是否保留 Ambient，避免重复计入。发布时须包含 Environment.hlsl。

GPU 回读覆盖常量高动态范围、漫反射、镜面方向与旋转、色调、强度、资源销毁和错误设置。宿主映射已接入 `SceneRenderPlan`。游戏侧按功能清单填写场景配置仍待完成。

## 2026-12-20 集成验收状态

第二至第五轮扩展已合并到 `Engine/Native/include/luo_api.h`。包括 MSAA、环境遮蔽、局部光、天空贴图、HDR 纹理上传与图像环境光。私有 `renderer_extensions.h` 当前仅包含公共头。

游戏宿主通过 `SceneRenderPlan` 和 `RendererBridge` 设置全局 MSAA、环境遮蔽、局部光、天空及图像环境光。它们对计划内所有离屏视图和主视图生效。`SceneImageBasedLighting.PreserveSceneAmbient` 明确控制是否把关卡 Ambient 与 HDR 环境光相加。源 HDR 纹理由渲染器纹理缓存管理。

根目录 `Build.ps1 -RunGpuTests -RequireGame -RequireRenderer` 最近通过。GPU 与托管渲染测试成功。宿主编译通过。该构建没有替游戏关卡选定实际 IBL、局部光或 MSAA 值。完整 LUO 画面与 Unity URP 固定镜头比较仍待完成。

## 第六轮骨骼动画接线

当前 LuoSkinnedVertex、LuoRendererCreateSkinnedMesh 和 LuoRendererSetSkinPose 位于私有扩展头，需由集成对话合并到公共 ABI。顶点由 LuoVertex、4 个 uint32 关节索引和 4 个 float 权重组成。权重非负且至少一个为正，上传时归一化。每个网格支持 1 至 128 个骨骼。

姿态矩阵将绑定空间顶点变换到当前网格局部空间，使用行向量顺序。矩阵须有限、仿射且可逆。创建后默认使用单位姿态。更新必须在窗口线程帧间执行，失败时保留旧姿态。一个网格句柄共享一份姿态。

托管层通过 Renderer.RegisterSkinnedMesh 注册，SceneObject.Mesh 填注册名。SkinSkeleton.Evaluate 将父节点优先的局部矩阵与 inverseBind 组合为蒙皮矩阵。SkinAnimationClip.Sample 可按时间插值局部 TRS 并输出调色板，随后调用 Renderer.SetSkinPose。注销使用 UnregisterSkinnedMesh。

游戏导出需要提供网格顶点、索引、关节权重、父索引、逆绑定矩阵、静止局部矩阵和动画关键帧，并约定网格局部坐标。当前未自动读取 Unity FBX 或动画控制器。集成层可负责将场景资产和动画时间传入渲染器。

集成接线时，请在共享场景契约中传递骨架、权重和动画时间，并由 RendererBridge 注册网格及逐帧提交姿态。每个独立动画实例使用独立网格句柄。游戏导出需保留关节顺序和网格局部空间。

## 第七轮　烘焙光照贴图

原菜单场景启用 LuoMenuLocalLightmapOverride。场景引用的本地旧版光照 EXR 使用 PIZ，方向图为线性 PNG。另一份 MenuBackground 光照 EXR 使用 ZIP。实际文件已在只读原目录解码验证。

请集成工作流将 renderer_extensions.h 中新增的 LuoLightmappedVertex、LuoLightmapBinding、LuoRendererCreateLightmappedMesh、LuoRendererDrawLightmapped 和 LuoRendererCreateExrTexture 合并到公共 ABI。保留之前的骨骼声明，合并后私有头可继续只包含公共头。

LuoLightmappedVertex 在 LuoVertex 后增加 lightU、lightV。UV2 和 scaleOffset 按 Unity 左下角坐标。渲染器在采样前转换到图像的自顶向下坐标。LuoLightmapBinding 含 colorTexture、directionTexture、scaleOffset、multiplier、encoding。颜色纹理必需，方向纹理可为 0。encoding 0 使用线性 RGB，1 使用 RGB × A。multiplier 必须为正数。每次绘制可以传不同图集变换。网格须由 CreateLightmappedMesh 创建。普通 Draw 仍可绘制该网格。EXR 路径按 UTF-16 传入 CreateExrTexture。

托管层通过 Renderer.RegisterLightmappedMesh 注册 UV2，RenderOptions.Lightmaps 按场景对象 ID 提供 BakedLightmap。颜色 EXR 按原始线性浮点读取，普通颜色贴图可通过 ColorSrgb 指定采样色彩空间。方向图按线性采样。方向重建使用 Unity EntityLighting.hlsl 中的 half-Lambert 与方向图 alpha 归一化。烘焙漫反射替代场景 Ambient 和 IBL 漫反射，IBL 镜面仍保留。

游戏和集成工作流需要传递网格 UV2、每个渲染器的 lightmapIndex 和 lightmapScaleOffset、对应颜色和方向贴图，并明确是否保留实时直射光。宿主通过 RenderOptions 接线。当前尚无自动 Unity 场景光照导出，也没有原版固定机位画面对照。

## 第八轮　门面屏幕投影

已接入 Gameplay-Requests.md 中的 baseTextureProjection = screen。Renderer 从 SceneObject.Properties 读取该值，设置原生材质位 32。普通材质继续使用网格 UV。每个视图根据自身目标宽高归一化像素坐标，适用于递归离屏目标与主目标。

请集成工作流在公共 LUO_RENDER_* 枚举中加入 LUO_RENDER_SCREEN_TEXTURE = 32。原生已接受该位。屏幕投影要求非零 BaseTexture，禁止采样当前输出目标。屏幕投影物体不参与方向光阴影投射。透明与裁剪使用屏幕采样的 alpha。

GPU 回读覆盖偏心门面、320 × 240、640 × 480、400 × 180 目标、前景遮挡、普通 UV、裁剪、MSAA 与 SSAO。托管测试覆盖属性读取及目标反馈检查。游戏工作流可继续用现有属性和 NonShadowCasters、UnlitObjects 接线。


## 第十轮　测试场景天空资源

Engine/Assets/Skies/DefaultProcedural.hdr 为三个测试场景提供可再生成的静态天空近似。SceneSkybox 和现有 SetSkybox 已支持 HDR，无需新增 ABI。

请集成工作流将 Engine/Assets/Skies 中的 HDR 纳入发布内容，并提供从场景资源名称到发布路径的解析。请游戏工作流在核实场景相机及主光后设置对应 SceneSkybox，并更新 A03 的证据和差异。原场景使用内置天空材质 ID 10304，太阳引用为空。当前资源使用已导出的方向光反向。只有确认环境照明与天空相同后才将该图用作 ImageBasedLighting。

生成器、验证命令和待核项见 Engine/Assets/Skies/README.md。原版相机对照、实际材质参数和运行时主光选择仍待验证。


## 第十一轮　URP Lit 材质输入核对

原工程 ProjectSettings.asset 的颜色空间为 Linear，GraphicsSettings.asset 启用线性光强。三个测试场景的材质引用 URP Lit。渲染端已按本机 URP 包修正直射与环境 BRDF，GPU 数值回读通过。

请游戏工作流核对 export_unity.py 从 .mat 和场景 YAML 取得的 _BaseColor、发光与 Light.m_Color 到着色器输入的实际转换。Unity 文档说明线性工作流中的材质颜色会转换，序列化字段是否已经转换仍需原版实测。请勿在缺少证据时重复转换。参考 [Unity 着色器属性文档](https://docs.unity3d.com/Manual/SL-PropertiesInPrograms.html)。

集成工作流请在固定机位验收时记录相同材质、光照、色彩空间与像素采样。当前尚无原版画面对照。


## 第十二轮　场景方向光阴影接线

原项目 Assets/Ridah/GameFramework/Scenes/Test_A.unity、Test_B.unity、Test_C.unity 的方向光均序列化 m_Shadows.m_Type = 0。当前独立渲染默认投影。固定机位截图已展示差异，见 Tests/Rendering/Captures/2026-12-20。

请游戏工作流在核实主光选择后，针对禁用阴影的场景将场景对象加入 Main 和相关视图的 NonShadowCasters，保留门户、涂鸦等动态标记。若要推广到其他场景，请在导出数据中保留光源阴影设置。集成工作流请验证宿主传递该集合并进行回归。现有接口可表达本例，无需新增 ABI。

真实 Unity 同机位截图和材质颜色转换仍待验证。请在有运行证据后更新清单。


## 第十三轮　菜单背景

原项目 LuoMainMenuRuntime.CreateMenuCamera 在批准素材分支中清屏黑色，剔除掩码为零，启用后处理。原版运行分支仍待验证。独立渲染器黑色清屏及后处理、SSAO、MSAA 的 GPU 回读通过。

请游戏工作流将 Levels/MainMenu.json 的 clearColor 明确设为 (0, 0, 0, 1)，保持空场景且不设置天空。当前省略字段会使用 LevelData 的深蓝色默认值。菜单批准视图的 HomeArtwork 及布局需继续由游戏和集成工作流核对。请保留条件失败时的背景加载分支记录。


## 第十四轮　屏幕贴图公共接线

原生屏幕贴图已实现并通过 GPU 回读。私有声明见 Engine/Native/src/renderer_sprites.h。请集成工作流将 LuoScreenSprite 和 LuoRendererDrawScreenSprite 的声明提升到公共 luo_api.h，随后使私有头仅包含公共头或移除重复声明。结构体大小 52 字节，三个 LuoVec4 依次为 rect、uv、color，随后 uint32_t texture。

请在 SceneRenderFeatures 增加有序屏幕贴图集合及清理逻辑。每项包含归一化左上角矩形、线性 RGBA、可选图片路径及 UV 矩形。宿主在 RendererBridge.Options 中映射到 Luo.Rendering.ScreenSprite。现有主视图和离屏视图都需要传递。具体语义与示例见 Tests/Rendering/ScreenSprites.md。

请游戏工作流核对菜单源 ApprovedMenuArtwork.png 的导出和相对路径，并按原布局生成主视图贴图。源引用为 Assets/Ridah/GameFramework/UI/Menu/Art/Approved/ApprovedMenuArtwork.png。当前工具仅绘制图片和纯色，字体、布局、交互和原版运行画面仍需验收。


## 第十五轮　设计区域适配

ScreenSprite 增加可选 DesignSize。为空时矩形相对目标归一化，设置时矩形相对居中等比适配的设计区域归一化。原菜单 LuoApprovedMenuView.FitStage 的设计尺寸为 1672 × 941。

请集成工作流在屏幕贴图契约中保留可选设计尺寸并映射到 ScreenSprite。请游戏工作流按该尺寸组织菜单贴图。原版 ArtworkBleed 的区域外淡出仍需界面层处理。截图工具可检查不同目标宽高，命令见 Tests/Rendering/Capture/README.md。


## 第十七轮　主相机视场角

原项目 Assets/Ridah/RidahPlayer/RidahFPS.prefab 的 CameraHolder 下为 Main Camera，保存视场角为 65 度。PlayerAiming.cs 的 LateUpdate 调用 ApplySourceCameraSettings，经 CachePortalViewCamera 获取子相机，并将其设为序列化值 73.73979 度。门户对活动时近裁剪面为 0.01905，否则为 0.01。Player.prefab 引用 RidahFPS.prefab。原版运行时覆盖仍待实测。

请游戏工作流为 LUO 玩家相机设置相应视场角，并核对门户激活时的近裁剪面和离屏相机参数。集成工作流请验证宿主使用每帧相机值。Unity 的 [Camera.fieldOfView 文档](https://docs.unity3d.com/cn/6000.0/ScriptReference/Camera-fieldOfView.html)将该值定义为垂直视场角。

设计区域适配可由 ScreenSprite 的 DesignSize 与 FadeOutsideDesign 完成。游戏侧应传设计区域内归一化矩形，避免对已适配的矩形再次设置 DesignSize。点击命中仍需要宿主提供真实视口尺寸。

## 第十八轮　URP 辉光模式

原项目 RidahVolumeProfile.asset 主配置引用的 BloomAndFlare 与 Bloom 均为 active = 0。文件内另有未被主配置引用的启用子对象。原项目设置覆盖的是 URP Bloom 的 intensity，动态 Volume 的实际基线仍待验证。

请集成工作流在公共 luo_api.h 纳入 LuoRendererSetBloomFilter(void*, int32_t) 的声明，0 为现有源 alpha 滤波，1 为 URP Gaussian。随后将 renderer_bloom.h 缩减为公共头包含。请在 ScenePostProcess 增加可选模式并由 RendererBridge 映射到 PostSettings.Filter。默认值保持 0。URP 模式的 BloomThreshold 使用 gamma 空间数值。

请游戏工作流将明确的辉光设置覆盖映射到该模式。无覆盖时保留实际场景基线，当前没有原版运行时基线证据。详见 Tests/Rendering/Bloom.md。

## 第二十轮　屏幕文字

ScreenText 与 RenderOptions.ScreenTexts 已提供画面内文字。请集成工作流在 SceneRenderFeatures 增加有序文字集合，映射 Text、Rect、Color、FontSize、FontFile、FontFamily、Bold、Horizontal、Vertical、DesignSize 到 Luo.Rendering.ScreenText。主视图和离屏视图均传递，场景切换时清空。现有 C ABI 无需新增。

请游戏工作流按原菜单布局提交文字。原预制体的粗体与常规 TMP 资产分别引用 NotoSansCJKsc-Bold.otf、NotoSansCJKsc-Regular.otf，源目录内有 NotoSansCJK-LICENSE.txt。请将所用字体及授权文件纳入游戏内容，并以项目相对路径传入。文字绘制在所有屏幕贴图之后。点击命中仍由游戏逻辑处理。

字体与布局限制见 Tests/Rendering/ScreenText.md。实际 TMP 排版和画面仍待同机位对照。

## 第二十一轮　多重采样能力

已提供 LuoRendererGetSupportedSamples 与 Renderer.GetSupportedSamples。原生返回位掩码，位值为 1、2、4、8。查询只读，允许在帧内的所属线程调用。SetSamples 与查询共用格式和解析支持检查。

请集成工作流在公共 luo_api.h 纳入查询声明，并将能力列表从渲染器传给 GameContext。宿主可在渲染器创建后缓存列表。SampleCounts.SelectSupported 选择不大于请求的最大支持值。关卡强制值不支持时记录实际值并降级。界面使用的关闭值 0 映射为渲染器的 1。

请游戏工作流依据实际能力列表显示选项，并在应用设置前校验。GPU 和模拟能力测试见 Tests/Rendering/Samples.md。


## 第二十二轮　Unity 天空和环境探针

已交付 LuoRendererSetAmbientProbe(void*, const LuoVec3*, int32_t)。空指针和数量 0 清除探针。其余调用要求九个有限的线性 RGB 系数。顺序为 x、y、z、1、xy、yz、zz、zx、xx-yy，输入为单位世界法线。调用限所属线程和帧外。无效输入保留原状态。

请集成工作流将此声明合入公共 luo_api.h，并在 SceneRenderFeatures 增加可空的九项 Vector3 数组。RendererBridge.Options 传给 Luo.Rendering.RenderOptions.AmbientProbe。每个视图独立传递，缺省清除。渲染器使用探针作为漫反射，仍保留 SetImageBasedLighting 的镜面环境光。请将 Engine/Assets/Skies/UnityProcedural.hdr 和所需探针数据纳入发布资源。

请游戏工作流为 Test_A、Test_B、Test_C 设置 UnityProcedural.hdr 作为天空和图像环境光，使用 UnityAmbientProbe.json 的 coefficients。三关源场景的天空六面和原始探针已核验相同。实际接口接线后需重新进行宿主画面验收。

原导出材质的 BaseColor 数值直接进入线性着色器时画面明显偏亮。请游戏工作流核对 export_unity.py 的 _BaseColor 语义，对本项目三个测试材质的 RGB 做一次 sRGB 到线性转换，保留 alpha，并补导出审计。试验保留光色原值的误差更低。请分别核对发光和 HDR 字段，避免重复转换。已发布的诊断截图显式使用 --srgb-materials。正式导出转换后，截图应省略该参数。

来源、验证及限制见 Tests/Rendering/UnityEnvironment.md。
## 渲染工作流 · Test1 范围审计

请集成工作流确认 Test1 是否属于独立版可启动内容。原构建启用该场景，场景 GUID 在 Assets 文本资源中无其他直接引用。其专用材质和视频仅由 Test1 引用。当前游戏目录无引用。

请游戏工作流将 F12 关联 Tests/Rendering/UnityReference/Test1.md 和对应截图。若将 Test1 纳入可启动范围，还需评估视频、专用着色器和运行时切换。静态扫描无法排除动态加载。

## 渲染工作流 · Unity 网格对照

已按游戏工作流的正式线性材质导出复测。立方体和圆柱使用 Unity 采样网格，Test_A 两机位误差下降。新截图不使用 --srgb-materials。天空与探针仍由截图工具显式配置。

集成工作流合并 SceneRenderFeatures.AmbientProbe 和逐视图映射后，请用正式游戏配置验证。游戏工作流可据此核对三个关卡的实际接线。完整证据见 Tests/Rendering/UnityReference/Primitives.md。

## 渲染工作流 · 方向光线性颜色

请游戏工作流修改 export_unity.py 的方向光颜色导出。三关 Light.color 为 (0.82, 0.91, 1)，强度 1.15，色温关闭。URP VisibleLight.finalColor 约为 (0.734026, 0.928448, 1.15)，对应 Light.color.linear 乘强度。导出 RGB 解码一次，保持强度和方向。原生与宿主继续接收线性 RGB。

请记录 lightColorEncoding、重新导出并执行 Tests/Rendering/Lighting/CompareUnityLights.py --check。三关当前导出的最大提交光色误差约 0.208974。实验截图使用一次解码后，六视角 sRGB MAE 为 0.003422 至 0.004410。来源及命令见 Tests/Rendering/Lighting/Lighting.md。

## 渲染工作流 · FXAA

原 RidahFPS 主相机启用 FastApproximateAntialiasing，六个 Unity 编辑模式参考视角均记录该设置。原生已交付 LuoRendererSetFastApproximateAntialiasing(void*, int32_t)，0 关闭，1 开启，限所属线程帧外调用。关闭后处理会清除 FXAA。请集成将声明纳入公共 luo_api.h，并在 ScenePostProcess 增加默认 false 的 FastApproximateAntialiasing，RendererBridge 映射至 PostSettings 的同名字段。保留现有 BloomFilter 请求的映射。

请游戏工作流在相应相机的后处理设置中接入该值。实际运行时相机覆盖仍需验证。GPU 测试、六视角误差及复现见 Tests/Rendering/Fxaa.md。原相机同时开启抖动，该项仍待核对。

## 渲染工作流 · 输出抖动

原相机启用 dithering。原生已提供 LuoRendererSetDithering(void*, int32_t)，0 关闭、1 开启，限所属线程帧外调用。禁用后处理会清除抖动及 FXAA。请集成将声明纳入公共 luo_api.h，在 ScenePostProcess 增加默认 false 的 Dithering，并将其映射至 PostSettings.Dithering。先前的 FXAA 和 BloomFilter 映射请求仍有效。

请集成在根 CMake 为 renderer.cpp 增加 renderer_fxaa.h、renderer_dithering.h 和生成的 renderer_blue_noise.h 的 OBJECT_DEPENDS，确保头文件单独变化时 Ninja 重编译。请游戏在实际启用后处理的相机设置中接入抖动。生成的蓝噪声与 Unity 的噪声纹理及偏移不同。证据见 Tests/Rendering/Dithering.md。

## 渲染工作流 · 宿主采图

Tests/Rendering/HostCapture 已链接生产 RendererBridge，使用实际 GameSession 在隐藏窗口采集三个场景。当前基线的严格配置检查返回 3。诊断显示天空和图像环境光已设置，探针数量为 0，后处理为空。请集成合并先前的公共接口和映射，请游戏设置三关相机的探针、FXAA 和抖动。合并后请用 HostCapture --strict 重测并比较图像。

源代码、运行命令及限制见 Tests/Rendering/HostCapture.md。基线见 Tests/Rendering/Captures/UnityHostBaseline-2026-12-20。

## 渲染工作流 · 离屏投影比例

已在 Luo.Rendering 增加 RenderOptions.MatchMainViewportAspect，默认 false。开启时离屏投影及三维叠加相机使用当前主视口比例，目标尺寸保持原值。窗口 Resize 后自动采用新比例。无需新增原生 ABI。

请集成工作流在 SceneRenderView 增加默认 false 的 MatchMainViewportAspect，并在 RendererBridge 为该视图构建 RenderOptions 时映射。主视图与普通离屏相机维持现有行为。请游戏工作流为 PortalViews 创建的每层 SceneRenderView 设置该值，保证屏幕投影在任意窗口比例下对齐。

GPU 回读测试在 800 × 600、1280 × 720、900 × 900 主视口下验证双层合成。4:3 默认质心误差 26.11 像素，校正后 0.64 像素。方形视口分别为 67.23 和 0.83 像素。复现见 Tests/Rendering/ViewportProjection/README.md。

请集成评估在根 Build.ps1 的 RunGpuTests 分支构建 LuoCaptureNative 并运行此托管测试。该库当前为 EXCLUDE_FROM_ALL。

## 渲染工作流 · PortalLab 宿主回读

已用实际 GameSession 和生产 RendererBridge 采集 PortalLab 的两个顶层离屏视图。4:3 实际与直接参考的 sRGB MAE 约 0.003612，强制主视口比例后约 0.000183。方形分别约 0.005285、0.000358。当前共享标志为 false，严格检查返回 3。

请集成映射 SceneRenderView.MatchMainViewportAspect，请游戏为 PortalViews 的所有层启用。接线后请按 Tests/Rendering/PortalHost/README.md 重建并运行 --strict。该测试会比较实际目标与强制校正目标的最大通道差。

## 渲染工作流 · 文字基线

ScreenText 新增默认 0 的 BaselineOffsetEm。正值沿屏幕向下，单位为字号。批准菜单常规与粗体在 12 组居中 TMP 对照中均使用 0.056 em 改善字形重叠率，平均从 0.465 升至 0.663。

请集成在屏幕文字契约与 RendererBridge 映射时提供可选的 BaselineOffsetEm，保持默认 0。请游戏在确认使用上述字体且居中对齐的菜单文字上评估启用 0.056。其他字体和对齐方式需单独验证。证据见 Tests/Rendering/UnityReference/Text.md。

## 渲染工作流 · 菜单颜色空间

Unity 菜单的白、主页橙、禁用灰在 Canvas 采样中按 sRGB 色值显示。直接作为线性 tint 时，禁用灰输出 194，Unity 为 138。对 RGBA 做 8 位量化并解码 RGB 后，五组样本的最大通道差为 0 至 2 个码值。

Luo.Rendering 已提供 ScreenColor.FromSrgb，alpha 保持线性，第二个参数可启用字节量化。请集成在屏幕贴图契约说明中注明 Color 为线性 RGB 与直通 alpha。请游戏在移植原菜单 Graphic 色值时转换一次 RGB，保留 alpha；纹理颜色由渲染器的 sRGB 视图处理。证据见 Tests/Rendering/UnityReference/Colors.md。

## 渲染工作流 · 菜单图片采样

实际菜单图片缩小时，原生隐式 mip 采样与 Unity 的无 mipmap 导入设置有差异。屏幕贴图现固定采样第 0 层。960 × 540 的菜单图 sRGB MAE 由 0.0046826 降至 0.0000139，800 × 600 由 0.0056809 降至 0.0004738。800 × 600 少量高对比像素仍有差异。

九张图片的原文件和导入设置已核对。GPU 回归与旧着色器失败测试均通过预期检查。证据见 Tests/Rendering/UnityReference/Artwork.md。请游戏继续接入实际菜单图片及布局，完整菜单画面仍待验收。

## 渲染工作流 · 原菜单扩边

已用原 LuoMenuArtworkBleed 组件对照 ScreenSpriteLayout.FitWithBleed。960 × 540、800 × 600、1200 × 540 的 sRGB MAE 分别约为 0.0000147、0.0000839、0.0000776。最大通道差为 3。

游戏侧已有 MenuArtwork 的设计区域与色值映射。请集成在屏幕贴图契约中传递 DesignSize 和 FadeOutsideDesign，并保持调用顺序。完整宿主画面仍需复测。证据见 Tests/Rendering/UnityReference/Bleed.md。

## 渲染工作流 · 菜单标记

已根据原 LuoMenuMark 几何生成七张白色透明贴图，位于 Tests/Rendering/Fixtures/MenuMarks。原组件与原生回读的 11 组轮廓交并比为 0.9688 至 1.0000。边缘抗锯齿有差异。

请游戏评估将贴图复制到游戏内容，补充品牌、边框、方块及选中行装饰。布局尺寸和原源码位置见 Tests/Rendering/UnityReference/Marks.md。贴图颜色由调用方传线性 RGB 和直通 alpha。

## 渲染工作流 · 文字中线布局

Luo.Rendering 的 ScreenText 新增 Layout，默认 Default 为 0，Typographic 为 1，Midline 为 2。Midline 要求 Vertical=Center，按可见字形范围垂直居中。BaselineOffsetEm 默认仍为 0，正值向下。

请集成在 SceneScreenText 增加对应布局枚举和默认值，并在 RendererBridge 映射至 ScreenText.Layout。请游戏对原 TMP MidlineLeft 和 MidlineRight 标签评估使用 Midline，对 TopLeft 正文评估使用 Typographic。原标题 Center 的 0.056 em 结论保持原范围。

36 组对照见 Tests/Rendering/UnityReference/Midline.md。首页选中标签还需核对原源码按 preferredWidth 将文字缩至最多 300 设计像素的处理。

## 渲染工作流 · 整页菜单

[整页菜单对照](../Tests/Rendering/MenuHost/README.md)已用原预制体和游戏 MenuArtwork 做六组比较。当前导航区域 MAE 为 0.0772 至 0.0872，原版坐标诊断后为 0.0122 至 0.0175。

请游戏按原版选中行扩展、后续行下移、选中文字宽度 300 设计像素限制修正布局和命中。英文 Chapter Select 的原版选中字号为 41.4066。请接入品牌、边框、方块与选中装饰。底部标题的 Typographic 加 0 em 在多数样本中改善，部分尺寸保留 0.056 更接近，需结合实际窗口复核。

## 渲染工作流 · 菜单测量与复测

Luo.Rendering.Renderer.MeasureTextWidth(text, fontSize, fontFile, fontFamily, bold) 已提供排印宽度。返回单位与字号相同，调用前将游戏字体路径解析为绝对路径。方法限渲染器所属线程，宽度缓存上限 512 项。

请集成在 RendererBridge 中把该方法接到游戏的 HomeMenuPresentation.Texts 与 TrailSprites 测量回调，并映射 MenuTextSpec.Layout 和 MenuSpriteSpec.Tint。游戏已补齐品牌、边框、选中装饰与行布局。

六组整页复测的当前游戏布局 MAE 为 0.00269 至 0.00442。中文装饰起点 349 与原版 349.01 接近。英文选中字号 41.408 与原版 41.4066 接近。证据见 [整页菜单对照](../Tests/Rendering/MenuHost/README.md)。生产桥接和窗口操作仍待验收。

## 渲染工作流 · 文字宽度校准

136 组原 TMP 宽度已与 MeasureTextWidth 对照。112 组菜单标签平均绝对误差 0.2196 设计像素，最大 3.0570。粗体菜单标签最大误差 0.0221。常规拉丁字距存在差异。

请集成用绝对字体路径和设计字号调用测量，供游戏计算选中缩字与装饰位置。证据及复现见 [文字测量](../Tests/Rendering/TextMeasure/README.md)。

## 章节浏览的屏幕裁剪

渲染层已为 ScreenSprite 和 ScreenText 增加可选 ClipRect。原生增加 LuoRendererDrawScreenSpriteClipped，声明暂在 Engine/Native/src/renderer_sprites.h。请集成将函数与屏幕贴图类型合入公共 luo_api.h，保留原 ABI 布局，并在 SceneScreenSprite 和 SceneScreenText 增加可空 ClipRect，逐项映射至 Luo.Rendering。空值保持现有绘制。

ClipRect 是与 Rect 相同坐标系的归一化矩形，使用左上原点和正宽高。指定 DesignSize 时，两者一起适配设计画布。原生裁剪按目标像素中心执行，保留 UV 和渐变插值。文字保持原排版后裁剪。

请游戏按章节浏览的分类视口 (75, 244, 355, 514) 和关卡视口 (463, 306, 550, 450) 设置行背景及文字的裁剪框。坐标以 1672 × 941 设计画布归一化，滚动偏移只改变行的位置。搜索输入和导航由宿主接线验证。详情见 [裁剪测试](../Tests/Rendering/ScreenClip/README.md)。

## HUD 字体度量与绘制

Renderer.MeasureText 已返回 Vector2，X 为保留尾随空格的排印宽度，Y 为字体行进高度乘行数，单位与字号相同。调用须在渲染器所属线程。游戏 BuildHudScreen 的回调可用 MeasureText(text, size, fontFamily: "Arial")。

游戏返回左上原点物理像素。映射时将矩形除以视口宽高，先绘制背景，再以 Arial、Near 水平与垂直对齐、Typographic 布局绘制文字。保留布局起点，文字绘制框宽高分别取上整值并加 2 像素。五组字体样本中，宽松框与该绘制框一致。请单独绘制 HudScreenView.SupplementalLines，避免重复显示已映射的 HudLines。

中文样本使用游戏自带 NotoSansCJKsc-Regular.otf 后字宽与 Unity 参考一致。可按文本选择字体，以 Noto 测宽、Arial 提供行进高度。Noto 绘制框按自身行高扩展，并向上移动行高差的一半。该基线方案已做隐藏窗口回读，原版视觉基线仍待验证。

请集成接入游戏 BuildHudScreen，并核对暂停、菜单、检查点隐藏及同时按键。15 张回读与 70 组原版度量见 [HUD 测试](../Tests/Rendering/HudHost/README.md)。

## 生产桥接回读补充

[BridgeParity](../Tests/Rendering/BridgeParity/README.md)直接编译生产 RendererBridge，覆盖探针、FXAA、抖动、辉光滤镜、视口比例、贴图扩边与裁剪、文字布局与裁剪。真实契约基线通过，扩展因缺字段返回 3。临时副本映射后通过，九项错误注入均被检测。详见[记录](../Tests/Rendering/BridgeParity/Evidence-2026-12-20-r01.json)。

请集成按[合并清单](Rendering-Merge-Checklist.md)接入契约及桥接，并运行 BridgeParity、HostCapture 和 PortalHost 严格检查。BridgeParity 只验合成视图，游戏配置与窗口仍需另验。

## 正交相机接线

请集成在 CameraState 增加可空 OrthographicSize。空值表示透视，非空正值为垂直半高，单位为世界单位。主视图和各离屏视图分别传入 RenderOptions.OrthographicSize。SceneOverlay 的相机值传入 OverlayObject.OrthographicSize。默认行为保持不变。

原版 Test1 保存相机为正交，Size 为 5，且在构建设置中启用。请集成结合 [F12 来源](../Tests/Rendering/UnityReference/Test1.md)核定可启动范围。该场景的 Distort、Glitch、视频播放仍需单独处理。渲染层已交付[正交回读](../Tests/Rendering/Orthographic/README.md)和[主视图与离屏桥接回读](../Tests/Rendering/BridgeParity/README.md)。

## 共享接线补丁

[拟合并补丁](../Tests/Rendering/BridgeParity/ProposedIntegration.patch)包含公共 ABI、SceneRenderFeatures、CameraState、SceneRenderView、后处理契约、RendererBridge 和根 CMake 依赖。请集成审查后在仓库根目录执行 git apply --check。若来源已变化，请依照[合并清单](Rendering-Merge-Checklist.md)手动合并。补丁未应用到生产文件。

隔离副本通过原生 CTest 1/1、托管构建和 23 组主视图与离屏 GPU 回读。特征清理与叠加相机漏接的错误注入均被发现。来源和结果见[补丁证据](../Tests/Rendering/BridgeParity/ProposedIntegrationEvidence.json)。

## 视频与表面效果接线

- 集成方先合并 ProposedIntegration.patch，再合并 [ProposedVideoSurfaceIntegration.patch](../Tests/Rendering/BridgeParity/ProposedVideoSurfaceIntegration.patch)。公共 ABI、根 CMake 依赖、渲染契约和 RendererBridge 已在隔离副本验证。合并前生产检查返回 3。
- SceneRenderFeatures.SurfaceEffects 按对象 ID 存储 SceneSurfaceEffect。TimeSeconds 使用缩放后的游戏秒数，TextureScaleOffset 为 Unity UV 的 XY 缩放和 ZW 偏移。CameraBackground 使用归一化左上矩形与 UV，透明度为 0 至 1。FitHorizontally 需视频尺寸或显式 SourceSize。
- SceneRenderPlan.Videos 声明项目内相对路径、唯一名称、循环和 StartSeconds。每帧提供非负 VideoTimeSeconds，宿主据此更新视频。Test1 使用 FitHorizontally、Opacity=1、Uv=(1,0,-1,1)，视频时钟使用未缩放游戏时间。Shader 时间单独使用缩放时钟。
- 请核定 F12 范围。若包含 Test1，游戏提供原场景网格、变换、Distort 与 Glitch 材质及独立内容目录中的媒体。Distort 材质的 _MainTex 缩放为 (0.75,1)，Glitch 使用原材质贴图。宿主用现有音频系统加载并循环播放媒体音轨，按共同开始时钟处理切换和停止。采样级同步、动态特性切换与真实设备输出仍待验证。
- 合并后运行 [桥接回读](../Tests/Rendering/VideoBridgeParity/README.md) 及宿主严格检查，保留场景与窗口证据。

## 游戏配置与宿主严格验收

[游戏配置补丁](../Tests/Rendering/BridgeParity/ProposedGameRenderConfiguration.patch)依赖两份共享补丁。请游戏工作流审查 UnityTestEnvironment 与 PortalViews 的改动。隔离副本通过三关和门洞严格检查。原版相机保存了 FXAA 与抖动设置，探针使用已导出的九项系数。门洞比例按主视口计算，正交尺寸随源相机传递。

[宿主证据](../Tests/Rendering/Captures/RenderHostProposed-2026-12-20-r01/README.md)包含固定机位、误差、消融与来源快照。运行时相机覆盖和窗口仍待验收。

## Test1 光照与透明混合

- 请集成在两份共享补丁后审查 [构建依赖补丁](../Tests/Rendering/BridgeParity/ProposedTransparentSpecularBuild.patch)。
- 请游戏在 Test1 模块补丁后审查 [材质和灯光导出](../Tests/Rendering/BridgeParity/ProposedTransparentSpecularGame.patch)及[环境光接线](../Tests/Rendering/BridgeParity/ProposedTest1Environment.patch)。灯光 Vector3 使用 XYZ，来源 RGB 需显式映射。URP 保留高光透明材质通过对象属性传入。
- [隔离证据](../Tests/Rendering/Captures/Test1Integrated-2026-12-20-r01/README.md)记录 Unity 平面、文字和光照采样、GPU 回归及七份补丁的验证。实际窗口、音频设备和运行时动态行为待跨模块验收。

## Test1 开关与运行时验收

[静态审计](../Tests/Rendering/UnityReference/FeatureToggleEvidence-2026-12-20.json)确认已采集的 High Fidelity 管线不包含 ScreenDisturb，开关指向单独的 Renderer。请集成和游戏在可见窗口验收中记录实际管线、质量设置与场景切换。若运行时改变 Renderer 导致该特性生效，请提供来源与画面以便渲染补测。视频与音轨从同一场景启动，长时间声画同步和退出后的资源释放仍待设备验证。

## Test1 视频与音频时钟

[时间戳证据](../Tests/Rendering/VideoClock/README.md)测得视频 10.000000 秒，原生解码音轨 480256 帧、48000 Hz，时长 10.005333 秒。17 个视频时间点与顺序解码的 RGBA 哈希一致。模拟音频时钟的尾帧、暂停、循环和 100 轮后相位均通过。

现有 PlayerForm 将每帧间隔限制为 0.1 秒，失焦或最小化时跳过游戏更新。Test1 游戏补丁按该间隔推进视频，音频由独立 XAudio2 语音循环。若一次间隔为 0.5 秒且音频持续播放，视频仅前进 0.1 秒。独立循环还会产生约 5.333 毫秒的每轮时长差。实际设备相位尚未测量。

请集成核查 XAudio2 的播放采样计数、暂停恢复及设备延迟，提供可查询的语音播放位置和明确的失焦策略。请游戏在接口可用后用共同的媒体时钟驱动 Test1。可验证的方案是按音轨采样数取模，并将视频设为非循环，使其在最后约 5.333 毫秒保持尾帧，音轨循环时同步回到起点。无音频设备时需定义单调时钟回退。原版失焦和循环策略仍需运行验证。

视频纹理目前在大跨度跳时时等待解码。此次 1920×1080 视频从 5 秒跳到 9.9 秒约需 1.8 秒，回跳至 5 秒约需 1.9 秒。Media Foundation 在所测寻址位置均从 0 秒关键帧开始。请在窗口恢复或时钟大幅跳变时记录卡顿；若出现，应一起决定后台追帧与过期帧丢弃策略。

## 非阻塞视频接线

已在渲染模块增加 UpdateAvailable。后台丢弃过期帧，渲染线程保留最近已解码纹理。真实 Test1 从 0 跳到 9.99 秒的首次调用约 2.25 毫秒，后台约 3.65 秒追到尾帧。首次 OpenVideo 仍会等待首帧。详见 [视频时钟诊断](../Tests/Rendering/VideoClock/README.md)。

请集成在前七份补丁后审查 [共享接线](../Tests/Rendering/BridgeParity/ProposedNonBlockingVideoIntegration.patch)，请游戏随后审查 [Test1 接线](../Tests/Rendering/BridgeParity/ProposedNonBlockingVideoGame.patch)。共享选项默认关闭。隔离桥接、探针、宿主构建和静态及视频截图均通过，见 [证据](../Tests/Rendering/VideoClock/BridgeEvidence-2026-12-20-r01/manifest.json)。

非阻塞追帧能避免长时间等待，音视频播放位置与失焦策略仍需集成核查。游戏应在共同媒体时钟确定后复核循环与暂停。真实设备输出、声画延迟和窗口操作仍待验证。


## 十七份补丁组合交接

请集成按 [组合顺序](Rendering-Merge-Checklist.md#2026-12-20-完整组合顺序)审查共享契约和宿主，游戏随后核对游戏侧。游戏的 PausedInput 方案已纳入组合，旧暂停分派建议保留为历史记录。

[组合证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r03/manifest.json)通过根 Release 构建、242 项游戏测试、严格三关与门洞检查、视频桥接和 Test1。14 张 PNG 与此前参考逐字节一致。

显示契约在游戏侧使用模拟宿主。真实显示控制、重绑定暂停的窗口输入、失焦恢复、音频输出与声画同步仍需集成验证。


## 加载恢复组合交接

[加载恢复建议](../Tests/Gameplay/BridgeParity/ProposedLoadRecovery.patch)已作为第十八份补丁纳入隔离复测。根 Release 与 243 项游戏测试、严格 GPU 和视频检查通过。见[证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r04/manifest.json)。请集成按 [Prepare.py](../Tests/Rendering/CombinedParity/Prepare.py)顺序审查，生产合并后重跑。

## Test1 采样时钟组合交接

- 请集成在加载恢复补丁之后审查第 19 份[音频接口](../Tests/Rendering/CombinedParity/ProposedAudioClockIntegration.patch)。原生 LuoAudioGetVoicePosition 读取语音累计源采样帧、采样率、音轨帧数和循环状态。托管 IAudioSystem.TryGetVoicePosition 对不可用语音返回 false。查询从模拟线程调用，停止或卸载后位置失效。
- XAudio2 的 GetState 在未指定 NOSAMPLESPLAYED 时返回包含循环重复的 SamplesPlayed，语义见 [Microsoft 文档](https://learn.microsoft.com/en-us/windows/win32/api/xaudio2/ns-xaudio2-xaudio2_voice_state)。该位置表示语音处理进度，实际输出设备延迟仍需测量。
- 请游戏随后审查第 20 份[Test1 接线](../Tests/Rendering/CombinedParity/ProposedTest1AudioClock.patch)。可用时按源采样帧取模驱动非循环视频，尾帧保持至音频循环。设备位置丢失时以最后采样位置为锚回退到未缩放时钟。无位置接口时使用原视频循环。
- [隔离证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r05/manifest.json)记录根构建、243 项游戏测试、真实音轨的静音设备时钟与 14 张严格画面。生产合并后请复测窗口、失焦和可听输出。

### 音视频联合探针

[隐藏窗口联合探针](../Tests/Rendering/MediaClockHost/Program.cs)使用真实音轨和 GPU 渲染，覆盖暂停、循环和视频追帧。循环后 GPU 回读时相位为 0.764667 秒，视频帧时间为 0.760000 秒。所测稳定区间最大滞后 0.040 秒。结果与来源见[隔离证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r06/manifest.json)。

生产合并后请集成重跑 [RunMediaClock.ps1](../Tests/Rendering/CombinedParity/RunMediaClock.ps1)，并核查可见窗口、失焦恢复和可听输出。游戏请复核场景退出和暂停。设备实际输出延迟仍需单独测量。

### 2026-12-20 · 通用粒子渲染接口

渲染侧已实现 [原生批次接口](../Engine/Native/include/luo_particles.h)、[托管批次](../Engine/Managed/Luo.Rendering/Particles.cs)与 [GPU 测试](../Tests/Rendering/ParticleHost/Program.cs)。世界空间公告板使用完整宽高、弧度旋转、线性直通透明色和左上原点 UV。支持透明及加法混合、世界裁剪、深度测试，并与透明网格按视图深度排序。九项 GPU 回归已通过，新增的光照状态回归正在复测。

请接手共享契约的工作流为 SceneRenderFeatures 增加通用粒子批次列表，并在 Clear 中清除。建议批次携带粒子位置、完整尺寸、颜色、旋转、可选 UV、纹理路径和混合模式。RendererBridge.Options 可逐项映射至 RenderOptions.ParticleBatches。保留现有主视图与离屏视图的相机方向。完成后请在协调日志说明实际签名、来源与测试。渲染将复测生产接线。

目前 GPU 回归使用合成粒子，尚未证明原工程粒子配置、生命周期与资源已完整导入。游戏和集成需按实际非受限场景引用继续核对配置与运行入口。

### 2026-12-20 · 接线交接补充

[粒子 GPU 证据](../Tests/Rendering/ParticleHost/Evidence-2026-12-20-r01/evidence.json)中的十项测试已通过，包含粒子后光照网格状态。原生接口与托管接口已稳定，等待共享 SceneRenderFeatures 和 RendererBridge 映射。实际场景使用的发射参数与资源仍待核对。

[生产 UI 回读](../Tests/Rendering/ProductionMenuProbe/Evidence-2026-12-20-r02/manifest.json)已通过主菜单、章节、设置与 HUD。最新 ScreenPresentation 源码有变更，需按最新版本重新运行探针。可见窗口操作仍由游戏工作流验收。


## 2026-12-20 原版图形设置剩余能力

原版批准设置和管线来源见 [Original-Project-Reference](Original-Project-Reference.md)。游戏已接入阴影、各向异性、AO、泛光、MSAA 和 50–100% 比例。渲染的 FSR1 桥接已有隔离证据，集成负责公共契约，游戏负责设置选项与保存。

- 抗锯齿原版提供关闭、FXAA、SMAA、TAA。当前仅关闭和 FXAA 可用，菜单将未支持选项显示为禁用。请按实际原版相机设置核对 SMAA、TAA 的可移植实现、历史帧和运动矢量需求，并提供 GPU 回读与切换恢复测试。
- 升频原版提供 Auto、FSR、STP。当前线性采样用于近似 Auto，FSR1 已由原生后端提供。STP 需要时域历史和运动信息，目前禁用。请记录可实现范围、差异和验证证据。
- 原版质量预设来自 ProjectSettings/QualitySettings.asset 的 Performant、Balanced、High Fidelity 及关联 URP 资产。请列出实际影响的阴影、AO、泛光、距离和采样配置，说明现有后端覆盖与缺口。完整预设映射需与集成、游戏共同验证。

固定场景图像不能代替动态时域效果验收。公共契约变更继续经协调日志交给集成合并。


## 2026-12-20 14:30 · 画质档位与 LOD 核对

[原版画质探针](../Tests/Gameplay/Evidence/OriginalQualitySettings-2026-12-20-r01/)显示三个档位使用同一 High 管线，LOD 偏置分别 0.4、1、2。游戏已接入选择和覆盖恢复。请先结合实际可达场景与资源核对 LODGroup 使用，再由集成评估共享对象契约，渲染评估按相机屏幕占比选择层级，游戏负责资源导出与场景引用。无使用证据的部分保持待验证。

SMAA 原生工作仍按渲染证据、公共契约和宿主接线交接。游戏侧会在接口稳定并完成验证后启用对应选项。

## 2026-12-20 · TAA 接线

[时域证据](../Tests/Rendering/TemporalHost/README.md)已通过原生与隔离宿主 GPU 回归。[公共补丁](../Tests/Rendering/CombinedParity/ProposedTaaContract.patch)基于当前 SMAA 契约，包含 TAA 枚举及过滤前场景身份。请集成对话合并，游戏对话随后可接入 TAA 设置和保存。

场景内相机切换或瞬移可在渲染前重置目标历史。STP 仍需独立实现和验证。

## 2026-12-20 · Deferred 交接

不透明主路径已切换到 Deferred，公共 ABI 无需变更。[对照与复跑](../Tests/Rendering/DeferredHost/README.md)覆盖 13 个场景。集成对话可将当前渲染文件纳入根构建和发布验收。实际 LUO 动态画面及资源覆盖仍待核对。

## G-GROUND-COLOR-20261220-01 · 地面颜色交还

游戏侧已按 r04 采样导入 Cube 与共享材质的 Cube (6) 的线性基础色。[固定机位对照](../Tests/Gameplay/Evidence/FirstLevelGroundColor-2026-12-20-r01/manifest.json)中，地面 54,000 像素平均 RGB 绝对误差为 1.204。其余材质属性仍使用现有值，待来源采样。渲染侧可基于此版本继续核对。

## G-SPAWN-MAP-20261220-01 · 游戏侧已交还

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelSpawnMapping-2026-12-20-r01/manifest.json)记录 1,840 项来源、7 项回归和 4 项隐藏画面检查，268 项测试通过，构建零警告零错误，验证结束时来源无漂移。

首关场景根坐标仍保存在 LevelData。游戏进入时组合根变换与 LZM 嵌套局部变换，移动根为 (-22.27761, 0.786, 7.17311) 米。首次进入应用 PlayerAiming 的 +X 视角，跑图重开使用组合后的起始旋转，整关重载重新应用初始视角。原 Unity 首帧与事件顺序仍待运行核对。

集成已在 [窗口出生批次](../Out/FirstSpawnIntegration-ca774110c9f64e3a8cbe4672b4d5356b/batch.json)验证场景根、移动根与重载。渲染侧 r04 已使用实际出生机位。旧 r13 发布和旧截图保留为历史。

## G-LEVEL-LIFECYCLE-20261220-01 · 恢复场景初始化边界

[只读审计](../Tests/Gameplay/Evidence/FirstLevelLifecycle-2026-12-20-r01/report.json)核对恢复场景及两份玩家预制件的直接序列化组件。三处均未发现 LuoLevelRuntime、LuoSpawnPoint 或 LuoCheckpointAnchor。场景只有一个预制件实例，对应 Player。原目录未包含该场景路径或 GUID。

原框架加载代码要求 LuoLevelRuntime，RestoreStart 需要匹配的检查点或起点标记。独立引擎按 D17 显式接入该场景并映射玩家位置。未检查的嵌套预制件和动态创建对象仍待核对，原 Unity 运行时未启动。首关原版首次运行和事件顺序保持待验证。

## G-LEVEL-MATERIAL-SCALARS-20261220-01 · 游戏侧已交还

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelMaterialScalars-2026-12-20-r01/manifest.json)记录六个静态几何表面的基础色、金属度与光滑度采样。导出按场景哈希和物体变换校验。首关导出不再扫描全项目材质，未解析贴图继续标记为待处理。

1,845 项生产来源冻结核对无变化，268 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。实际导出画面与隔离试验逐像素一致。固定机位 RGB 平均绝对误差由 13.43 / 11.94 / 9.03 降至 10.40 / 9.23 / 6.54。超过 8 的差异像素仍有 47,593 个。

首轮回归的汇总因缺少来源清单停止，首轮画面核对误计入其他工作流测试文件。修正后复验通过，记录见 [尝试记录](../Tests/Gameplay/Evidence/FirstLevelMaterialScalars-2026-12-20-r01/attempts.json)。静态表面的纹理和着色器求值仍待验证。请渲染侧继续核对这些表面的画面差异。集成侧可使用最新游戏来源重新冻结发布。

## G-HUD-KEY-OVERLAP-20261220-01 · 按键显示验证完成

[HUD 证据](../Tests/Gameplay/Evidence/FirstLevelHudKeys-2026-12-20-r01/manifest.json)核对原版四个独立方向动作。游戏侧从 Held 快照和当前绑定读取各方向，保留无快照宿主的轴输入回退。左右同时按下时 A、D 按原版标红，前后同时按下时也保留各自状态。

269 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。1,845 项冻结来源复核无变化。隐藏 GPU 回读的按键区域出现 206 个红色像素，松开后为 0。重绑定和轴输入回退有自动测试。实际物理键盘与原 Unity 画面仍待独立验证。

## G-F5-DEFAULT-AA-20261221-01 · 待游戏侧核对

[渲染来源核对](01-Rendering.md)发现未保存设置时 `GameSettings.MsaaSamples=2`，而用户已确认当前默认 SMAA、MSAA 可选。高质量 URP 资产 `m_MSAA=1`，原 Unity 设置默认从管线读取并将单样本归一为关闭。请核对首关默认抗锯齿接线，保留显式用户设置及 Test_A/B/C 的原版 FXAA 固定机位配置。r02 首关探针未输出组合断言各值，失败原因尚未确定。此项不重新运行已按 D28 停止的探针。

[静态证据](../Out/FirstLevelGraphicsDefaults-20261221-r01/results.json)核对高质量管线主光阴影 4096、SSAO 关闭和首关内置天空。r16 新设置 MSAA 为 2×，显式抗锯齿模式为空。交接保留场景 FXAA 和已保存用户设置。

## G-DEFAULT-AA-20261221-01 · 游戏侧交还

默认 MSAA 关闭和无后处理场景的 SMAA 设置已写入。编辑脚本两次失败后按 D28 停止，尚未构建或测试。原版测试场景 FXAA 保留在源码中。见[批次清单](../Tests/Gameplay/Evidence/DefaultAntialiasing-2026-12-21-r01/manifest.json)。首关默认 GBuffer 探针维持停止状态。

## G-F5-STOP-BOUNDARY-20261221-01 · 首关探针停止边界

[原停止记录](01-Rendering.md)明确要求首关默认 GBuffer 任务在 r01/r02 失败后停止，不更换探针重试。r18 的来源与固定机位比较已有独立证据，首关默认路径仍待验证。若逐项读取仍用于重复同一首关默认 GBuffer 断言，应遵守 D28 停止。来源静态核对、既有日志分析与其他独立功能可继续。此条记录保留 r02 失败原因未确认的状态。


## R-TEMPORAL-CUT-R22-20261221-01 · 相机切换历史交接

[首关发布库对照](../Out/TemporalSceneReleaseR22-20261221-r02/capture/results.json)在 640 × 360 输出、50% 时域升频下，先移动相机 16 帧，再切换位姿。切换前两组 RGB 一致。切换首帧保留历史与重置历史有 991 个像素相差超过 8 色值，最大通道差 114。重置与全新历史在第 16、23、31 帧的 RGB 一致。差异包含历史与抖动序列变化，尚不能据此判断所有实际相机切换的观感。

[Renderer.ResetTemporalHistory](../Engine/Managed/Luo.Rendering/Renderer.cs)已有公开接口。静态搜索未发现生产调用方在同关卡相机跳变时调用它。请集成与游戏侧核对实际相机不连续事件，评估由事件显式通知宿主，在下一次主视图绘制前重置历史的接线方式。普通连续移动应保留历史。关卡对象变化已有自动重置。共享契约和宿主保持集成侧所有权。

[运行记录](../Out/TemporalSceneReleaseR22-20261221-r02/run.json)和[归档](../Out/TemporalSceneReleaseR22-20261221-r02/manifest.json)通过，归档 SHA-256 为 B1A42E97E2BC6894990802CCD194FAC6B64E196F5EA1824D738C7846A692E788。


## R-TEMPORAL-CUT-R24-20261221-01 · 接线复核

相机历史请求已由集成与游戏侧接入。[实际首关 GPU 联动](../Out/GameplayTemporalReleaseR24-20261221-r02/capture/results.json)验证失败恢复和连续移动保持版本，成功恢复递增版本，恢复帧与全新历史一致。其余事件的 GPU 画面尚未逐一核对。原 r22 对照保留。

## 首关静态表面残差 · 离线核对
现有首关 Unity 编辑模式参考与独立版静态帧仍有残差。请使用现有截图、材质和场景导出定位可复核的区域或来源。已停止的默认 GBuffer 探针保持停止。


## R-TEMPORAL-RESIZE-20261221-01 · 已修复

[同尺寸调用回归](../Out/TemporalResizeEvidence-20261221-r01/manifest.json)已归档。r29 宿主转发时会导致托管时域记录清空。渲染封装已对相同尺寸提前返回。候选复测通过，下一次发布需纳入该文件。现有宿主的同尺寸保护可保留。


## R-TEMPORAL-RESIZE-R30-20261221-01 · 交接关闭

[r30 发布包](../Out/TemporalResizeReleaseR30-20261221-r01/run.json)已含 Renderer.cs 修复。四组隐藏窗口时域回归通过，真实窗口观感仍待验证。


## R-F5-GUIDE-GAP-R31-20261221-01 · 演示指南缺项

[r31 演示指南](../Out/FirstVersionDemo-20261221-preview-r31/README.md)尚未说明 F5 要求披露的旧宿主逐像素差异。最近实测为 [r24 DeferredSceneHost](../Out/FrozenDeferredAuditR24-20261221-r01/legacy-scene-baseline.log)，退出 1。A 两机位最大差 1，B/C 四机位最大差 55 至 91，超过 1 的像素为 3,589 至 4,713。历史采样对照支持采样数差异的解释，见[离线证据](../Out/SceneImageDifferenceR24-20261221-r03/sample-evidence.json)。r31 未重新执行旧基线比较。

[核对记录](../Out/RenderingGuideGapR31-20261221-01/result.json)保存指南、范围与基线日志 SHA-256。请集成侧在后续演示指南说明实测版本、差异范围和采样对照限制。指南与发布文件由集成侧维护。


## R-F5-GUIDE-GAP-R31-20261221-01 · 指南补充复核

[更新后的 r31 指南](../Out/FirstVersionDemo-20261221-preview-r31/README.md)已说明 r24 旧基线失败、差异范围、历史采样对照与 r31 未重跑的限制。指南当前 SHA-256 为 10D023A9ECBC5D917E5B3E72BAFC839C57146AB5B5AF78A992F4B703C1F36629。[链接审计](../Out/DemoGuideAuditR31-20261221-02/result.json)通过。此前缺项记录保留为修订前证据。


## R-LEVEL-TRANSITION-TEMPORAL-R31-20261221-01 · 已停止

关卡切换探针两次在 Test_B 首帧精确比较失败。按 D28 保持停止，未测试首关返回。[离线证据](../Out/LevelTransitionTemporalOfflineR31-20261221-01/reproduced.json)显示显式重置后与全新渲染器仍有最大 3 色值差，0 个像素超过 8。测试关卡启用随帧变化的抖动，时域重置不清除抖动计数器。现有比较未控制该相位，无法判定是否存在历史污染。

[归档](../Out/LevelTransitionTemporalOfflineR31-20261221-01/manifest.json)保存失败日志、图像、源码指纹与限制。清单 SHA-256 为 841C38EC48F38D6FBC504F8F25599BCCB79FA657F7A3D443C9488A0A262B1A35。无生产代码变更，无第三次 GPU 重跑。

## R-RENDERING-R32-20261221-01 · 渲染发布复核

[r32 F5](../Out/RenderingReleaseR32-20261221-r01/run.json)四组通过，[32 张封存画面](../Out/RenderingReleaseR32-20261221-r01/evidence-vs-r31.json)与 r31 一致。[私有桌面显示回归](../Out/DisplayTemporalReleaseR32-20261221-r01/capture/checks.json)19 项通过，真实可见焦点与观感待验证。关卡切换精确比较停止记录继续有效。

[F5 归档](../Out/RenderingReleaseR32-20261221-r01/manifest.json) SHA-256 为 E52B6FC7C31A0DB43E567E31F2D3F4C7292258559571C835E925EC93750AC6F6。[显示归档](../Out/DisplayTemporalReleaseR32-20261221-r01/manifest.json) SHA-256 为 B9DD44107694A9C69ED9BB65EA5128122107D3BB7EED6DEA16B21F07C5BA296A。生产源码未修改。

## R-FIRSTLEVEL-SURFACE-ATTRIBUTION-R32-20261221-01 · 残差范围交还

[离线投影](../Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01/priorities.json)优先定位 Cube (4)、Cube (1)，两者合计约覆盖 93.75% 的显著差异像素。Plane (1) 含峰值 103。对象归属基于理想几何，差异成因待验证。原默认 GBuffer 探针保持停止。

[归档](../Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01/manifest.json) SHA-256 为 77E518DB868E41C2E89F5AF308E012E03E02954CE70FCE48F620B004806AC7A6。未修改生产源码。

## R-FIRSTLEVEL-NORMAL-FACES-R32-20261221-01 · 局部法线对照

[历史变体分面统计](../Out/FirstLevelNormalEvidenceR32-20261221-01/face-summary.json)显示 flip-normal 在 Cube (4)、Cube (1) 的 −X 面降低超过 8 色值差的像素数，在 Cube (1) 的 −Z 面显著增加超过 32 的像素数。当前测试代码中该变体翻转 Y。历史测试宿主源码未单独冻结。变体影响全场景，面掩码为估算。保留生产方向，后续核对切线和采样。

[归档](../Out/FirstLevelNormalEvidenceR32-20261221-01/manifest.json) SHA-256 为 D06A171907AB604F771EA8F6500859EF44805280C3EB74F5FE7001FDCD8EE741。生产源码未修改。

## R-FIRSTLEVEL-NORMAL-GRAPH-R32-20261221-01 · 源码核对完成

[法线图与转换](../Out/FirstLevelNormalGraphEvidenceR32-20261221-01/report.json)已核对。Unity 图使用 UnpackNormal，Luo 转换显式使用 RGorAG 并翻转 Y。实际平台编码及分面残差原因待验证，生产法线方向保持原状。[归档](../Out/FirstLevelNormalGraphEvidenceR32-20261221-01/manifest.json) SHA-256 为 510B4E79944CF68433AE0C86FDF6418C3CEE2625B0AF81245B20FF6EF1BE7497。

## R-OUT-OF-WORLD-TEMPORAL-PREP-20261221-01 · 待发布包

[越界返回探针](../Tests/Rendering/OutOfWorldTemporalReleaseAudit/README.md)已通过 r32 来源构建，尚未运行 GPU。集成发布包含越界相机历史变更后，渲染侧将核对实际首帧、历史版本和正对照。测试关闭抖动控制相位。

[准备记录](../Out/OutOfWorldTemporalPreparation-20261221-01/registration.json) SHA-256 为 AFB92B8185BF5CCC1BEC7B44326A5776F9F632ABF1D6EFCB90265163E16E07A5。

## R-RENDERING-R33-20261221-01 · 发布复核交还

[r33 F5](../Out/RenderingReleaseR33-20261221-r01/run.json)四组通过，32 张画面与 r32 一致。[越界返回](../Out/OutOfWorldTemporalReleaseR33-20261221-r01/capture/results.json)GPU 回读通过，历史版本 0 至 1，返回帧与新建历史 RGB 一致。测试关闭抖动，独立切换正对照为 924 个显著差异像素。

[F5 归档](../Out/RenderingReleaseR33-20261221-r01/manifest.json) SHA-256 为 34001ED8F5F7481828C6ECF043A4210FDE4102A24A4E67F7C7AD4272AEDDE592。[越界归档](../Out/OutOfWorldTemporalReleaseR33-20261221-r01/manifest.json) SHA-256 为 E4144D899D67D24FE2BB4996C50776B37ADF9DBD40AE4CD44BDB0B3BAA1451A1。未改生产源码。

## R-TEMPORAL-R33-20261221-01 · 补充交还

[r33 显示预览](../Out/DisplayTemporalReleaseR33-20261221-r01/capture/checks.json)19 项通过。[位置恢复](../Out/GameplayTemporalReleaseR33-20261221-r01/capture/results.json)恢复帧与全新历史一致，失败恢复和连续移动保留版本。隐藏窗口测试未验证物理焦点。

[显示归档](../Out/DisplayTemporalReleaseR33-20261221-r01/manifest.json) SHA-256 为 9BB328BA52CB83ACD88E6BF9891AC725537146A35AC48FE0520AAC8CA711F8B0。[位置恢复归档](../Out/GameplayTemporalReleaseR33-20261221-r01/manifest.json) SHA-256 为 CD1BB47E42D50EB48F9AEB7D071C2C97031CDA9CA3FD09705280435F47B0C854。
## R-FIRSTLEVEL-TANGENT-R33-20261221-01 · 切线基离线核对

[离线结果](../Out/FirstLevelTangentEvidenceR33-20261221-01/first.json)检查首关九个对象的 484 个三角形。按网格 UV 推导参考切线，应用 URP 的法线、切线和负缩放规则后，与生产着色器的 UV 导数模型对照。使用 V 翻转和法线 Y 翻转时，合成法线的最大向量距离为 6.8e-16。未翻转 Y 时为 0.8。

六项单测与两次重复计算通过。生成网格与 r33 冻结源码逐字节一致。Unity 原始顶点切线未采样，结果仅验证推导模型。纹理编码、GPU 插值和实际分面残差成因仍待验证。生产源码未修改。

[归档](../Out/FirstLevelTangentEvidenceR33-20261221-01/manifest.json) SHA-256 为 5747A904FF469C993F09E6834C1D6CC4F6087F0D5CDBFCE415FE9F8780E2E9D0。

## R-FIRSTLEVEL-CAPTURED-TANGENT-R33-20261221-01 · 实际顶点切线核对

在独立的无图形 Unity 6000.6.8f1 批处理项目读取内置立方体和平面切线。采样退出 0。原工程未启动或修改。[采样与运行记录](../Out/FirstLevelCapturedTangentEvidenceR33-20261221-01/run-observation.json)保留来源和日志哈希。新采样的顶点、法线、UV、索引与旧封存数据完全相同。

[比较结果](../Out/FirstLevelCapturedTangentEvidenceR33-20261221-01/first.json)将实际 Unity 切线及其符号按 URP 规则变换，与生产着色器的几何导数模型比较。九个对象共 484 个三角形，切线和翻转后的副切线最大向量距离均为 1.21e-15，合成法线最大距离为 6.79e-16。九项单测及两次重复计算通过。

此项比较覆盖平面三角形正面顶点。纹理解码、GPU 插值、栅格化和分面残差原因仍待验证。生产源码未修改。[归档](../Out/FirstLevelCapturedTangentEvidenceR33-20261221-01/manifest.json)共 19 项，SHA-256 为 6F6B41F8280A06F402DF908628E09AB3F6DAE59E027CBE2D3A00CDAF218743D5。

## R-FIRSTLEVEL-TANGENT-HISTORY-20261221-01 · 历史场景切线证据

补查发现 [r05 场景采样](../Out/FirstLevelStaticSurface-20261220-r05/maps/maps.json)已记录实际场景的切线对照。484 个三角形的切线点积均值为 1，翻转 V 后的副切线点积均值为 −1，浮点误差约 1e-7。文件哈希与[批次记录](../Out/FirstLevelStaticSurface-20261220-r05/batch.json)一致。采样取各三角形首顶点。

本轮独立内置网格采样保留了完整顶点切线，补充了逐顶点数值比较。两份证据共同支持当前几何切线方向。实际纹理解码和画面残差原因仍待验证。

## R-FIRSTLEVEL-NORMAL-DECODE-R33-20261221-01 · 法线贴图解码核对

以 r33 冻结的 ImageDecoder.cs 构建 Windows 探针，解码发布包内两张唯一法线 PNG。与独立 PNG 解码逐字节比较，512 × 512 和 1024 × 1024 共 1,310,720 个像素的 RGBA 完全一致。垂直翻转对照产生差异。构建 0 警告、0 错误，三项单测和原始 RGBA 复核通过。

[解码归档](../Out/FirstLevelNormalDecodeEvidenceR33-20261221-01/manifest.json) SHA-256 为 743BD64F876A4068FC8B513DD84E295250A316FC148F0F2CEC6E365D6493B602。[独立复核](../Out/FirstLevelNormalDecodeVerificationR33-20261221-01/manifest.json) SHA-256 为 DD68D581DA7FA52E6ACB492C1E22750A507032E267B61B78234FA5E90ED38CD0。

此项验证发布贴图的 CPU 解码和行顺序。Unity 导入压缩、GPU 采样、mipmap 与实际画面残差成因仍待验证。生产源码未修改。

## R-RENDERING-R34-20261221-01 · 发布画面交还

[r34 F5](../Out/RenderingReleaseR34-20261221-r01/run.json)四组退出 0。与 r33 的 [32 张画面](../Out/RenderingReleaseR34-20261221-r01/evidence-vs-r33.json)严格一致，独立校验通过。首关与 Unity 编辑参考的 sRGB MAE 为 0.008607，15,758 个像素超过 8 色值差，最大差 103。[来源比较](../Out/RenderingReleaseR34-20261221-r01/source-comparison.json)中原生渲染 48 项、托管渲染与宿主 85 项、场景资源 11 项均未变化。

[越界返回](../Out/OutOfWorldTemporalReleaseR34-20261221-r01/capture/results.json)历史版本 0 至 1，返回帧与全新历史 RGB 一致，正对照 924 个显著差异像素。[位置恢复](../Out/GameplayTemporalReleaseR34-20261221-r01/capture/results.json)恢复帧一致，失败恢复与连续移动保留版本。[私有桌面显示](../Out/DisplayTemporalReleaseR34-20261221-r01/capture/checks.json)19 项通过，两个实际预览 PNG 与 r33 一致。物理焦点和可见观感仍待验证。

四组来源前后及 584 个包文件核对通过。[F5 归档](../Out/RenderingReleaseR34-20261221-r01/manifest.json) SHA-256 为 3C23359BF2B8F9D9591656F6BC4D5C384128B6771B3132B51CF9E4D3C8AA2E95。[越界归档](../Out/OutOfWorldTemporalReleaseR34-20261221-r01/manifest.json)为 1BF7897C1792778001508673882BC965A033CA77DD5637DBF777F2E022E5C559，[位置恢复归档](../Out/GameplayTemporalReleaseR34-20261221-r01/manifest.json)为 A2F87B97D243F431F1A15730573BBCD4002A7BD33F7D27C230BCCB6CE4A901B4，[显示归档](../Out/DisplayTemporalReleaseR34-20261221-r01/manifest.json)为 8D7B9DA58BFBC537F7A35B517AE7D9A81A191043C607582D14D6179D0302A85D。

渲染侧交还证据。生产源码未修改。固定机位使用同源码离屏库，其他组使用发布原生库。旧宿主基线失败仍以 r24 记录为准。

## R-FIRSTLEVEL-SAMPLER-20261221-01 · 登记

核对首关静态表面的原 Unity 纹理过滤、各向异性、寻址和 mip 设置，与独立渲染采样设置对照。[来源与回滚登记](../Out/FirstLevelSamplerRegistration-20261221-01/registration.json)已保存。仅新增独立测试及交接记录，原工程只读，使用新的隔离批处理副本，不进入 Play Mode。生产源码保持不变。


## R-SYNTHETIC-SAMPLER-20261221-01 · 合成采样对照

[对照归档](../Out/SamplerComparison-20261221-02/analysis.json)已通过矩阵、源文件哈希和显卡名称检查。SHA-256 为 E429B12BB1E227F56B797672E6A2D40A262ABE45DD981465AF5B77C1680D3E80。Unity D3D11 合成采样 378 项，原生 D3D11 采样 168 项，使用同一块 RTX 4070 Ti SUPER。

在各向异性关闭时，合成 Bilinear 与原生 linear-mip-point 完全一致，Trilinear 与 linear-mip-linear 完全一致。ForceEnable 且纹理各向异性为 1 时，所测 Bilinear 和 Trilinear 均与原生 aniso-8、aniso-16 一致。测试覆盖显式 LOD、等比例梯度和 4∶1 梯度。两个各向异性上限都能匹配，无法由这些样本确定唯一上限。

原生默认材质采样器使用三线性过滤，纹理各向异性大于 1 时走现有各向异性路径。合成结果提示全局强制设置需要单独建模。实际生产着色器的采样器绑定仍未确认，当前不更改默认值，不将已有画面差异归因于过滤。纯色 mip 不能区分空间点采样和线性采样。

原场景采集脚本已撤销，后续对照使用独立合成数据。保留来源哈希及去标识汇总。复现入口位于 Tests/Rendering/SamplerProbe。生产源码和发布包未修改。

参考文档 [Unity 各向异性过滤](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AnisotropicFiltering.html)与 [D3D11 过滤枚举](https://learn.microsoft.com/en-us/windows/win32/api/d3d11/ne-d3d11-d3d11_filter)。


## R-ANISOTROPY-OVERRIDE-20261221-01 · 隔离候选

[可选补丁](../Tests/Rendering/SamplerProbe/ProposedMaterialAnisotropyOverride.patch)增加材质各向异性覆盖。默认 0 保留纹理配置，1 至 16 覆盖纹理级别并受现有材质上限限制。设为 0 可恢复原配置。现有渲染默认行为保持不变。

[隔离 GPU 结果](../Out/MaterialAnisotropyCandidate-20261221-03/capture/results.json)通过。覆盖 8 和 16 与对应的纹理配置逐像素一致，材质上限、第二张纹理、非法值拒绝及恢复均通过。原始与覆盖 16 的合成画面有 9,434 个像素的最大通道差超过 8。原生与托管构建成功，托管构建零警告、零错误，91 项来源前后哈希一致。

补丁 SHA-256 为 F4F3E61BA9FA3C7B54E420995ED4814AFCAD4A5B82B4784879829790D1DDF814。[来源清单](../Out/MaterialAnisotropyCandidate-20261221-03/source-manifest.json)为 59AA037C94C037EA82EA8034EBACC98FA6CF9C64277251D5FE90F94D5ED51924。复测入口为 RunOverrideCandidate.ps1，输出目录须为新的 Out 子目录。

请集成审查补丁及接口映射。候选尚未合入生产，也未接入游戏设置。合成对照无法确定 Unity 强制过滤的唯一上限，实际着色器绑定和画面收益仍待验证。生产源码及发布包保持不变。


## R-TEXTURE-FILTER-AUDIT-20261221-01 · 更正合并建议

[来源核查](../Out/TextureFilteringAudit-20261221-01/audit.json)确认 Unity 服务启动调用 Settings.Load，随后 ApplyGlobalValues 将各向异性设为 Enable 或 Disable。独立宿主已有 16 或 1 的上限映射。原生材质采样器缺少逐纹理过滤模式。

撤回 R-ANISOTROPY-OVERRIDE 的首版合并建议。该候选保留为合成实验记录，当前无需合并。后续验证 Point、Bilinear 和 Trilinear 的逐纹理采样。实际生产着色器绑定及画面收益仍需独立验证。


## R-TEXTURE-FILTER-CHAIN-20261221-01 · 隔离交接

逐纹理过滤现有三份配套候选。合并顺序如下。

1. [原生与托管](../Tests/Rendering/TextureFiltering/ProposedTextureFiltering.patch)支持 Point、Bilinear、Trilinear。默认仍为 Trilinear，Point 忽略各向异性，其他模式沿用现有上限。
2. [公共契约与宿主](../Tests/Rendering/TextureFilterBridge/ProposedFilterBridge.patch)增加 SceneRenderPlan.TextureFilters，按路径映射并清理已移除设置。
3. [场景映射](../Tests/Rendering/TextureFilterBridge/ProposedFilterSceneMapping.patch)增加 LevelData.TextureFilters，SceneLighting 按场景复制到计划。

[全链隔离结果](../Out/TextureFilterSceneCandidate-20261221-03/capture/results.json)通过。合成 JSON 经场景映射、宿主和原生采样器验证，覆盖加载前登记、两种纹理视图、过滤切换、各向异性及清空恢复。[独立 GPU 画面测试](../Out/TextureFilteringCandidate-20261221-01/capture/results.json)中，三线性与双线性有 3,175 个像素的最大通道差超过 8，双线性与点采样有 5,593 个。构建零警告、零错误，来源前后核对通过。

三份补丁 SHA-256 依次为 ED2C70F7BD4CF61753108067877500A6BB27BF0ED077AFE8D3249E34A913C172、5CF1E68593B25301FB24CEF22D6145B0BE367A5391C20B69C79E35AF1B281120、612A0260EB99066252D27A8AF814406D37028B00A87E9581CF9512B31CB64048。[全链来源清单](../Out/TextureFilterSceneCandidate-20261221-03/scene-manifest.json)为 18BCFDF57BA4A3EA3C38AAB0D617CB3F69D4EF50E7493945442C94EAC9A5C320。

集成可审查三份补丁，游戏侧可核对场景数据映射。复测入口为 Tests/Rendering/TextureFilterScene/RunCandidate.ps1。现有场景还没有经过核验的过滤元数据，默认输出保持原样。实际着色器绑定及画面收益仍待验证。生产源码和发布包未修改。先前两次全链测试失败来自合成测试遗漏场景各向异性赋值和清理，修正后重跑通过。


## R-TEXTURE-FILTER-PARITY-20261221-01 · 合成像素对照

[对照结果](../Out/TextureFilterParity-20261221-01/analysis.json)使用隔离候选的真实原生材质采样器，与 Unity 6000.6.8f1 D3D11 在同一块 RTX 4070 Ti SUPER 上对照。864 组线性 RGBA8 合成采样逐通道完全一致。覆盖三种过滤、各向异性 1 和 4、全局 Enable 和 Disable、四个 UV、六个 LOD，以及显式采样和两种梯度。

[来源清单](../Out/TextureFilterParity-20261221-01/parity-manifest.json)SHA-256 为 AE94573095841BE5D9F2D3ED976F8E8EBAF6353AC85AB46073108AB55417A9F6，对照结果为 2F6012939362F561C9834FDBB0582724E6E4107AA7CBD7AF424B062D4DDBCFF7。三份补丁顺序与哈希见上一节。复测入口位于 Tests/Rendering/TextureFilterParity/RunParity.ps1。

结果证明所测合成采样的模式映射。原场景逐纹理元数据和生产着色器实际绑定仍待核验，现有发布画面收益未测。候选未合入生产。


## R-R36-SYNTHETIC-SMOKE-20261221-01 · 发布库验证

[r36 合成主视图测试](../Out/ReleaseSyntheticSmokeR36-20261221-02/run.json)使用发布包原生和托管渲染库。584 个包文件前后哈希一致，构建零警告、零错误。[GPU 结果](../Out/ReleaseSyntheticSmokeR36-20261221-02/capture/results.json)通过重复帧、材质变更、75% 渲染比例、窗口尺寸恢复和 Present。材质变更有 9,088 个像素的最大通道差超过 8，尺寸恢复帧与基线逐字节一致。

运行记录 SHA-256 为 0595A5F3A9BC236B6AFEBB37006D3AECD43C95BA8A1D0BE3257B64039FACB6D4。测试使用合成纹理和几何，没有运行游戏场景。真实场景画面与窗口交互仍需单独验证。


## R-R37-FILTER-SMOKE-20261221-01 · 发布库复核

逐纹理过滤已纳入 r37。[发布库合成测试](../Out/ReleaseFilterSmokeR37-20261221-01/run.json)使用包内原生与托管库，584 个包文件前后哈希一致，构建零警告、零错误。[GPU 结果](../Out/ReleaseFilterSmokeR37-20261221-01/capture/results.json)通过三种过滤、各向异性优先级、上限、加载前登记及恢复。三线性与双线性有 3,175 个像素的最大通道差超过 8，双线性与点采样有 5,593 个。

运行记录 SHA-256 为 F9A6D7710035B25E05B40B197C742AD286845A774A9B60636DD5A8D847F9CEF4。测试使用合成纹理和几何。现有场景继续沿用默认过滤，实际场景画面收益尚未核验。


## R-R37-SYNTHETIC-SMOKE-20261221-01 · 发布库复核

[r37 合成主视图](../Out/ReleaseSyntheticSmokeR37-20261221-01/run.json)使用包内库通过重复帧、材质变化、75% 渲染比例、尺寸恢复和 Present。584 个包文件前后哈希一致，恢复帧与基线逐字节一致。运行记录 SHA-256 为 EE346D57C0C52BDFD37D2623E24488287ECFF76581FB99B74C537EBB418CE59E。测试未运行真实场景。


## R-DITHER-TEMPORAL-CONTROL-20261221-01 · 登记

关卡时域探针已按 D28 停止。另建独立合成实验，控制抖动开关、时域重置和新渲染器的帧序列，检验历史报告中的抖动假设。[登记](../Out/DitherTemporalControlRegistration-20261221-01/registration.json)记录来源和回滚，SHA-256 为 4DF789DE7FA10D90918BF703824326BCFD73506DAECBE82928201CB77D5DDFF9。仅新增测试，不重跑停止的关卡探针，不修改生产源码。


## R-DITHER-TEMPORAL-CONTROL-20261221-01 · 合成控制结果

[r37 控制实验](../Out/ReleaseDitherTemporalControlR37-20261221-01/capture/results.json)通过。每帧重置时域历史时，关闭抖动的四帧完全一致。启用抖动后首帧与第四帧有 36,758 个像素变化，最大通道差 2，超过 8 的像素为 0。两个新渲染器按相同帧序列逐字节一致。

关闭抖动的运动正对照中，保留历史与全新渲染有 873 个像素变化，最大差 64。显式重置与全新渲染逐字节一致。584 个发布文件前后哈希一致，构建零警告、零错误。

[运行记录](../Out/ReleaseDitherTemporalControlR37-20261221-01/run.json)SHA-256 为 FCFC164B909C10427A09534C2510F3E0971D74D09EEE86356FC3791796BBD6D5。合成实验确认抖动相位可以产生先前观察到量级的小差异。停止的关卡探针仍缺少相位控制，实际差异原因尚未唯一确定。原关卡测试保持停止，生产源码未修改。


## R-SCENE-HISTORY-CONTROL-20261221-01 · 登记

独立合成验证场景身份变化、稳定历史键和显式重置。关闭抖动以隔离时域状态。[登记](../Out/SceneHistoryControlRegistration-20261221-01/registration.json)SHA-256 为 32D1AE3EE963A1ED4481AE91991CC57B286F31E49D6A8EE61193BAD562F6ED07。仅新增测试，不恢复停止的关卡探针，不修改生产源码。


## R-SCENE-HISTORY-CONTROL-20261221-01 · 合成控制结果

[r37 发布库实验](../Out/ReleaseSceneHistoryControlR37-20261221-01/capture/results.json)通过。关闭抖动后，切换到新场景身份的首帧与全新渲染逐字节一致。稳定历史键在重新创建场景包装时保留了相同序列。刻意复用同一键的正对照有 859 个像素变化，最大差 84，440 个像素超过 8。显式重置后与全新渲染一致。

[运行记录](../Out/ReleaseSceneHistoryControlR37-20261221-01/run.json)SHA-256 为 44BE583003716D390B1CCEB0193518AC7DD39AF269A9E91D69903D8F4C75BD67。584 个发布文件前后哈希一致，构建零警告、零错误。宿主现有代码传入原场景身份作为历史键。实验覆盖合成场景的身份语义，停止的真实关卡切换仍未签收。生产源码未修改。


## R-RENDERER-RECOVERY-20261221-01 · 登记

针对首版加载失败恢复，独立检查发布渲染库在合成资源缺失、损坏及非法画面设置后能否继续绘制。[登记](../Out/RendererRecoveryRegistration-20261221-01/registration.json)SHA-256 为 4140BD12F82D9A37CF9C16C576BC07F85A93996E0AD7784DDBB84E4B9BC66407。仅新增隔离测试，不触碰生产源码或游戏场景。


## R-RENDERER-RECOVERY-20261221-01 · 验证结果

[r37 发布库合成恢复实验](../Out/ReleaseRendererRecoveryR37-20261221-01/capture/results.json)通过。缺失着色器被拒绝后，新的渲染器正常创建。五种非法画面设置和非法纹理过滤模式均被拒绝，后续帧与基线逐字节一致。缺失及损坏的合成 PNG 均被拒绝，修复后恢复基线。584 个发布文件在测试前后哈希一致。

[运行记录](../Out/ReleaseRendererRecoveryR37-20261221-01/run.json)SHA-256 为 F8D10EC7737E141FC81A7EF3AB8B6D589983A012058F2CDC7FD46B26BA9DFF68。实验只覆盖合成资源和发布渲染库，真实游戏资源加载及整机首版验收仍待各自验证。生产源码未修改。


## R-TARGET-LIFECYCLE-20261221-01 · 登记

独立合成验证离屏目标创建、绑定、重绑、释放、反馈拒绝和主视图尺寸恢复。[登记](../Out/RenderTargetLifecycleRegistration-20261221-01/registration.json)SHA-256 为 C41F09CF7146569EF860DCDFD91A1717182002616DB432CA33D532142712AFF1。仅新增隔离测试，不修改生产源码或游戏场景。


## R-TARGET-LIFECYCLE-20261221-01 · 首次失败记录

[首次运行](../Out/ReleaseTargetLifecycleR37-20261221-01/run.json)在反馈拒绝后的目标保留断言失败。托管端在 finally 结束帧，原生端执行时清屏，因此失败帧可能改变目标内容。测试原先假定了未经契约保证的原子性。修正实验以记录实际变化，重新绘制后验证恢复。生产源码保持不变。若第二次失败，按 D28 停止并登记。


## R-TARGET-LIFECYCLE-20261221-01 · 第二次验证

[发布库合成实验](../Out/ReleaseTargetLifecycleR37-20261221-02/capture/results.json)通过。两个离屏目标重绑后有 950 个像素的最大通道差超过 8，重绑恢复逐字节一致。反馈被拒绝后目标内容发生变化，显式重绘恢复。失效句柄、重复销毁和旧别名均按预期处理，主视图缩放后离屏目标仍可使用。

[运行记录](../Out/ReleaseTargetLifecycleR37-20261221-02/run.json)SHA-256 为 DD66FD158C13A8CFCD2475687BC3028D713B64339FBB5AA16A688F915E88FB16。584 个发布文件前后哈希一致，构建零警告、零错误。首次失败及修正见上节。调用方若需要保留目标，失败后需重新绘制。生产源码未修改，实验未运行游戏场景。


## R-FEEDBACK-ABORT-20261221-01 · 登记

针对离屏反馈被拒绝后目标可能清屏的问题，在隔离副本验证原生帧取消候选。[登记](../Out/FeedbackAbortRegistration-20261221-01/registration.json)SHA-256 为 22EA61CEF466E512011BDE5B4F855BAD44AAFEA9DA227FDA2F94FAABE5F980FD。仅修改隔离候选，生产源码留给集成交接流程。


## R-FEEDBACK-ABORT-20261221-01 · 首次构建失败

[首次记录](../Out/FeedbackAbortCandidate-20261221-01/run.json)中补丁可应用，CMake 配置因 Windows 反斜杠路径转义失败。已改用正斜杠路径。第二次失败将按 D28 停止登记。生产源码未修改。


## R-FEEDBACK-ABORT-20261221-01 · 隔离候选结果

[原生候选](../Tests/Rendering/FeedbackAbortCandidate/ProposedFeedbackAbort.patch)在反馈验证失败时取消本帧执行。材质、粒子、贴花和屏幕图元反馈均进入同一检查。下一帧照常开始。公共 ABI 和正常绘制路径保持不变。

[隔离构建与 GPU 结果](../Out/FeedbackAbortCandidate-20261221-02/run.json)通过。[回读](../Out/FeedbackAbortCandidate-20261221-02/capture/results.json)确认反馈前已排队的有效图元也未写入，原目标逐字节保留。重绑、释放、失效句柄、尺寸调整和后续绘制通过。原生渲染单独构建，托管使用 r37 发布库。584 个包文件前后哈希一致。托管构建零警告、零错误。

补丁 SHA-256 为 F01045AFA36C5533AA198C2764625217C412772C41D9C2C6C73650655EF60848，运行记录为 2E32C22890D6172A9218F8C4B1CE153E06F0101FBC93315044C8E5BEAEAB0B40。候选原生源码为 0AA4DF95A361A7802791F53A348C908210D9770F3240A8CE0592C6B9373A061A。

请集成在确认源码哈希和冻结窗口后审查合并，并用完整发布库复核。候选尚未写入生产。此修正处理反馈失败后的黑帧，正常绘制无需依赖该行为。未运行真实游戏场景。


## R-FEEDBACK-PATHS-20261221-01 · 登记

使用隔离候选的原生库分别验证粒子、贴花和屏幕图元的反馈拒绝与目标保留。[登记](../Out/FeedbackAbortPathsRegistration-20261221-01/registration.json)SHA-256 为 124AC47DD03F79F86276D86E7B0A1B07010F22CEF7826129E09655D73C86A73A。仅新增合成测试。


## R-FEEDBACK-PATHS-20261221-01 · 验证结果

[隔离 GPU 回读](../Out/FeedbackAbortPaths-20261221-01/capture/results.json)通过。贴花、粒子及屏幕图元尝试采样当前目标时均被拒绝，目标保持逐字节一致，下一帧正常。该实验使用 R-FEEDBACK-ABORT 的原生候选与 r37 托管库。584 个包文件前后哈希一致。[运行记录](../Out/FeedbackAbortPaths-20261221-01/run.json)SHA-256 为 DAC33558D5AC8BEBF198148BBB38534362CF9C4C78A8630993251FF2D0A04。生产源码未修改。


## R-RELEASE-FEEDBACK-20261221-01 · 登记

r38 已发布。使用发布包的原生与托管库复核反馈取消、目标生命周期、加载恢复、过滤和合成主视图。[登记](../Out/ReleaseFeedbackVerificationRegistration-20261221-01/registration.json)SHA-256 为 AD913326C38EBC970F4FB469D4B4DD8064FB186FC03394B5BCCCEEAAB048C3D7。仅新增测试编排，生产文件只读。


## R-RELEASE-FEEDBACK-20261221-01 · r38 发布库结果

[r38 渲染复核](../Out/ReleaseFeedbackVerificationR38-20261221-01/run.json)通过。目标生命周期、错误恢复、纹理过滤和合成主视图均通过。反馈拒绝后目标逐字节保留，贴花、粒子和屏幕图元的反馈也被拒绝。下一帧正常。584 个发布文件前后哈希一致。

发布清单 SHA-256 为 3CB192A60F3A73980BB6F7A51155CA1919C2259C9445B5766727B3B6D69767FF，源码清单为 9A16E35808A82BD34BEB170736A2165E56BFF39AD71E7777ADEAAF781D36BCF7。运行记录为 98F3843DEDE3D41CCADB636C9C94E765C630E80E50047827B11043FEBC92124F。

原生反馈修正已进入 r38。此处证据仅覆盖合成画面和发布库，真实场景动态画面仍待独立验收。请集成保留发布证据，游戏侧按各自范围复核。


## R-RELEASE-DEFERRED-20261221-01 · 登记

为 F5 复核 r38 发布库的现有合成 Deferred 公共接口回归。[登记](../Out/ReleaseDeferredR38Registration-20261221-01/registration.json)SHA-256 为 AB805B1E8E2DA08AF557308A219DF5E0E0039CE9CABC07D89C1388AF4EDBAC39。只运行合成几何和材质，不加载游戏场景。


## R-RELEASE-DEFERRED-20261221-01 · r38 合成回归

[r38 发布库 Deferred 回归](../Out/ReleaseDeferredVerificationR38-20261221-01/run.json)通过。13 组对照全部运行，与归档参考的最大 RGB 色值差为 1，最大平均通道差为 0.00423。19 张合成回读与封存的 r17 回读逐字节一致。584 个发布文件前后哈希一致。

运行记录 SHA-256 为 DF335EC82DF389224F911663142F8B072C160EA24E207E4C1787F910615EF07F。测试通过公开 ABI 使用发布原生库。固定机位真实场景证据仍以既有归档为准，真实动态场景未在本轮运行。F5 整体签收保持待验证。


## R-RENDER-SOURCE-DELTA-20261221-01 · 登记

对照 r34 固定机位证据与 r38 冻结渲染源码，明确哪些来源发生变化。[登记](../Out/RenderingSourceDeltaRegistration-20261221-01/registration.json)SHA-256 为 25CB94ED8F87B9155B0CA11F4BB882D31A2B959292A7189CA239648016750A86。只比较渲染源码及着色器哈希。


## R-RENDER-SOURCE-DELTA-20261221-01 · 源码对照结果

[r34 与 r38 渲染来源对照](../Out/RenderingSourceDeltaR34R38-20261221-01/analysis.json)已验证两个冻结快照中所选文件的哈希。49 项中 42 项一致，着色器均未变化。变化涉及宿主桥接、渲染契约、托管接口、原生接口、原生渲染及视频实现。

分析 SHA-256 为 ACDF387129D64B689AA2428C495AB8BFF607CD6A3ECA156DD44357349F7A2378。r34 固定机位截图仍只证明当时的快照。r38 合成 Deferred 与反馈回归已通过，实际场景画面等价性尚未在本轮验证。


## R-RELEASE-R39-20261221-01 · 登记

r39 已生成。复核其原生反馈与 Deferred 合成回归。[登记](../Out/ReleaseR39RenderingRegistration-20261221-01/registration.json)SHA-256 为 54E41CA328102FCC718F71F294A938DDF4271024584E5CFBF5AAA2910E8FB51D。只读发布包，不修改生产源码。


## R-RELEASE-R39-20261221-01 · 发布库回归

[r39 反馈与恢复回归](../Out/ReleaseR39Feedback-20261221-01/run.json)和[Deferred 回归](../Out/ReleaseR39Deferred-20261221-01/run.json)均通过。584 个发布文件前后哈希一致。反馈拒绝保留目标，恢复、过滤、主视图和各反馈路径通过。13 组合成 Deferred 对照最大 RGB 差为 1，19 张回读与封存参考逐字节一致。

两份运行记录 SHA-256 依次为 958B11FCB7700AECDE41A113637010BECE83650AA78DE2E08BEE93CC6C2873B2、0EF78BC1AAAB1B32C2AA61D5103625B41EDF2380A14E43C10E565A70994CEDA6。发布清单为 28F02D9B3C27CC764CB57CD0252796E96A3E1477C6E3D7E7E954B806804AE61E，源码清单为 7B94DD8E01060A54E9878E2274971D1A2BB198EA8E6B06D343BF7593156F8225。

真实场景固定机位使用集成工作流的独立证据。此处仅签收合成渲染回归。


## R-F5-HANDOFF-R39-20261221-01 · 渲染交接

独立核对 [r39 固定机位归档](../Out/RenderingReleaseR39-20261221-r01/evidence-vs-r34.json)，严格一致检查通过，涵盖第一关 1 张、固定机位 6 张、抗锯齿 6 张及 Deferred 19 张。归档清单 117 项哈希全部匹配，清单 SHA-256 为 B8B34190FC0C7775D6F171B02CE4ED1D5440007C15F248B73CF75FAFCD9B18CE。

结合 [r39 合成 Deferred](../Out/ReleaseR39Deferred-20261221-01/run.json)与[反馈回归](../Out/ReleaseR39Feedback-20261221-01/run.json)，渲染工作流已交还 F5 固定机位、公共接口和合成画面证据。旧宿主基线差异继续按演示说明页记录。真实场景动态时域探针仍按 D28 停止，未签收其动态等价性。整机首版签收由集成汇总。


## R-RENDER-HANDOFF-20261221-01 · 当前责任状态

原生渲染已交还 r39 的合成 Deferred、反馈恢复及固定机位归档证据。后续发布若修改渲染源码，需要按变更范围复核。真实场景动态时域等价性仍未验证。渲染工作流未签收武器相关功能及整机首版，当前不满足关机条件。


## R-R39-CURRENT-IDENTITY-20261221-01 · 首次核对失败

[登记与失败记录](../Out/RenderR39CurrentIdentity-20261221-01/attempt-1.json)显示核对脚本误选 r38 源码清单。已改用 r39 发布清单所指的源码快照，重试一次。未改生产文件。


## R-R39-CURRENT-IDENTITY-20261221-01 · 当前源码核对

[核对结果](../Out/RenderR39CurrentIdentity-20261221-01/analysis.json)通过。63 项选定渲染来源与 r39 快照一致，选定目录无新增文件。584 个发布文件、117 个固定机位归档文件哈希匹配。32 张固定画面和两组 r39 合成回归证据可继续引用。

首次脚本误选 r38 来源清单，已保留[失败记录](../Out/RenderR39CurrentIdentity-20261221-01/attempt-1.json)，修正后通过。结果 SHA-256 为 3B75F10A3A3DA1B1F231B044A7623392AA1F6CB4B8EBAE7D6BA7D6A50FF0C92E，复核脚本为 CAEAF11657BA8D55754BD983492C82231224CD5CF3D4300210F6C5FB03734E0A。此核对仅覆盖所列渲染来源和归档完整性，真实动态画面与整机验收仍需各自证据。生产文件未修改。


## R-COVERAGE-R39-20261221-01 · 文档更新

[渲染覆盖矩阵](../Tests/Rendering/Coverage.md)顶部补充 r39 当前首版证据，标明固定画面与 Unity 编辑参考的实测差异。历史阶段记录保留。未修改生产文件。


## R-FIRSTLEVEL-SPATIAL-ALIGNMENT-20261221-01 · 登记

使用封存的首关回读、Unity 参考和近似表面索引，检查有限亚像素平移对差异的解释力。训练与留出空间区域分开。[登记](../Out/FirstLevelSpatialAlignmentRegistration-20261221-01/registration.json)SHA-256 为 7C94E90B52D7BA6D176FEA3A828DB19A858D7E12CFB163746CB6200A72BCE8E9。离线分析不修改生产源码，不重新运行已停止的探针。


## R-FIRSTLEVEL-SPATIAL-ALIGNMENT-20261221-01 · 离线结果

[空间平移分析](../Out/FirstLevelSpatialAlignmentRegistration-20261221-01/analysis.json)通过合成自测。25,263 个采样像素按 32 像素方块划分训练与留出区域。全局最优平移为 (0, 0)，留出 MAE 为 3.142 色值。部分表面的拟合方向相反，且达到 ±1 像素搜索边界。结果无法支持统一相机平移修正。

分析 SHA-256 为 DCFD829A26C6424E398B6C03A6D55B16CB8A3C32E8E573C3F527AD517E565DC6，脚本为 D6A31F62270D305CF0222E5BE0CE32C9913B197FF8A3870A2B5C1AF1E1600D95。按字节空间双线性插值和近似表面标签计算，无法据此确定真实栅格化或着色原因。生产源码保持原状。


## R-FIRSTLEVEL-COLOR-RESIDUAL-20261221-01 · 离线颜色分析

[首关颜色拟合](../Out/FirstLevelColorResidualRegistration-20261221-01/analysis.json)使用固定回读和近似表面标签。32 像素方块分组后，训练 12,357 像素，留出 12,906 像素。留出 RGB 平均绝对误差从 3.142 降至全局拟合的 2.323，逐表面拟合为 1.299。最大通道误差超过 8 的像素数依次为 1,534、612、340。

结果 SHA-256 为 934FA7387E67E2AC6607902D11F073C009132BDB09BA7D54234B58D8308E5182，脚本为 CACD6C095C29E94BF2258F324900E37CBC95F4ED51D7F717C902FA694669BDCA，登记为 CA570CBC8509833B220535487D64FC1AF37FEC91416741D544F115827C37C06F。首次运行要求全部标签均有训练像素，遇到未显示的表面后失败。修正为空标签跳过并重新运行通过，[失败记录](../Out/FirstLevelColorResidualRegistration-20261221-01/attempt-1.json)保留。

拟合采用字节空间逐通道线性最小二乘。表面标签为近似值，结果提示不同表面的颜色残差不同，尚无法确定光照或材质计算原因。未将拟合系数写入着色器，未改生产文件。r40 冻结期间继续保留现有渲染来源。


## R-R40-RENDERING-20261221-01 · 预览回归交还

r40 发布包与源码清单分别为 B4E5B56D8AB85865982243FD9D6297F29D016FCD4429B2CF02C75D9092B5E92D、9DB613D9BAACE3BD83641FFAEE59749B16421361756D4EE9FA54EE77D8183A8A。与 r39 对照，所选原生渲染、托管渲染与宿主、场景资源分别有 48、85、11 项一致。

[r40 固定画面验收](../Out/RenderingReleaseR40-20261221-r01/run.json)四组通过。[封存对照](../Out/ReleaseR40FixedRegistration-20261221-01/seal.json)确认首关 1 张、固定机位 6 张、抗锯齿 6 张、Deferred 19 张与 r39 逐字节一致。固定机位使用同源码离屏读取库，其余使用发布原生库。验收与封存结果 SHA-256 分别为 A803793402BB13D4C8F04B42350A95C87E360F878998BC3714875324B8DDF537、1922364CEA46AD83DE4D8DAD217B5F89D5A9A0D3B5A82001CA8B55254E091CC3。

[r40 原生 GPU 回归](../Out/ReleaseR40Rendering-20261221-01/run.json)通过，19 张 Deferred 回读与 r39 一致。[纹理过滤回归](../Out/ReleaseR40Rendering-20261221-01/filter/run.json)通过，三线性与双线性有 3,175 个像素差异超过 8，双线性与点采样有 5,593 个。重置恢复原画。GPU 结果 SHA-256 为 55020D05921817187881FCD4D70B60B1F18955F3AB0E99764580008C26FA529F。

首关与 Unity 编辑参考的 sRGB MAE 仍为 0.008607，15,758 个像素最大通道差超过 8，峰值为 103。动态时域等价性仍未验证。未修改生产文件。整机首版由集成汇总，当前未满足关机条件。


## R-F5-DEFERRED-HOST-R40-20261221-01 · 命名验收与旧基线

[r40 检查](../Out/DeferredHostR40-20261221-01/run.json)完成冻结来源前后核验。DeferredHost 的 13 个合成案例通过，最大 RGB 色值差为 1。[逐项结果](../Out/DeferredHostR40-20261221-01/host-parity.log)无超过 8 的像素。构建使用 r40 冻结渲染源码。

[DeferredSceneHost 旧基线](../Out/DeferredHostR40-20261221-01/scene-parity.log)退出 1。候选来自 [r40 固定机位](../Out/RenderingReleaseR40-20261221-r01/fixed/run.json)。A 两机位最大差 1，超过 1 的像素为 0。B 出生与细节机位最大差 91、55，超过 1 的像素为 3,594、4,713。C 两机位最大差 90、55，超过 1 的像素为 3,589、4,694。旧基线失败保留，固定画面与 r39 一致的结果另见 [32 张封存对照](../Out/ReleaseR40FixedRegistration-20261221-01/seal.json)。

[历史采样对照](../Out/SceneImageDifferenceR24-20261221-r03/sample-evidence.json)支持单样本与旧宿主 2× 采样的差异解释，r40 本轮未重新强制 2×。原版动态画面仍未验证。结果 SHA-256 为 7F34A37BF41E996A3EBFCBA6F9B4D7D0751172EA3E9CEFB5190A88FBB51FD4A7。

请集成侧在下次演示指南明确写入上述 B/C 旧基线失败范围、采样解释的证据边界及链接。[r40 指南](../Out/FirstVersionDemo-20261221-preview-r40/README.md)目前仅说明首关与 Unity 参考存在差异，尚未列出 B/C 旧宿主基线数据。


## R-F5-GBUFFER-PRECISION-FIX-R40-20261221-01 · 测试修正

[原始原生测试](../Out/RenderingPrecisionR40-20261221-01/run.json)在精度断言之后的精灵测试失败。[像素诊断](../Out/RenderingPrecisionR40-20261221-01/diagnostic/gpu.log)显示四个采样点均为黑色。测试在同一帧拒绝目标反馈后继续排队，原生结束帧按反馈契约取消了执行。

[测试修正](../Out/RenderingPrecisionFixR40-20261221-01/change.patch)将反馈拒绝与有效精灵分成两帧，并断言拒绝后目标保持原样。已更新 Tests/Rendering/RenderingTests.cpp，生产渲染源码未变。[当前源码完整 GPU 测试](../Out/RenderingPrecisionFixR40-20261221-01/current-result.json)构建与运行退出 0，包含关闭空间抗锯齿时的紧凑缓冲、FXAA 与 SMAA 的高精度缓冲断言。设备为 RTX 4070 Ti SUPER。

候选结果及当前源码结果 SHA-256 分别为 58A50087270CF112B5ED226EFC54CB2BFDE995917BC128703640A33723F52611、41FED7BED28902EB2FF9135A49902595CA7694B4865766479E813305F9BAA0A2。r40 发布包仍保留原冻结测试记录，请集成下次冻结纳入修正后的测试。此测试不证明 Unity 动态画面一致。


## R-F5-GUIDE-R40-20261221-01 · 指南交接完成

复核 [r40 演示指南](../Out/FirstVersionDemo-20261221-preview-r40/README.md)已列出 B/C 四机位旧基线失败数值、历史采样证据及 r40 未强制采样的限制。先前的指南缺项请求已处理。完整首版仍未签收。


## R-SDF-FONT-20261221-01 · 静态 SDF 文字路径

已在托管渲染层加入可选 .luofont 支持，原有 TTF、OTF 和系统字体继续使用 GDI+。实现见 [SdfFont.cs](../Engine/Managed/Luo.Rendering/SdfFont.cs) 与 [TextRasterizer.cs](../Engine/Managed/Luo.Rendering/TextRasterizer.cs)。[导出器](../Tests/Rendering/Tools/ExportTmpFont.py)从原项目静态 TMP Alpha8 图集生成 [测试字体](../Tests/Rendering/Fixtures/LuoApprovedSans.luofont)，许可随字体保存在同目录。

[当前 GPU 对照](../Out/SdfFontVerification-20261221-03/report.json)覆盖 18 个常规单行样本，平均字形掩码 IoU 为 0.999791，灰度 MAE 为 0.009011。归档 GDI+ 样本平均 IoU 为 0.790337。测量、缩放、换行、缺字替换、合成粗体、空文本和损坏文件检查通过，旧 GDI+ 冒烟测试通过。报告 SHA-256 为 15D63036489CF6C302CC797A7E5545A5E1A3AE59D159EBE9B12012CF90584864。

[使用方式与限制](../Tests/Rendering/SdfFonts.md)记录字体只有 938 个字符，独立粗体、完整 TMP 排版和富文本尚未验证。游戏尚未选用此字体，r40 发布包保持原状。游戏工作流可按需选择静态标签，迁移字体及许可并将对应基线偏移设为 0；集成工作流下次冻结时需纳入新渲染来源。无需改菜单布局或公共接口。


## R-SDF-STANDALONE-20261221-01 · 无原项目验证

[独立验证](../Out/SdfFontVerification-20261221-04/report.json)仅使用仓库内字体夹具和参考图，18 个样本及冒烟检查通过。报告 SHA-256 为 5938A0BB447DB71D5D811709D57484C9F35C315A49DB9592A053C407DA3DD16E。带原项目资源的重新导出验证见上一节。首次验证的 Windows 默认代码页无法解码损坏字体的错误输出，已显式使用 UTF-8，后续两次运行无此警告。


## R-F5-SAMPLE-LINEAGE-R40-20261221-01 · 固定画面来源链

[逐张复核](../Out/RenderSampleLineageR40-20261221-02.json)确认 r40 六张固定图与 r24 及 r18 默认图逐字节相同。r40 记录的 A/B/C 采样数为 2/1/1。r18 受控实验将三关设为 2，六张图与此前宿主归档逐字节相同。此前宿主归档与 r40 比较所用参考的最大通道差均为 1。

脚本重新计算了 r40 与参考的像素差，复现旧基线失败的四张 B/C 图，超过 1 的像素分别为 3,594、4,713、3,589、4,694。报告 SHA-256 为 D7BD3224EBD4035A1DC489632CF4601BAECD71BF8B59974E5E211A6FE5674AB3。相机和关卡记录已核对，受控与默认 r18 的原生库、桥接、着色器等来源一致。

这条来源链支持采样数解释。r40 尚未执行强制 2× 的直接 GPU 实验，动态画面仍待验证。首次复核误选此前宿主归档作为比较参考，已修正为 r40 实际使用的参考，[失败记录](../Out/RenderSampleLineageR40-20261221-01-attempt1.json)保留。生产源码未修改。


## R-SDF-GAME-COVERAGE-20261221-01 · 游戏接入与发布核对

游戏源码已为覆盖范围内的常规标签选择 SDF，粗体和缺字保留原字体。[游戏固定窗口对照](../Out/MenuSdfIntegration-20261221-01/comparison.json)中，1280 × 720 设置页平均 sRGB 绝对差从 0.017824 降至 0.016845，章节参考输入不同。此处记录游戏侧已有结果。

[当前字符表检查](../Out/MenuFontCoverageCurrent-20261221-01.json)确认 938 个字符与字体清单一致。[r41 快照](../Out/MenuFontCoverageR41-20261221-01.json)冻结早于游戏接入，包内未选择该字体，符合冻结源码。请集成下次冻结纳入游戏映射、字体和许可，并运行 [发布核对](../Tests/Rendering/Tools/VerifyMenuFontCoverage.py)。检查器验证源码清单与发布清单关联、字符覆盖和包内文件哈希，五项单测通过。

[混用快照负例](../Out/MenuFontCoverageMixedSnapshot-20261221-01.json)按预期拒绝。此项静态检查不证明菜单运行交互，渲染路径的 GPU 结果见 [SDF 字体](../Tests/Rendering/SdfFonts.md)。


## R-SDF-R42-PACKAGE-20261221-01 · 发布字体核对

[r42 核对](../Out/RenderMenuFontR42Audit-20261221-01.json)确认发布清单关联的源码包含游戏字体映射和字符表，包内字体与许可的哈希均匹配。检查器确认 938 个字符完全一致。[检查报告](../Out/MenuFontCoverageR42-20261221-01.json)已由集成侧生成，未覆盖原有输出。核对报告 SHA-256 为 D7AE7731E95466B286151A7E8AB6EAA914D592847998FF081EE37E511AC3DF2E。

[发布侧选择测试](../Out/MenuSdfReleaseR42-20261221-01/result.json)通过全部 BMP 字符、粗体与混合文本回退检查。此项不覆盖实际窗口交互或所有字重画面。r42 固定画面与交互验收各见对应发布记录。


## R-R42-FIXED-RELEASE-20261221-01 · 固定画面发布复核

[r42 渲染验收](../Out/ReleaseR42Rendering-20261221-01/run.json)的首关、固定机位、抗锯齿与 Deferred 四组通过。[32 张对照](../Out/ReleaseR42Rendering-20261221-01/evidence-vs-r41.json)与 r41 逐字节一致。发布清单核对 586 个文件，渲染来源中 48 项原生和 86 项托管文件与 r41 相同。

[首关记录](../Out/ReleaseR42Rendering-20261221-01/first-level.log)与 Unity 编辑参考的 sRGB MAE 仍为 0.008607，15,758 个像素最大通道差超过 8，峰值为 103。固定机位回归不覆盖真实动态时序。r42 验收 SHA-256 为 F1CE3B1865560FEB38E910EF9DECE5A600EC64667B3A57DF2167A784954DEA07。


## R-F5-BRIDGE-ALLOC-R47-20261221-01 · 渲染宿主分配候选

[r47 耗时测量](../Out/FirstLevelRenderTimingR47-rendering-20261221-01/capture/results.json)发现渲染线程每帧分配 20,160 字节。登记[隔离候选](../Out/BridgeAllocR47Registration-rendering-20261221-01.json)，仅评估空计划集合的临时分配。调用方为 RendererBridge、SceneRenderPlan、SceneRenderFeatures 和 RenderOptions。公共签名与 ABI 保持原样。窗口线程逐帧执行，非空集合和清理路径需保留。宿主由集成负责，生产冻结期间不合并。候选通过后请集成审查并执行完整宿主回归。

## R-F5-BRIDGE-ALLOC-R47-20261221-01-REVIEW · 宿主候选交还

[隔离候选](../Out/BridgeAllocR47-rendering-20261221-01/RendererBridge.patch)在第一关四档减少每帧 1,488 字节分配，四张图一致。[对照结果](../Out/BridgeAllocR47-rendering-20261221-01/run.json)保留构建与采集退出码。请集成审查空集合分支、非空状态和清理生命周期，完成宿主回归后再决定解冻合并。公共接口与 ABI 未改。

## R-F5-BRIDGE-PARITY-R47-20261221-03 · 宿主候选回归

[隔离专项](../Out/BridgeParityR47-rendering-20261221-03/run.json)通过 23 组视图比较、视频与表面效果、纹理过滤和清理恢复。两次失败及测试探针修复见[r47 交接](Rendering-F5-R47.md)。请集成审查[宿主补丁](../Out/BridgeAllocR47-rendering-20261221-01/RendererBridge.patch)，解除源码冻结后执行完整宿主与发布验收。公共签名和 ABI 未变。
