# 对话一　独立渲染

<!-- LUO-DECISIONS-20261220 -->
## 三方已确认决定

用户已保留完整原项目范围，武器功能必须有，相关受限工作保留未完成且整体不签收。用户已授权游戏对话接手本轮共享接口、宿主合并和仅限 LuoEngine 窗口的验收。请勿重复询问这两项。最新分工、文件归属与交接见 [三方协调入口](COORDINATION.md)。旧记录中的等待授权状态已被上述决定取代。

## 任务

实现 LuoEngine 的 Windows x64 原生 Direct3D 11 渲染和 HLSL，以及 C# 渲染封装。游戏完全独立运行。以 LUO 的 URP/Lit、传送门、叠加视图、贴花和后处理为功能参照。

## 先读

- ../README.md、../MILESTONES.md 仅作背景，当前优先独立运行
- ../Engine/Native/include/luo_api.h 是共享 ABI
- ../Engine/Managed/Luo.Engine/Contracts.cs 是共享 C# 契约
- D:\Unity\LUO\Docs\RENDERING_AND_AUDIO.md、UI_AND_SETTINGS.md
- D:\Unity\LUO\Assets\Ridah\RidahRendering 及实际配置

## 文件所有权

只修改以下范围。公共 ABI、根 CMake、宿主和 Contracts.cs 由集成对话维护。需要调整共享接口时写入 Workstreams/Rendering-Requests.md，先完成可独立推进部分。

- Engine/Native/src/renderer.cpp 和渲染专用头文件
- Engine/Shaders/
- Engine/Managed/Luo.Rendering/
- Tests/Rendering/
- Workstreams/Rendering-Requests.md

## 首轮交付

1. 实现 luo_api.h 中全部 LuoRenderer 开头的导出函数。窗口由宿主创建，接收 HWND。使用 D3D11 swap chain、颜色与深度模板缓冲、窗口缩放、清晰错误信息及资源释放。所有渲染调用在同一窗口线程。
2. 自编 HLSL 实现 Lit 方向光、环境光、基础色、金属度、光滑度、发光、透明、裁剪和双面。支持基础色、法线、金属光滑度、遮蔽和发光贴图，明确通道和色彩空间。无贴图应有默认值。矩阵采用 System.Numerics 行向量布局，HLSL 使用 row_major 和 mul(vector, matrix)。
3. 原生支持网格、纹理和带深度模板的离屏目标。帧 target=0 为交换链，其他值为离屏目标。End 解除绑定，Present 单独调用。处理读写同一纹理的冲突。
4. C# 提供 Luo.Rendering.Renderer(nint hwnd,int width,int height,string shaderPath)，实现 Resize、Render(LevelData level,CameraState camera,string contentRoot)、Dispose。负责生成 cube、cylinder、sphere、plane 网格，缓存 GPU 资源，支持场景对象变换和材质。Render 从契约读取灯光和相机。首版可用 System.Drawing 或 Windows 图像 API 解码纹理，清晰报告缺失资源。
5. 增加阴影、多视图、贴花与可扩展后处理。传送门视图需能设置离屏相机、裁剪和合成。共享 ABI 扩展写明需要的字段和调用顺序，由集成对话合并。逐项对照 LUO 实际使用的效果。

## 验证

以原生或托管独立测试检查创建、缩放、销毁、网格、深度遮挡、材质颜色与贴图。渲染演示需实际显示受光物体，记录显卡、分辨率和截图。当前无法验证的项单独标注。不要启动或修改原 Unity 工程。构建命令见根目录构建脚本，集成对话负责根 CMake 接入。

## 交接

完成后更新本文件末尾的进度记录，列出文件、命令、结果、未完成项和接口变更。不要修改其他对话负责的文件。

## 2026-12-19 进度记录

已交付原生 D3D11 前向渲染、HLSL Lit、方向光阴影、离屏目标、世界裁剪、投影贴花、独立相机叠加及可选后处理。C# 封装支持基础场景、内置网格、OBJ 与图片解码。新增文件位于 Engine/Native/src/renderer.cpp、renderer_extensions.h、Engine/Shaders、Engine/Managed/Luo.Rendering 和 Tests/Rendering。

Windows x64、MSVC 19.44、RTX 4070 Ti SUPER 上，Ninja CTest 的 GPU 回读测试和 .NET 8 托管测试通过。640 × 480 示例实际显示，回读图为 Tests/Rendering/Reference.png。根 CMake 的 LuoNative 已通过 Ninja Release 构建，托管测试也已使用该完整 DLL 通过。游戏场景仍需集成验收。

新增扩展声明和宿主接线建议见 Rendering-Requests.md。首轮使用单方向光、单张阴影图、基础贴花与曝光、泛光、暗角、色调映射。当时尚无 MSAA、SSAO、蒙皮和局部光源。URP 及传送门画面需要逐项对照。

## 2026-12-19 第二轮　抗锯齿与环境遮蔽

- 新增可选 2×、4×、8× MSAA，按设备检查 HDR 和深度格式支持。颜色在线性空间解析，贴花使用最小深度解析。默认单样本。
- 新增 SSAO 深度与法线预通道、8/16/32 次采样和双边模糊。遮蔽作用于环境光，透明物体不参与遮蔽预通道。默认关闭。
- 改动位于 Engine/Native/src/renderer.cpp、renderer_extensions.h、Engine/Shaders/Lit.hlsl、SSAO.hlsl、Engine/Managed/Luo.Rendering 和 Tests/Rendering。
- RTX 4070 Ti SUPER 上 GPU 回读通过边缘覆盖、接触遮蔽、直接光保持和 MSAA、贴花、后处理组合。托管测试覆盖设置和错误输入。参考画面见 Tests/Rendering/QualityReference.png。
- 接口与宿主接线见 Rendering-Requests.md。宿主图形设置的映射已接入，关卡覆盖仍需游戏数据。真实 LUO 场景与 URP 同机位对照仍待完成。

### 第二轮集成验证

2026-12-19 从引擎根目录以 Ninja Release 构建完整 LuoNative 成功。仓库内渲染 CTest 通过，托管测试使用完整 LuoNative.dll 通过，.NET 构建无警告。测试输出位于临时目录。公共 ABI 中新增的两个质量设置接口仍待集成对话合并。

## 2026-12-20 第三轮　局部光源

- 新增最多 32 个点光源或聚光灯，支持线性颜色、范围、强度和聚光内外角。使用距离衰减和柔和范围边缘。局部光源不投射阴影。
- 原生通过 LuoRendererSetLocalLights 设置，托管通过 Renderer.SetLocalLights 设置。光源在所有后续视图生效，空列表清除。调用限于窗口线程的帧间。
- GPU 回读验证点光颜色、光源叠加、范围和聚光锥排除。托管测试验证参数拒绝与清除。接口接入说明见 Rendering-Requests.md。
- 宿主和游戏尚未传递局部光源。烘焙光照与局部光源阴影仍待实现。


### 第三轮集成验证

2026-12-20 从引擎根目录以 Ninja Release 构建完整 LuoNative 成功。仓库内 RenderingReadback CTest 通过，托管测试使用完整 LuoNative.dll 通过，.NET 构建为 0 警告、0 错误。验证设备为 RTX 4070 Ti SUPER。

## 2026-12-20 第四轮　天空贴图

- 新增经纬度天空背景，按相机视线采样，支持旋转、线性色调和曝光。主视图与离屏视图均可使用。
- 原生通过 LuoRendererSetSkybox 设置，托管通过 Renderer.SetSkybox 设置。空设置恢复纯色背景。天空贴图不会改变环境光。
- GPU 回读验证相机旋转与平移、贴图旋转、色调曝光，以及离屏目标、MSAA、后处理组合。托管测试验证图片加载和非法参数。
- 接口与资源约定见 Rendering-Requests.md。当前使用 8 位经纬度图片，HDR 天空和基于图像的环境光照尚未实现。


### 第四轮集成验证

2026-12-20 从引擎根目录以 Ninja Release 构建完整 LuoNative 成功。仓库内 RenderingReadback CTest 通过，托管测试使用完整 LuoNative.dll 通过，.NET 构建为 0 警告、0 错误。验证设备为 RTX 4070 Ti SUPER。天空接口已由集成对话合并。

## 2026-12-20 第五轮　HDR 天空与图像环境光照

- 支持 Radiance RGBE .hdr 图片解码和线性浮点纹理上传。天空贴图保留大于 1 的辐亮度，显示结果受曝光和色调映射设置影响。
- 新增独立图像环境光照。载入时生成余弦加权漫反射图和 7 级 GGX 镜面预滤波图，材质粗糙度选择镜面级别。天空背景与环境光可分别设置。
- 环境贴图变更时执行 GPU 卷积，更新旋转、强度或色调时复用结果。调用限于窗口线程帧间。
- RTX 4070 Ti SUPER 回读验证 HDR 曝光、漫反射、镜面反射、环境旋转、关闭和错误输入。托管测试覆盖 RGBE 新旧游程、方向和损坏文件。
- 接口、限制及宿主接线见 Rendering-Requests.md。原场景的 HDR 资源和骨骼动画仍需接入。烘焙光照及局部阴影尚待实现。

### 第五轮集成验证

2026-12-20 从引擎根目录以 Ninja Release 构建完整 LuoNative 成功。仓库内 RenderingReadback CTest 通过，托管测试使用完整 LuoNative.dll 通过，.NET 构建无警告。验证设备为 RTX 4070 Ti SUPER。

## 2026-12-20 第六轮　骨骼蒙皮与动画采样

- 新增四骨权重 GPU 蒙皮，主画面、阴影和 SSAO 法线预通道共用同一姿态。支持每骨逆转置法线，更新保守蒙皮包围盒用于阴影范围。
- 托管层提供 SkinVertex、SkinSkeleton、SkinAnimationClip 和网格注册、姿态更新、注销。骨架按父节点在前排序，支持局部 TRS 关键帧插值与循环。
- GPU 回读验证双骨混合、非法姿态保留和蒙皮阴影与静态几何对照。托管测试验证骨架层级、插值、循环和原生资源生命周期。
- 每个网格句柄持有一份姿态。实例需要独立姿态时应分别注册。Unity 骨骼、权重与动画资产的导出和游戏时钟接线仍待协调。

### 第六轮集成验证

2026-12-20 从引擎根目录以 Ninja Release 构建完整 LuoNative 成功。RenderingReadback CTest 通过，托管测试使用完整 DLL 通过，.NET 构建无警告。设备为 RTX 4070 Ti SUPER。骨骼公共 ABI 和宿主接线待集成。

## 2026-12-20　第七轮烘焙光照

- 核查菜单场景实际启用的本地光照覆盖。场景引用 PIZ EXR 和方向 PNG。另一份菜单光照 EXR 使用 ZIP。
- 新增独立 UV2 网格与逐对象图集变换，支持线性、RGBM 和方向光照。烘焙漫反射参与材质着色，实时直射和环境镜面继续计算。
- 使用固定版本 TinyEXR 和 miniz 解码 EXR。支持单部分扫描线 RGB(A)，限制尺寸并检查像素。依赖来源及许可证见 Engine/Native/src/third_party/TinyEXR。
- 原生测试覆盖 NONE、ZIPS、ZIP、PIZ 的半精度和浮点往返，以及 GPU 图集坐标、方向响应、RGBM 和无效绑定。托管测试覆盖 EXR 加载、注册与逐对象接线。
- 公共 ABI、场景导出和宿主接线见 Rendering-Requests.md。真实菜单画面与 Unity 的固定机位对照仍待验证。

### 第七轮完整引擎验证

Ninja Release 完整 LuoNative 构建、RenderingReadback CTest 和使用完整 DLL 的托管测试均通过。托管构建无警告。RTX 4070 Ti SUPER 完成 GPU 回读。

## 2026-12-20　第八轮门面屏幕投影

- 接入游戏工作流提出的 baseTextureProjection = screen。材质采样使用当前视图的像素位置和目标尺寸，普通材质保持网格 UV。
- 屏幕投影禁用方向光阴影投射，并检查纹理存在及目标反馈。裁剪和法线预通道使用同一屏幕坐标。
- GPU 回读覆盖偏心门面、不同尺寸和宽高比、前景遮挡、普通 UV、MSAA、SSAO 与裁剪。托管测试验证场景属性和反馈检查。
- 公共材质标志需由集成工作流合并，见 Rendering-Requests.md。真实递归门面画面仍需固定镜头对照。

### 第八轮完整引擎验证

Ninja Release 完整 LuoNative、RenderingReadback CTest 和完整 DLL 的托管测试通过。RTX 4070 Ti SUPER 回读覆盖不同目标尺寸和前景遮挡。


### 第九轮　Ridah 辉光滤波

第十八轮复核更正此处来源判断。先前选取了同文件内未被主 VolumeProfile 的 components 引用的子对象。主配置引用的 BloomAndFlare 与 Bloom 均为 active = 0，运行时是否加载其他配置仍待验证。

Post.hlsl 和 renderer.cpp 改为两次二倍降采样、逐通道阈值、两轮纵横分离模糊及加法合成。保留现有强度和阈值接口。遮罩、迭代数和模糊扩散目前固定为上述配置。原 C# 宽高比使用整数除法，当前实现使用浮点宽高比。源代码中的镜头光斑分支被注释，本轮未实现。

GPU 回读验证了饱和蓝色提取、源 alpha 遮罩和阈值。原版固定机位比较、相机实际配置、动态 Volume 混合和其他配置的滤波参数仍待验证。

### 第九轮完整构建复核

Ninja Release 完整 LuoNative、RenderingReadback CTest 和完整 DLL 的托管测试均通过。RTX 4070 Ti SUPER 完成辉光回读。


### 第十轮　测试场景天空资源

Test_A、Test_B、Test_C 的 RenderSettings 均引用内置天空材质 ID 10304，未指定太阳。独立导出先前使用环境色。新增 Engine/Assets/Skies/DefaultProcedural.hdr 和可复现生成器。太阳方向取三个导出场景方向光的反向，资源为 1024 × 512 线性 RGBE。

生成器使用球形大气、Rayleigh 和 Mie 散射、有限太阳圆盘及地平线过渡。此资源是内置天空的近似。实际材质参数、相机覆盖、运行时主光选择及 Unity 固定机位像素仍待核验。资源为静态天空，光源变动时需重新生成或采用动态实现。

Python 几何与资源解码测试通过。完整 DLL 的托管测试已加载该资源，设置天空和环境光并完成离屏绘制。现有 GPU 回读验证天空方向和曝光。真实场景的固定机位比较仍待完成。


### 第十一轮　URP Lit 光照响应

原项目三个测试场景的 FrameworkTrim、FrameworkFloor、FrameworkCheckpoint 均引用本机 URP Lit。依据 com.unity.render-pipelines.universal@66a8e36658da 的 ShaderLibrary/BRDF.hlsl、Lighting.hlsl 和 GlobalIllumination.hlsl 核对直射与环境响应。

Lit.hlsl 使用 URP 的金属工作流漫反射系数、紧凑 GGX 高光近似及环境镜面粗糙度响应。直射光按 Unity 光照单位计算。原实现采用另一套 BRDF，造成漫反射和高光强度差异。烘焙与环境漫反射也使用相同的材质漫反射系数。桌面路径保留高光峰值。

GPU 数值回读覆盖正常入射的介电体、金属、极光滑高光与环境粗糙度。完整画面的色彩仍取决于材质与光源的线性化、环境探针及相机设置。原项目材质序列化值到着色器输入的转换尚需实测确认。

### 第十一轮完整构建复核

完整 LuoNative Ninja Release、RenderingReadback GPU CTest 和使用完整 DLL 的托管测试均通过。


### 第十二轮　固定机位截图

Tests/Rendering/Capture 提供隐藏窗口的离屏截图工具。测试 DLL 编译生产渲染器，额外提供测试专用回读。托管工具经 Renderer 绘制 Test_A、Test_B、Test_C。每关保存出生和斜向细节视角，以及各自关闭阴影投射的版本。操作见 Tests/Rendering/Capture/README.md。

Tests/Rendering/Captures/2026-12-20 包含 12 张 960 × 540 PNG 和 capture.json。清单记录相机、光照、GPU 和输入文件哈希。出生相机为出生位置局部向上 64 HU，垂直视场角为 74 度。细节机位为工具选择的检查角度。

原项目 Assets/Ridah/GameFramework/Scenes/Test_A.unity、Test_B.unity、Test_C.unity 的方向光均有 m_Shadows.m_Type = 0。独立版默认仍会投影。截图工具通过 NonShadowCasters 关闭全部场景对象的投射，给出对照。两版本的 RGB 差异像素数依次为 A 出生 12584、细节 34836，B 和 C 出生 12270、细节 34227。B、C 导出物体的渲染属性相同，差异在对象 ID，因此本次截图相同。

RTX 4070 Ti SUPER 上测试 DLL 和托管工具构建通过。PNG 完整性与关卡、着色器、天空、原生渲染器哈希验证通过。图片来自独立渲染器。Unity 同机位参考图、真实颜色转换与逐像素误差仍待验证。


### 第十三轮　菜单黑色相机

核对原项目 LuoMainMenuRuntime.CreateMenuCamera。批准素材分支创建清屏黑色、剔除掩码为零、启用后处理的相机。LuoGameUI 的批准视图负责画面上的菜单元素。原版运行分支尚未实测。

RenderingTests.cpp 新增空场景黑色回读，覆盖默认状态及辉光、色调映射、SSAO 和可用的 4 倍 MSAA。GPU CTest 通过。独立版的菜单数据目前省略 clearColor，托管默认值会产生深蓝色背景。请求游戏工作流设置明确的黑色清屏。


### 第十四轮　屏幕贴图层

为菜单画面与 HUD 增加原生屏幕贴图合成。Sprite.hlsl 在场景后处理与抗锯齿之后绘制，支持归一化矩形、UV 裁剪和翻转、线性颜色与直通 alpha。主目标和离屏目标共用。托管入口位于 Luo.Rendering 的 ScreenSprite 和 RenderOptions.ScreenSprites。

私有 C 声明位于 Engine/Native/src/renderer_sprites.h。贴图仅接受图像句柄，拒绝目标反馈。接入公共契约的请求见 Rendering-Requests.md。用法及限制见 Tests/Rendering/ScreenSprites.md。

RTX 4070 Ti SUPER 上 GPU 回读通过方向、翻转、混合顺序、边界、后处理与可用 MSAA 的组合。托管测试通过图片加载、纯色及非法矩形恢复。实际菜单布局、文字排版和输入仍待游戏与宿主接线。完整仓库构建复核另行记录。


### 第十四轮完整构建复核

从独立输出目录完成 LuoNative Ninja Release 构建、RenderingReadback CTest 和生产 DLL 的托管测试。测试设备为 RTX 4070 Ti SUPER。截图工具使用当前测试 DLL 重新生成三关图像，12 张 PNG 与已保存图像逐字节一致，capture.json 已更新着色器和原生源文件哈希。输入哈希校验通过。


### 第十五轮　设计区域缩放

核对 LuoApprovedMenuView.FitStage，原菜单按 1672 × 941 设计区域等比居中。ScreenSprite 新增可选 DesignSize，托管端根据当前目标尺寸换算矩形。ScreenSpriteLayout.FitRect 提供同一计算。

托管测试覆盖 4:3、超宽和设计尺寸原值。截图工具新增单张贴图模式。使用原项目本地图像进行 720 × 540 和 960 × 400 离屏测试，核对黑色边界和图像内容变化通过。原版 ArtworkBleed 的边缘淡出仍待实现或由界面层表达。


### 第十六轮完整构建复核

干净 Ninja Release 的 LuoNative、RenderingReadback 和托管测试均通过。RTX 4070 Ti SUPER 的 VerifySprites.py 通过 160 × 120 和 240 × 100 的边缘透明度检查。三关重新截图的 12 张 PNG 与已保存图像逐字节一致，capture.json 已更新输入哈希。


### 第十七轮　主相机视场角

原项目 RidahFPS.prefab 中 CameraHolder 下的 Main Camera 保存视场角为 65 度。PlayerAiming 挂在 CameraHolder，CachePortalViewCamera 获取其子相机。LateUpdate 调用 ApplySourceCameraSettings，按序列化 csgoVerticalFieldOfView 将该相机设为 73.73979 度。门户对活动时近裁剪面设为 0.01905，其他情况为 0.01。

固定截图先前使用取整的 74 度。现改为 73.73979 度，并重新生成 12 张图。校验脚本检查相机投影与输入哈希。原版实际运行时相机值仍待采样。

### 第十八轮　URP 辉光模式

复核原配置主对象的 components 引用。15 个组件均保存为 active = 0，其中 BloomAndFlare 与 Bloom 未启用。文件内启用的 BloomAndFlare 子对象没有被该主对象引用。原项目 Assets 的文本文件中未找到配置 GUID 的直接引用。动态加载仍待验证。

原设置脚本通过相机 Volume 栈读取 URP Bloom，并可覆盖 intensity。新增可选 URP Gaussian 滤波，支持 gamma 阈值、软阈值和最多六层模糊。原有源 alpha 滤波保留为默认。实现、限制和源位置见 Tests/Rendering/Bloom.md。

独立 Ninja Release GPU 回读与托管测试通过。新版本重新生成的 12 张固定机位 PNG 与保存图逐字节一致。capture.json 已更新输入哈希。公共 ABI、宿主与游戏设置映射等待对应工作流接入。原版同机位画面与运行时基线仍待采样。

### 第十八轮发布目录复核

干净 Ninja Release 从发布目录构建完整 LuoNative、GPU 回读和截图 DLL。GPU CTest、生产 DLL 的托管测试、截图输入哈希校验和贴图边缘测试均通过。设备为 RTX 4070 Ti SUPER。

### 第十九轮　离线图像对比

新增 CompareCaptures.py 与合成测试。工具核对相机、场景哈希和参考记录，输出 sRGB 与线性误差及差异图。三项单元测试通过。六张独立渲染图的合成自比较为零误差，原版场景与导出文件哈希核对通过。

目前没有 Unity 同机位参考图。采集时需记录实际相机、光照、质量和后处理设置。操作说明见 Tests/Rendering/Capture/COMPARE.md。

### 第二十轮　屏幕文字

Luo.Rendering 增加 ScreenText 与 RenderOptions.ScreenTexts，使用 Windows GDI+ 生成直通 alpha 纹理，再通过现有屏幕贴图绘制。支持字体文件、系统字体、对齐和设计区域缩放。文字纹理有缓存上限，资源随渲染器释放。

托管测试验证非法参数和缓存上限。GPU 截图测试在系统字体及原项目 Noto Sans CJK SC 常规、粗体文件上通过。修正了私有字体集合的句柄所有权，字体释放和进程退出均通过。12 张场景截图与已保存图逐字节一致。

原菜单 TMP 字体引用和接线方式见 Tests/Rendering/ScreenText.md 与 Rendering-Requests.md。宿主及游戏映射待集成，真实 TMP 排版对照仍待验证。

### 第二十轮发布目录复核

从发布目录构建托管渲染测试与截图工具，产物写入独立临时目录。生产 LuoNative DLL 的托管测试通过。RTX 4070 Ti SUPER 上，系统字体及原项目 Noto 常规、粗体的两种尺寸截图检查通过。固定截图哈希校验通过。

### 第二十一轮　多重采样能力

新增只读 LuoRendererGetSupportedSamples 和托管 Renderer.GetSupportedSamples。查询与设置共用颜色、深度和解析支持判断。SampleCounts.SelectSupported 按请求向下选择可用值。

GPU 测试验证查询与设置一致、帧内查询保持状态和非法设置不改变原值。托管测试覆盖模拟降级。测试构建显式跟踪渲染器源文件，已验证 Ninja 增量构建会重编译两个测试目标。12 张固定截图与原保存图逐字节一致。

请集成工作流合并公共声明和 GameContext 能力传递，请游戏工作流接入设置选项。详见 Rendering-Requests.md 和 Tests/Rendering/Samples.md。

### 第二十一轮发布目录复核

干净 Ninja Release 完整 LuoNative 与渲染测试构建通过。GPU CTest、生产 DLL 的托管检查、屏幕文字与固定截图哈希检查通过。增量依赖测试在修改临时源码后重编译了两个渲染测试目标。


## 第二十二轮　Unity 参考图与环境光

已在隔离副本运行 Unity 6000.6.8f1 编辑模式采图。六个固定视角和对应相机、源场景哈希通过对比校验。参考图及诊断在 Tests/Rendering/Captures/Unity-2026-12-20。原始独立版误差报告在 Comparison-2026-12-20。

原生支持九项世界空间二次环境光系数。Unity 天空立方体采样重投影为 UnityProcedural.hdr，环境探针由 26 个方向拟合。三关天空六面和原始探针逐字节相同。GPU 回读验证常量、方向、非法输入、帧内拒绝及镜面环境光保留。托管构建与测试通过。

诊断截图启用材质 RGB 解码、天空、探针和镜面环境光。六个无阴影视角 sRGB MAE 为 0.007970 至 0.009947。正式游戏的材质转换及宿主接线待其他工作流完成。运行时动态覆盖和完整游戏画面仍待验收。详见 Tests/Rendering/UnityEnvironment.md 和 Rendering-Requests.md。
### 第二十三轮　Test1 范围审计

已在隔离 Unity 编辑模式中采集 Test1 的 960 × 540 画面和材质、相机、管线记录。源场景哈希、静态 GUID 引用和图像哈希均已留存。Test1 使用正交相机、专用扭曲与故障着色器、视频及 UI。视频播放和运行时切换仍待验证。

Test1 在原构建设置启用，当前游戏目录无引用。建议单列为视觉测试场景，由集成确认可启动内容范围。证据与命令见 Tests/Rendering/UnityReference/Test1.md。

根目录原生 LuoNative Release 和渲染测试目标构建通过。GPU CTest 1 项通过，生产 DLL 托管检查通过，托管构建 0 警告 0 错误。环境与截图 Python 测试共 6 项通过。新增探针哈希校验和错误探针拒绝检查通过。

### 第二十四轮　Unity 内置网格

正式导出材质已改为线性 RGB。已采集 Unity 内置立方体和圆柱的顶点、法线、UV、索引，并接入托管网格生成。三关共有 29 个立方体和 1 个圆柱。圆柱由 32 段调整为 Unity 的 20 段。

同一正式关卡与 Unity 参考图下，Test_A 出生和细节视角 sRGB MAE 从 0.008651、0.009947 降至 0.008580、0.009791。其余四视角按六位小数显示未变化。来源、脚本、基线快照和图像见 Tests/Rendering/UnityReference/Primitives.md。

托管 Release 构建与检查通过，网格生成器 5 项测试通过。截图记录两份网格源哈希，校验覆盖正式关卡、天空、探针、着色器和原生源。运行时宿主接线仍待跨模块验证。

### 第二十五轮　方向光线性颜色

隔离 Unity URP 相机请求的 VisibleLight.finalColor 已采样。三关原 Light.color 为 (0.82, 0.91, 1)，强度 1.15，色温关闭。实际提交值约为 (0.734026, 0.928448, 1.15)，与颜色线性化后乘强度一致。

同一正式关卡与参考图下，截图工具单独解码方向光 RGB，六视角 sRGB MAE 降至 0.003422 至 0.004410。先前保留原光色的建议已修正。实验源码、输入快照和图像见 Tests/Rendering/Lighting/Lighting.md。

请游戏工作流在导出器中解码方向光 RGB 一次，保留强度和方向。正式导出后由渲染工作流复测。公共探针映射及正式宿主画面仍待验收。

### 第二十六轮　FXAA

原相机开启 FXAA。已实现最终合成后的 FXAA，提供私有原生调用及 PostSettings.FastApproximateAntialiasing。GPU 和托管测试通过。使用同一参考与方向光解码，六视角无阴影 sRGB MAE 从 0.003422 至 0.004410 降至 0.003199 至 0.004209。

请集成合并公共声明和逐视图后处理映射，请游戏接入相机设置。抖动及运行时覆盖仍待核对。证据与复现见 Tests/Rendering/Fxaa.md。

### 第二十七轮　正式方向光与 FXAA 复测

正式导出三关方向光对照通过，最大提交 RGB 误差约 0.000000226。新关卡未启用截图光色解码，已在隔离 Unity 编辑模式重新采集参考。FXAA 开启时六个无阴影视角 sRGB MAE 为 0.003199 至 0.004209。根目录原生 Release、GPU CTest 和生产 DLL 托管检查通过。

正式输入、参考图与开关比较见 Tests/Rendering/Captures/UnityFormalFxaa-2026-12-20。宿主映射和运行时相机覆盖仍待验证。

### 第二十八轮　输出抖动

已实现 8 位 sRGB 输出抖动，含独立生成的周期蓝噪声、逐帧偏移与托管开关。GPU 分数码值、FXAA 组合及非法调用测试通过。蓝噪声生成器的直方图、频谱及再生成检查通过。

与 Unity 参考独立噪声的逐像素 MAE 会受噪声影响。六视角开启抖动时为 0.003493 至 0.004408。证据见 Tests/Rendering/Dithering.md。请集成合并公共声明和映射，请游戏接入实际相机配置。

### 第二十九轮　宿主固定机位采图

新增隐藏窗口采图工具，链接生产 RendererBridge，并通过 GameSession 加载实际游戏场景。主视图特征复制到离屏视图。六张图与 Unity 参考的 sRGB MAE 为 0.003572 至 0.004491。当前配置检查发现探针为 0、后处理为空，严格模式返回 3。

来源和六张图哈希验证通过。宿主配置尚未达到请求的接线状态。请集成与游戏工作流合并后重测。命令和限制见 Tests/Rendering/HostCapture.md。

### 第三十轮　离屏投影比例

发现固定比例的门洞目标在主视口变更宽高比时会改变屏幕投影位置。已为托管渲染器增加可选的 MatchMainViewportAspect。普通离屏视图默认保持原行为，窗口调整后使用最新主视口比例。

双层 GPU 合成与直接渲染的质心误差在 4:3 下从 26.11 降至 0.64 像素，方形下从 67.23 降至 0.83 像素。16:9 对照为 0.55 和 0.56 像素。托管回归检查通过。复现见 Tests/Rendering/ViewportProjection/README.md。

请集成和游戏按 Rendering-Requests.md 合并视图标志。实际门洞场景和窗口操作仍待验收。

### 第三十一轮　实际门洞宿主回读

新增 PortalHost，链接生产 RendererBridge，通过 GameSession 加载 PortalLab。三个视口比例各读取两个顶层视图。4:3 实际 sRGB MAE 为 0.003612，校正为 0.000183。方形为 0.005285、0.000358。16:9 与直接参考一致。

来源、图像哈希和独立误差验证通过。共享标志尚未接入，严格检查按预期返回 3。证据见 Tests/Rendering/Captures/PortalHostBaseline-2026-12-20，复现见 Tests/Rendering/PortalHost/README.md。请在契约与游戏接线后复测。

### 渲染覆盖矩阵

A02、A03、A04 的来源、原生验证、宿主状态与剩余工作已整理至 Tests/Rendering/Coverage.md。阶段 C 等待共享接线、严格宿主回读与实际窗口证据。

### 第三十二轮　菜单文字基线

隔离 Unity 编辑器采集常规和粗体的 12 组 TMP 文字样本。字体来源 GUID 与哈希已核对，游戏 OTF 与原字体相同。GDI+ 居中文字的基线校正为 0.056 em，平均字形交并比由 0.465 升至 0.663。托管回归和图像哈希验证通过。

已提供默认 0 的 ScreenText.BaselineOffsetEm。请集成在屏幕文字契约映射该字段，请游戏对批准字体的居中文字评估使用。字距、边缘和实际菜单画面仍待验证。证据见 Tests/Rendering/UnityReference/Text.md。

### 第三十三轮　菜单颜色与透明合成

隔离 Unity 编辑模式采集五组 Canvas 样本，覆盖菜单色、透明叠加和纹理着色。源色直接作为线性 tint 时禁用灰输出 194，Unity 为 138。经字节量化和 sRGB 解码后，五组最大通道差为 0 至 2 个码值。

已提供 ScreenColor.FromSrgb 及托管测试。截图、原菜单色值来源、源代码快照和比较报告见 Tests/Rendering/Captures/UnitySpriteBaseline-2026-12-20。请游戏在屏幕元素接线时转换源 RGB 一次。真实菜单布局仍待验收。

### 第三十四轮　实际菜单图片采样

九张原菜单图片与游戏副本哈希一致，原导入关闭 mipmap。已将屏幕贴图改为显式第 0 层采样。菜单图 960 × 540 的 sRGB MAE 从 0.0046826 降至 0.0000139，800 × 600 从 0.0056809 降至 0.0004738。后者少量高对比像素仍有差异。

原生 GPU 测试通过。使用旧着色器时新增回归按预期失败。文字和配色候选图复测与保存图逐字节相同。证据、源码快照和复现见 Tests/Rendering/UnityReference/Artwork.md。完整菜单布局仍待接线验收。

### 第三十五轮　原菜单图片扩边

隔离编辑模式使用原 LuoMenuArtworkBleed 组件，覆盖接近设计比例、上下扩边和左右扩边。原生 FitWithBleed 的三组 sRGB MAE 为 0.0000147、0.0000839、0.0000776，最大通道差为 3。

图像、来源及校验见 Tests/Rendering/UnityReference/Bleed.md。请在宿主屏幕贴图映射完成后复测完整菜单。

### 渲染合并清单

[合并清单](Rendering-Merge-Checklist.md)汇总公共 ABI、逐视图探针与后处理、屏幕元素及投影比例的字段和映射。当前共享契约尚未合并。

### 第三十六轮　菜单标记

根据原 LuoMenuMark 的矩形、线段和圆弧生成七张透明贴图。使用原组件采集七种标记和四个显示尺寸，原生回读的轮廓交并比为 0.9688 至 1.0000。生成图采用超采样，边缘颜色与 Unity 几何栅格化存在差异。

贴图位于 Tests/Rendering/Fixtures/MenuMarks。生成器、参考和验证见 Tests/Rendering/UnityReference/Marks.md。请游戏评估接入品牌、边框和选中行装饰。

### 第三十七轮　菜单文字中线

新增默认关闭的 ScreenText.Layout。Typographic 使用 GDI+ 排印格式，Midline 按可见字形边界垂直居中。原 TMP 左右中线的平均交并比由约 0.22 提升至约 0.83，顶左排印由约 0.24 提升至约 0.83。托管布局校验和缓存测试通过。

36 组图像与来源见 [菜单文字对齐](../Tests/Rendering/UnityReference/Midline.md)。边缘、字距、多行和溢出仍有差异或待验证。请集成映射布局枚举，游戏核对原菜单的对齐与缩字。

### 第三十八轮　菜单整页对照

已采集原预制体的六组中英文菜单，使用游戏 MenuArtwork 直接提交原生渲染。当前整页 MAE 为 0.0115 至 0.0138，原版坐标诊断后为 0.0027 至 0.0045。证据和复现见 [整页菜单对照](../Tests/Rendering/MenuHost/README.md)。

选中行扩展、后续行偏移、英文缩字和品牌装饰需游戏接线。标题排印在不同字号与视口下仍有差异。当前测试直接映射游戏数据，生产桥接与窗口操作尚未验收。

### 第三十九轮　菜单测量与复测

已实现 Renderer.MeasureTextWidth，使用 GDI+ 排印测量并缓存。托管测试通过。游戏已补齐菜单布局、标记和中线文字。六组新回读的整页 MAE 为 0.00269 至 0.00442，选中字号和装饰起点与原版接近。

请集成映射布局、着色和测量回调。底部标题排印仍有尺寸相关差异，真实窗口与动态交互待验。证据见 [菜单整页对照](../Tests/Rendering/MenuHost/README.md)。

### 第四十轮　文字宽度校准

原 TMP GetPreferredValues 与原生 GDI+ 测量的 136 组比较通过来源校验。菜单标签平均绝对误差 0.2196，最大 3.0570 设计像素。补充拉丁样本最大误差 7.1690。

游戏当前选中字号与装饰位置已在六组整页样本中接近原版。其他字体和字距仍需单独测量。证据见 [文字宽度](../Tests/Rendering/TextMeasure/README.md)。

### 屏幕裁剪与宿主复测

为屏幕贴图和文字增加可选 ClipRect，使用目标像素裁剪并保留渐变插值。三种视口的九组 GPU 对照通过，原生和托管回归通过。接口映射见 [渲染合并清单](Rendering-Merge-Checklist.md)。

新增裁剪后重跑生产宿主固定机位与门洞回读，来源及图像校验通过。严格检查均返回 3，探针、后处理和门洞比例接线仍待完成。证据见 [宿主复测](../Tests/Rendering/Captures/RenderHostCheck-2026-12-20-r08/README.md)。

### HUD 字体度量与画面

已提供 Renderer.MeasureText 的宽度和行进高度测量，并修复绝对字体路径在空内容根目录时的解析。游戏 HUD 布局完成 15 张离屏回读，70 组 Unity UI Text 样本通过来源校验。

Arial 的平均字宽误差为 2.648 像素，平均行高误差为 0.173 像素。中文使用游戏自带 Noto 后，样本字宽误差为 0。Unity 编辑模式请求 Arial.ttf 失败，参考使用 LegacyRuntime.ttf。实际运行时字体和视觉基线仍待核对。证据见 [HUD 测试](../Tests/Rendering/HudHost/README.md)。

### 生产桥接回读

新增 [BridgeParity](../Tests/Rendering/BridgeParity/README.md)，编译实际 RendererBridge，比较离屏画面与直接渲染结果。真实契约的基线逐字节一致，扩展检查因七个共享字段缺失返回 3。临时契约与桥接副本的九个用例逐字节一致，九项错误注入均被发现。临时模拟尚未合入生产。来源和结果见 [回读记录](../Tests/Rendering/BridgeParity/Evidence-2026-12-20-r01.json)。

阶段 C 待共享映射、实际游戏配置与宿主复测。当前未签收。

### 正交相机与主视图回读

原项目 Test1 保存相机为正交投影，Size 为 5 世界单位。渲染器现支持 RenderOptions.OrthographicSize，数值为可见垂直范围的一半。三维叠加相机可单独指定尺寸。Lit 的视线保持平行，SSAO 沿相机深度轴比较。默认透视路径保持原计算顺序。

[正交 GPU 回读](../Tests/Rendering/Orthographic/README.md)通过不同深度、旋转、裁剪、视口、着色与遮蔽测试。临时透视着色和遮蔽错误均被检测。原生 GPU、托管、屏幕裁剪和多视图回归通过。

[生产桥接回读](../Tests/Rendering/BridgeParity/README.md)现覆盖主视图和离屏视图。真实契约两项基线通过，扩展返回 3。临时合并副本的 21 组比较逐字节一致，15 项错误注入均被检测。见[最新记录](../Tests/Rendering/BridgeParity/Evidence-2026-12-20-r02.json)。阶段 C 仍待实际接线和场景验收。

### 共享接线补丁

已整理 [拟合并补丁](../Tests/Rendering/BridgeParity/ProposedIntegration.patch)。隔离副本的原生 CTest 1/1、托管构建和 23 组桥接回读通过，叠加相机映射和特征清理错误均被检测。生产共享文件尚未合并。补丁与来源见[证据](../Tests/Rendering/BridgeParity/ProposedIntegrationEvidence.json)。

### 视频背景与表面效果

新增 Distort、Glitch 的 HLSL 与透明队列映射。新增 Media Foundation 视频解码、三帧预取、动态纹理和相机背景。视频时钟以秒为单位，原生时间戳以 100 ns 为单位。Test1 的视频水平翻转和宽度适配已通过合成检查。

[表面效果](../Tests/Rendering/SurfaceEffects/README.md)的 1284 个参考采样平均线性误差 0.001954，三项着色错误均被检测。[视频测试](../Tests/Rendering/VideoTexture/README.md)通过合成夹具和原视频解码。干净原生构建通过。[隔离桥接](../Tests/Rendering/VideoBridgeParity/README.md)的基础 23 组和新增四组通过。生产契约仍待集成合并。完整来源及输出见 [证据](../Tests/Rendering/VideoSurfaceEvidence-2026-12-20-r01.json)。

Test1 的发布范围、完整场景、动态特性切换和音频设备输出仍待验收。阶段 C 暂未签收。

### Glitch 原始片元对照

从原版 Glitch.shader 提取片元并转换为 D3D11 参考，在两种目标尺寸和六组时间下比较生产输出。12 组零差异，三项错误注入被检测。见 [对照说明](../Tests/Rendering/GlitchReference/README.md)和[证据](../Tests/Rendering/GlitchReference/Evidence-2026-12-20.json)。完整场景与运行时画面仍待验。

### Distort 原始片元对照

[Distort 对照](../Tests/Rendering/DistortReference/README.md)从原版着色器提取噪声与片元，使用带透明度的纹理完成 12 组 GPU 回读，零差异。三项错误注入被检测。完整场景的运行画面仍待验证。

### 隔离宿主接线验收

HostCapture 现可镜像新增特征字典与正交尺寸。两份共享补丁合并后，游戏配置仍缺探针、FXAA、抖动及门洞比例。已提供 [游戏配置补丁](../Tests/Rendering/BridgeParity/ProposedGameRenderConfiguration.patch)供游戏工作流审查。隔离合并后，三关六机位和六个门洞视图的严格检查均通过。

[宿主证据](../Tests/Rendering/Captures/RenderHostProposed-2026-12-20-r01/README.md)记录来源快照、画面及消融。六视角 sRGB MAE 为 0.003649 至 0.004693。生产源码尚未合并，阶段 C 暂未签收。

### Test1 平面与光照修正

平面改用 Unity 6000.6.8f1 的 121 顶点、200 三角形采样。新增 URP 保留高光透明混合，使用对象属性传递。六项平面测试、原生 CTest、透明 GPU 回归和三项着色器错误注入通过。

隔离画面发现 Test1 灯光 RGB 字段与 Vector3 的 XYZ 不匹配。已提供游戏导出和环境光补丁。七份补丁按顺序在新副本应用，Test1 探针、桥接、视频、三关和门洞严格检查通过。详见 [画面与来源](../Tests/Rendering/Captures/Test1Integrated-2026-12-20-r01/README.md)。运行时视频声音、动态特性与窗口仍待验收。

### Test1 动态开关引用复核

[引用审计](../Tests/Rendering/UnityReference/FeatureToggleEvidence-2026-12-20.json)确认 ToggleRenderFeature 操作的 ScreenDisturb 属于单独的 2D Renderer。High Fidelity 编辑器采集的两个 Renderer 均不包含此特性。静态审计复核通过。运行时质量切换、脚本修改、声画同步与可见窗口仍待验收。阶段 C 保持未签收，等待共享接线和完整运行证据。

### Test1 视频时钟与循环

[视频时钟证据](../Tests/Rendering/VideoClock/README.md)使用真实媒体验证 17 个时间点与顺序解码的像素一致，另以模拟音频采样位置验证尾帧、暂停与循环。视频时长 10 秒，解码音轨时长 10.005333 秒。现有宿主更新上限与失焦路径可能造成独立音视频时钟偏离。大跨度跳时在本机阻塞约 1.8 至 2.4 秒。已在 [渲染请求](Rendering-Requests.md)写明集成与游戏需要核查的时钟和恢复策略。实际声音、运行时同步和窗口仍待验收。

### 非阻塞视频取帧

渲染模块提供可选 UpdateAvailable，后台丢弃目标时间之前的过期帧。同步接口保持原行为。真实媒体的首次跳时约 2.25 毫秒返回，后台约 3.65 秒追到尾帧。快速回跳、循环与同步切换的像素校验通过。

[隔离桥接](../Tests/Rendering/VideoClock/BridgeEvidence-2026-12-20-r01/manifest.json)通过九份补丁后的构建与画面检查。请集成和游戏按 [合并清单](Rendering-Merge-Checklist.md)审查最后两份补丁。实际声画同步、失焦恢复与窗口操作仍待验收，阶段 C 尚未签收。

### 非阻塞接线后的严格复测

九份补丁的隔离副本通过三关与门洞严格检查。12 张固定视角 PNG 与此前参考逐字节一致，见[来源与结果](../Tests/Rendering/VideoClock/HostEvidence-2026-12-20-r01/manifest.json)。生产接线和实际窗口、音频设备仍待验收。


### 2026-12-20 组合接线复测

十七份建议补丁已在隔离副本合并。根 Release 验收通过，242 项游戏测试通过。严格三关六机位、六个门洞视图、Test1 静态和视频画面均通过，14 张图与既有参考逐字节一致。证据见 [组合清单](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r05/manifest.json)。

复核发现非阻塞视频与时钟补丁存在上下文冲突，已提供时钟之后的接线版本。输入分派会影响 Test1 的 Escape 暂停，已提供回归补丁。游戏工作流的 PausedInput 方案已采用，旧暂停分派建议保留历史证据。

请按 [合并清单](Rendering-Merge-Checklist.md#2026-12-20-完整组合顺序)完成生产接线。真实窗口、音频设备、声画相位与失焦恢复仍待验收，阶段 C 尚未签收。


### 2026-12-20 加载恢复组合复测

按游戏交接将加载恢复补丁加入组合，十八份补丁隔离合并后根 Release 验收通过，243 项游戏测试通过。严格三关、门洞、Test1 和视频桥接通过，14 张 PNG 与既有参考逐字节一致。见[最新证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r05/manifest.json)。

请集成审查加载失败与宿主错误提示，游戏核对场景恢复。生产合并和真实窗口、声音设备验收仍待完成。

### 2026-12-20 · Test1 音频采样时钟

二十份建议补丁的隔离根构建、243 项游戏测试、严格三关与门洞、Test1 和视频桥接通过。14 张 PNG 与既有参考逐字节一致。真实 Test1 音轨以零音量在设备语音上跨循环读取源采样位置。此次采样为 485760 帧，48000 Hz。实际可听输出及设备延迟尚未测量。见[组合证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r05/manifest.json)。

共享接口与游戏接线分别提交第 19、20 份建议补丁。生产尚未合并，请按[合并清单](Rendering-Merge-Checklist.md)审查后复测。

### Test1 音视频联合回读

[联合探针](../Tests/Rendering/MediaClockHost/Program.cs)用真实零音量语音驱动游戏与渲染桥接。313 帧中循环前 231 次、循环后 32 次稳定区间采样通过，最大滞后 0.040 秒。循环后 GPU 回读时视频时间 0.760000 秒，音频相位 0.764667 秒。见[证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r06/manifest.json)。

生产接线、可见窗口和设备实际输出仍待验收。

### 生产验收工具复核

[生产验收脚本证据](../Tests/Rendering/CombinedParity/ProductionHarnessEvidence-2026-12-20-r01/manifest.json)记录无补丁快照、根构建、严格画面和真实音轨驱动的隐藏窗口探针。测试仓库来自隔离合并快照，来源指纹与 r06 一致。实际生产合并仍由游戏工作流按用户授权处理，接线稳定后渲染复测。

### 生产菜单黑屏回归

[真实会话探针](../Tests/Rendering/ProductionMenuProbe/Program.cs)检查主菜单、章节与设置的主视图，并通过移除文字及精灵的第二次 GPU 回读确认实际像素贡献。[失败基线](../Tests/Rendering/ProductionMenuProbe/Evidence-2026-12-20-r01/manifest.json)的三个页面均为黑色。游戏工作流正在接入生产呈现，完成后须复跑并核验窗口输入和 HUD。

在阶段根目录完成根构建及 LuoCaptureNative 后，可运行 [PowerShell 脚本](../Tests/Rendering/ProductionMenuProbe/RunProductionMenuProbe.ps1)。输出必须是仓库 Out 下的新目录。脚本失败时会保留图片和日志。

### 2026-12-20 · 生产菜单与粒子复测

[真实菜单回读](../Tests/Rendering/ProductionMenuProbe/Evidence-2026-12-20-r02/manifest.json)已通过主菜单、章节、设置与游戏 HUD。探针使用生产屏幕呈现回调，并单独移除文字和精灵验证 GPU 像素贡献。该证据对应当次源码，随后屏幕呈现文件有变更，最新源码仍须复跑。窗口交互、完整入关流程和原版布局精度仍需验收。

[粒子绘制](../Tests/Rendering/ParticleHost/README.md)支持世界空间公告板、透明与加法、深度和裁剪、图集 UV、透明网格排序。现有渲染回归及十项合成粒子 GPU 测试通过。共享场景批次与实际发射配置仍待接线。

### 2026-12-20 · 渲染工作流 · 根构建通过，严格场景配置待合并

独立生产快照 r02 的根构建通过，包含粒子十项测试和生产 UI 回读。严格场景探针失败。三个场景的环境光探针数量均为 0，后处理、FXAA 和抖动未启用。生产 Games/LUO/Gameplay/UnityTestEnvironment.cs 的 Apply 只设置天空与图像环境光。

已提供可直接审查的[最小修复](../Tests/Rendering/CombinedParity/ProposedProductionEnvironment.patch)。在独立副本中补入九项环境光系数、FXAA 和抖动后，严格配置检查通过，六张场景 PNG 与既有渲染基线逐字节相同。修复尚未写入生产。请游戏工作流合并该补丁并复跑，集成工作流在下一轮根验收中复核。记录见 Out/ProductionAcceptance-r02/visual.log 和 Out/ProductionEnvironmentFix-r01/verify.log。

### 2026-12-20 12:56 · 主菜单工作边界

游戏工作流维护菜单实现、布局与操作。渲染工作流通过生产会话验证字体、素材、透明度、屏幕合成和多尺寸 GPU 画面。复用已有生产回读证据，发现布局或行为问题记录到协调日志交游戏处理。窗口及输入由集成验收。

### 2026-12-20 · 生产场景原图对照与 Test1 灯光

[六视角证据](../Tests/Rendering/HostCapture/ProductionUnityEvidence-2026-12-20-r01/manifest.json)通过独立生产快照的来源核对和 Unity 原图比较。Test_A/B/C 出生与细节机位的 sRGB 平均绝对误差为 0.003649 至 0.004693，通道差超过 8 的像素比例为 0.37% 至 0.52%。比较已加入 RunVisual。编辑模式原图无法覆盖游戏动态行为。

Test1 的生成关卡以 r、g、b 保存灯光颜色，运行时三维向量读取 x、y、z，直射光因此丢失。已在隔离副本修正导出器、关卡和测试，4 项导出测试及原项目导出校验通过。GPU 回读的灯光区域误差由 0.020130 降至 0.007827。修复前检查失败，修复后通过。动态着色器时间未对齐。详见 [原图对照说明](../Tests/Rendering/HostCapture/ProductionUnity.md)和[前后证据](../Tests/Rendering/HostCapture/ProductionTest1LightEvidence-2026-12-20-r01/manifest.json)。

游戏工作流负责合并 [Test1 灯光补丁](../Tests/Rendering/CombinedParity/ProposedProductionTest1Light.patch)。合并后请运行导出校验并告知集成。生产视觉验收现会在缺少修复时返回失败。

### 2026-12-20 · 视口比例与完整视觉流程

[生产视口证据](../Tests/Rendering/PortalHost/ProductionViewportEvidence-2026-12-20-r01/)记录六视图严格检查从失败到通过。已提供单行[比例补丁](../Tests/Rendering/CombinedParity/ProposedProductionViewportAspect.patch)，请游戏工作流合并。隔离流程 r04 的三关原图、视口比例、视频桥接与 Test1 原图比较全部通过。生产 Test1 灯光修复已核对字节及 4 项导出测试。

### 2026-12-20 · 材质过滤后端

原生和托管逐纹理各向异性级别、全局上限与 GPU 检查已完成。证据见 [AnisotropyHost](../Tests/Rendering/AnisotropyHost/README.md)。游戏原设置使用 Unity Enable 和 Disable，导入级别需由游戏资产导出传递。已提供[共享契约补丁](../Tests/Rendering/CombinedParity/ProposedProductionAnisotropyContract.patch)，等待游戏接线。

### 2026-12-20 · 桥接与视口合并复核

[各向异性桥接证据](../Tests/Rendering/AnisotropyHost/BridgeEvidence-2026-12-20-r01/manifest.json)记录生产快照加建议补丁的零警告构建和 GPU 回读。开关影响 9,434 个像素，元数据清除与计划重置通过。生产契约和宿主当前尚未合并，游戏工作流需接入设置与纹理导入数据。

先前视口比例待合并的记录已过时。生产文件已含 MatchMainViewportAspect=true，集成工作流已核对其与视觉测试源逐字节一致。当前生产快照的完整验收正在执行。

### 2026-12-20 · 最新生产快照复测

[本轮证据](../Tests/Rendering/CombinedParity/FinalRenderingEvidence-2026-12-20-r01/manifest.json)记录 r05 根构建在游戏测试处停下，243 通过、3 失败。r06 独立视觉流程全部通过。r07 仅更新玩家控制绑定及游戏测试，原生源码 31 项哈希一致。新批次游戏测试 247 通过、0 失败，菜单及 HUD 隐藏 GPU 回读通过，采集期间源码核验通过。完整根构建仍需在 r07 源码批次重跑。菜单行为由游戏工作流维护，渲染只做画面验收。

### 2026-12-20 · 阴影分辨率

原生与托管支持方向光 1024、2048、4096 像素阴影贴图。GPU 回归验证非法值、档位变化与恢复，隔离宿主桥接的 109 个像素变化超过 8，计划重置通过。见[证据与复跑方法](../Tests/Rendering/ShadowHost/README.md)。[共享契约建议](../Tests/Rendering/CombinedParity/ProposedProductionShadowContract.patch)已在隔离副本验证，待游戏接入设置和原管线默认值。级联、距离与额外光源阴影仍需分别验证。各向异性共享接线已由游戏合并。

## 2026-12-20 · 主视图比例与 FSR1

主视图支持 50–100% 内部尺寸。屏幕 UI 在输出尺寸合成，显式离屏目标保持各自尺寸。线性采样及 FSR1 的 EASU、RCAS 已接入，FSR 使用线性颜色视图，EASU 在 gamma 2.0 空间计算。AMD 着色器头文件保留原 MIT 许可，来源为原项目本地 SRP Core 17.6.0 包的 ffx 目录。原生 GPU 测试和隔离宿主桥接通过。STP 尚未实现，原版像素级升频对照仍需验证。

[共享接线建议](../Tests/Rendering/CombinedParity/ProposedProductionScaleContract.patch)基于已合并阴影契约。集成可合并或按已存在字段接入，游戏负责设置与持久化。复跑可用 [RunScaleBridge.ps1](../Tests/Rendering/ScaleHost/RunScaleBridge.ps1)。

### 2026-12-20 · FSR 与阴影最新证据

[FSR 证据](../Tests/Rendering/ScaleHost/Evidence-2026-12-20-r01/manifest.json)记录 2,646 个像素变化、恢复和计划重置，原生回归全部通过。[阴影最新证据](../Tests/Rendering/ShadowHost/Evidence-2026-12-20-r02/manifest.json)使用当前原生源码复测已合并的契约。共享比例已合并，FSR 契约建议已重新基于该版本生成。STP 与原版 FSR 像素对照仍待完成。

## 2026-12-20 · 场景粒子模拟

[通用模拟与桥接证据](../Tests/Rendering/ParticleSimulation/README.md)覆盖 8 项模拟回归和生产桥接的隔离 GPU 回读。首次画面有 1,717 个可见像素，0.75 秒后 5,253 个像素变化超过 8，过期和计划重置通过。

[共享契约建议](../Tests/Rendering/CombinedParity/ProposedProductionParticleContract.patch)和[根构建建议](../Tests/Rendering/CombinedParity/ProposedParticleSimulationBuild.patch)等待集成合并。游戏侧负责实际资源与场景生命周期，渲染侧按实际模块补充图像验证。真实资源尚未签收。

## 2026-12-20 · SMAA 1x

[SMAA 说明与证据](../Tests/Rendering/SmaaHost/README.md)记录原生高质量 1x、线性混合、抖动顺序和隔离宿主切换验证。原生斜边有 616 个像素变化超过 8，生产桥接相对关闭有 1,244 个像素变化。首次全屏输入签名错误已修复。

公共模式和根构建依赖建议已交集成，游戏随后接入设置。TAA 与原版动态画面对照仍开放。

## 2026-12-20 · 时域抗锯齿

已交付 D3D11 TAA、刚体与蒙皮运动、深度拒绝、透明与动态背景处理、逐目标历史和场景切换重置。详见 [时域说明与证据](../Tests/Rendering/TemporalHost/README.md)。GPU 和隔离生产桥接均通过，宿主首帧与稳定帧有 3,062 个像素变化超过 8。

[共享契约建议](../Tests/Rendering/CombinedParity/ProposedTaaContract.patch)增加 TAA 枚举并传递过滤前的场景身份。等待集成合并后，游戏可接入设置。原版动态画面对照、STP、LOD 与完整生产根验收仍开放。

## 2026-12-20 · Deferred 与 GBuffer

已将不透明主路径切换为 GBuffer 几何通道与屏幕空间光照通道。透明、粒子、叠加视图继续按各自通道合成。原有材质、环境光、光照贴图、探针和阴影已接入。GBuffer 按目标缓存，MSAA 额外保存像素中心深度，避免逐样本重建导致光照偏差。

[13 项画面对照](../Tests/Rendering/DeferredHost/README.md)与[证据](../Tests/Rendering/DeferredHost/Evidence-2026-12-20-r01/manifest.json)使用同一显卡上的改动前画面，最大 RGB 色值差均为 1。原生 GPU 回归及多视图资源复用、销毁、采样变更测试通过。原版动态画面对照、真实场景覆盖及性能仍待验证。

## 2026-12-20 · 时域升频

主视图增加独立时域重建模式。内部尺寸为输出的 50–100%，历史颜色与深度使用输出尺寸，运动使用内部尺寸。通过投影抖动补偿、深度拒绝、运动重投影与邻域颜色限制累积。空间抗锯齿仍可用于其他视图，屏幕 UI 在输出尺寸合成。模式切换、尺寸变化和场景切换会重置相关历史。

[复跑说明](../Tests/Rendering/TemporalUpscaleHost/README.md)与[GPU 证据](../Tests/Rendering/TemporalUpscaleHost/Evidence-2026-12-20-r01/manifest.json)记录固定场景、原生测试和生产桥接。50% 内部尺寸的固定场景中，32 帧时域结果相对全分辨率 TAA 参考的 RGB 平均绝对误差为 2.6964，线性为 2.8567。单次移动后稳定结果为 2.6837，重置历史为 2.7521。宿主首帧与稳定帧有 2,638 个像素变化超过 8。

此算法为独立时域升频。Unity STP 的源码受 Unity Companion License 约束，未移植到独立引擎。原版动态画面、运动伪影、实际资源与性能仍需验证。共享契约建议由集成合并，名称为 Temporal。

## 2026-12-20 · Deferred 空间抗锯齿精度

真实关卡六机位的改动前后对照发现，半精度 GBuffer 的小误差会经 FXAA 放大。现有实现仅在 FXAA 或 SMAA 生效时使用 32 位浮点材质缓冲，其他模式维持 16 位。主视图启用时域升频时使用紧凑缓冲。多重采样能力查询同时检查高精度格式。空间抗锯齿时 GBuffer 的颜色附件由每像素 24 字节增加至 48 字节，未计深度及多重采样。

[实际场景证据](../Tests/Rendering/DeferredSceneHost/Evidence-2026-12-20-r01/manifest.json)覆盖三关六机位，最大 RGB 通道差均不超过 1。独立快照的根构建、GPU 回归、来源与场景验证通过。显存和性能需在目标设备继续评估。

时域升频与固定场景 Deferred 对照已使用精度修复和已合并公共契约重新验证。[时域 r02](../Tests/Rendering/TemporalUpscaleHost/Evidence-2026-12-20-r02/manifest.json)和[Deferred r02](../Tests/Rendering/DeferredHost/Evidence-2026-12-20-r02/manifest.json)的当前来源检查通过。

## 2026-12-20 · 第一版场景阴影

[固定机位阴影证据](../Tests/Rendering/ShadowSceneHost/Evidence-2026-12-20-r01/manifest.json)覆盖三关六机位。导入的非投影标记生效时，1024、2048、4096 三档及主视图与同配置离屏视图的最大色值差均不超过 1。临时启用投影后，六机位各有 11,120–32,400 个像素的最大通道差超过 8。重复固定帧通过。PortalLab 六个视图的 12 项共享非投影标记及 GPU 回读通过。

该检查覆盖固定画面和标记传递。动态阴影闪烁、痤疮与悬浮阴影的人工检查仍开放。复跑见 [说明](../Tests/Rendering/ShadowSceneHost/README.md)。

## 2026-12-20 · 第一版固定门相机渲染

[固定门相机检查](../Tests/Rendering/PortalSweepHost/README.md)使用生产 PortalViews 与 RendererBridge，在两扇门前及映射出口共采集 12 个机位。六个门洞视图的 GPU 回读、相机映射和重复帧检查通过。8 个门前机位均测到门面带来的画面变化。[证据](../Tests/Rendering/PortalSweepHost/Evidence-2026-12-20-r01/manifest.json)保存图像、来源清单及探针。

该检查使用隔离的历史源码快照。游戏入口和运行时随后仍有并行改动。相机映射不验证玩家实际穿越、远端碰撞或窗口输入，这些由首版集成与游戏验收覆盖。渲染生产源码保持交还状态。

## 2026-12-20 · 首版渲染证据复验交还

[阴影 r02](../Tests/Rendering/ShadowSceneHost/Evidence-2026-12-20-r02/manifest.json)和[固定门相机 r02](../Tests/Rendering/PortalSweepHost/Evidence-2026-12-20-r02/manifest.json)均使用最新隔离快照复验通过。根构建、原生捕获构建、两项 GPU 检查及采集后的 1,781 项生产来源复核均通过。两项验证包含当前 PortalLab 和游戏入口来源。固定门相机覆盖两扇门前及映射出口的 12 个机位，每机位回读六个门洞视图。

Deferred 13 项、三关六机位、时域升频与固定门检查的来源核验通过。旧阴影证据因游戏入口并行修改无法通过当前来源核对，现已提供 r02。渲染生产文件保持交还。集成在游戏和窗口输入工作完成后冻结最终来源，执行发布审计并生成首版说明页。

## 2026-12-20 · 首版运行时相机投影验证

[相机 GPU 证据](../Tests/Rendering/CameraProjectionHost/Evidence-2026-12-20-r01/manifest.json)核对 PortalLab 运行时的 73.73979° 垂直视野、1000 米远平面和 0.01905 米门激活近平面。0.01 与 0.01905 米的投影分别传播到六个门洞视图，共 12 次检查通过。合成几何回读验证近远裁剪、视野、主窗口比例和世界裁剪平面。

该证据使用隔离源码快照。游戏入口与场景仍由游戏工作流修改，首版最终冻结后需以发布快照复验。渲染生产源码保持交还，复跑见[相机检查说明](../Tests/Rendering/CameraProjectionHost/README.md)。

## 2026-12-20 · 第一关画面与相机回读

[第一关相机证据](../Tests/Rendering/FirstLevelCameraHost/Evidence-2026-12-20-r01/manifest.json)使用第一关隔离源码快照和生产桥接采集出生点。相机参数为 73.73979°、近平面 0.01 米、远平面 1000 米。九个场景网格参与渲染，隐藏场景对象的对照有 124,980 个像素变化超过 8，重复固定帧色值差不超过 1。

[复跑说明](../Tests/Rendering/FirstLevelCameraHost/README.md)记录来源与构建方式。此结果验证第一关能出画面，原版材质与逐像素一致性仍待验证。游戏工作流正在核对材质来源，最终发布需使用完成后的快照。渲染生产文件保持交还。

## 2026-12-20 19:55 · 渲染来源待集成交还

当前来源核对发现 `renderer.cpp` 与 `RendererBridge.cs` 已由集成更新以支持主画面采集。既有 Deferred、阴影、固定门、相机及第一关图像证据仍对应各自归档快照。待接口交还后，需重新构建并回读检查当前渲染路径。渲染对话未改动这两个文件。

## 2026-12-20 · 首版预览渲染统一复验

集成交还画面采集接口后，使用预览发布的同一份 1,808 项源码快照完成 [渲染复验](../Tests/Rendering/PreviewHost/README.md)。13 项 Deferred 对照、三关六机位、阴影、固定门、相机投影和第一关画面均通过。六机位最大色值差不超过 1，第一关出生点隐藏场景对象的对照有 124,980 个像素变化超过 8。

[统一证据](../Tests/Rendering/PreviewHost/Evidence-2026-12-20-r01/manifest.json)保留图像、指标、来源及日志。渲染与测试输入的当前核对通过。预览快照后的游戏改动和最终发布需要另行冻结，原版材质逐像素一致性与动态质量仍待验证。渲染生产文件保持交还。

## 2026-12-20 · 渲染候选复验交还

主画面透明通道修正后，已用 1,810 项隔离源码重新完成根构建、原生捕获构建、13 项 Deferred 对照、三关六机位、阴影、固定门、相机与第一关回读。全部通过。[候选证据](../Tests/Rendering/PreviewHost/Evidence-2026-12-20-r02/manifest.json)和[复跑说明](../Tests/Rendering/PreviewHost/README.md)保留结果与来源。

渲染来源和探针当前核对通过。完整源码核对发现第一关配置导出在采集后继续变化，见[来源日志](../Tests/Rendering/PreviewHost/Evidence-2026-12-20-r02/current-verify.log)。最终发布仍需冻结并复验游戏来源。渲染生产文件保持交还。

## 2026-12-20 · 屏幕精灵切片与自述背景来源

通用 `SceneSpriteSlice` 从公共场景接口经宿主桥接进入 `ScreenSpriteLayout.Slice`，按源 UV 比例和目标像素边距拆分九格。设计画布适配、裁剪、翻转 UV 与四角透明度均保留。源边距必须非负且相对两边之和不超过 1。切片不能与扩边渐隐同时使用。

原版 SpeakSelfUI 的背景引用 Unity 内置 Background（文件 ID 10907）。通过 Unity 6000.6.8f1 的隔离批处理工程读取内置精灵，图像与来源见 [图像](../Games/LUO/Content/UI/UnityBackground.png)和 [元数据](../Tests/Rendering/SpriteSliceHost/UnityBackground.json)。预制件画布参考每单位 100 像素，精灵每单位 200 像素，原始边距各 10 像素，对应设计边距各 5 像素。原图含透明圆角和灰色中心，黑色着色保留其透明度。

[测试说明](../Tests/Rendering/SpriteSliceHost/README.md)记录几何、三个视口 GPU 采样与裁剪验证。游戏侧接入和原版动态画面对照仍需完成。原版 CanvasScaler 使用 Expand，参考分辨率 800 × 600。

## 2026-12-20 · 切片最终复验

[切片 r05](../Tests/Rendering/SpriteSliceHost/Evidence-2026-12-20-r05/manifest.json)通过原生捕获构建、Player 桥接构建和三个视口的 GPU 回读。验证九格采样、裁剪、圆角、中心与边框，99 项来源核对通过。游戏侧已使用该接口。动态 Unity 对照仍待验证。

内置精灵的独立发行权限尚未确认，见[来源说明](../Tests/Rendering/SpriteSliceHost/README.md)。渲染生产文件已交还。

## 2026-12-20 · 屏幕精灵 mip 采样与 Unity 静态对照

Unity 内置 Background 有 6 层 mip。固定采样第 0 层时，自述尺寸的 960 × 540 对照有 780 个像素的最大通道误差超过 8。新增显式 `Mipmapped` 选项，使用三线性采样。默认保留第 0 层。切片、扩边、透明度与裁剪可组合使用。

[生产构建与 GPU 验证](../Tests/Rendering/SpriteSliceHost/Evidence-2026-12-20-r07/manifest.json)通过，722 项来源核对通过。[Unity 静态对照](../Tests/Rendering/UnityCanvasReference/Evidence-2026-12-20-r01/manifest.json)在三种视口测得自述背景最大 RGB 通道误差 2、3、2。六组关闭切片的对照均被检测，指标重算通过。

游戏侧需透传 `Mipmapped` 并为自述背景启用。动态文字与完整场景仍待对照。内置精灵发行权限见[来源说明](../Tests/Rendering/SpriteSliceHost/README.md)。

## 2026-12-20 · 第一关通用 Lit 引用

[来源核对](../Tests/Rendering/FirstLevelLitMaterial/README.md)在原工程锁定的 URP 17.6.0 包缓存中找到第一关的一项通用 Lit 引用。基础色序列化值为 0.5，金属度为 0，光滑度为 0.5，主要贴图为空。原场景及材质哈希见[记录](../Tests/Rendering/FirstLevelLitMaterial/SourceAudit.json)。游戏侧接入与实际色彩空间仍需验证。

## 2026-12-20 · 通用 Lit 基础色 GPU 核对

[隔离 Unity 探针](../Tests/Rendering/FirstLevelLitMaterial/Evidence-2026-12-20-r01/manifest.json)确认该材质的 CPU 基础色为 (0.5, 0.5, 0.5, 1)，线性项目中通过 Color 属性写入浮点目标得到 RGB 0.21404114、alpha 1。游戏侧可据此核对引擎的线性基础色字段。此探针验证颜色转换，完整 URP 画面仍需比较。

## 2026-12-20 · 渲染生产文件交还

按 D28 补记[批次日志](Rendering-Batches.md)。切片、静态背景对照和基础色探针的当前来源复核通过。生产文件已交还，游戏侧仍需接入 mip 设置。完整场景画面和内置图像发行权限仍待确认。

## 2026-12-20 · 旧原型 mip 状态

游戏侧按 D27 保留旧自述原型的默认 mip 关闭设置。该原型不参与首版验收。渲染生产文件已交还，集成冻结期间保持不变。

## 2026-12-20 · r11 F5 证据对照

只读核对了固定机位、Test1 与第一关的发布证据。指标和剩余差异见[渲染批次日志](Rendering-Batches.md)。第一关完整原版画面仍待对照。

## 2026-12-20 · 首版 HUD 状态回读

[R-HUD 批次](Rendering-Batches.md)补充三种视口下的计时、速度、暂停和隐藏状态 GPU 回读。12 组转换独立重算通过，变化均在对应文字区域内。使用构造状态，真实设备输入仍待核验。生产文件未修改。

## 2026-12-20 · 首关运行时 HUD

[运行时探针](../Tests/Rendering/HudRuntimeHost/README.md)使用生产游戏会话和宿主桥接。第一关模拟移动 32 个 128 Hz tick 后，计时和速度在画面中更新。三组像素对照通过，详见[批次日志](Rendering-Batches.md)。未验证真实设备输入。

## 2026-12-20 · F4 时域选项差异

[只读核对](../Out/GraphicsAudit-20261220-r01/batch.json)发现原生契约有 Temporal 升频，游戏设置只映射自动和 FSR。TAA 是独立选项，STP 不在首版。旧时域证据的 6 项来源已变化，当前证据未签收。按 D28 停止本批，跨模块差异见[批次日志](Rendering-Batches.md)。

## 2026-12-20 · 当前 Temporal 桥接回读

[当前批次](Rendering-Batches.md)在独立源码快照上重建捕获库和生产桥接探针。82 项来源一致，四步均通过，合成场景的历史重置和升频切换检查通过。F4 游戏设置与保存仍待游戏侧验证，真实动态画面画质仍待核对。原有 r02 来源失配记录保留。

## 2026-12-20 · Temporal 归档复核

[当前桥接归档核验](../Tests/Rendering/TemporalUpscaleHost/README.md)已通过，82 项来源、构建产物、图像和像素指标可独立复核。游戏设置接线仍由游戏侧负责。

## 2026-12-20 · 首关同机位参考

[采集批次](Rendering-Batches.md)已得到同机位 Unity 编辑模式参考，天空接近，画面下半部颜色差明显。完整画面尚未签收。

## 2026-12-20 · 首关地面材质差异

[原版地面采样](../Out/FirstLevelGround-20261220-r04/ground.json)为橙色 URP/Lit，冻结游戏输入为灰色。场景色差与几何有关，游戏侧需核对材质导出。详见[批次记录](Rendering-Batches.md)。

## 2026-12-20 · 地面参数确认

[地面采样](../Out/FirstLevelGround-20261220-r05/ground.json)确认原版基础色与冻结输入不同，金属度 0、光滑度 0.5。游戏导出修复后需重新采集同机位画面。

## 2026-12-20 · 地面颜色隔离试验

[对照试验](../Out/FirstLevelGroundParity-20261220-r01/batch.json)仅替换地面基础色后，显著差异像素从 111,717 降至 85。该结果使用旧固定机位，生产导出与最新出生姿态仍待联合复采。

## 2026-12-20 · 最新出生机位

[首关采集](Rendering-Batches.md)在游戏侧出生映射后通过来源核验。地面颜色接近，静态结构表面仍有明显差异。Unity 编辑模式参考与完整运行时首帧仍有区别。

## 2026-12-20 · 静态表面参数

[匿名采样](../Out/FirstLevelMaterialAudit-20261220-r03/materials.json)记录材质族和贴图存在性。受限资源的身份与导入不处理。当前首关画面差异尚未签收。

## 2026-12-20 · 标量更新后的首关画面

[生产复采](../Out/FirstLevelReference-20261220-r05/batch.json)和当前来源核验通过，RGB 平均绝对差为 10.40 / 9.23 / 6.54。纹理差异仍明显，F5 画面未签收。

## 首版收敛与交接顺序 · 2026-12-20

现阶段先完成已登记的材质标量和 HUD 输入修正，各自记录来源、回归与交还点。游戏侧随后完成 G-SETTINGS-TEMPORAL-20261220-01。集成侧负责设置窗口与新预览包验证。渲染侧在材质交还后复采实际出生机位，保留纹理差异和来源限制。各侧将剩余首版差异列为待验证项，避免继续扩展到首版范围之外。

## 2026-12-20 · 统一静态材质对照

[同机位试验](../Out/FirstLevelUniform-20261220-r02/batch.json)把九个静态表面暂时替换为统一灰色。显著差异像素由 47,593 降至 671，来源与图像核验通过。主要差异与原表面材质相关，具体贴图、着色器和参数贡献尚未区分。F5 仍待签收。试验未更改生产文件，详情见[渲染批次](Rendering-Batches.md)。

## I-TEMPORAL-WINDOW-20261220-01 · 窗口验证通过

[批次](../Out/TemporalWindowIntegration-35e5c8373a2943de9066d8ecaed605cf/batch.json)中快照、原生来源、构建、私有桌面窗口与当前来源核对均退出 0。源清单 SHA-256 为 42DC7E283269F439DC07AF2D75906011BF03B8F9BDA422C0F536FBB384E184F7。窗口选择 Temporal 后取消，保存和渲染值保持 1；应用 Temporal 与 TAA 后，保存和渲染值分别为 2 和 3，重启恢复一致。详见 [结果](../Out/TemporalWindowIntegration-35e5c8373a2943de9066d8ecaed605cf/window/results.json)。探针源文件已交还。使用合成输入，物理设备仍待验证。

## I-PREVIEW-20261220-r14 · 预览发布登记

冻结已通过窗口验证的生产来源，生成新目录 Out/release/LuoEngine-preview-20261220-r14。发布脚本核对源码、独立包与场景启动，保留现有正式目录。发布期间各侧只读生产来源。完成后核对异目录启动与退出，记录包哈希和已知差异。

## 2026-12-20 · 通用材质通道转换

[着色器图与合成采样](../Out/SyntheticGltfMaterial-20261220-r04/batch.json)确认 GLTF 金属读取 B × `_Metallic`，光滑度为 1 − G × `_Roughness`，遮蔽读取 R。Luo Lit 使用金属 R、光滑 A × Smoothness、遮蔽 G。[参考转换](../Tests/Rendering/SyntheticGltfMaterialHost/PackMaps.py)与合成验证已通过。实际表面法线编码、顶点色和贴图仍待核对，F5 保持未签收。

## 2026-12-20 · 首关静态表面转换

[隔离转换与画面](../Out/FirstLevelStaticSurface-20261220-r05/batch.json)将显著差异像素从 47,593 降至 15,810。九个内置网格切线与 Unity 一致，副切线相反。生成的[贴图清单](../Out/FirstLevelStaticSurface-20261220-r05/maps/maps.json)可供游戏侧核对。剩余画面差异仍待验证，F5 未签收。

## I-PREVIEW-20261220-r15 · 阶段发布登记

游戏侧已交还普通静态表面与截图源码。冻结当前来源，生成新目录 Out/release/LuoEngine-preview-20261220-r15，仅执行通用构建、包校验和场景启动。截图、语言与材质诊断的 D28 停止记录保留，相关功能不作完整签收。正式目录保持原样。发布期间生产源码只读。

## 2026-12-21 · 静态表面交还状态

游戏侧已将六个 GLTF 静态表面接入生产数据。[游戏诊断](../Tests/Gameplay/Evidence/FirstLevelStaticSurfaces-2026-12-20-r01/manifest.json)记录已有 GPU 回读与渲染 r05 转换参考帧逐像素一致。批次预检和后处理曾失败，按 D28 停止重跑。该结果仅用于诊断，F5 未签收。集成侧正使用交还来源制作阶段预览。阴影隔离也已按 D28 停止，见[批次记录](Rendering-Batches.md)。

## R-F5-EVIDENCE-20261221-01 · r15 渲染证据来源核对登记

只读比较 r15 冻结来源与 DeferredHost r02、DeferredSceneHost r01 已有证据中的渲染输入，区分匹配、变化和未覆盖项。改动限于 `Tests/Rendering/Tools/` 下新增核对脚本、本文和 `Out/RenderingF5Evidence-20261221-r01/` 审计输出。回滚副本为 [原文](../Out/RenderingF5Evidence-20261221-r01/01-Rendering.before.md)。本批不运行 GPU、Unity 或已按 D28 停止的静态表面及阴影测试，也不签收画面。证据来源为已归档的两份 Deferred 清单与 r15 冻结源码目录。失败时记录并停止本批。

### R-F5-EVIDENCE-20261221-01 · 来源核对完成

[核对结果](../Out/RenderingF5Evidence-20261221-r01/results.json)与[脚本](../Tests/Rendering/Tools/AuditF5Evidence.py)记录 DeferredHost r02 的 28 项渲染输入匹配、3 项变化，DeferredSceneHost r01 的 28 项匹配、6 项变化，均无缺失。各证据未覆盖的 r15 渲染来源分别为 17 项和 14 项，包含托管封装等文件。变化包含共享头、renderer.cpp 和 Sprite.hlsl，场景对照还涉及桥接与契约。哈希变化本身不能证明画面变化。脚本退出 0，仅完成来源核对。脚本 SHA-256 `A7C32354D22B8008CC583A68C8D04E5C73E47B2B3215F449E3D42AA3EBAB828C`，结果 SHA-256 `1CA42F3D87CB57916B12D2406F2BC974C18ADAE5EF80D7D9B0CFD3B81B4C2B69`。

## R-F5-DEFERRED-R15-20261221-01 · 固定场景原生回归登记

使用已发布 r15 的冻结来源，在独立构建目录编译原生 DeferredParity 与渲染回归宿主，按既有 13 个合成场景及历史参考图比较。输入为 [r15 冻结清单](../Out/PublishSource-39d6e422e7eb4ee89c6761f28ade0ee1-stage.sources.json)，SHA-256 `68C92A4EA65B3EF1BC0E9379095C71B6135563C320D75AC687D9ACB71E8CF361`。构建和输出仅写入 `Out/DeferredR15Parity-20261221-r01/`，验证前后核对冻结清单。回滚仅需移除本批输出及本文新增记录，生产源码保持原样。使用既有 `DeferredHost` 阈值，记录命令、退出码与差异。失败即按 D28 登记停止。本批不重跑已停止的首关材质、阴影或截图诊断，结果只覆盖原生合成画面。

### R-F5-DEFERRED-R15-20261221-01 · 原生回归通过

[r15 批次](../Out/DeferredR15Parity-20261221-r01/run.json)的冻结前后核对、配置、构建、原生回归、采集和比较均退出 0。RTX 4070 Ti SUPER 上 13 个合成场景最大 RGB 色值差为 1，最大平均通道差约 0.00423，超过 8 的像素为 0。[比较](../Out/DeferredR15Parity-20261221-r01/comparison.log)与[原生测试](../Out/DeferredR15Parity-20261221-r01/native-test.log)对应 r15 来源。来源清单核对 1,855 项。仅覆盖合成场景，F5 仍需当前固定场景的宿主证据。

## R-F5-SCENE-R15-20261221-01 · 固定场景宿主回归登记

使用同一 r15 冻结快照的生产游戏、渲染桥接和渲染库，采集 Test_A/B/C 出生及细节机位，与既有 DeferredSceneHost 的六张参考图比较。仅在 `Out/DeferredR15Scene-20261221-r01/` 写构建、日志与图像，来源清单 SHA-256 同上一批。运行前后核对快照，使用既有最大通道差 1 阈值。采集使用隐藏窗口，不修改生产文件。若失败按 D28 记录停止，保留证据，不扩大范围。回滚范围为本批输出和本段登记。

### R-F5-SCENE-R15-20261221-01 · 固定场景宿主回归通过

[r15 固定场景批次](../Out/DeferredR15Scene-20261221-r01/run.json)的快照核对、原生捕获库与托管宿主构建、参考重绑定、隐藏采集、来源检查、比较均退出 0。Test_A/B/C 的出生与细节六机位最大 RGB 色值差均为 1，超过 1 的像素均为 0。[比较结果](../Out/DeferredR15Scene-20261221-r01/comparison.log)与[采集核验](../Out/DeferredR15Scene-20261221-r01/capture-verify.log)可复查。1,855 项冻结来源核对通过，源码清单 SHA-256 为 `68C92A4EA65B3EF1BC0E9379095C71B6135563C320D75AC687D9ACB71E8CF361`。

运行脚本 SHA-256 为 `BED2D493B91657ED634388FF759C193D0DA13772EB6693E279724D9E78E7FCE2`，批次记录 SHA-256 为 `1AECC5708ECBFFD4E20D460E6E106E408E2245E3EF52221106CE7BDC667171D8`。本次比较对象为既有宿主参考帧。首关与原 Unity 的画面差异、动态画面和 D28 停止的诊断仍保留，F5 维持未签收。

## R-F5-UNITY-R15-20261221-01 · 原版固定机位离线比较登记

使用刚完成的 [r15 六机位回读](../Out/DeferredR15Scene-20261221-r01/run.json)，与已存档的 Unity Test_A/B/C 固定机位参考图比较。使用既有 CompareCaptures，默认画面、8 色值阈值，记录 sRGB 与线性误差和差异图。只读取原版场景文件哈希、r15 导出报告及已生成图像，输出写入 `Out/UnityParityR15-20261221-r01/`。不启动 Unity，不重复已停止的首关或阴影诊断。若失败按 D28 停止。回滚范围为本批输出及本文新增记录。此批只覆盖固定机位，原版动态行为仍未验证。

### R-F5-UNITY-R15-20261221-01 · 固定机位离线比较完成

[比较报告](../Out/UnityParityR15-20261221-r01/comparison.json)使用 r15 六机位与存档 Unity 编辑模式 URP 参考，验证了导出关卡和原 Unity 场景文件哈希。默认画面 sRGB MAE 为 0.003649 至 0.004693，通道差超过 8 的像素占 0.37% 至 0.52%。[运行记录](../Out/UnityParityR15-20261221-r01/run.json)退出 0，报告 SHA-256 为 `0135436AB0851EB7FC43281D27BDC37E983C94DCE21346EDC080184CEEA143E4`。差异图同目录保存。

比较仅覆盖固定姿态与原 Unity 编辑模式画面。首关原版运行帧、动态行为与已停止的首关诊断仍待处理，F5 保持未签收。

### R-F5-EVIDENCE-20261221-01 · 归档补充

将上述 r15 两批回归与 Unity 固定机位比较的日志、采集图、参考图及运行脚本纳入同一 SHA-256 清单。清单和核对脚本写入 `Out/RenderingF5Evidence-20261221-r01/`，只读取现有产物，不执行回归。清单用于三方核查证据完整性。

[r15 固定场景证据清单](../Out/RenderingF5Evidence-20261221-r01/manifest.json)封存 87 项来源、脚本、日志、图像及运行库，清单 SHA-256 为 `6770FA3672B31D8AB937DC821174F15D5646E88E057C94FC6111D3133886354A`。`python -B Out/RenderingF5Evidence-20261221-r01/SealEvidence.py --check` 退出 0。此清单用于核对归档完整性。

## I-PREVIEW-20261221-r16 · 碰撞层预览登记

游戏侧已交还玩家碰撞层，三个测试场景的层覆盖静态核对无差异。集成侧冻结 1,856 项来源，生成 Out/release/LuoEngine-preview-20261221-r16。执行通用发布与包校验、异目录启动和第一关移动检查。保留 D28 停止项和正式目录。

## R-F5-R16-SOURCE-20261221-01 · 预览证据来源核对登记

集成已登记 r16 发布。只读比较 r15 与 r16 的冻结清单中渲染器、着色器、渲染封装、宿主桥接及固定场景输入，判断既有证据能否覆盖新来源。输出限于 `Out/RenderingF5Evidence-20261221-r16/`，新增脚本限于 `Tests/Rendering/Tools/`。比较不执行 GPU 测试，不将哈希一致视为完整画面签收。若清单缺失或未完成发布，保留待核对状态。回滚范围为新增脚本、输出和本文记录。

### R-F5-R16-SOURCE-20261221-01 · 来源核对完成

[清单比较](../Out/RenderingF5Evidence-20261221-r16/results.json)退出 0。r15 与 r16 的 48 项原生渲染输入、85 项托管渲染与宿主输入、3 个固定场景数据哈希一致。93 项游戏 C# 来源中 4 项变化，需复核场景宿主输出。原生合成回归的记录来源一致，运行环境与二进制仍应按实际发布记录核查。两份源清单 SHA-256 分别为 `68C92A4EA65B3EF1BC0E9379095C71B6135563C320D75AC687D9ACB71E8CF361` 与 `F455530FEDDD7FA0FA31FD2AEB9333338EE78E082A8275BF593EADB8B52F64AE`。

## R-F5-SCENE-R16-20261221-01 · 固定场景宿主回归登记

r16 游戏来源变化，使用 r16 冻结快照运行与 r15 相同的 Test_A/B/C 六机位宿主对照。仅写入 `Out/DeferredR16Scene-20261221-r01/`，验证源清单哈希与运行前后快照。参考图和阈值沿用既有场景基线。失败按 D28 登记停止。无需重新运行来源一致的原生合成回归。回滚范围为本批输出及本文新增记录。

### R-F5-SCENE-R16-20261221-01 · 离线原版比较登记

r16 六机位采集与宿主参考的比较已完成。继续使用已生成图像与存档 Unity URP 参考做离线比较，核对 r16 导出关卡和原场景哈希。输出限于 `Out/UnityParityR16-20261221-r01/`。阈值与 r15 相同，失败按 D28 停止。

### R-F5-SCENE-R16-20261221-01 · 验证与归档完成

[r16 固定场景批次](../Out/DeferredR16Scene-20261221-r01/run.json)的快照核对、构建、隐藏采集、来源核对和比较均退出 0。六机位与既有宿主参考最大 RGB 色值差均为 1，且[采集 PNG 哈希](../Out/RenderingF5Evidence-20261221-r16/image-hashes.json)与 r15 六机位逐项相同。[Unity 比较](../Out/UnityParityR16-20261221-r01/comparison.json)退出 0，sRGB MAE 为 0.003649 至 0.004693，超过 8 色值差的像素占 0.37% 至 0.52%。

[r16 证据清单](../Out/RenderingF5Evidence-20261221-r16/manifest.json)包含 67 项，SHA-256 为 `F92C8F819B7303DA406D859465EC9004503CC214A80FDA56ECE7B019CB0C8D09`。首次归档因脚本中预期哈希少一位而退出 1，修正后归档与 `--check` 均退出 0，记录见[尝试日志](../Out/RenderingF5Evidence-20261221-r16/seal-attempts.json)。r16 原生渲染输入与 r15 一致，沿用其合成测试来源证据。首关动态画面和先前停止的诊断仍未签收。

## R-FIRST-LEVEL-DEFERRED-R16-20261221-01 · 默认主路径核对登记

F5 仍需证明第一关默认主视图实际分配 GBuffer 并提交几何。新增独立测试宿主，在 r16 冻结快照上使用生产 GameSession 和 RendererBridge，保留关卡默认渲染配置，通过测试专用原生库读取主视图缓冲与提交统计，保存一帧。源码限于 `Tests/Rendering/FirstLevelDeferredHost/`，输出限于 `Out/FirstLevelDeferredR16-20261221-r01/`，不改生产接口。使用 r16 源清单 `F455530FEDDD7FA0FA31FD2AEB9333338EE78E082A8275BF593EADB8B52F64AE`，运行前后核对快照。此批只验证默认路径和几何，不重跑已停止的材质、阴影或截图诊断。失败即按 D28 登记停止。回滚限于新增测试、输出及本段。

### R-FIRST-LEVEL-DEFERRED-R16-20261221-01 · r01 失败与修正

[r01](../Out/FirstLevelDeferredR16-20261221-r01/run.json)配置、原生及托管构建退出 0，采集退出 -532462766。日志显示物理宿主加载不到 LuoNative.dll。已补做[失败后快照核对](../Out/FirstLevelDeferredR16-20261221-r01/snapshot-after-failure.log)，退出码见[诊断](../Out/FirstLevelDeferredR16-20261221-r01/failure-diagnostic.json)。

D28 允许同一任务在一次失败后修正重试。r02 仅将冻结快照的 LuoNative.dll 复制到测试宿主目录，重新执行同一检查。若再次失败停止本任务，保留两次记录。原生产来源和探针源码保持不变。

### R-FIRST-LEVEL-DEFERRED-R16-20261221-01 · D28 停止

[r02](../Out/FirstLevelDeferredR16-20261221-r02/run.json)的快照核对、原生和托管构建退出 0，采集退出 -532462766。[错误日志](../Out/FirstLevelDeferredR16-20261221-r02/capture.log)记录 `Unexpected main GBuffer`。探针已读取到主视图三个缓冲附件，随后宽高、采样数、提交数的组合断言失败。日志未保存各项值，无法判定哪项不符。失败后的[快照核对](../Out/FirstLevelDeferredR16-20261221-r02/snapshot-after-failure.log)通过。

r01 缺少运行库，r02 修正后仍失败。按 D28 停止本任务，不更换探针重试。两批均未生成可签收的首关画面。首关默认路径的来源与实际画面仍需后续独立决定处理方式。新增测试源码与失败日志保留，生产源码未改。

## R-F5-GRAPHICS-DEFAULTS-20261221-01 · 图形默认值来源核对

首关探针失败后，独立核对默认图形设置来源。高质量 URP 资产的 `m_MSAA` 为 1，默认渲染器索引 0 的 SSAO 功能处于关闭。原 Unity 的设置默认值从当前管线读取 MSAA，采样不超过 1 时保存 0。独立版 `GameSettings.MsaaSamples` 默认为 2，且 `MsaaPolicy` 将其映射到 2 个样本。用户已确认当前默认 SMAA、MSAA 为可选项，见[协调决策](COORDINATION.md)。

需游戏侧核对首关未保存设置时的抗锯齿默认与用户决定。保留 Test_A/B/C 的原版 FXAA 固定机位配置、显式用户设置和关卡覆盖。此为源码差异，r02 未记录组合断言的实际数值，无法确认失败由采样数引起。此核对不重跑已停止的首关探针。原版相机渲染器覆盖与运行时设置顺序仍待验证。

### R-F5-GRAPHICS-DEFAULTS-20261221-01 · 静态证据归档登记

将原 Unity 高质量管线、默认渲染器、首关天空设置及设置服务的默认值，与 r16 游戏图形默认源码做只读核对。记录来源哈希和字段，不执行 GPU，不修改游戏源码，不重试已停止的首关探针。输出限于 `Out/FirstLevelGraphicsDefaults-20261221-r01/`，新增脚本限于 `Tests/Rendering/Tools/`。回滚范围为新增脚本和输出。

[静态核对](../Out/FirstLevelGraphicsDefaults-20261221-r01/results.json)退出 0。原项目编辑器质量索引 2，所选高质量管线的默认渲染器索引 0、主光阴影图 4096 像素、SSAO 功能关闭，首关使用内置天空 10304，环境模式 0。r16 源码默认 MSAA 2×，显式抗锯齿模式为空。原版设置服务读取管线原始采样数，单样本归一为 0。原版平台默认质量与编辑器当前质量不同，运行时覆盖仍待核验。

[运行记录](../Out/FirstLevelGraphicsDefaults-20261221-r01/run.json)保存命令，结果 SHA-256 为 `8E495AE544D080D8587F8996CD1F1B6036988A2CAE3DC0044BEDC000F5AC7DC2`，脚本 SHA-256 为 `B53915771E4CE9D91ED5EB952846A44753DC02A957511BD67A24E2381AFD4902`。此项只核对序列化来源，首关 GBuffer 运行断言失败原因仍未确认。

## R-F5-DEFAULT-AA-BRIDGE-20261221-01 · 原生接线路径核对登记

游戏侧默认抗锯齿改动按 D28 停止验证。渲染侧只读核对现有桥接、枚举及原生 SMAA 映射，并与 r16 冻结来源比较哈希。此项不执行游戏测试或停止的首关探针，输出限于 `Out/GraphicsDefaultAA-RenderBridgeReview-20261221-r01/`。源码与生产配置保持原样。

### R-F5-DEFAULT-AA-BRIDGE-20261221-01 · 静态核对完成

[接线核对](../Out/GraphicsDefaultAA-RenderBridgeReview-20261221-r01/results.json)退出 0，五项渲染来源与 r16 一致。枚举 `Smaa=2` 经 `RendererBridge.Post`、`Renderer.SetAntialiasingMode` 传至原生 `smaaEnabled`，空间抗锯齿启用时按现有条件选择高精度 GBuffer。时域升频主视图保留其独立条件。

游戏侧已写入默认值修改，按 D28 停止定向测试注册。此核对仅证明源码接线存在，尚无该修改的构建、GPU 或发布通过证据。

### R-F5-R17-SOURCE-20261221-01 · 发布来源核对登记

r17 发布和异目录检查已通过。使用既有 CompareF5Snapshots.py 对 r16 图像验证来源与 r17 冻结清单进行只读比较，覆盖原生渲染、托管渲染接线、Test_A/B/C 场景文件和游戏代码变更数量。输出限于 Out/RenderingF5Evidence-20261221-r17/。此项不重跑已停止的首关探针，也不替代 r17 GPU 验证。

### R-F5-R17-SOURCE-20261221-01 · 来源比较完成

[来源比较](../Out/RenderingF5Evidence-20261221-r17/results.json)退出 0。48 项原生渲染、85 项托管渲染与接线、3 项固定场景数据、93 项游戏代码的记录哈希均与 r16 一致。r17 的 LuoNative.dll 和 LUO.Game.dll 与 r16 二进制哈希不同，运行结果尚未验证。

### R-F5-R17-FIXED-20261221-01 · 固定机位回归登记

使用 r17 冻结产物和已有 Test_A/B/C 六机位采集、校验及参考图比较流程，验证本次发布的实际二进制。仅写入 Out/DeferredR17Scene-20261221-r01/，前后校验快照。此项不执行已停止的首关探针。若失败，保留日志并遵循 D28。

### R-F5-UNITY-R17-20261221-01 · 离线比较登记

r17 六机位采集、构建与快照校验均退出 0。六张 PNG 与 r16 逐文件哈希相同。继续用 r17 关卡导出和已采集图像对存档 Unity 参考做离线比较，输出限于 Out/UnityParityR17-20261221-r01/，沿用阈值 8。首关动态画面仍未验证。

### R-F5-R17-FIXED-20261221-01 · r17 验证与归档完成

[r17 固定机位回归](../Out/DeferredR17Scene-20261221-r01/run.json)九步均退出 0，运行前后核对 1,861 项冻结来源。六机位与宿主基线最大 RGB 色值差为 1，且[六张 PNG](../Out/DeferredR17Scene-20261221-r01/r16-image-hashes.json)与 r16 字节一致。实际使用 r17 的 LuoNative.dll 和 LUO.Game.dll。

[r17 Unity 离线比较](../Out/UnityParityR17-20261221-r01/comparison.json)退出 0，sRGB MAE 为 0.003649 至 0.004693，超过 8 色值差的像素占 0.371% 至 0.517%。比较使用存档的 Unity 固定机位参考，未执行 Unity 游戏运行时。

[证据清单](../Out/RenderingF5Evidence-20261221-r17/manifest.json)覆盖 37 项，SHA-256 为 26D2A2A63C37AA75ACEEAB6DA8D47FE9C4DAA588F5DA1C1C1D11422343DCEB1D，回读校验通过。此次仅覆盖 Test_A/B/C 固定机位，首关动态画面和先前停止的探针仍未验证。默认抗锯齿的后续工作见游戏侧交接。

## R-F5-PRODUCTION-AA-R17-20261221-01 · 发布 DLL 抗锯齿登记

F5 的 FXAA/SMAA 高精度路径已有独立渲染器测试，r17 固定机位使用 FXAA。新增仅调用公共 ABI 的合成几何测试，直接链接 r17 冻结发布 DLL，检查关闭、FXAA、SMAA 的平面与斜边回读，以及模式切换。源码限于 Tests/Rendering/ProductionAntialiasing/，构建和输出限于 Out/ProductionAA-R17-20261221-r01/。不改生产文件，不重跑首关停止探针。运行前后核对冻结清单，失败按 D28 登记。

### R-F5-PRODUCTION-AA-R17-20261221-01 · 发布 DLL 验证完成

[GPU 回归](../Out/ProductionAA-R17-20261221-r01/run.json)的快照前后核对、配置、构建和 GPU 测试均退出 0。直接链接 r17 发布 DLL，通过公共 ABI 在 640 × 480 合成几何上验证平面保持、斜边滤波、模式切换与关闭后恢复。以任一 RGB 通道差超过 8 计数，FXAA 和 SMAA 各改变 1,240 像素，两者有 8 像素不同。

[PNG 回读验证](../Out/ProductionAA-R17-20261221-r01/png-verification.json)退出 0，六张预览的 RGB 与原 RGBA8 数据逐字节一致，原始 alpha 均为 255。[清单](../Out/ProductionAA-R17-20261221-r01/manifest.json)已回读校验 30 项，SHA-256 为 05F1403D1F60AF769C8E17788D1CA2055A487D20915D77510A2A49B0E6132295。

此批未直接读取 DLL 内部 GBuffer 格式。内部精度断言来自 [r15 原生测试](../Out/DeferredR15Parity-20261221-r01/native-test.log)，r17 相关源码与 r15 一致。首关动态画面与游戏侧默认抗锯齿修改仍需各自证据。

### R-F5-MATRIX-20261221-01 · 验收证据索引

[逐项证据与差异](Rendering-F5-Evidence.md)汇总材质、天空、间接光、SSAO、阴影、抗锯齿和固定机位的已验证范围。首关动态画面与停止项保持待验证。

## R-F5-PRODUCTION-DEFERRED-R17-20261221-01 · 发布 DLL 画面对照登记

使用 r17 冻结发布 DLL 和公共渲染扩展接口，在隐藏窗口绘制既有 Deferred 合成案例。与改动前归档的 480 × 360 参考比较，并检查天空方向、方向光阴影与 SSAO 响应。测试源码限于 Tests/Rendering/ProductionDeferred/，输出限于 Out/ProductionDeferred-R17-20261221-r01/。运行前后校验 r17 快照，生产文件不改。此批不重跑首关停止探针，失败按 D28 登记。

### R-F5-PRODUCTION-DEFERRED-R17-20261221-01 · 编译失败与修正登记

[r01](../Out/ProductionDeferred-R17-20261221-r01/run.json)快照核对和配置退出 0，编译退出 1。测试缺少 renderer_samples.h 中的采样能力声明，GPU 测试未运行。此前两次补丁预检因数组字面量上下文不匹配而拒绝写入，已改用唯一行匹配和原测试常量复制，记录见[修正日志](../Out/ProductionDeferred-R17-20261221-r01/edit-recovery.json)。

r02 仅补充缺失头文件后重试同一批测试，输出写入新目录。若再失败，保留日志并登记停止。

### R-F5-PRODUCTION-DEFERRED-R17-20261221-01 · 发布 DLL 对照通过

[r02 批次](../Out/ProductionDeferred-R17-20261221-r02/run.json)的六步均退出 0，直接调用 r17 发布 DLL，在主视图读取 480 × 360 RGBA8。与[归档的改动前参考](../Out/ProductionDeferred-R17-20261221-r02/png/comparison.json)比较 13 个案例，最大 RGB 色值差均为 1。天空旋转检查通过，方向光阴影与 SSAO 接触响应分别影响 2,262 和 8,419 像素，计数阈值见测试源码。

[证据清单](../Out/ProductionDeferred-R17-20261221-r02/manifest.json)覆盖 60 项，回读哈希通过，SHA-256 为 4062CB7ED9BD4C08AE9BC483640CE3B9CB007A96FF4C1ACEC26034BC052AF89B。r01 编译失败记录和补丁预检记录保留。测试使用合成场景，首关动态画面仍待验证。

## R-F5-R18-FIXED-20261221-01 · r18 来源与固定机位登记

r18 已发布，包含游戏侧运动控制、场景动作和默认抗锯齿修改。先比较 r17 与 r18 的渲染、固定场景和游戏来源，再用 r18 发布产物回读 Test_A/B/C 的六个固定机位。输出限于 Out/RenderingF5Evidence-20261221-r18/ 和 Out/DeferredR18Scene-20261221-r01/。保持作者指定 FXAA 的既有机位设置，核对快照前后哈希。此项不重跑停止的首关探针或游戏默认抗锯齿专用测试。

### R-F5-R18-FIXED-20261221-01 · 旧基线差异登记

[r01](../Out/DeferredR18Scene-20261221-r01/run.json)构建、采集和来源核对退出 0，旧宿主基线比较退出 1。Test_A 最大色值差 1，B/C 四张图最大色值差 55 至 91。失败后[快照复核](../Out/DeferredR18Scene-20261221-r01/snapshot-after-failure.log)退出 0。r18 的 B/C 实际采样为 1，r17 为 2，A 两版均为 2。该差异与默认 MSAA 修改相符，仍需对 Unity 参考核对画面差异。此批停止重跑旧基线。

下一步仅对现有 r18 图像与存档 Unity 参考做离线比较，记录结果供游戏侧判断默认设置影响。输出限于 Out/UnityParityR18-20261221-r01/，不修改游戏配置。

### R-F5-R18-UNITY-20261221-01 · Unity 离线比较完成

[r18 Unity 比较](../Out/UnityParityR18-20261221-r01/comparison.json)退出 0。A 两机位指标与 r17 一致。B/C 四机位的 sRGB MAE 均降低，超过 8 色值差的像素占比由约 0.37% 至 0.41% 降至约 0.04%。旧宿主基线按原阈值仍失败。r18 B/C 的单样本配置与用户决定的默认 MSAA 关闭一致，其他游戏改动的独立影响尚未隔离。

登记可复用的离线报告，核对两版参考图和候选图哈希，并逐机位记录采样、抗锯齿及 Unity 指标。此项只读取现有数据，不重跑已失败的捕获。

### R-F5-R18-FIXED-20261221-01 · 差异归档与交还

[r17 至 r18 来源比较](../Out/RenderingF5Evidence-20261221-r18/results.json)显示 48 项原生渲染、85 项托管渲染与接线、3 项固定场景数据一致，93 项游戏代码中 5 项变化。[r18 采集](../Out/DeferredR18Scene-20261221-r01/run.json)与来源核对通过，旧宿主基线比较退出 1。A 两机位最大差 1，B/C 四机位最大差 55 至 91。失败后快照核对退出 0。

[Unity 离线比较](../Out/UnityParityR18-20261221-r01/comparison.json)与[逐机位报告](../Out/UnityParityR18-20261221-r01/release-delta.json)核对了相同关卡、机位和 Unity 参考。B/C 的实际采样从 2 变为 1，FXAA 保持启用。四机位的 sRGB MAE 均降低，超过 8 色值差的像素占比由 0.371% 至 0.411% 降至 0.039% 至 0.042%。A 的指标不变。

默认 MSAA 变更与采样差异相符，其他游戏变更的独立影响未隔离。旧宿主基线保持原阈值和原失败记录。请游戏与集成侧按用户决定的默认设置评估旧基线的适用范围，保留 Unity 对照。停止的首关探针和默认设置专用测试未重跑。

[归档清单](../Out/RenderingF5Evidence-20261221-r18/manifest.json)回读 40 项通过，SHA-256 为 334EBEC4FE401AE8F3961FDDCCF5D05871EEF6E6C4AEF8D1A1A6AFA4B67E3ECA。

## R-F5-R18-CONTROLLED-SAMPLES-20261221-01 · 受控采样实验登记

为隔离 B/C 的采样变化，在独立生成的测试宿主中将 r18 场景采样固定为旧基线的 2×，记录覆盖前后值。使用 r18 冻结生产程序集和着色器，复用 r01 的采集原生库与参考文件。此实验检查其余变化对旧基线的影响。r18 默认画面保留现有失败和 Unity 比较，生产设置不变。输出限于 Out/DeferredR18ControlledSamples-20261221-r01/，运行前后核对快照。

### R-F5-R18-CONTROLLED-SAMPLES-20261221-01 · 受控实验完成

[受控批次](../Out/DeferredR18ControlledSamples-20261221-r01/run.json)七步均退出 0。测试宿主记录原采样 A=2、B/C=1，并统一覆盖为 2×。六张[受控 PNG](../Out/DeferredR18ControlledSamples-20261221-r01/r17-image-hashes.json)与 r17 字节一致。此实验将采样差异与其余游戏改动对固定机位的影响分开。

r18 默认配置的旧宿主基线比较仍为退出 1。默认画面的 [Unity 离线比较](../Out/UnityParityR18-20261221-r01/release-delta.json)显示 B/C 指标改善。测试覆盖只存在于生成的测试宿主，生产设置保持原样。[清单](../Out/DeferredR18ControlledSamples-20261221-r01/manifest.json)回读 29 项通过，SHA-256 为 81D63D165931201DDEFAAE813A64C10F565543F8F1B771FCCF22136D46CF126E。

## R-F5-FIRST-LEVEL-R18-20261221-01 · 首关主路径核验登记

旧 r16 探针将采样数固定断言为 1，且未记录组合断言各项值。源码中 r16 默认 MSAA 为 2×，因此该断言缺少正确配置依据。r16 两次失败及停止记录保留。

针对新的 r18 冻结产物建立独立核验，按实际渲染计划核对主 GBuffer 尺寸、采样数和过滤后提交数。分别使用发布 DLL 与同源码的带读数测试库渲染首关默认视图，保存图像与逐项读数并比较。仅使用隐藏窗口，不启动 Unity，不改生产设置。输出限于 Out/FirstLevelPathR18-20261221-r01/，运行前后核对快照。

### R-F5-FIRST-LEVEL-R18-20261221-01 · r01 编排失败与修正

[r01](../Out/FirstLevelPathR18-20261221-r01/run.json)快照核对、配置和两项构建退出 0。PowerShell 尝试写入只读 Host 变量时停止，采集未运行。失败后快照核对通过。r02 仅将脚本变量改为 auditProgram，在新目录重试，保留 r01 日志。

### R-F5-FIRST-LEVEL-R18-20261221-01 · 首关主路径核验完成

[r02](../Out/FirstLevelPathR18-20261221-r02/run.json)八步均退出 0。r18 默认首关主视图提交 9 个可见网格，读到 640 × 360、1 样本、全精度 GBuffer，方向光强度 1。生产 DLL 与同源码读数库的[RGBA 图像](../Out/FirstLevelPathR18-20261221-r02/comparison.json)逐字节一致。结果覆盖初始化后的一个静态帧。
 
[r01](../Out/FirstLevelPathR18-20261221-r01/run.json)因 PowerShell 只读变量名失败，修正后重试通过。[归档](../Out/FirstLevelPathR18-20261221-r02/manifest.json)回读 30 项，SHA-256 为 E70FBB5F0322CDACE2D1513778FE1CB3314EF04DACFE7907A01D40DFA61903D0。

### R-F5-FIRST-LEVEL-UNITY-R18-20261221-01 · 首关离线比较登记

使用 r18 冻结游戏程序集读取默认出生机位的完整位置、旋转和投影，与既有 Unity 编辑模式参考的 pose.json 核对。机位一致后，对 r02 的生产图与存档 Unity 图做离线比较并保存差异图。记录逐通道误差和超过 8 色值差的像素比例。此项不启动 Unity，不改变渲染配置。

### R-F5-FIRST-LEVEL-UNITY-R18-20261221-01 · r01 编译修正

[r01](../Out/FirstLevelUnityR18-20261221-r01/run.json)在机位工具编译时缺少 Luo.Engine 的 ISaveStore 引用。快照前后核对通过，未执行比较。补充 using 后在 r02 重试，保留失败记录。

### R-F5-FIRST-LEVEL-UNITY-R18-20261221-01 · 离线比较完成

[r02](../Out/FirstLevelUnityR18-20261221-r02/run.json)五步均退出 0。r18 出生机位的位置、旋转、投影与[存档 Unity 机位](../Out/FirstLevelReference-20261220-r05/pose.json)误差均为 0。[画面比较](../Out/FirstLevelUnityR18-20261221-r02/comparison/comparison.json)的 sRGB MAE 为 0.008607，RGB 色值平均绝对差为 2.037 / 2.127 / 2.420，超过 8 的像素为 15,758，占 6.839%。[差异图](../Out/FirstLevelUnityR18-20261221-r02/comparison/difference-x4.png)放大 4 倍。

参考来自 Unity 编辑模式单相机请求，运行时脚本未执行。r18 使用默认 SMAA，历史 Unity 参考的运行时行为未验证。首关画面仍有明显表面差异，F5 尚未签收。[归档](../Out/FirstLevelUnityR18-20261221-r02/manifest.json)回读 21 项通过，SHA-256 为 77863D10D72EDC852408F777D91E77BE7FDC8542606362AF8B8915476F06C44E。

## R-F5-FIRST-LEVEL-RESIDUAL-R18-20261221-01 · 残差离线分析登记

将 r18 默认首帧与相同机位的 Unity 参考及历史静态表面转换帧比较。核对历史图哈希、机位和原指标，记录 8 × 6 区块的误差与超过 8、32 色值差的像素分布。仅处理现有图像，不执行已停止的材质和阴影探针，不修改生产文件。输出限于 Out/FirstLevelResidualR18-20261221-r01/。

### R-F5-FIRST-LEVEL-RESIDUAL-R18-20261221-01 · 离线分析完成

[残差报告](../Out/FirstLevelResidualR18-20261221-r01/residual.json)核对归档哈希、机位和历史指标，退出 0。r18 超过 8 色值差的 15,758 个像素中，15,240 个也出现在历史转换帧，占 96.7%。超过 32 的像素为 109，历史帧为 283。两张原生图的 RGB 平均绝对差为 0.137 色值。差异集中在画面左侧和中下部的若干区块，具体成因尚未确认。历史法线翻转虽然降低超过 8 的像素数，平均误差和超过 32 的像素数均上升，现阶段保留源切线方向。

## R-F5-FIRST-LEVEL-RELEASE-R19-20261221-01 · 发布包核对登记

使用 r19 发布包中的运行程序集、原生库、着色器和首关资源，在隐藏窗口捕获初始化静态帧。核对发布清单与所用文件哈希、冻结来源，比较 r18 原生帧和存档 Unity 参考。测试宿主使用 r19 冻结源码的渲染桥。输出限于新的独立批次，生产文件保持不变。

### R-F5-FIRST-LEVEL-RELEASE-R19-20261221-01 · 发布包核对完成

[r19 发布包首帧](../Out/FirstLevelReleaseR19-20261221-r01/run.json)构建、捕获及来源前后核对均退出 0。31 项发布输入哈希通过。r19 实际发布文件生成的 RGBA 与 r18 首帧逐字节相同，Unity 参考的 sRGB MAE 为 0.008607，超过 8 色值差的像素为 15,758。测试覆盖初始化单帧，未读取 r19 内部 GBuffer，动态运行仍待验证。

[来源比较](../Out/FirstLevelReleaseR19-20261221-r01/source-comparison.json)显示 r18 至 r19 的原生渲染 48 项、托管渲染与宿主 85 项、首关资源 8 项、固定场景数据 3 项均一致。游戏代码 94 项中有 7 项变化。固定机位的 r19 运行画面仍需独立核对。[归档](../Out/FirstLevelReleaseR19-20261221-r01/manifest.json)回读通过，SHA-256 为 D73AEB5E8236189E6DBBCA7ABB63623008A2D3B04A109A929529966F19A0EDEA。

## R-F5-FIXED-RELEASE-R19-20261221-01 · 固定机位核对登记

使用 r19 冻结场景与渲染桥、发布游戏程序集和物理原生库，配合同源码读数库捕获 A/B/C 各两个固定机位。核对 Unity 编辑模式参考、来源与图像哈希，并记录与 r18 固定机位的差异。读数库用于读取离屏目标，实际发布库的首关主路径证据见上一批。仅使用隐藏窗口，不改变生产源码。

### R-F5-FIXED-RELEASE-R19-20261221-01 · 固定机位完成

[r19 固定机位](../Out/FixedReleaseR19-20261221-r01/run.json)八步退出 0。六张图与 r18 默认图逐字节相同。对 Unity 编辑模式参考的 sRGB MAE 为 0.003486 至 0.004689，超过 8 色值差的像素占比为 0.039% 至 0.517%。运行使用 r19 发布游戏程序集、物理库及冻结渲染源码构建的读数库。旧宿主基线在 r18 的 B/C 四机位失败，原记录保留。

[归档](../Out/FixedReleaseR19-20261221-r01/manifest.json)回读 29 项通过，SHA-256 为 B71FA12D58B973E46B49929AFB99EA2889064FBC45B772FCCD19935EDA79D01F。

## R-F5-AA-RELEASE-R19-20261221-01 · 抗锯齿发布库登记

使用既有合成测试，链接 r19 冻结来源的导入库，运行时加载发布包原生库和着色器。核对关闭、FXAA、SMAA 的平面与边缘回读、模式切换及恢复。对照 r17 回读记录差异，保留原有高精度 GBuffer 独立测试的证据范围。

### R-F5-AA-RELEASE-R19-20261221-01 · 发布库核对完成

[r19 抗锯齿测试](../Out/ProductionAAR19-20261221-r01/run.json)五步退出 0。六张 RGBA 回读与 r17 相同。平面保持一致，FXAA 与 SMAA 各改变 1,240 个边缘像素，两者在 8 个像素上有超过 8 的通道差。无效模式拒绝、切换和关闭恢复均通过。测试直接加载 r19 发布原生库与着色器。

[归档](../Out/ProductionAAR19-20261221-r01/manifest.json)回读 15 项通过，SHA-256 为 687F5F3FD560B581C7174E2C05CFBC5696EA90CA2F962C1A20C11A4AE01642EF。高精度 GBuffer 内部读数来自此前独立测试，其渲染来源与 r19 一致。

## R-F5-DEFERRED-RELEASE-R19-20261221-01 · 发布库合成回归登记

用 r19 发布原生库和着色器运行既有 13 项 Deferred 合成案例，核对材质、天空、间接光、遮蔽和阴影响应，对照归档参考。测试限定合成图，首关实际发布帧和固定机位另有独立证据。

### R-F5-DEFERRED-RELEASE-R19-20261221-01 · 合成回归完成

[r19 发布库回归](../Out/ProductionDeferredR19-20261221-r01/run.json)构建、GPU 测试、参考比较和来源核对退出 0。13 项合成案例与归档参考的最大 RGB 色值差均为 1。[GPU 日志](../Out/ProductionDeferredR19-20261221-r01/gpu-test.log)记录阴影响应 2,262 像素、SSAO 响应 8,419 像素。

[全部 19 张回读的离线核对](../Out/ProductionDeferredR19-20261221-r01/all-readbacks.json)与 r17 逐字节一致。原 run.json 的 6 项附加图未在当时的 13 项比较表中找到，故其 sameAsR17 字段记为 false。离线核对验证了这 6 项的归档哈希，确认相同。脚本已修正缺项的记录方式。原始运行记录保留。

[归档](../Out/ProductionDeferredR19-20261221-r01/manifest.json)回读 33 项通过，SHA-256 为 57A109A6D9ADF7CEF8D0C4A13ECBA0F8A4179576BC108C3D0E9E634A350EA0EF。首关、固定机位、合成效果与抗锯齿的 r19 证据已齐，供集成侧按 F5 清单审阅。首关与 Unity 的表面差异和动态运行限制仍记录在案。

## R-F5-IMPORT-R19-20261221-01 · 静态材质导入核对

[导入审计](../Out/FirstLevelImportAudit-20261221-r01/report.json)对照 r19 发布首关、Unity 存档材质采样及 r05 转换贴图。九个静态对象的线性基础色、金属和粗糙度因子、光滑度、法线强度、16 个贴图引用及 UV 变换均未发现差异。贴图字节与发布清单及转换归档哈希一致。四项临时副本测试通过，覆盖正常输入、颜色变化、法线缺失和贴图字节变化。

此项核对未测量原始贴图采样或着色器计算，首关画面残差成因仍未确认。[归档](../Out/FirstLevelImportAudit-20261221-r01/manifest.json)回读 8 项通过，SHA-256 为 E5BE1A81A642DB58EEF8E5CE28A9396EE620ADA279CA9E0D2DE4EB759D4BF4B8。

## R-F5-RELEASE-R20-20261221-01 · 新发布核对登记

集成侧已生成 r20 发布包。使用其冻结来源与发布原生库复核首关、固定机位、抗锯齿和 Deferred 合成回归，对照已有 Unity 与历史图。记录 r19 至 r20 渲染与场景来源变化。仅写新测试输出，生产文件保持只读。

### R-F5-RELEASE-R20-20261221-01 · 发布核对完成

[r20 回归](../Out/RenderingReleaseR20-20261221-r01/run.json)四组均退出 0。[来源比较](../Out/RenderingReleaseR20-20261221-r01/source-comparison.json)中原生渲染 48 项、托管渲染与宿主 85 项、首关及固定场景资源 11 项均与 r19 一致。游戏代码 95 项中有 4 项变化。

[首关](../Out/RenderingReleaseR20-20261221-r01/first-level/run.json)实际发布库单帧与 r18 一致，Unity sRGB MAE 为 0.008607，超过 8 色值差的像素占 6.839%。[固定机位](../Out/RenderingReleaseR20-20261221-r01/fixed/run.json)六张图与 r18 一致。[抗锯齿](../Out/RenderingReleaseR20-20261221-r01/aa/run.json)六张及 [Deferred](../Out/RenderingReleaseR20-20261221-r01/deferred/all-readbacks.json) 19 张回读与 r17 一致。固定机位使用同源码构建的离屏读数库，其余测试使用发布原生库。

[归档](../Out/RenderingReleaseR20-20261221-r01/manifest.json)回读 112 项通过，SHA-256 为 41AC32FF35FA43AA0ADA8710519BCC46FB73DC09C2B94146FA567C9AC1F5CB6F。Unity 参考为编辑模式，动态顺序与静态表面残差成因仍未确认。

[r20 静态材质导入核对](../Out/FirstLevelImportAuditR20-20261221-r01/report.json)覆盖九个对象、16 个贴图引用，结果与 r19 逐项一致。此项未执行着色器采样。


## R-F5-RELEASE-R21-20261221-01 · 发布核对完成

[r21 四组回归](../Out/RenderingReleaseR21-20261221-r01/run.json)通过。原生渲染 48 项、托管渲染与宿主 85 项、场景资源 11 项均与 r20 一致。首关发布库静态帧和六固定机位与 r18 相同，抗锯齿六张及 Deferred 19 张回读与 r17 相同。首关 Unity 编辑模式参考 sRGB MAE 为 0.008607，15,758 个像素超过 8 色值差。动态顺序和表面残差成因尚未确认。

[静态材质审计](../Out/FirstLevelImportAuditR21-20261221-r01/report.json)九个对象、16 个贴图引用与 r20 一致。新增 [可指定发布版本的回归入口](../Tests/Rendering/ReleaseAudit/RunRelease.py)和[材质审计入口](../Tests/Rendering/FirstLevelImportAudit/AuditRelease.py)。[完整证据与边界](Rendering-F5-Evidence.md)已更新。


## R-F5-MAIN-VIEW-R21-20261221-01 · 发布主视图核对

[主视图回归](../Out/MainViewReleaseR21-20261221-r02/run.json)使用发布托管程序集和原生库，调用生产宿主桥接及帧捕获队列，在隐藏窗口 Present 前读取六个固定机位。[比较结果](../Out/MainViewReleaseR21-20261221-r02/comparison.json)与同源码离屏图的 RGB 最大色值差为 0 至 3，均无超过 8 色值差的像素。对 Unity 编辑模式参考的 sRGB MAE 为 0.003478 至 0.004689。动态顺序仍待验证。[可复用入口](../Tests/Rendering/MainViewReleaseAudit/Run.py)支持指定发布包与参考清单。


## R-F5-GRAPHICS-SETTINGS-R21-20261221-01 · 设置提交与发布渲染

[运行记录](../Out/GraphicsSettingsReleaseR21-20261221-r02/run.json)通过。使用发布程序集、原生库与生产桥接，直接调用游戏设置提交方法，依次切换阴影档位、50% 至 100% 比例、线性、FSR1、时域升频及 Off、FXAA、SMAA、TAA。每档捕获第 8 帧。计划值、内存保存和重新载入均通过。[结果](../Out/GraphicsSettingsReleaseR21-20261221-r02/capture/results.json)中恢复帧与初始帧的 RGB 一致。测试未覆盖菜单点击、磁盘保存或发布库内部尺寸读数。[测试入口](../Tests/Rendering/GraphicsSettingsReleaseAudit/Run.py)可指定冻结来源与发布包。


## R-F5-RELEASE-R22-20261221-01 · r22 交还

[r22 四组回归](../Out/RenderingReleaseR22-20261221-r01/run.json)通过，渲染与场景来源和 r21 一致。[主视图](../Out/MainViewReleaseR22-20261221-r01/comparison.json)六张与 r21 相同，离屏最大 RGB 差 0 至 3。[图形设置](../Out/GraphicsSettingsReleaseR22-20261221-r01/run.json)与[静态材质](../Out/FirstLevelImportAuditR22-20261221-r01/report.json)复验通过。首关动态顺序与表面残差成因仍待确认。证据和边界见[渲染证据页](Rendering-F5-Evidence.md)。


## R-TEMPORAL-CUT-R22-20261221-01 · 相机切换历史

[发布库首关测试](../Out/TemporalSceneReleaseR22-20261221-r02/run.json)通过。50% 时域升频下，切换首帧保留历史与显式重置有 991 个像素相差超过 8 色值。重置与全新历史在三个采样点一致。差异包含抖动序列变化。[接口交接](Rendering-Requests.md)记录现有重置接口及同关卡相机切换接线建议。


## R-F5-RELEASE-R23-20261221-01 · r23 交还

[r23 四组回归](../Out/RenderingReleaseR23-20261221-r01/run.json)通过。原生渲染 48 项、托管渲染与宿主 85 项、场景资源 11 项与 r22 一致。[主视图](../Out/MainViewReleaseR23-20261221-r01/comparison.json)和[图形设置画面](../Out/GraphicsSettingsReleaseR23-20261221-r01/capture/results.json)各六张与 r22 一致。[静态材质](../Out/FirstLevelImportAuditR23-20261221-r01/report.json)核对通过。相机跳变的时域历史接线已交接。


## R-F5-RELEASE-R24-20261221-01 · r24 交还

[r24 四组回归](../Out/RenderingReleaseR24-20261221-r01/run.json)通过。[主视图](../Out/MainViewReleaseR24-20261221-r01/comparison.json)与[图形设置](../Out/GraphicsSettingsReleaseR24-20261221-r01/capture/results.json)各六张与 r23 一致。[实际首关位置恢复联动](../Out/GameplayTemporalReleaseR24-20261221-r02/capture/results.json)确认游戏事件传至生产桥接，50% 时域恢复帧与全新历史相同。其他事件的 GPU 画面尚未逐一核对。


## R-F5-NAMED-R24-20261221-01 · 命名验收检查

[冻结回归](../Out/FrozenDeferredAuditR24-20261221-r01/run.json)中原生渲染测试、DeferredHost 合成比较通过。DeferredSceneHost 旧基线比较退出 1，A 两机位最大差为 1，B/C 四机位最大差为 55 至 91。差异范围已写入[渲染证据](Rendering-F5-Evidence.md)，请在演示指南保留此项。

## R-TEST1-VIDEO-R26-20261221-01 · 视频生命周期交还

[发布审计](../Out/Test1VideoReleaseR26-20261221-r02/run.json)通过。使用 r26 发布的 Test1 项目、游戏程序集、原生库与着色器，在 640 × 360 隐藏窗口经生产桥接回读 GPU 画面。实际视频帧与独立顺序解码的像素哈希逐项一致。七个目标覆盖启动、播放、暂停、恢复、循环前后及音频时钟降级。

[采样与画面差异](../Out/Test1VideoReleaseR26-20261221-r02/capture/results.json)记录暂停时材质时间保持 1 秒，视频从 1 秒推进至 1.5 秒。两张画面有 41,498 个像素的最大通道差超过 8。循环后目标为 0.014667 秒，呈现首帧。两轮关闭共完成两次音频停止和卸载，重新初始化创建了新视频资源。音频位置由测试时钟提供，未验证实际音频设备或 Unity 播放画面。

[可复用入口](../Tests/Rendering/Test1VideoReleaseAudit/README.md)与[归档](../Out/Test1VideoReleaseR26-20261221-r02/manifest.json)已更新。17 项回读通过，归档 SHA-256 为 9B0BD10062063F42B361A1CA83B49ADB723D8404297D11C7F45DE0143581B7BE。源码与包清单 SHA-256 分别为 3DD0FD48819395E41332FCED8B4829415DC12D8DCFF93B7BF524410AFB121414、7B63C5191F7B2237964B7F3098F2A04C87795E16F82496828D00B6E871C9A2A5。生产源码未修改。
## R-SCENE-SAMPLE-DIFFERENCE-R24-20261221-01 · 旧基线追踪

[离线差异分析](../Out/SceneImageDifferenceR24-20261221-r03/results.json)显示 r24 的 A 两张与此前宿主图一致。B/C 四张超过 8 色值差的像素为 1,710 至 1,838，差异主要沿几何边缘分布。B/C 出生机位有 1,818 个共同差异像素，其中 1,817 个有符号通道变化相差不超过 1。两个细节机位对应数量为 1,680 和 1,678。小范围平移采样以零平移误差最低。

[采样证据](../Out/SceneImageDifferenceR24-20261221-r03/sample-evidence.json)核对三份历史归档。r24 A 为 2×，B/C 为单样本；此前宿主三关均为 2×。r24 六图与 r18 默认图的 PNG 哈希一致。r18 仅在测试宿主强制 2× 后，六图与此前宿主图的 PNG 哈希一致。这些记录支持采样数导致旧基线差异的解释。r24 未重新执行强制采样实验，旧基线比较仍为失败。

[分析入口](../Tests/Rendering/SceneImageDifference/README.md)和[归档](../Out/SceneImageDifferenceR24-20261221-r03/manifest.json)已保存。9 项回读通过，归档 SHA-256 为 DC993A7F26143EB94B45D0BB46A683473173B7CF1F88170777C5F09770763AC9。生产源码未修改。
## R-TEST1-AUDIO-R26-20261221-01 · 真实设备时钟联动

[r26 发布审计](../Out/Test1AudioReleaseR26-20261221-r01/run.json)使用生产 `AudioSystem` 和真实源语音，测试包装器固定零音量。生产渲染桥接在 640 × 360 隐藏窗口绘制 Test1。暂停与恢复期间材质时间按预期冻结与继续，视频时间持续跟随音频相位。

[运行结果](../Out/Test1AudioReleaseR26-20261221-r01/capture/results.json)记录 456 帧、457 次音频位置查询，48,000 Hz、480,256 采样帧。循环前 339 次、循环后 3 次稳定区间采样通过，所选稳定采样最大视频滞后 0.040 秒。循环后 GPU 图见[回读](../Out/Test1AudioReleaseR26-20261221-r01/capture/after-loop.png)。未验证可听输出、扬声器延迟、可见窗口和 Unity 播放。

[测试入口](../Tests/Rendering/Test1AudioReleaseAudit/README.md)与[归档](../Out/Test1AudioReleaseR26-20261221-r01/manifest.json)已保存。11 项回读通过，归档 SHA-256 为 6D60C4A9065B91813B97599FF41D220898AE41066D79D79CCB8F686304F235B8。生产源码未修改。
## R-TEST1-STALL-R26-20261221-01 · 更新停顿恢复

[r26 停顿测试](../Out/Test1StallReleaseR26-20261221-r01/run.json)在真实零音量源语音继续播放时，跳过游戏更新和隐藏窗口渲染约 2 秒。恢复时更新间隔限制为 0.1 秒。音频实际推进 2.010 秒，视频目标立即跟随音频相位。

[采样结果](../Out/Test1StallReleaseR26-20261221-r01/capture/results.json)记录首个恢复桥接调用约 2.87 毫秒。首次采样视频落后 1.88 秒，约 1.03 秒后落后量进入 0.15 秒范围。该轮测量受机器调度影响。见[恢复画面](../Out/Test1StallReleaseR26-20261221-r01/capture/resumed.png)和[追赶画面](../Out/Test1StallReleaseR26-20261221-r01/capture/caught-up.png)。实际窗口失焦、最小化和可见显示延迟仍待核。

[测试入口](../Tests/Rendering/Test1StallReleaseAudit/README.md)和[归档](../Out/Test1StallReleaseR26-20261221-r01/manifest.json)已保存。12 项回读通过，归档 SHA-256 为 49FCE07015EF381A62CC09C7D9D543ED4BA45C0963A8FCF4C7CD3322267EF024。生产源码未修改。
## R-TEST1-RESIZE-R26-20261221-01 · 视频尺寸适配

[r26 发布包](../Out/Test1ResizeReleaseR26-20261221-r01/run.json)在隐藏窗口依次重设为 640 × 360、640 × 480、960 × 405、360 × 640，再恢复 640 × 360。固定 Test1 视频时间，比较水平适配和独立计算的显式矩形及 UV。五次 GPU 回读的 RGB 最大差均为 0。

[尺寸与布局数据](../Out/Test1ResizeReleaseR26-20261221-r01/capture/results.json)包含宽屏裁剪和较高视口的留白布局。此项使用静音系统，未比较 Unity 对应尺寸的运行画面。[测试入口](../Tests/Rendering/Test1ResizeReleaseAudit/README.md)与[归档](../Out/Test1ResizeReleaseR26-20261221-r01/manifest.json)已保存。20 项回读通过，归档 SHA-256 为 BF72F5BEF6C0D36C54F0A6DC4985455F41FD5CB97556F7E4F267F5A7DD581098。生产源码未修改。
## R-FIRSTLEVEL-TIMING-R27-20261221-01 · 耗时交还

[r27 首关测试](../Out/FirstLevelRenderTimingR27-20261221-r02/run.json)使用发布包、隐藏窗口、静音系统与固定相机旋转序列。每档预热 30 帧，测量 120 次桥接提交，VSync 关闭。输出为 720p 和 1080p，分别使用 100% 线性和 50% 时域升频。

[结果](../Out/FirstLevelRenderTimingR27-20261221-r02/capture/results.json)中，720p 两档的 CPU 提交中位数为 0.2474 和 0.1038 毫秒，1080p 为 0.5141 和 0.1224 毫秒。结果另含 P95、最大值、线程分配量和三次含回读耗时。CPU 提交包含 Present，GPU 可异步执行。回读含传输与同步。该测试未测 GPU 时间戳、可见窗口帧率或目标设备兼容性。

[测试入口](../Tests/Rendering/FirstLevelRenderTiming/README.md)和[归档](../Out/FirstLevelRenderTimingR27-20261221-r02/manifest.json)已保存。18 项回读通过，归档 SHA-256 为 0D369F88F1C75301067E11BE0AC50DB447D37C2E0FEFBA81F8DD1C1FCB5052EF。r01 因手工输入来源哈希错误在构建前停止，修正见[记录](../Out/FirstLevelRenderTiming-R27-20261221/correction.json)。生产源码未修改。
## R-FIRSTLEVEL-RESIDUAL-REGIONS-20261221-01 · 首关区域归因

[离线区域分析](../Out/FirstLevelResidualRegions-20261221-r02/results.json)核对 r24 首关帧、同机位 Unity 编辑模式参考、历史静态表面转换帧及统一材质对照。按最大 RGB 通道差超过 8 分组，组内横纵距离最多 2 像素。15,758 个差异像素分为 135 组。

前三组分别有 9,259、5,060、466 个像素，包围框为 (0,152)–(298,292)、(0,73)–(121,215)、(562,163)–(639,216)。第三组峰值为 103，含 64 个差值超过 32 的像素。当前差异中 15,240 个与历史静态表面对照重合，286 个与统一材质对照重合。

[重合图](../Out/FirstLevelResidualRegions-20261221-r02/overlap-mask.png)以红色标当前、绿色标统一材质、蓝色标历史残差。统一材质试验同时改变多项因素，且使用历史来源。区域重合支持优先检查前三处画面范围，尚不能确定具体物体、贴图或着色参数的成因。未运行已停止的 GBuffer 探针。

[分析入口](../Tests/Rendering/FirstLevelResidualRegions/README.md)与[归档](../Out/FirstLevelResidualRegions-20261221-r02/manifest.json)已保存。5 项回读通过，归档 SHA-256 为 5261448F2B0811A9A3EF07290C2F346A681E8350DE9AB700D56764556F3C18E8。生产源码未修改。

## R-TEST1-AUDIO-R29-20261221-01 · 模块加载变更回归

[r29 发布包回归](../Out/Test1AudioReleaseR29-20261221-r01/run.json)使用项目本地模块优先的加载器，实际打开 Test1、初始化游戏模块、播放零音量源语音并经生产 GPU 桥接渲染。冻结来源 SHA-256 为 6AEE8F77B30768CD53CDBD13DC52027F22A52A0D27D00449EC8CB35F99943419，包清单 SHA-256 为 A7D6E31D11BBA3DCEA8D67F1E97FB636957325DAEB6B7285AEEA9166D27C344B。来源前后复核、构建和采集退出码均为 0，584 个包文件核验通过。

[采样结果](../Out/Test1AudioReleaseR29-20261221-r01/capture/results.json)共 460 帧、461 次音频查询，循环前后稳定采样分别为 342 和 3 次，稳定区间最大视频落后量 0.04 秒。该项使用隐藏窗口与零音量，未验证实际可听输出、显示延迟或 Unity 播放画面。测试命令与退出码见[运行记录](../Out/Test1AudioReleaseR29-20261221-r01/run.json)，[归档](../Out/Test1AudioReleaseR29-20261221-r01/manifest.json)共 11 项，SHA-256 为 2DC64B4FCC48B25E0262F352D1591F819C6F0EB6BBBF371BAE57AB1E7A5AEB20。生产源码未修改。


## R-TEMPORAL-RESIZE-20261221-01 · 同尺寸调用修复

[r29 基线](../Out/TemporalResizeReleaseR29-20261221-r01/capture/results.json)在尺寸和比例改变后与新建渲染器三帧 RGB 一致。无变化组失败，首帧与连续历史相比最大差 114，991 个像素超过 8。调用链中 r29 宿主直接转发 Resize，托管封装在原生无变化返回后仍清空 temporalLevels，下一帧重置历史。

[修复](../Engine/Managed/Luo.Rendering/Renderer.cs)在检查线程与释放状态后，对相同宽高提前返回。来源前后 SHA-256 及回滚副本见[登记](../Out/TemporalResizeFix-20261221-r01/registration.json)。源文件由 A146EC1B32F65617A091B6C5CA41986508770572990598FDE4B85B253ABDEAD5 更新为 6AC2403DE7CF2DDA7CED53CC4CCBD2C5E6B9134137F5F55E17A06C619B6511D1。

[候选复测](../Out/TemporalResizeCandidateR29-20261221-r02/run.json)以 r29 冻结包为基础，只覆盖 Renderer.cs 编译托管渲染程序集。四组的三帧均与各自对照 RGB 相同。无变化组保留历史，与全新历史首帧相差 991 个显著像素。构建、采集与来源复核均返回 0。该结果使用隐藏窗口，未验证可见窗口的缩放观感。r29 发布包仍为旧版本。后续发布需纳入本次源码。

[测试入口](../Tests/Rendering/TemporalResizeReleaseAudit/README.md)和[证据清单](../Out/TemporalResizeEvidence-20261221-r01/manifest.json)共 37 项，清单 SHA-256 为 499E51BEE4874C0247FF08927CD185B187CDE235768BE765711BBDE3381DF063。


## R-TEMPORAL-RESIZE-R30-20261221-01 · 发布包复核

[r30 发布包](../Out/TemporalResizeReleaseR30-20261221-r01/run.json)已包含同尺寸修复。四组测试均通过，交换链尺寸改变、比例升降后与新建历史三帧 RGB 完全一致。无变化调用保留历史，首帧与新建历史最大差 114，991 个像素超过 8。构建、采集与来源前后复核均返回 0，584 个包文件哈希通过。

[结果](../Out/TemporalResizeReleaseR30-20261221-r01/capture/results.json)使用隐藏窗口，未核对可见窗口缩放观感。来源 SHA-256 为 3CF577BE23BD827BFD892E41817299FECE0F69ECDBD5999A09444E5170C7F739，包清单 SHA-256 为 8689A49671712922882B391C1AB2388657C7E93431EAAA5137342A9D97EE30D6。[归档](../Out/TemporalResizeReleaseR30-20261221-r01/manifest.json)共 18 项，SHA-256 为 C1C109BE71FAA410299F1772716415C90113F802A0C22B7E490E869608B3ABC6。


## R-TEMPORAL-RESIZE-R31-20261221-01 · 发布复核

[r31 时域尺寸回归](../Out/TemporalResizeReleaseR31-20261221-r01/run.json)通过。尺寸改变、比例升降及无变化四组各三帧与对照 RGB 一致。来源和 584 个包文件复核通过，构建与采集退出 0。来源 SHA-256 为 7A2BBE7CCDC15CCEBEE18D09996690A3FE02964EE8D8EB3C61B5583FAC59D118，包清单为 4DB79ACFA7A55A9F3CE95EAC3E835111E49E1067F60F71FA3FF1FF94B2CB5D4B。该项直接使用渲染桥接和隐藏窗口，未验证显示预览超时的窗口事件。
[归档](../Out/TemporalResizeReleaseR31-20261221-r01/manifest.json)共 18 项，SHA-256 为 237F3A2F641208F6A66F49B9AEE00E2F8620B802973B81D6082B93336EA575C0。


## R-DISPLAY-TEMPORAL-R31-20261221-01 · 预览恢复 GPU 回归

[r31 私有桌面回归](../Out/DisplayTemporalReleaseR31-20261221-r02/run.json)使用生产 PlayerForm、宿主显示控制、首关和渲染桥接。先积累时域历史，再以相机切换对照确认历史生效，共 4581 个像素的最大 RGB 通道差超过 8。

窗口从 800 × 600 预览为 640 × 400 后，实际视口 GPU 画面与显式重置历史画面逐字节一致。隐藏窗口等待宿主期限后，原配置与视口恢复，恢复帧再次与重置对照一致。19 项检查通过。该项直接调用宿主期限服务，游戏确认逻辑另有独立测试。私有桌面未切换用户显示模式，物理焦点与可见观感仍待验证。

来源 SHA-256 为 7A2BBE7CCDC15CCEBEE18D09996690A3FE02964EE8D8EB3C61B5583FAC59D118，包清单为 4DB79ACFA7A55A9F3CE95EAC3E835111E49E1067F60F71FA3FF1FF94B2CB5D4B。584 个包文件及来源前后复核通过，构建和采集退出 0。[测试入口](../Tests/Rendering/DisplayTemporalReleaseAudit/README.md)与[归档](../Out/DisplayTemporalReleaseR31-20261221-r02/manifest.json)已保存，清单 SHA-256 为 1E92EE5F967954B1603EDAE0F3FFED4357F4BA5CF9110AD9AAFDAEC408D96820。


## R-F5-RELEASE-R31-20261221-01 · 发布复核

[r31 四组回归](../Out/RenderingReleaseR31-20261221-r01/run.json)全部通过。首关发布库 RGBA 与 r18 一致，Unity 编辑模式参考的 sRGB MAE 为 0.008607，15,758 个像素超过 8 色值差，峰值 103。六固定机位与 r18 一致，六张抗锯齿与 r17 一致，19 张 Deferred 回读逐字节匹配封存的 r17 数据。

[来源比较](../Out/RenderingReleaseR31-20261221-r01/source-comparison.json)中原生渲染 48 项未变，托管渲染与宿主 85 项中 1 项为显示契约变更。固定机位使用同源码离屏读数库，首关、抗锯齿与 Deferred 使用发布原生库。旧宿主基线失败仍以 r24 实测记录为准，r31 未重新执行该比较。

Deferred 摘要中六项的 `sameAsR17` 为空，完整 19 项比较见[逐项结果](../Out/RenderingReleaseR31-20261221-r01/deferred/all-readbacks.json)。[封存修订](../Out/RenderingReleaseR31-20261221-r01/seal-correction.json)记录了首次封存断言的误判与修正。

[归档](../Out/RenderingReleaseR31-20261221-r01/manifest.json)共 114 项，SHA-256 为 69F08BD8FCEBB8CC6D84D67F8832E8682A2E79F1FC3CEDADEDC336F540F54D50。来源 SHA-256 为 7A2BBE7CCDC15CCEBEE18D09996690A3FE02964EE8D8EB3C61B5583FAC59D118，包清单为 4DB79ACFA7A55A9F3CE95EAC3E835111E49E1067F60F71FA3FF1FF94B2CB5D4B。


## R-F5-EVIDENCE-VERIFY-R31-20261221-01 · 独立证据校验

现有发布汇总会记录部分历史哈希差异，退出码不一定反映该差异。新增[离线校验器](../Tests/Rendering/ReleaseAudit/VerifyEvidence.py)，核对两批已封存画面的哈希、集合与发布检查状态。默认报告变化。显式使用 `--require-identical` 时，画面变化返回非零。该选项适合预期渲染画面不变的批次。

[r31 对 r24 校验](../Out/RenderingEvidenceVerificationR31-20261221-01/result.json)覆盖首关 1 张、固定机位 6 张、抗锯齿 6 张及 Deferred 19 张，32 张全部一致。4 项单测通过，包含已封存变化、清单不一致和缺失画面。该检查未验证动态画面或 Unity 运行时。

[归档](../Out/RenderingEvidenceVerificationR31-20261221-01/manifest.json)共 6 项，SHA-256 为 95DB29F08497B344EDAB25370A462E8BF034CFC55DD9BD79CB81D3F7E06FDC2B。生产源码与历史审计脚本未修改。


## R-LEVEL-TRANSITION-TEMPORAL-R31-20261221-01 · 关卡切换探针停止

发布包 r31 的实际游戏会话先积累历史，再切换 Test_A、Test_B 和首关。r01、r02 均在 Test_B 首帧逐字节比较处退出 1。按 D28 停止，首关返回未到达。构建、来源前后和 584 个包文件核对通过。

[r02 离线比较](../Out/LevelTransitionTemporalOfflineR31-20261221-01/reproduced.json)中实际与全新、显式重置与全新的最大通道差均为 3，超过 8 的像素均为 0。探针没有控制抖动相位。冻结源码的测试关卡启用抖动，原生计数器随绘制递增，时域重置不会清除该计数器。此机制与小幅差异相符，尚未通过控制实验确认唯一原因，不能据此判定历史污染。

[源码核对](../Out/LevelTransitionTemporalOfflineR31-20261221-01/source-analysis.json)和[完整归档](../Out/LevelTransitionTemporalOfflineR31-20261221-01/manifest.json)已保存，清单 SHA-256 为 841C38EC48F38D6FBC504F8F25599BCCB79FA657F7A3D443C9488A0A262B1A35。r01 初始探针源码未单独冻结。生产源码未修改。

## R-RENDERING-R32-20261221-01 · 发布渲染与显示复核

[r32 F5 回归](../Out/RenderingReleaseR32-20261221-r01/run.json)首关、固定机位、抗锯齿、Deferred 均退出 0。与 r31 的 32 张封存画面[严格比较](../Out/RenderingReleaseR32-20261221-r01/evidence-vs-r31.json)全部一致。首关 Unity 编辑参考的 sRGB MAE 为 0.008607，15,758 个像素超过 8，最大通道差 103。固定机位采用同源码离屏库，其余三组使用发布原生库。

[源码比较](../Out/RenderingReleaseR32-20261221-r01/source-comparison.json)的渲染与场景输入无变化。集成侧变更的三个启动宿主文件见 I-PREVIEW-R32-20261221-01。584 个发布文件哈希及来源前后核对通过。[F5 归档](../Out/RenderingReleaseR32-20261221-r01/manifest.json)共 115 项，SHA-256 为 E52B6FC7C31A0DB43E567E31F2D3F4C7292258559571C835E925EC93750AC6F6。

[r32 私有桌面显示回归](../Out/DisplayTemporalReleaseR32-20261221-r01/run.json)19 项通过，历史阳性对照为 4,581 个显著像素。预览与期限恢复后的实际帧均与显式重置历史对照一致，两个 PNG 与 r31 一致。该项直接调用宿主期限服务，未切换用户显示模式，物理焦点与可见观感待验证。[显示归档](../Out/DisplayTemporalReleaseR32-20261221-r01/manifest.json)共 13 项，SHA-256 为 B9DD44107694A9C69ED9BB65EA5128122107D3BB7EED6DEA16B21F07C5BA296A。

## R-FIRSTLEVEL-SURFACE-ATTRIBUTION-R32-20261221-01 · 首关表面投影

使用 r32 发布场景、相机参考与封存画面，在 CPU 按像素中心投影七个立方体、两个平面。五项几何单测与重复计算均通过，结果与首次完整离线计算逐字节一致。脚本核对来源、发布清单、参考图与画面哈希。

[表面优先级](../Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01/priorities.json)中，Cube (4) 估算覆盖 9,673 个超过 8 色值差的像素，Cube (1) 为 5,100 个，合计约占 15,758 个差异像素的 93.75%。两者的对象边界邻域分别为 382 和 132 个。Plane (1) 为 803 个，包含峰值 103。边界按 3 × 3 邻域内的投影对象序号变化定义。

[导入审计](../Out/FirstLevelImportAuditR24-20261221-r01/report.json)的关卡哈希与 r32 相同。该审计已核对静态材质因子及贴图引用。投影采用理想几何，边缘、遮挡、阴影、纹理过滤与后处理可能影响归属。结果可缩小表面核对范围，差异成因仍待验证。

[投影图与统计](../Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01/analysis/results.json)及[归档](../Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01/manifest.json)已保存。13 项清单 SHA-256 为 77E518DB868E41C2E89F5AF308E012E03E02954CE70FCE48F620B004806AC7A6。命令与退出码见[运行记录](../Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01/run.json)。生产源码未修改，未运行 GPU 或 Unity。

## R-FIRSTLEVEL-NORMAL-FACES-R32-20261221-01 · 历史法线变体分面分析

[离线分面结果](../Out/FirstLevelNormalEvidenceR32-20261221-01/face-summary.json)使用历史 r05 全场景法线变体与 Unity 编辑参考。按理想几何估算，Cube (4) 局部 −X 面有 26,127 个像素。转换基线超过 8 色值差的为 9,085 个，flip-normal 为 230 个。该面超过 32 的像素由 23 增至 40。Cube (1) 的 −X 面也由 1,854 降至 687 个。Cube (1) 的 −Z 面在 flip-normal 下平均 RGB 绝对差由 6.24 增至 11.12，超过 32 的像素由 2 增至 643。

当前历史测试代码中 flip-normal 翻转 Y。原批次未单独冻结测试宿主源码。各变体同时影响所有带法线贴图的表面。面标签与边缘采用 CPU 估算。结果提示需核对局部面、切线和采样，尚不能确认逐面翻转的正确性。保留生产法线方向。

[源码比较](../Out/FirstLevelNormalEvidenceR32-20261221-01/source-comparison.json)显示历史与 r32 的 Lit、原生渲染和内置几何源码一致，托管 Renderer.cs 仅有同尺寸缩放保护变化。三项单测和两组重复计算退出 0。[归档](../Out/FirstLevelNormalEvidenceR32-20261221-01/manifest.json) SHA-256 为 D06A171907AB604F771EA8F6500859EF44805280C3EB74F5FE7001FDCD8EE741。生产源码未修改，未启动 GPU 或 Unity。

## R-FIRSTLEVEL-NORMAL-GRAPH-R32-20261221-01 · 法线图源码核对

[锁定材质图核对](../Out/FirstLevelNormalGraphEvidenceR32-20261221-01/report.json)确认 NormalTS 使用 _BumpScale 乘 _BumpMap 采样，再进入 Normal Unpack。Unity 节点调用 UnpackNormal，Core 函数按平台宏选择分支。Luo 转换工具显式调用 RGorAG 并翻转 Y，生产 Lit 从 RGB 解码法线。

[源码审计复跑](../Out/FirstLevelNormalGraphEvidenceR32-20261221-01/run.json)退出 0，报告逐字节一致。源码检查无法确认实际运行时纹理编码或分面残差成因。[归档](../Out/FirstLevelNormalGraphEvidenceR32-20261221-01/manifest.json) SHA-256 为 510B4E79944CF68433AE0C86FDF6418C3CEE2625B0AF81245B20FF6EF1BE7497。原 Unity 工程与生产源码均未修改。

## R-OUT-OF-WORLD-TEMPORAL-PREP-20261221-01 · 越界返回 GPU 探针准备

[探针](../Tests/Rendering/OutOfWorldTemporalReleaseAudit/README.md)通过实际游戏会话设置越界位置，下一固定更新由游戏执行返回。计划核对历史版本仅递增一次、返回首帧与全新历史的 RGB 回读。独立相机切换对照确认时域历史生效。测试关闭抖动以控制相位。

[准备记录](../Out/OutOfWorldTemporalPreparation-20261221-01/registration.json)使用 r32 冻结来源构建，来源前后核对及构建退出 0，零警告。r32 尚未包含游戏侧修复，GPU 测试尚未运行。待 r33 发布且来源冻结后核对该事件与包哈希，再执行一次定向回归。生产源码未修改。

## R-RENDERING-R33-20261221-01 · 发布画面与越界历史复核

[r33 F5](../Out/RenderingReleaseR33-20261221-r01/run.json)首关、固定机位、抗锯齿、Deferred 四组退出 0。与 r32 的 [32 张封存画面](../Out/RenderingReleaseR33-20261221-r01/evidence-vs-r32.json)严格比较全部一致。首关 Unity 编辑参考 sRGB MAE 为 0.008607，15,758 个像素超过 8 色值差，最大通道差 103。

[来源比较](../Out/RenderingReleaseR33-20261221-r01/source-comparison.json)中原生渲染 48 项和场景资源 11 项无变化。托管渲染与宿主筛选集的音频契约变更 1 项。固定机位使用同源码离屏库，其余三组使用发布原生库。584 个包文件及来源前后复核通过。[F5 归档](../Out/RenderingReleaseR33-20261221-r01/manifest.json)共 115 项，SHA-256 为 34001ED8F5F7481828C6ECF043A4210FDE4102A24A4E67F7C7AD4272AEDDE592。

[越界返回 GPU 回归](../Out/OutOfWorldTemporalReleaseR33-20261221-r01/capture/results.json)通过。首关移动后设置越界位置，下一固定更新返回并使历史版本由 0 增至 1，随后 tick 保持版本。50% 时域升频、关闭抖动时，返回首帧与全新历史 RGB 完全一致。独立切换正对照有 924 个像素差超过 8，峰值 117。测试使用隐藏窗口，未验证 Unity 运行画面或可见观感。

[越界归档](../Out/OutOfWorldTemporalReleaseR33-20261221-r01/manifest.json)共 12 项，SHA-256 为 E4144D899D67D24FE2BB4996C50776B37ADF9DBD40AE4CD44BDB0B3BAA1451A1。渲染侧交还测试与文档，生产源码未修改。

## R-TEMPORAL-R33-20261221-01 · 显示与位置恢复补充

[r33 显示预览](../Out/DisplayTemporalReleaseR33-20261221-r01/capture/checks.json)在私有桌面通过 19 项，历史正对照为 4,581 个显著像素。预览与期限恢复的两张实际 PNG 与 r31 一致。物理焦点与可见观感仍待验证。

[r33 位置恢复](../Out/GameplayTemporalReleaseR33-20261221-r01/capture/results.json)移动 0.662859 米后恢复，历史版本由 0 增至 1。失败恢复和连续移动保持版本，恢复帧与全新历史 RGB 完全一致。两项使用发布库与隐藏窗口，来源前后和 584 个包文件复核通过。

[显示归档](../Out/DisplayTemporalReleaseR33-20261221-r01/manifest.json)共 13 项，SHA-256 为 9BB328BA52CB83ACD88E6BF9891AC725537146A35AC48FE0520AAC8CA711F8B0。[位置恢复归档](../Out/GameplayTemporalReleaseR33-20261221-r01/manifest.json)共 12 项，SHA-256 为 CD1BB47E42D50EB48F9AEB7D071C2C97031CDA9CA3FD09705280435F47B0C854。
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


## R-TEMPORAL-VIEW-ISOLATION-20261221-01 · 时域视图隔离

主画面渲染比例和交换链尺寸变化曾清除所有原生时域历史，托管 Resize 也清除所有视图的记录。现仅使主视图历史失效，独立尺寸的离屏历史继续保留。修改位于 Engine/Native/src/renderer.cpp 和 Engine/Managed/Luo.Rendering/Renderer.cs。

原生测试分别复现比例变化和窗口调整导致的离屏历史丢失。修复后 [GPU 回归](../Out/TemporalTargetIsolation-20261221-01/native-after.log)通过。托管测试在原生修复后仍复现 Resize 导致的重置，修复后 [像素结果](../Out/TemporalTargetIsolation-20261221-01/managed-after.json)中比例变化和窗口调整均与连续参考一致，显式重置改变 118 个像素。[来源哈希与范围](../Out/TemporalTargetIsolation-20261221-01/run.json)已记录。

测试使用合成视图和隐藏窗口。r42 尚未包含本次修改，请集成下次冻结纳入两个渲染文件。真实场景动态时序和可见窗口仍待验证。

生产 LuoNative Release 构建及[生产库托管回归](../Out/TemporalTargetIsolation-20261221-01/production-managed.json)也已通过，像素结果与测试库一致。[运行记录](../Out/TemporalTargetIsolation-20261221-01/run.json)已纳入生产库哈希。

## R-TEMPORAL-VIEW-ISOLATION-R43-20261221-01 · 发布复核

r43 冻结源码已包含原生和托管修复。[发布包回归](../Out/TemporalViewIsolationR43-20261221-01/result-verified.json)使用包内原生库、托管程序集和着色器。主比例变化和窗口调整后，离屏第五帧均与连续参考一致，显式重置改变 118 个像素。

[来源核对](../Out/TemporalViewIsolationR43-20261221-01/audit-verified.json)验证相关文件哈希及测试实际加载的库和着色器。混用原生库哈希的负例被拒绝。测试工具在冻结后更新，未纳入 r43 源码快照。真实场景动态时序仍待验证。

## R-R43-AA-DEFERRED-20261221-01 · 发布图形回归

[r43 GPU 回归](../Out/ReleaseR43Graphics-20261221-01/run.json)使用发布包原生库和着色器。抗锯齿 6 张、Deferred 19 张合成回读均与 r42 逐字节一致。AA 边缘测试中 FXAA、SMAA 各改变 1,240 个像素，Deferred 阴影和 SSAO 均有有效响应。测试程序使用当前工作区源码，未纳入 r43 冻结快照。

此项不覆盖真实关卡动态时序。时域视图隔离的发布验证另见 [r43 专项](../Out/TemporalViewIsolationR43-20261221-01/audit-verified.json)。

## R-SKY-TEMPORAL-REPROJECTION-20261221-01 · 天空时域重投影

原时域着色器将远平面上的世界点投回上一帧，导致相机平移影响无限远天空。现按世界方向重投影，保留相机旋转和亚像素抖动。正交投影无法得到有效透视方向时直接使用当前颜色。改动仅涉及 Engine/Shaders/Temporal.hlsl。

[发布库专项](../Out/TemporalSkyReleaseR43-20261221-01/audit.json)使用 r43 原生与托管库，基线复现平移误差。旋转和平移组合的 TAA 平均 RGB 字节差由 0.5111 降至 0.000734，时域升频由 1.1403 降至 0.001289，候选最大通道差均为 1。候选只替换 Temporal.hlsl，发布包保持不变。

[原生回归](../Out/TemporalSkyParity-20261221-01/regression-upscale.log)也通过。测试使用合成天空，尚未验证真实关卡动态画面。请集成下次冻结纳入着色器与渲染测试，候选着色器 SHA-256 为 E5B3D86AC77A7382375158408D92085A36441CEC0DBA2D59D303515A8FEFA5C8。

## R-SKY-SETTINGS-HISTORY-20261221-01 · 天空设置变化

天空纹理、旋转、曝光或色调变化后，旧背景历史会造成残影。原生层为天空设置记录版本，每个视图在下一帧拒绝旧天空历史，几何运动历史继续保留。相同设置不更新版本。禁用天空和销毁天空纹理也会更新版本。

[发布基线与生产候选](../Out/TemporalSkySettingsAuditR43-20261221-01/audit.json)对照中，天空旋转后 TAA 平均 RGB 字节差从 2.3235 降至 0，时域升频从 4.6079 降至 0。重复设置与连续渲染一致。[原生回归](../Out/TemporalSkyParity-20261221-01/final.log)还验证了各视图独立失效、前景运动历史保留、禁用和销毁纹理。

测试使用 r43 托管程序集，候选原生库由当前生产目标构建。脚本核对 1,332 个相关冻结来源，生产来源变化仅为 Engine/Native/src/renderer.cpp 和 Engine/Shaders/Temporal.hlsl。r43 发布包尚未包含这两处改动，请下次冻结纳入并复跑专项。真实关卡动态时序仍待验证。

## R-SKY-R44-FREEZE-20261221-01 · 冻结来源核对

[r44 冻结来源](../Out/TemporalSkyR44Freeze-20261221-01.json)中的原生渲染、Temporal.hlsl 和原生回归测试与当前工作区一致。天空曝光、色调和纹理替换的额外[原生回归](../Out/TemporalSkyParity-20261221-01/variants.log)通过。生产候选专项见 [r43 基线对照](../Out/TemporalSkySettingsAuditR43-20261221-01/audit.json)。

集成侧正在发布。r44 包内验证需等发布完成，冻结来源匹配不能证明发布运行成功。当前保持生产源码和冻结测试稳定。

## R-SKY-R44-RELEASE-20261221-01 · 天空发布验证

[r44 发布包专项](../Out/TemporalSkyR44-20261221-01/audit.json)通过。包内原生库、托管程序集和着色器哈希与清单一致，冻结的原生渲染、Temporal.hlsl 和原生测试与工作区一致。

合成天空旋转和平移的 TAA、时域升频平均 RGB 字节差分别为 0.000734、0.001289，最大通道差均为 1。天空设置变化与显式重置逐像素一致，重复设置保留历史。测试程序使用工作区源码编译。真实关卡动态时序仍待验证。

## R-R44-DEFERRED-FIX-20261221-01 · 无天空时域回归修复

r44 的四个差异像素来自无天空背景的时域重投影。使用 r44 原生库换回 r43 着色器，19 张 Deferred 回读恢复 r43。单独采集当前抖动画面确认四个位置均为背景色，r44 有一个残留前景色，r43 有三个。

现将无限远方向重投影限定在启用天空盒时。无天空场景保留原有路径。原生常量缓冲区传递天空状态，公共 ABI 未改变。[候选专项](../Out/TemporalSkyDeferredFix-20261221-01/audit.json)中 19 张 Deferred 回读与 r43 逐字节一致，原归档比较通过。天空平移、旋转、设置变化的生产库专项与原生回归也通过。

请集成下次冻结纳入 Engine/Native/src/renderer.cpp 和 Engine/Shaders/Temporal.hlsl。r44 发布包仍保留四像素差异，修复尚未进入发布包。真实关卡动态时序仍待验证。

## R-DEFERRED-EVIDENCE-VERIFY-20261221-01 · 候选证据核验

新增[核验入口](../Tests/Rendering/TemporalSkyDeferredAudit/README.md)，验证冻结来源、候选库哈希、19 张 Deferred 回读和天空两种时域模式。[独立核验](../Out/TemporalSkyDeferredFix-20261221-01/audit-verified-v2.json)通过，修改一张回读的[负例](../Out/TemporalSkyDeferredFix-20261221-01/verifier-negative.json)被拒绝。生产源码未新增改动。

## R-R45-DEFERRED-SKY-RELEASE-20261221-01 · 发布复核

[r45 发布专项](../Out/TemporalSkyR45-20261221-01/audit.json)通过。19 张 Deferred 回读与 r43 逐字节一致，归档参考比较通过。天空重投影与设置历史专项使用 r45 包内原生库、托管程序集和着色器，TAA 与升频均通过。

冻结的原生渲染、Temporal.hlsl 和原生测试与当前工作区一致。包清单及源码清单哈希、加载库与着色器哈希均已核对。真实关卡动态时序与 Unity 同输入画面对照仍待验证。

## R-R45-INDEPENDENT-VERIFY-20261221-01 · 发布证据独立复核

[复核入口](../Tests/Rendering/TemporalSkyDeferredAudit/README.md)新增 VerifyPublished.py。[r45 复核](../Out/TemporalSkyR45-20261221-01/audit-independent-v2.json)退出码 0，核对冻结来源与包清单、19 张 Deferred 原始回读、13 项归档比较及天空时域图像。天空设置历史检查使用已保存的专项结果。错误包清单哈希的[负例](../Out/TemporalSkyR45-20261221-01/verifier-negative.json)退出码 1，未生成输出。

源码清单 SHA-256 为 5C51AF20AD0343ACC0F4EEEAE0ABF79F29ADFB59580974B01CB2123CC8D8A426，包清单 SHA-256 为 7F5E9757018CBFCEC5888CDF197BAA8B6259BE3D3B9E27CC198E66E22CCA19CD。命令见复核入口。此批次仅新增证据核验和说明，生产源码保持冻结。真实关卡动态画面仍待 Unity 同输入对照。

## R-F5-NAMED-HOSTS-R45-20261221-01 · 命名宿主发布复核

[r45 命名宿主审计](../Out/DeferredHostR45-20261221-02/run.json)完成冻结来源前后校验、Release 构建与隐藏窗口采集。DeferredHost 的 13 个合成案例通过，最大 RGB 色值差为 1。实际运行命令、退出码与输入哈希保存在运行记录。

DeferredSceneHost 对 r45 已封存的六张固定机位执行旧宿主基线比较，退出 1。A 两张最大差为 1，超过 1 的像素为 0。B 出生、细节最大差为 91、55，超过 1 的像素为 3,594、4,713。C 对应为 90、55 和 3,589、4,694。六张指标与 r40 完全相同。旧基线失败继续保留，历史受控采样对照支持采样数差异的解释。

来源清单 SHA-256 为 5C51AF20AD0343ACC0F4EEEAE0ABF79F29ADFB59580974B01CB2123CC8D8A426，包清单 SHA-256 为 7F5E9757018CBFCEC5888CDF197BAA8B6259BE3D3B9E27CC198E66E22CCA19CD。命令见[复核说明](../Tests/Rendering/DeferredHost/README.md)。此批次只新增审计工具与记录，生产源码未改。真实 Unity 动态画面对照仍待验证。

## R-NATIVE-F5-R45-20261221-01 · 原生验收

[冻结来源原生回归](../Out/NativeF5R45-20261221-01/run.json)构建、GPU 测试、13 项合成比较和来源复核通过。旧六机位基线比较退出 1，B/C 四张差异与此前一致。源清单与包清单哈希见[批次登记](../Out/NativeR45Registration-20261221-01.json)。[F5 汇总](Rendering-F5-R45.md)列出证据和剩余边界。

## R-FIRSTLEVEL-GBUFFER-R45-20261221-02 · 直接测量暂缓

第一关 GBuffer 检查[首次](../Out/FirstLevelGBufferR45-20261221-01/run.json)选错采集库，检查导出缺失。[第二次](../Out/FirstLevelGBufferR45-20261221-02/run.json)的专用测试目标链接缺少 LuoMediaFoundation 定义，CMake 尚未加入冻结来源的 media_foundation.cpp。两次均保留日志，生产源码和发布包未改。

按 D28 停止本批。后续渲染批次可审查测试目标的媒体实现链接依赖，重新构建后测量第一关缓冲并与发布帧逐字节比较。当前第一关直接测量未通过。完整记录见 [F5 汇总](Rendering-F5-R45.md)和[检查说明](../Tests/Rendering/FirstLevelPathAudit/README.md)。

## R-GBUFFER-CAPTURE-REPAIR-20261221-01 · 第一关直接检查通过

测试目标补入冻结的 media_foundation.cpp，检查脚本将 CMake 路径转为正斜杠。第三次运行因路径转义失败，日志已保留。[第四次检查](../Out/FirstLevelGBufferR45-20261221-04/run.json)全部步骤退出 0，测得第一关主 GBuffer 为 640×360、单样本、高精度，网格提交数为 9。专用采集库与包内原生库的帧 RGBA 逐字节一致。

来源清单、包清单和 31 项发布输入前后核对通过。检查脚本、命令、哈希和历次失败见 [F5 汇总](Rendering-F5-R45.md)及[运行说明](../Tests/Rendering/FirstLevelPathAudit/README.md)。本批只改测试目标与检查脚本，生产源码和发布包未改。请集成据此更新 F5 证据。Unity 同输入动态画面对照仍待验证。

## R-FIXED-SAMPLES-R45-20261221-01 · 固定采样受控复核

[r45 受控检查](../Out/ControlledSamplesR45-20261221-02/run.json)通过。默认 Test_A/B/C 采样为 2/1/1。测试宿主将三关都设为 2× 后，六张图与 r17 逐字节一致，与旧宿主参考的最大通道差均为 1，超过 1 的像素均为 0。

测试复用 r45 默认采集库、场景和着色器，发布生产配置保持原值。首次清单查询错误与修正登记见[失败记录](../Out/ControlledSamplesR45-20261221-01/run.json)和[修正登记](../Out/ControlledSamplesR45RepairRegistration-20261221-01.json)。命令见 [DeferredSceneHost 说明](../Tests/Rendering/DeferredSceneHost/README.md)。

默认图的 B/C 四张旧基线比较仍失败。请集成在演示说明中保留默认差异范围，并加入本次受控采样证据。详见 [F5 汇总](Rendering-F5-R45.md)。生产源码和发布包未改。

## R-SKY-PUBLISHED-R46-20261221-01 · r46 渲染复核

[r46 天空专项](../Out/TemporalSkyR46-20261221-01/run.json)全部步骤退出 0，核对发布原生库、托管程序集与着色器。TAA 和时域升频平均 RGB 字节差为 0.000734、0.001289，峰值均为 1。天空设置变化与显式历史重置逐像素一致，重复设置保留历史。

[r46 发布画面](../Out/ReleaseR46Rendering-20261221-01/run.json)四组通过。48 项原生渲染、86 项托管渲染与宿主、11 项场景资源与 r45 一致。默认 B/C 旧基线差异保留，[r45 受控 2× 采样](../Out/ControlledSamplesR45-20261221-02/run.json)六张图与 r17 一致。

源码清单为 8732E5A501ECE760267DCA6298E2757DFDE58E732593EACAD644204F3ED8074C，包清单为 F7E0B78BCAB6F4CF5EFD0F46FB4E5058FD425F2662A9F150CD94B8A96EEE4D7F。见 [r46 F5 交接](Rendering-F5-R46.md)和[天空复跑命令](../Tests/Rendering/TemporalSkyDeferredAudit/README.md)。生产源码与发布包未改，真实 Unity 同输入动态画面对照仍待验证。

## R-F5-PUBLISHED-R47-20261221-01 · r47 渲染交接

[r47 F5 交接](Rendering-F5-R47.md)汇总发布画面、[天空](../Out/TemporalSkyR47-20261221-01/run.json)、[第一关缓冲](../Out/FirstLevelGBufferR47-20261221-01/run.json)和[固定采样](../Out/ControlledSamplesR47-rendering-20261221-01/run.json)。天空与缓冲结果复用已完成的检查。受控 2× 的六张图与 r17 逐字节一致，旧参考最大通道差为 1。

r47 的 48 项原生渲染、86 项托管渲染与宿主、11 项场景资源与 r45 一致。默认 B/C 旧基线差异继续披露。源码清单 9F7C7A6D1EE797C7FF8F000F098EC75E21E2117366F152CF7552CF01253A3A56，包清单 4E399341D5AD91F8F71DBB8BCCC21FFFC514A80AF5E655EC6FDFE6AC13CC38B3。真实 Unity 同输入动态画面对照仍待验证。生产源码和发布包未改。

## R-F5-NATIVE-R47-20261221-01 · 原生回归

[r47 冻结源码原生回归](../Out/NativeF5R47-rendering-20261221-01/run.json)通过。默认旧场景基线的 B/C 差异继续保留。复跑命令见[冻结源码检查](../Tests/Rendering/FrozenDeferredAudit/README.md)，验证边界见[r47 交接](Rendering-F5-R47.md)。

## R-F5-TIMING-R47-20261221-01 · 第一关渲染耗时

[r47 两种分辨率与比例测量](../Out/FirstLevelRenderTimingR47-rendering-20261221-01/run.json)通过。[原始数据](../Out/FirstLevelRenderTimingR47-rendering-20261221-01/capture/results.json)记录 CPU 提交、线程分配和回读耗时。隐藏窗口关闭 VSync，GPU 时间戳和可见窗口帧率尚未测量。详见[r47 交接](Rendering-F5-R47.md)。

## R-F5-BRIDGE-ALLOC-R47-20261221-01-REVIEW · 宿主分配候选

[隔离对照](../Out/BridgeAllocR47-rendering-20261221-01/run.json)中每帧分配从 20,160 降至 18,672 字节，四张图一致。[宿主补丁](../Out/BridgeAllocR47-rendering-20261221-01/RendererBridge.patch)待集成审查。生产源码未改。

## R-F5-BRIDGE-PARITY-R47-20261221-03 · 宿主候选专项

[视图、视频、纹理回归](../Out/BridgeParityR47-rendering-20261221-03/run.json)通过。生产宿主保持冻结，候选及已修复的测试探针见[r47 交接](Rendering-F5-R47.md)。合并由集成负责。

## R-F5-R49-GATES-20261221-01 · r49 首版画面门槛

[r49 门槛表](Rendering-F5-Evidence.md)列出发布画面、[天空](../Out/TemporalSkyR49-20261221-01/run.json)、[首关缓冲](../Out/FirstLevelGBufferR49-20261221-01/run.json)、[命名宿主](../Out/DeferredHostR49-rendering-20261221-01/run.json)和[受控采样](../Out/ControlledSamplesR49-rendering-20261221-01/run.json)。旧默认 B/C 基线仍失败，Unity 同输入动态对照未验证。生产源码和发布包未改。

## R-F5-UNITY-FIXED-R49-20261221-01 · Unity 固定机位

[六图对照](../Out/UnityFixedR49-rendering-20261221-01/comparison/comparison.json)完成 r49 与归档 Unity 编辑图比较，sRGB MAE 0.003486 至 0.004689。原场景和机位一致，导出哈希重建记录见[来源](../Out/UnityFixedR49-rendering-20261221-01/run.json)。Unity MSAA 1，独立版默认 2/1/1，动态对照仍待验证。

## R-F5-UNITY-SAMPLE-ONE-R49-20261221-01 · 采样数实验

[测试宿主实验](../Out/UnitySampleOneR49-rendering-20261221-01/run.json)将 A 的 2× 临时改为 1× 后，超过 8 的像素数降至 266、258，B/C 图不变。原 Unity 的 Test_A 强制 2×，归档编辑图使用 1× 且未运行覆盖。生产设置保持 2×，运行时同输入对照待验证。详见[门槛记录](Rendering-F5-Evidence.md)。

## R-F5-UNITY-LINEAGE-R50-20261221-01 · r50 固定机位

[r50 来源核验](../Out/UnityLineageR50-rendering-20261221-01.json)通过，六张发布图与 r49 Unity 对照候选图的哈希一致。r49 的编辑模式差异指标可用于这六张图。Test_A 运行时强制 2×，动态对照仍待验证。详见[门槛记录](Rendering-F5-Evidence.md)。

## R-F5-HOST-R50-20261221-01 · r50 宿主回归

[命名宿主](../Out/DeferredHostR50-rendering-20261221-01/run.json)合成测试通过，默认旧基线的 B/C 四图仍失败。[2× 受控实验](../Out/ControlledSamplesR50-rendering-20261221-01/run.json)六图与 r17 一致。动态 Unity 对照待验证，详情见[门槛记录](Rendering-F5-Evidence.md)。

## R-F5-GAMEPLAY-TEMPORAL-R50-20261221-01 · 首关时域恢复

[r50 发布探针](../Out/GameplayTemporalReleaseR50-20261221-01/run.json)通过。模拟移动 32 tick 后恢复，50% 比例的 TAA 与时域升频画面和新建视图逐通道一致。此项使用隐藏窗口与模拟输入，Unity 同输入动态对照仍待验证。详见[门槛记录](Rendering-F5-Evidence.md)。

## R-F5-OUT-OF-WORLD-R50-20261221-01 · 越界时域恢复

[r50 越界返回](../Out/OutOfWorldTemporalReleaseR50-20261221-01/run.json)通过，历史仅重置一次，返回图与新建历史最大通道差为 0。测试使用隐藏窗口、模拟输入并关闭抖动。Unity 动态对照仍待验证。详见[门槛记录](Rendering-F5-Evidence.md)。

## R-F5-TEMPORAL-RESIZE-R50-20261221-01 · 尺寸变化

[r50 回归](../Out/TemporalResizeReleaseR50-20261221-01/run.json)通过。窗口尺寸、比例增减和无变化调用后，三帧均与对应参考一致。无变化调用保留历史。测试使用隐藏窗口，Unity 动态对照仍待验证。

## R-F5-CAMERA-CUT-R50-20261221-01 · 相机切换

[r50 相机切换采集](../Out/TemporalSceneReleaseR50-20261221-01/run.json)完成。显式重置后与新建历史三帧一致，未重置的切换帧有 992 个像素超过 8。自动检测和 Unity 动态对照未验证。

## R-F5-TEMPORAL-HANDOFF-R50-20261221-01 · 时域证据复核

[复核结果](../Out/TemporalHandoffR50-rendering-20261221-01.json)重新计算 13 对发布 PNG 的 RGB 差，与探针指标一致。来源和发布包核验通过。仅覆盖已保存画面与显式重置，Unity 动态对照仍待验证。

## R-F5-GPU-TIMING-R50-20261221-01-STOP · GPU 时间戳批次停止

[停止记录](../Out/GpuTimingR50Stop-rendering-20261221-01.json)保留两次工具失败。第二次已构建成功，参考采集因解析器重复注册失败。尚无 GPU 耗时数据，生产文件未改。

## R-F5-GPU-TIMING-RESOLVER-REPAIR-R50-20261221-01 · 首关 GPU 时间

[隔离计时](../Out/GpuTimingR50-rendering-20261221-03/run.json)通过，首帧与发布图哈希一致。[统计核对](../Out/GpuTimingR50-rendering-20261221-03/validation.json)通过。RTX 4070 Ti SUPER 上 1080p 的 100% 与 50% 时域 GPU 中位数为 0.2990、0.1659 毫秒。隐藏窗口关闭 VSync，计时不包含 Present 与回读，实际显示帧率仍待验证。详情见[门槛记录](Rendering-F5-Evidence.md)。

## R-F5-GPU-TIMING-R51-20261221-01 · r51 首关 GPU 时间

[四档计时复核](../Out/GpuTimingR51-rendering-20261221-01/validation.json)通过，带时间戳、无时间戳及发布库首帧哈希一致。1080p 100% 与 50% 时域的 GPU 中位数为 0.3011、0.1666 毫秒。隐藏窗口关闭 VSync，计时排除 Present 和回读。实际窗口帧率仍待验证。

## R-F5-RELEASE-R51-20261221-01 · r51 发布回归

[r51 四组回归](../Out/ReleaseR51Rendering-20261221-01/run.json)通过，[32 张图像](../Out/ReleaseR51Rendering-20261221-01/independent-verification.json)与 r50 逐字节一致。固定机位使用同源码离屏读数库，其余组使用发布库。Unity 动态对照仍待验证，旧宿主基线差异保留。

## R-F5-HOST-R51-20261221-01 · r51 宿主回归

[命名宿主](../Out/DeferredHostR51-rendering-20261221-01/run.json)合成案例通过，旧默认基线 B/C 四图仍失败。[受控 2×](../Out/ControlledSamplesR51-rendering-20261221-01/run.json)六图与 r17 一致。动态 Unity 对照仍待验证。

## R-F5-SKY-R51-20261221-01 · 发布天空时域

[r51 天空专项](../Out/TemporalSkyR51-rendering-20261221-01/run.json)通过。冻结源码与发布包核验、两组测试构建和运行均退出 0。测试实际加载 r51 原生库、渲染程序集、引擎程序集与对应着色器，哈希见结果。合成天空的 TAA 与放大比较最大通道差均为 1，超过 8 的像素均为 0。设置无变化与设置变更的历史检查最大差均为 0。

[批次登记](../Out/SkyR51Registration-rendering-20261221-01.json)记录来源、命令和回滚边界。生产文件未改。真实关卡与 Unity 的动态同输入对照仍待验证，旧宿主 B/C 基线差异仍保留。
## R-F5-GBUFFER-R51-20261221-01 · 首关内部读数

[r51 GBuffer 检查](../Out/FirstLevelGBufferR51-rendering-20261221-01/run.json)通过。冻结来源、发布包与回读清单核验通过，配置、原生与托管构建和采集均退出 0。内部读数为 640×360、单样本、全精度，提交 9 个网格。检查帧与 r51 发布帧 RGBA SHA-256 一致。内部读数使用同源码构建的专用采集库，发布帧来自发布原生库。

[登记](../Out/GBufferR51Registration-rendering-20261221-01.json)保存命令与输入哈希。生产文件未改。Unity 动态同输入对照与首关表面残差成因仍待验证。
## R-F5-TEMPORAL-MSAA-R51-20261221-01 · 时域与多重采样

[发布库专项](../Out/TemporalMsaaR51-rendering-20261221-01/run.json)覆盖设备支持的 1、2、4、8 样本和 TAA、50% 时域升频，共 8 组。天空仅平移的最大通道差为 1，超过 8 的像素为 0。切换采样数后的首帧与显式重置结果最大差为 0。旋转正对照有 66,030 个像素超过 8。

[登记](../Out/TemporalMsaaR51Registration-rendering-20261221-01.json)保存来源与边界。首次启动因测试脚本路径转义语法错误退出 1，[失败记录](../Out/TemporalMsaaR51Attempt1-rendering-20261221-01.json)保留。修正后源码核验、构建与运行均退出 0。测试使用合成天空和隐藏窗口，未覆盖真实关卡的动态画面对照。生产文件未改。
## R-F5-GAMEPLAY-TEMPORAL-R52-20261221-01 · 首关移动后恢复

[r52 发布库复验](../Out/GameplayTemporalR52-rendering-20261221-01/run.json)通过，586 个包文件与冻结来源核验通过，构建和采集退出 0。[画面指标](../Out/GameplayTemporalR52-rendering-20261221-01/capture/results.json)记录 128Hz 模拟移动 0.663 米后恢复。连续移动保留历史版本，失败恢复保持版本，成功恢复更新版本。恢复帧与新建视图最大通道差为 0。

[登记](../Out/GameplayTemporalR52Registration-rendering-20261221-01.json)固定输入与命令。测试使用发布原生库、生产桥接和隐藏窗口。Unity 同输入动态画面对照与实际显示延迟仍待验证。生产文件未改。
## R-F5-RELEASE-R52-20261221-01-STOP · 发布回归封存停止

[r52 四组 GPU 回归](../Out/ReleaseR52Rendering-20261221-01/run.json)均通过。封存工具两次失败，按 D28 停止本批封存。[停止记录](../Out/ReleaseR52SealStop-rendering-20261221-01.json)保留失败与部分输出。第二次发现旧清单的历史对照报告被当成新批次必需文件。当前目录尚无完整封存清单。生产文件未改。后续按独立批次修复工具并复核已有画面。
## R-F5-SEAL-REPAIR-R52-20261221-01 · 封存工具修复

独立登记后新增 SealReleaseV2.py，保留旧工具及其历史哈希。新版排除前一批的历史比较报告，保留当前回归画面与运行记录。两项选择规则单测通过。已按[登记](../Out/ReleaseR52SealRepairRegistration-20261221-01.json)的 569 项哈希复制已有采集，原失败目录保留。

[r52 修复后封存](../Out/ReleaseR52SealRepair-20261221-01/manifest.json)通过，清单 SHA-256 为 58F5F13F855A919C0134B5E7455B892F0EC9A54B64C84FCFF14F62220AEEE395。[独立图像复核](../Out/ReleaseR52SealRepairVerification-20261221-01.json)确认 32 张与 r51 相同。r51 与 r52 两份清单共 235 项文件哈希均核对通过。来源比较显示 48 项原生渲染、86 项托管渲染与宿主、11 项场景资源一致，游戏源码 1 项变化。

首关与 Unity 编辑参考仍有差异，动态同输入对照未验证。生产文件未改。
## R-F5-TEMPORAL-R52-20261221-01 · 发布库时域专项

[r52 多重采样与时域](../Out/TemporalMsaaR52-rendering-20261221-01/run.json)和[r52 天空时域](../Out/TemporalSkyR52-rendering-20261221-01/run.json)均通过。8 组合成天空测试覆盖 1、2、4、8 样本与 TAA、50% 时域升频。平移最大通道差为 1，切换采样后的首帧与显式重置最大差为 0。天空重投影与设置历史检查通过。

[登记](../Out/TemporalR52Registration-rendering-20261221-01.json)固定来源和测试源码。测试实际加载 r52 发布库与着色器。真实关卡的 Unity 动态对照仍待验证，生产文件未改。
## R-F5-GAMEPLAY-TEMPORAL-R53-20261221-01 · 首关恢复复验

[r53 首关时域恢复](../Out/GameplayTemporalR53-rendering-20261221-01/run.json)通过，586 个发布文件与冻结来源核验通过，构建和采集退出 0。[恢复画面指标](../Out/GameplayTemporalR53-rendering-20261221-01/capture/results.json)记录移动与恢复结果。生产文件未改。Unity 同输入动态对照仍待验证。
## R-F5-RELEASE-R53-20261221-01 · r53 发布画面

[r53 封存清单](../Out/ReleaseR53Rendering-20261221-01/manifest.json)覆盖四组发布回归。首关 1 张、固定机位 6 张、抗锯齿 6 张、Deferred 19 张与 r52 逐字节一致。48 项原生渲染、86 项托管渲染与宿主、11 项场景资源来源一致。游戏源码有 7 项变化。[批次登记](../Out/ReleaseR53RenderingRegistration-20261221-01.json)保留输入哈希。

## R-F5-REFERENCE-MATCHED-R53-20261221-01 · 按参考配置核验

[统一核验](../Out/ReferenceMatchedR53-rendering-20261221-01/run.json)通过命名宿主合成测试、历史 2× 采样六机位和默认配置对 Unity 固定参考的比较。受控六图与 r17 一致。默认配置与 Unity 的六机位图和指标与 r49 对照一致，sRGB MAE 为 0.003486 至 0.004689。旧默认配置对历史 2× 基线仍失败，宿主退出码 1 和差异保留在报告中。新版工具分别记录两种配置的结果。

[登记](../Out/ReferenceMatchedR53Registration-rendering-20261221-01.json)固定输入与工具哈希。Unity 参考为编辑模式，画面签收仍需审阅，真实动态同输入对照仍待验证。生产文件未改。
## R-F5-NORMAL-RECONSTRUCT-R53-20261221-01 · 法线过滤实验

[隔离着色器实验](../Out/FirstLevelNormalReconstructR53-rendering-20261221-01/run.json)完成。基线 RGBA 与 r53 发布画面哈希一致。候选在采样后从 XY 重建 Z，首关 Unity 参考的 sRGB MAE 从 0.00860713 变为 0.00859936，超过 8 的像素从 15,758 变为 15,737，最大通道差从 103 变为 89。1,093 个像素改善，1,023 个变差。交替空间分块的两组平均误差均有轻微下降。

[登记](../Out/FirstLevelNormalReconstructRegistrationR53-20261221-01.json)固定源码、发布包、Unity 参考和解包源码哈希。改善幅度很小，无法解释主要表面差异，未将候选写入生产着色器。Unity 动态对照仍待验证。
## R-F5-LIGHTING-ISOLATION-REPAIR-R53-20261221-01 · 光照分量实验

[隔离实验](../Out/FirstLevelLightingIsolationR53-rendering-20261221-02/run.json)完成。基线 sRGB MAE 为 0.00860713。移除直射高光后为 0.01647233，移除环境镜面后为 0.11750261，改用恒定环境光后为 0.02044854。各分量对当前画面均有明显作用，移除分量无法解释剩余差异。

首次因测试着色器的零向量语法错误失败，记录保存在[失败目录](../Out/FirstLevelLightingIsolationR53-rendering-20261221-01/attempt-1.json)。修复后验证通过，[修复登记](../Out/FirstLevelLightingIsolationRepairRegistrationR53-20261221-01.json)保留输入哈希。生产文件未改。
## R-F5-ENVIRONMENT-LOD-R53-20261221-01 · 环境镜面预滤波与采样

[隔离实验](../Out/EnvironmentLodR53-rendering-20261221-01/run.json)完成。Unity 源码以 r × (1.7 − 0.7r) 映射感知粗糙度到反射层级。仅调整采样时首关 sRGB MAE 从 0.00860713 增至 0.010817。同步调整预滤波层级的粗糙度后，首关降至 0.00819268，差值超过 8 的像素从 15,758 降至 14,019。六个固定机位的 Unity 对照均有改善，具体数值见实验报告。

[登记](../Out/EnvironmentLodRegistrationR53-20261221-01.json)固定实验输入。结果来自隔离着色器与固定参考图，动态同输入对照仍待验证。生产源码尚未修改。
## R-F5-ENVIRONMENT-LOD-INTEGRATION-R54-20261221-01 · 停止并交还源码

[登记](../Out/EnvironmentLodIntegrationR54-20261221-01/registration.json)中的两个生产着色器已改为通过隔离实验的候选哈希。首次 GPU 回读缺少游戏程序集，补齐后第二次预检发现冻结期间 Apps/Player/Program.cs、Engine/Managed/Luo.Runtime/SaveStore.cs、Engine/Managed/Luo.Runtime/UserDataPaths.cs 与快照不同。按 D28 停止本批，[失败与变更哈希](../Out/EnvironmentLodIntegrationR54-20261221-01/stopped.json)已保存。

本批源码冻结解除。生产着色器保留，集成回归尚未通过，需在后续稳定快照上单独验证。无发布包变更。动态 Unity 同输入对照仍待验证。
## R-F5-ENVIRONMENT-LOD-MAPPING-20261221-01 · 数值核查通过

[数值结果](../Out/EnvironmentLodMapping-20261221-01/result.json)验证 4,097 个感知粗糙度样本及七个层级。采用 binary32 运算，正逆往返最大误差为 0.000000656，和 Unity Core 逆映射的最大差为 0.000000417。预滤波传入层级序号除以 6，逆映射得到感知粗糙度，再平方得到 GGX 粗糙度。采样使用 Unity Core 的正向映射。

[输入登记](../Out/EnvironmentLodMapping-20261221-01/registration.json)固定 Unity Core 文件及三个生产源码哈希。CPU 数值核查不覆盖 GPU 编译和运行时结果。生产着色器保留，完整集成回读仍待稳定快照验证。
## R-F5-RELEASE-R55-20261221-01 · 发布画面回归与环境反射

[r55 四组回归](../Out/ReleaseR55Rendering-20261221-01/run.json)全部通过。[封存比较](../Out/ReleaseR55Rendering-20261221-01/evidence-vs-r53.json)显示首关 1 张、固定机位 6 张和 Deferred 环境图 1 张有变化。抗锯齿 6 张与其余 Deferred 18 张与 r53 一致。两项生产着色器与隔离候选哈希一致。

[首关回读](../Out/ReleaseR55Rendering-20261221-01/first-level/run.json)对 Unity 编辑模式参考的 sRGB MAE 为 0.00819268，超过 8 的像素为 14,019。[固定机位对照](../Out/ReleaseR55Rendering-20261221-01/fixed/comparison/comparison.json)记录六图。Unity 动态同输入对照仍待验证。

[空间分析](../Out/EnvironmentLodSpatial-20261221-01/analysis/result.json)中七个参考画面的平均误差均下降。首关有 60,172 个像素改善，14,891 个变差，37 个分块改善，5 个变差。固定机位细节视图仍有局部误差增加。变化图以绿色表示改善，红色表示变差。

## R-F5-LEGACY-DEFAULT-R55-OFFLINE-20261221-01 · 历史画面对照

[离线对照](../Out/LegacyDefaultR55Offline-20261221-01/result.json)使用 [r55 封存画面](../Out/ReleaseR55Rendering-20261221-01/manifest.json)与旧宿主参考比较。六个默认采样视角均超过历史逐像素阈值。对照未启动 GPU，也未修改生产源码。

| 机位 | 最大通道差 | 通道差超过 1 的像素数 |
| --- | ---: | ---: |
| Test_A-spawn.png | 53 | 21,198 |
| Test_A-detail.png | 57 | 3,916 |
| Test_B-spawn.png | 91 | 24,192 |
| Test_B-detail.png | 55 | 7,653 |
| Test_C-spawn.png | 91 | 24,252 |
| Test_C-detail.png | 55 | 7,624 |

[输入登记](../Out/LegacyDefaultR55Offline-20261221-01/registration.json)固定候选图、参考图及比较工具哈希。[受控 2× 采样](../Out/ReferenceMatchedR53-rendering-20261221-01/controlled/run.json)在 r53 与历史六图匹配。r55 默认采样与历史基线存在上述差异，后续版本的六图尚未取得同范围验证。下版演示指南需明确说明两种采样条件及差异范围。


## R-F5-SOURCE-CONTINUITY-R64-20261221-01 · 审计停止

[本批记录](../Out/RenderSourceContinuityR64-20261221-01/stopped.json)记录脚本两次失败，已按 D28 停止完整复验。脚本已修正哈希大小写处理，语法及两份快照的单个头文件哈希检查通过，完整审计尚未重跑。

已读取的 r55、r64 源清单显示着色器 16/16、天空资源 6/6、SMAA 4/4、Player 宿主 8/8 相同。原生目录 31/32、托管目录 37/39 相同。该比较仅依据清单，未完成全部快照文件复验。r64 首关静态回读见 [结果](../Out/FirstLevelRenderR64-20261221-01/result.json)，固定机位的 r64 GPU 输出尚未验证。


## R-F5-DEMO-GUIDE-R64-20261221-01 · 演示指南候选

[候选补丁](../Out/RenderingDemoGuideR64-20261221-01/guide.patch)为 r64 指南补充旧宿主差异、r53 受控采样和 r64 验证边界。[隔离验证](../Out/RenderingDemoGuideR64-20261221-01/result.json)中 git apply 预检及应用均退出 0，结果字节一致。原指南未修改。请集成在下一版指南生成内容中纳入该段，避免覆盖现有指南。目标原文哈希见 [登记](../Out/RenderingDemoGuideR64-20261221-01/registration.json)。


## R-F5-FIRST-LEVEL-REFERENCE-R64-20261221-01 · 首关静态画面复算

[r64 离线复算](../Out/FirstLevelReferenceR64-20261221-01/result.json)核验 r55 封存与 r64 回读的 PNG、RGBA 逐字节一致，并直接对照 [Unity 编辑模式参考](../Out/FirstLevelReference-20261220-r05/unity.png)。640 × 360 的归一化 sRGB 平均绝对误差为 0.00819268，14,019 个像素的最大 RGB 通道差超过 8，最大通道差为 103。结果与 r55 封存指标一致。

[复算脚本](../Tests/Rendering/FirstLevelPathAudit/CompareSealedReference.py)只读取图像及证据。动态 Unity 同输入画面和 r64 六个固定机位的 GPU 回读仍未验证。此结果不关闭完整 F5 门槛。


## R-F5-FIXED-NEXT-STABLE-20261222-01 · 下一稳定快照固定机位

任务为下一份已交还、来源固定的发布快照采集 Test_A/B/C 六个固定视角，核对截图、清单及 Unity 参考误差。仅使用 Tests/Rendering/HostCapture、DeferredSceneHost 和已有比较工具，输出到新的 Out 子目录。生产源码、公共接口与现有发布包保持不变。回滚点为保留原有发布包，丢弃本批新增输出即可。

集成负责登记生产冻结和对应源码清单、发布包路径及哈希，渲染核对后执行。若来源在采集期间变化，停止并记录变化文件。此任务覆盖新快照的固定机位，r57 已停止的四组 GPU 批次和 r64 源码连续性批次均不重开。当前尚未启动 GPU 采集。


## R-F5-RUNNER-PREFLIGHT-STOP-20261222-01 · 准备脚本停批

[停批记录](../Out/FixedSnapshotRunnerStopped-20261222-01/stopped.json)记录历史 r64 包预检两次失败，原因是快照的 Engine/Shaders 与发布包的 Shaders 路径映射。已停止该准备脚本，GPU 未启动，生产源码未修改。候选文本仅通过语法和一个着色器路径对的局部检查，完整预检未重跑。

下一稳定快照仍需集成登记冻结。可使用现有 FixedReleaseAudit 的固定机位流程，执行前配置对应源码、发布包与哈希。不要将本次准备失败记为 GPU 回归结果。


## R-F5-FIXED-AUDIT-CONFIG-20261222-01 · 固定机位工具参数化

为现有 FixedReleaseAudit 增加源码快照、发布包及两项哈希的成组参数，保持旧调用方式。仅修改 Tests/Rendering/FixedReleaseAudit 的脚本与参数测试，回滚为恢复该脚本并移除本批新增测试。生产源码、共享接口和发布包不改。

本批只用合成配置验证参数和引用传递，不重开已停批的 r64 预检或 r57 GPU 回归。后续新稳定快照仍按冻结交接执行固定机位采集。


## R-F5-FIXED-AUDIT-CONFIG-20261222-01 · 已交还

[参数测试](../Out/FixedAuditConfig-20261222-01/result.json)通过 3 项。现有 [FixedReleaseAudit](../Tests/Rendering/FixedReleaseAudit/Run.py)支持成组传入 --stage、--package、--source-sha、--package-sha，原有调用仍可用。参数同步到发布包校验器，缺失或格式错误的哈希会被拒绝。

[测试日志](../Out/FixedAuditConfig-20261222-01/tests.log)仅覆盖合成配置。未启动 GPU，未重开 r64 停批或验证新发布包。下一稳定快照仍需按冻结交接执行采集。原脚本备份见 [回滚文件](../Out/FixedAuditConfig-20261222-01/Run.before.py.txt)。


## R-F5-FIXED-AUDIT-CURRENT-20261222-01 · 当前源码核验登记

显式指定新快照时，固定机位工具应在采集前后检查生产源码与快照一致。仅调整 FixedReleaseAudit 的验证命令与合成测试，保留历史默认调用。回滚为恢复本批脚本和测试备份。无需运行 GPU。


## R-F5-FIXED-AUDIT-CURRENT-20261222-01 · 已交还

[配置回归](../Out/FixedAuditCurrent-20261222-01/result.json)通过 4 项。显式指定快照时，FixedReleaseAudit 的采集前后核验均带 --check-current，同时检查生产源码和验证工具与快照一致。历史默认调用保持原行为。测试覆盖命令构造，GPU 未启动。

[日志与备份](../Out/FixedAuditCurrent-20261222-01/tests.log)见同目录。待集成登记新稳定发布的源码及包哈希后，可使用已参数化的 FixedReleaseAudit。采集仍需单独核对冻结交接。


## R-F5-RELEASE-SOURCE-GUARD-20261222-01 · 发布回归来源保护

发现 F5 总入口只验证快照清单，未在整批前后核对当前生产源码。调整 Tests/Rendering/ReleaseAudit/RunRelease.py，加入源码核验并向固定机位入口传递明确配置。仅用合成测试验证路由与失败停止，不运行 GPU 或重开旧批次。回滚为恢复该脚本和本批测试。


## R-F5-RELEASE-SOURCE-GUARD-20261222-01 · 已交还

[F5 总入口回归](../Out/ReleaseSourceGuard-20261222-01/result.json)通过 3 项合成测试。总入口在整批前后运行 --check-current，前置核验失败时不启动各 GPU 子任务。固定机位子任务接收明确的快照、发布包和哈希。

首次隔离测试缺少模块搜索路径，修正测试环境后通过。未执行 GPU，未重开历史停批。[测试日志](../Out/ReleaseSourceGuard-20261222-01/tests.log)与[原脚本](../Out/ReleaseSourceGuard-20261222-01/RunRelease.before.py.txt)保留。新发布仍需集成登记冻结。


## R-F5-RELEASE-ROUTING-20261222-01 · 模块路由复核

[测试](../Out/ReleaseRoutingIntegration-20261222-01/result.json)实际加载总入口使用的发布校验器与固定机位模块，确认参数进入同一个校验器实例。4 项测试通过。使用合成路径和哈希，GPU 未启动。[日志](../Out/ReleaseRoutingIntegration-20261222-01/tests.log)与原测试备份保留。


## R-F5-FIXED-R65-PREFLIGHT-20261222-01 · 源码预检

[r65 预检](../Out/FixedR65SourcePreflight-20261222-01/result.json)核对候选快照、当前生产源码及验证工具，退出码见结果。源码清单为 6B92069D8884DCA1FE7A17769CFDE5F05A9E0952457D6403EBC0794A7B2D2261。[命令日志](../Out/FixedR65SourcePreflight-20261222-01/verify.log)已保存。此次未验证发布包或启动 GPU。集成生成并交还对应发布包后，再执行固定机位采集。


## R-F5-RELEASE-R65-20261222-01 · r65 画面验收登记

[源码候选](../Out/FirstVersionCandidateR65-20261222-01/result.json)的 SHA-256 为 6B92069D8884DCA1FE7A17769CFDE5F05A9E0952457D6403EBC0794A7B2D2261。[当前来源预检](../Out/FixedR65SourcePreflight-20261222-01/result.json)通过。r65 包生成并由集成登记源码冻结和包清单哈希后，渲染使用同一来源运行 F5 总入口，覆盖首关、六个固定机位、抗锯齿与 Deferred。输出使用新的 Out/ReleaseR65Rendering-20261222-01。

本批针对新的 r65 候选，r57 已停止的批次保持停止。采集前后核对当前源码；若发生变化，停止并保存差异。r65 发布包和冻结交接尚未完成，GPU 未启动。


## R-F5-R65-PACKAGE-HANDOFF-20261222-01 · 候选包已识别

[候选静态校验](../Out/PreviewPackageR65-20261222-01/result.json)对应源码 6B92069D8884DCA1FE7A17769CFDE5F05A9E0952457D6403EBC0794A7B2D2261，包清单 122E06D860319D4836CB5442F04B6A2226B188ABC921D89A15AA43A157A19ED4。源码当前预检通过。打包冻结已解除，F5 GPU 尚未启动。

请集成在开始 F5 前登记本次采集的生产源码冻结。渲染侧将使用该候选与同一源码清单运行 F5 总入口，完成或停批后交还冻结。若源码或包发生变化，保留本候选记录并停止采集。


## R-F5-R65-PACKAGE-PREFLIGHT-20261222-01 · 候选包预检

[r65 包预检](../Out/FixedR65PackagePreflight-20261222-01/result.json)核对发布输入、着色器、三个场景及六张参考图，并检查当前源码与快照。脚本和[来源日志](../Out/FixedR65PackagePreflight-20261222-01/source-check.log)保存在同目录。此次退出码见结果，GPU 未启动。正式采集仍需集成登记冻结。

## 2026-12-22 · r65 F5 画面验收交还

[总验收](../Out/ReleaseR65Rendering-20261222-02/run.json)首关、六固定机位、抗锯齿与 Deferred 均通过执行检查，源码与候选来源已锁定。[汇总](../Out/ReleaseR65Rendering-20261222-02/evidence-summary.json)保留 Unity 固定参考差异、18/19 个 Deferred 回读完全相同及旧主机六图不一致的结果。动态运行覆盖尚未验证。渲染冻结已交还，首版整体尚未签收。

## 2026-12-22 · 文字采样诊断

[离线字形模型](../Out/R-FONT-PHASE-R65-20261222-01/result.json)确认整数平移时两种采样一致，半像素平移时最大透明度差为 0.3461。该模型尚未证明菜单实际差异的完整来源。生产代码与布局未改，详见[交接记录](COORDINATION.md)。

## 2026-12-22 · r66 F5 画面验收交还

[总入口](../Out/ReleaseR66Rendering-20261222-01/run.json)四组执行通过，源码前后核对一致。[差异汇总](../Out/ReleaseR66Rendering-20261222-01/evidence-summary.json)保留 Unity 固定参考和旧主机像素差异。原生渲染、托管渲染与宿主及场景资源均与 r65 相同。动态运行对照仍未验证。冻结已交还。

## 2026-12-22 · r66 固定门洞视图

[六视图回读](../Out/R-PORTAL-VIEW-R66-20261222-01/handoff.json)均与同尺寸校正目标一致，最大通道差为 0。不同宽高比的缩放参考仍有小幅误差。首次离线验证入口缺依赖，使用同版本仓库验证器复核通过，未重采。动态与 Unity 对照尚未验证，详见[交接](COORDINATION.md)。

## 2026-12-22 · r66 宿主与演示说明

[DeferredHost](../Out/R-DEFERRED-HOST-R66-20261222-01/host-audit/run.json)13 案例通过，旧场景参考比较失败，差异已登记。演示说明候选已包含差异范围，联合补丁验证停批，详见[停批记录](../Out/RenderingDemoGuideR66-20261222-01/stopped.json)。

## 2026-12-22 · 首关 GBuffer 后续

[r66 预检](../Out/R-FIRST-LEVEL-GBUFFER-R66-20261222-01/result.json)因游戏源码更新停止，未运行 GPU。需使用新冻结候选继续实际 GBuffer 检查。

## R-SDF-PIXEL-ALIGN-R66-20261222-01 · 隔离候选停批

[设置回读](../Out/R-SDF-PIXEL-ALIGN-R66-20261222-01/result.json)全图平均绝对 sRGB 差异从 0.004189 降至 0.001053，差异大于 8 的像素从 25136 降至 4436。仅覆盖固定设置画面。[字体回归停批](../Out/R-SDF-PIXEL-ALIGN-R66-20261222-01/stopped.json)记录两次失败。首次冻结快照没有探针源码，第二次参考集只有 6 个常规字形记录，检查器要求 18 个。生产源码和 r68 候选均未修改，未验证的字体改动不得视为已通过。

## 2026-12-22 · r68 预检停止与 r69 来源差异

[r68](../Out/ReleaseR68Rendering-20261222-01/run.json)因冻结范围内的测试说明变化在 GPU 前停止。[r69 来源差异](../Out/R-F5-SOURCE-DELTA-R69-20261222-01/result.json)记录两个清单的逐文件哈希。等待 r69 候选交还后使用新输出执行一次画面复验。

## 2026-12-22 · r68 Deferred 与来源审计

[主机](../Out/R-DEFERRED-HOST-R68-20261222-01/result.json)通过，旧场景比较未通过，来源与输入稳定。六张固定机位与 r66 相同，Unity 对照平均绝对 sRGB 差为 0.003473–0.004354。六项抗锯齿和十九项 Deferred 回读与 r66 相同。[首关来源审计](../Out/R-FIRST-LEVEL-PROVENANCE-R68-20261222-01/result.json)记录程序集、着色器和关卡文件哈希。r68 首关运行回读未完成，静态核对不能替代运行证据。

## 2026-12-22 · 已有 r68 首关窗口回读补充

先前“r68 首关画面未生成”仅适用于停止的专用探针。现已审计集成侧[窗口回读](../Out/R-FIRST-LEVEL-WINDOW-EVIDENCE-R68-20261222-01/result.json)，出生、移动和重启均有 1280×720 画面。捕获库与发布库二进制不同，32 个原生源码文件与 r68 一致。静态调用链经过 GBuffer 和 DeferredPass。独立 GBuffer 计数与 Unity 动态对照尚未采集。

## R-FIRST-LEVEL-POSE-R68-20261222-01 · 机位说明

[离线机位估算](../Out/R-FIRST-LEVEL-WINDOW-EVIDENCE-R68-20261222-01/pose-analysis.json)显示窗口出生截图为 tick 26，站立眼高按源码估算为 1.7192，固定 Unity 参考为 2.0052。两者分辨率也不同。窗口未直接记录相机位置，估算假设站立且重力向上。窗口图不用于 Unity 逐像素比较。

## 2026-12-22 · 字体参考契约

[离线核查](../Out/R-SDF-REFERENCE-CONTRACT-20261222-01/result.json)确认正确参考为 UnityMidlineBaseline r02 的 18 项常规样本，历史指标逐项复算一致。先前使用的 UnityTextBaseline 只有 6 项。停批候选仍未验证。

## 2026-12-22 · r68 发布字体回归

[18 项回归](../Out/R-SDF-PRODUCTION-R68-20261222-01/result.json)与边界检查通过。[逐像素比较](../Out/R-SDF-PRODUCTION-R68-20261222-01/image-comparison.json)与历史 GPU 样本 18/18 相同。使用 r65 捕获包装，原生渲染源码与 r68 相同。此项直接测试字体栅格化，未证明菜单布局或动态文字一致。

## R-FIRST-LEVEL-STATIC-R73-20261222-01 · 静态量化完成

[首关静态采集](../Out/R-FIRST-LEVEL-STATIC-R73-20261222-01/result.json)使用 r73 发布库和 640×360 固定相机。相机位置、FOV、近平面和远平面与封存 r05 参数吻合。回读 PNG 与 r66 一致。对 Unity 参考的平均绝对 sRGB 差为 0.00819268，14,019 个像素最大通道差超过 8，最大通道差为 103。

此前 r68 停批源于探针缺少游戏程序集。本批先校验发布依赖并复制到探针目录，源码及发布包前后核对通过。该结果适用于静态机位，运行中的相机可能不同，Unity 动态对照仍未验证。

## G-SETTINGS-VISUAL-STAGE-R73-20261222-03 · 设置页视觉量化

[设置页采集](../Out/G-SETTINGS-VISUAL-STAGE-R73-20261222-03/result.json)与 r08 Unity 封存图比较。1280×720 全页平均绝对 sRGB 差为 0.00418886，25,136 个像素最大通道差超过 8。滑块指定区域逐字节一致。截图与 r68 一致，页眉、列表、预览和页脚仍有差异。

原批次的参考路径预检和原生库、着色器路径采集均有停批记录。新批次核对 Unity 原图清单、发布库、冻结渲染来源及原生依赖后完成。使用固定设置状态和编辑模式参考，其他状态与动态画面未验证。

## R-DEFERRED-HOST-R73-20261222-01 · 图形回归结果

[r73 六机位](../Out/ReleaseR73FixedGraphics-20261222-01/run.json)与 Unity 参考平均绝对 sRGB 差为 0.003473 至 0.004354。[抗锯齿和 Deferred](../Out/ReleaseR73AADeferred-20261222-01/run.json)离屏回归通过。

[DeferredHost](../Out/R-DEFERRED-HOST-R73-20261222-01/result.json)通过。DeferredSceneHost 旧场景基线比较未通过，六图各有 3,916 至 24,252 个像素的最大通道差超过 1，最大通道差为 53 至 91。见[逐图日志](../Out/R-DEFERRED-HOST-R73-20261222-01/host-audit/scene-parity.log)。首关静态与窗口相机采样分别见[静态采集](../Out/R-FIRST-LEVEL-STATIC-R73-20261222-01/result.json)和[运行时相机](../Out/G-CAMERA-POSE-R73-20261222-01/captures/results.json)。

## G-CAMERA-POSE-R73-20261222-01 · 运行时眼位

[私有窗口](../Out/G-CAMERA-POSE-R73-20261222-01/captures/results.json)在 128 Hz 的 tick 26、158、196 采样。前两次脚底 Y 为 0.5 米，实际相机与角色眼位 Y 均为 1.7192 米。移动后相机与眼位误差仍为 0。

静态参考相机 Y 为 2.0052 米，相差 0.286 米。首关保存的移动根 Y 为 0.786 米，运行时脚底为 0.5 米。站立眼高按 64 HU 换算为 1.2192 米，见原 Unity GokzKzTimerMovement 的眼位计算和引擎 SourcePlayer.EyePosition。静态参考取保存姿态，当前窗口已落地。Unity 运行时同 tick 对照仍未验证。

## SDF-SCOPED-PRODUCTION-R74-20261222-01 · 二级菜单文字

[发布回归](../Out/SDF-PUBLISHED-REGRESSION-R74-20261222-01/result.json)的 18 项字体平均 IoU 为 0.999791，四种视口均通过。像素对齐由文本属性启用，默认关闭。[渲染回归](../Out/ReleaseR74Rendering-20261222-01/run.json)通过首关、固定机位、AA 和 Deferred。[固定图哈希](../Out/R-FIXED-IDENTITY-R74-20261222-01/result.json)与 r73 相同。旧场景严格基线差异和 Unity 动态对照仍未签收。
