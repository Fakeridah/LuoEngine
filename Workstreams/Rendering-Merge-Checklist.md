# 渲染契约合并清单

本页汇总 [渲染请求](Rendering-Requests.md) 中尚未合并的事项。公共 ABI、Luo.Engine 和 RendererBridge 由集成工作流维护。游戏数据由游戏工作流接线。渲染工作流负责原生与托管实现、对照和复测。

## 集成工作流

1. 将 Engine/Native/src/renderer_ambient_probe.h、renderer_fxaa.h、renderer_dithering.h、renderer_bloom.h、renderer_sprites.h 的声明合入公共 luo_api.h。屏幕贴图包含 LuoScreenSprite 和两个绘制函数。合并后移除私有头中的重复声明，保留包含公共头的兼容文件。原有 ABI 布局保持不变。
2. 在 SceneRenderFeatures 增加可空的 AmbientProbe 九项 Vector3 数组，并在 RendererBridge.Options 映射。空值清除探针。每个视图独立传递，保留图像环境光的镜面设置。
3. 在 ScenePostProcess 增加默认 false 的 FastApproximateAntialiasing、Dithering，以及默认 SourceAlpha 的 BloomFilter。RendererBridge.Post 将三项传给 PostSettings。枚举值 SourceAlpha 为 0，UrpGaussian 为 1。保留已有字段和默认行为。
4. 在 SceneRenderView 增加默认 false 的 MatchMainViewportAspect，构建该视图 RenderOptions 时传递。主视图和普通离屏视图保持原行为。
5. 为 SceneRenderFeatures 提供有序 ScreenSprites 和 ScreenTexts。贴图映射 Rect、Color、Texture、Uv、DesignSize、CornerOpacity、FadeOutsideDesign。文字映射 Text、Rect、Color、FontSize、FontFile、FontFamily、Bold、Horizontal、Vertical、DesignSize、BaselineOffsetEm。对齐值 Near 为 0、Center 为 1、Far 为 2。默认基线偏移 0，正值向下，单位为字号。
6. 清空场景渲染特征时清空新增集合和探针。主视图及离屏视图均映射屏幕元素。Color 为线性 RGB 与直通 alpha。绘制顺序为场景后处理、贴图、文字。
7. 根 CMake 的 renderer.cpp 依赖补齐渲染专用头。相关列表见 Tests/Rendering/CMakeLists.txt 的 OBJECT_DEPENDS。根 GPU 测试可评估纳入 ViewportProjection。

## 游戏工作流

- 三关的探针、FXAA、抖动及天空按先前请求接入实际相机设置。PortalViews 创建每层视图时启用 MatchMainViewportAspect。
- MenuArtwork 已提供设计区域、贴图、线性色值及文字基线数据。接入时使用 1672 × 941 设计尺寸，保留 FadeOutsideDesign。已转换的颜色直接传递。
- 请在实际视口尺寸下核对菜单命中、窗口缩放和焦点。居中阶段标题的偏移为 0.056 em。左对齐按钮基线仍待单独采样。

## 接线后复测

集成合并并由游戏接线后，渲染工作流重建原生与游戏模块。按 [宿主采图](../Tests/Rendering/HostCapture.md) 和 [门洞宿主回读](../Tests/Rendering/PortalHost/README.md) 执行严格检查。结果及来源写入新证据目录，更新 Coverage.md 与协调日志。

根目录完整验收命令为 .\Build.ps1 -RunGpuTests -RequireGame -RequireRenderer。真实窗口、动态场景和完整菜单仍需跨模块验收。阶段 C 的签收由三方按总体计划完成。

## 菜单标记补充

渲染工作流提供七张生成的透明标记图及原组件对照。游戏可将所需图片复制到自身内容目录，并扩展 MenuSpriteSpec 以携带线性着色。品牌与选中行装饰的位置及来源见 [菜单标记](../Tests/Rendering/UnityReference/Marks.md)。

## 文字布局补充

集成需将 SceneScreenText 的布局枚举映射到 ScreenText.Layout。值 0 为 Default，1 为 Typographic，2 为 Midline，默认 0。Midline 要求 Vertical=Center。游戏对 TMP 的 MidlineLeft 和 MidlineRight 采用中线，对 TopLeft 正文采用排印。请保留原 Center 标题的基线设置。详情见 [文字中线对照](../Tests/Rendering/UnityReference/Midline.md)。

## 整页菜单复测

游戏接入中线文字、品牌和选中装饰后，按 [整页菜单对照](../Tests/Rendering/MenuHost/README.md)重建诊断。原版选中行高度 114、后续行下移 54、标签宽 350，选中文字首选宽度超过 300 时缩字。命中区域应随视觉布局更新。MenuHost 映射新增游戏字段后再复测生产宿主。

## 菜单测量接线

游戏已补齐品牌、选中行和装饰布局。渲染器已提供 MeasureTextWidth。集成请将其作为设计像素回调传给 HomeMenuPresentation.Texts 和 TrailSprites，映射游戏 Layout 与 Tint。原生回读已核对中英文三种视口，详见 [最新整页证据](../Tests/Rendering/MenuHost/README.md)。

## 屏幕裁剪补充

- 将 renderer_sprites.h 中的 LuoRendererDrawScreenSpriteClipped 声明合入 luo_api.h。参数为渲染器、贴图、四角透明度和目标归一化裁剪框的指针。保留现有结构布局。
- 在 SceneScreenSprite 和 SceneScreenText 增加可空 ClipRect，映射至托管 ScreenSprite 和 ScreenText。坐标与各自 Rect 相同，空值保持原行为。
- 游戏侧为章节浏览的分类与关卡滚动行设置对应视口裁剪框。搜索输入、滚轮和键盘导航需在宿主接线后验证。
- [裁剪回读](../Tests/Rendering/ScreenClip/README.md)九组对照与原生、托管回归通过。[最新宿主复测](../Tests/Rendering/Captures/RenderHostCheck-2026-12-20-r08/README.md)中，宿主与门洞严格检查均返回 3，等待原有探针、后处理和比例字段接线。

## HUD 度量与绘制接线

- 使用 Renderer.MeasureText 为 BuildHudScreen 提供物理像素宽度和行进高度。Arial 样本的平均行高误差为 0.173 像素。
- 将返回的物理像素矩形归一化，背景先绘制。左上对齐文字的绘制框宽高取上整值后加 2 像素，布局仍用测量值。
- 中文可选游戏自带 Noto 字体并使用其宽度。保留 Arial 行进高度，按两种字体行高差的一半调整 Noto 绘制起点。基线仍需原版画面对照。
- 单独绘制 HudScreenView.SupplementalLines，去除重复 HUD 回退。窗口、暂停与同时按键需在宿主接线后验收。详见 [HUD 回读](../Tests/Rendering/HudHost/README.md)。

## 生产桥接回读

共享字段合并后运行 [BridgeParity](../Tests/Rendering/BridgeParity/README.md)。该检查对真实桥接与直接渲染逐字节比较，并验证每项效果确实改变画面。当前真实契约返回 3。临时副本通过且九种漏接映射均被发现。详见[来源与结果](../Tests/Rendering/BridgeParity/Evidence-2026-12-20-r01.json)。实际场景和窗口验收仍按上文执行。

## 正交相机与主视图

- 在 CameraState 增加默认空值的 OrthographicSize，单位为世界单位，表示垂直可见范围的一半。将主视图与离屏视图相机的值传给 RenderOptions.OrthographicSize，叠加相机传给 OverlayObject.OrthographicSize。
- 原版 Test1 的正交 Size 为 5。其构建启用状态、特殊材质和视频来源见 [Test1 核查](../Tests/Rendering/UnityReference/Test1.md)。请按 F12 明确发布范围，若纳入则需场景、材质和视频播放证据。
- [BridgeParity](../Tests/Rendering/BridgeParity/README.md)同时检查主视图与离屏视图，覆盖相机与屏幕映射。真实契约当前返回 3。临时映射通过，15 项错误注入均被检测，见[记录](../Tests/Rendering/BridgeParity/Evidence-2026-12-20-r02.json)。

## 可审查的共享接线补丁

[补丁](../Tests/Rendering/BridgeParity/ProposedIntegration.patch)对应上述共享字段与构建依赖。集成方先检查当前源文件，再执行 git apply --check Tests/Rendering/BridgeParity/ProposedIntegration.patch。来源一致时可审查并合并。补丁已经在隔离副本构建，原生 CTest 1/1 和 23 组桥接回读通过。真实项目合并后仍需重跑宿主严格检查和根构建。见[补丁证据](../Tests/Rendering/BridgeParity/ProposedIntegrationEvidence.json)。

## 视频与表面效果合并

1. 审查并合并 [基础补丁](../Tests/Rendering/BridgeParity/ProposedIntegration.patch)。随后检查并合并 [视频与表面效果补丁](../Tests/Rendering/BridgeParity/ProposedVideoSurfaceIntegration.patch)。第二份补丁依赖第一份。来源变化时按 [接线请求](Rendering-Requests.md) 手动合并。
2. 公共头收敛 SurfaceEffect、视频读取、动态纹理和相机背景声明。根 CMake 增加两个私有头和 renderer_video.inc 的构建依赖。主视图与离屏视图分别映射 SurfaceEffects 和 CameraBackground。
3. SceneRenderPlan 的 Videos 为项目内相对路径，VideoTimeSeconds 为绝对未缩放游戏秒数。桥接按名称管理视频，变更或移除时释放资源。SurfaceEffect 的时间由调用方提供。
4. 重建后运行 BridgeParity、[VideoBridgeParity](../Tests/Rendering/VideoBridgeParity/README.md)、HostCapture 和 PortalHost 严格检查。隔离副本的 23 组基础与四组新增画面均通过。生产共享文件尚未合并。
5. 核定 Test1 的 F12 发布范围。若纳入，游戏提供场景与资源，宿主管理音轨。完整运行画面、动态特性和实际音频输出仍待验证。

## 游戏渲染配置补丁

两份共享补丁合并后，请游戏工作流审查 [游戏配置补丁](../Tests/Rendering/BridgeParity/ProposedGameRenderConfiguration.patch)。它设置三关探针、FXAA、抖动和门洞视口比例，并传递正交尺寸。隔离副本的真实 GameSession 通过 HostCapture 和 PortalHost 严格检查，来源与画面见 [宿主证据](../Tests/Rendering/Captures/RenderHostProposed-2026-12-20-r01/README.md)。生产文件尚未合并。

## Test1 与透明光照交接

在现有两份共享补丁后，集成工作流审查 [构建依赖补丁](../Tests/Rendering/BridgeParity/ProposedTransparentSpecularBuild.patch)。原生和托管渲染已支持 transparentBlend 的 premultipliedSpecular 值，标志位 64。构建补丁为根 CMake 的依赖列表添加 renderer_transparency.h。

游戏工作流依次审查 [三关配置](../Tests/Rendering/BridgeParity/ProposedGameRenderConfiguration.patch)、[Test1 模块](../Tests/Gameplay/BridgeParity/ProposedTest1Game.patch)、[Test1 材质和灯光导出](../Tests/Rendering/BridgeParity/ProposedTransparentSpecularGame.patch)、[Test1 环境光](../Tests/Rendering/BridgeParity/ProposedTest1Environment.patch)。环境光补丁依赖 Test1 模块。每份补丁先执行 git apply --check。

七份补丁已在全新副本依次应用。Test1 探针、桥接、视频桥接、三关和门洞严格检查通过。静态 sRGB MAE 从 0.00265245 降至 0.00238112。详细来源和未完成项见 [隔离证据](../Tests/Rendering/Captures/Test1Integrated-2026-12-20-r01/README.md)。生产接线仍待各工作流审查。

## 非阻塞视频接线

完成前述七份补丁后继续按顺序检查并应用以下补丁。

8. 集成工作流审查 [非阻塞视频共享补丁](../Tests/Rendering/BridgeParity/ProposedNonBlockingVideoIntegration.patch)。SceneVideoTexture.NonBlocking 默认为 false。启用时 RendererBridge 使用 UpdateAvailable，保留已解码纹理并由后台追帧。
9. 游戏工作流审查 [Test1 非阻塞补丁](../Tests/Rendering/BridgeParity/ProposedNonBlockingVideoGame.patch)。Test1 显式启用该选项，截图探针在采图前等待目标帧。

[隔离证据](../Tests/Rendering/VideoClock/BridgeEvidence-2026-12-20-r01/manifest.json)记录九份补丁、桥接、探针、宿主构建与截图结果。静态和视频截图与此前同步路径逐字节一致。实际设备声画同步、失焦恢复和可见窗口仍待验收。

## 九份补丁的严格宿主复测

[固定机位与门洞证据](../Tests/Rendering/VideoClock/HostEvidence-2026-12-20-r01/manifest.json)记录九份补丁的隔离副本。三关六机位与六个门洞视图严格检查通过，12 张图与此前参考逐字节一致。来源核验脚本见 [VerifyHostEvidence.py](../Tests/Rendering/VideoClock/VerifyHostEvidence.py)。真实窗口、声音设备和播放相位仍需集成验收。


## 2026-12-20 完整组合顺序

完整接线请以 [Prepare.py](../Tests/Rendering/CombinedParity/Prepare.py) 的 PATCHES 顺序为准。脚本在隔离副本先检查再应用十七份补丁。集成和游戏可按该列表审查各自拥有的文件。

第 8 份为 [Held 输入建议](../Tests/Rendering/CombinedParity/ProposedHeldInput.patch)。第 9 至 12 份依次为游戏控制、显示契约、显示游戏页和 Test1 未缩放时钟。第 13 份为非阻塞共享接线，第 14 份为 [时钟之后的非阻塞游戏接线](../Tests/Rendering/BridgeParity/ProposedNonBlockingVideoGameAfterClock.patch)。第 15、16 份为游戏提供的滚轮和暂停输入，第 17 份为 [Test1 Escape 补充](../Tests/Rendering/CombinedParity/ProposedTest1PauseInput.patch)。

早期九份清单中的非阻塞游戏补丁适用于未合并时钟的情况。完整组合使用第 14 份。旧 [暂停分派建议](../Tests/Rendering/CombinedParity/ProposedPausedInputDispatch.patch)已由游戏的 PausedInput 方案替代。

[最新组合证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r03/manifest.json)记录根 Release 验收、242 项游戏测试、严格 GPU 和视频检查。三关、门洞与 Test1 共 14 张图与参考逐字节一致。生产接线和实际窗口、设备验收仍待完成。


### 第十八份补丁 · 加载恢复

游戏工作流新增 [加载恢复建议](../Tests/Gameplay/BridgeParity/ProposedLoadRecovery.patch)，在暂停输入与 Test1 Escape 补丁之后应用。新场景初始化失败时保留旧场景，外部副作用仍需各模块自行处理。

[最新组合证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r04/manifest.json)记录十八份补丁。根 Release 构建、243 项游戏测试、严格三关与门洞、Test1 和视频桥接通过。14 张 PNG 与既有参考逐字节一致。生产接线及真实窗口验收仍待完成。

### 第十九、二十份补丁 · Test1 音频采样时钟

19. 集成审查[音频接口](../Tests/Rendering/CombinedParity/ProposedAudioClockIntegration.patch)。查询返回累计源采样帧、采样率、音轨帧数和循环状态。静音设备测试覆盖停止后查询、跨循环计数及真实立体声音轨。
20. 游戏随后审查[Test1 接线](../Tests/Rendering/CombinedParity/ProposedTest1AudioClock.patch)。音频时钟可用时视频采用非循环解码，按音频帧数取模。时钟丢失后使用最后位置和未缩放时间继续。无法提供位置的适配器保留原回退路径。

[组合证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r05/manifest.json)记录二十份补丁的隔离验收。生产合并后需重跑根构建与严格画面，并验证实际设备输出延迟及窗口恢复。

### 联合音视频验收

按 [RunVisual.ps1](../Tests/Rendering/CombinedParity/RunVisual.ps1) 完成严格画面后，运行 [RunMediaClock.ps1](../Tests/Rendering/CombinedParity/RunMediaClock.ps1)。隐藏窗口探针使用真实音频设备的零音量语音，验证采样驱动、暂停、循环及 GPU 回读。实际可听输出、设备延迟和可见窗口操作需另验。

[隔离证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r06/manifest.json)记录 313 帧，循环前后均收敛。此次测试最大稳定区间滞后 0.040 秒。

### 生产合并核对与复测

运行 `python -B Tests/Rendering/CombinedParity/AuditProduction.py check` 查看 51 个涉及文件与隔离结果的匹配状态。已有人为调整的文件可能显示 different，需要审查。核对结果不单独证明运行行为。

合并完成后可运行 `Tests/Rendering/CombinedParity/RunProduction.ps1 -OutputRoot <仓库Out下的新路径>`。它从当前源码建立无补丁快照，执行根构建、严格画面及音视频联合检查。总体计划要求的生产根构建和可见窗口验收仍由负责集成的工作流记录。
