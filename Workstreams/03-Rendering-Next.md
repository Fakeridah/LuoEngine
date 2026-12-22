# 渲染后续任务

## 当前基础

原生 D3D11、Lit、方向光阴影、离屏目标、裁剪、贴花、叠加视图、基础后处理和 C# 封装已交付。根构建和 GPU 回读、托管窗口、宿主渲染检查均已通过。

## 本轮目标

对照 D:\Unity\LUO\Docs\RENDERING_AND_AUDIO.md 和实际渲染配置，列出仍会影响 LUO 当前画面的功能。按实际使用范围优先完成，并保留可复现的 GPU 测试。优先核对抗锯齿、环境遮蔽、局部光源、蒙皮与后处理缺口。逐项标注已实现、已验证和仍缺失的部分。

## 边界

- 修改 Engine/Native/src/renderer.cpp、渲染专用头文件、Engine/Shaders、Engine/Managed/Luo.Rendering、Tests/Rendering。
- 共享 ABI、Luo.Engine 契约、宿主和根构建由集成对话维护。需要变更时在 Workstreams/Rendering-Requests.md 写明签名和原因。
- 游戏侧通过 GameContext.Rendering 提供视图、目标、裁剪、贴花及后处理。使用 SceneRenderPlan 与宿主接线。传送门空间变换可使用 PortalLink，具体游戏规则由游戏对话实现。
- 原 Unity 工程只读，运行时不依赖 Unity。

## 验证

运行 .\Build.ps1 -RunGpuTests -RequireRenderer。新增功能要有 GPU 回读或托管测试。完成后在 01-Rendering.md 记录改动、测试结果、画面限制和接口请求。

## 2026-12-20 当前核查

- 已完成 MSAA、SSAO、局部光、天空、HDR 图像环境光和 GPU 蒙皮的独立回读。公共契约状态见 Rendering-Requests.md。
- 菜单背景实际启用 LuoMenuLocalLightmapOverride，引用 EXR 光照图和方向贴图。正在补齐光照图采样及所需解码。
- 固定机位 Unity 画面对照和场景数据导出仍待完成。

### 第七轮验证

烘焙光照与 EXR 解码已通过完整原生和托管测试。后续核对游戏工作流提出的门面屏幕投影。实际场景光照映射和固定机位对照仍待完成。

### 第八轮验证

门面屏幕投影已接入，GPU 和托管测试通过。不同目标尺寸、前景遮挡与裁剪均已回读。


### 第九轮　辉光

已按 RidahVolumeProfile.asset 的启用组件和 BloomAndFlare.cs、BrightPassFilter.shader、SeparableBlurPlus.shader、Blend.shader 核对并实现固定参数的辉光滤波。GPU 独立回读通过。此处配置的运行时相机归属和固定机位画面对照仍待核验。集成与游戏工作流可在确认实际 Volume 后传递 BloomIntensity 和 BloomThreshold，无需新增 ABI。


### 第十轮　天空接线

已生成三个测试场景的静态 HDR 天空近似。生成与限制见 Engine/Assets/Skies/README.md。请集成工作流处理发布资源路径，游戏工作流在确认相机和主光后为对应场景设置 SceneSkybox。真实 Unity 固定机位对照仍待完成。


### 第十二轮　固定机位

独立版的三关双机位与无阴影变体截图已保存至 Tests/Rendering/Captures/2026-12-20。截图工具及校验命令见 Tests/Rendering/Capture/README.md。

原场景方向光关闭阴影。请游戏工作流核实并接入对应场景的 NonShadowCasters，保留门户等已有动态标记。集成工作流需验证主视图和各离屏视图收到该设置。Unity 参考图和逐像素比较仍待完成。


### 第十四轮　屏幕贴图接线

原生和托管屏幕贴图层已通过独立测试。请集成工作流合并公共声明、场景契约与宿主映射。请游戏工作流核对批准的菜单素材及布局，设置主视图贴图。具体接口与限制见 Rendering-Requests.md 和 Tests/Rendering/ScreenSprites.md。文字排版与输入仍由界面工作流处理。

### 第十八轮　辉光来源复核

已补充可选 URP Gaussian 路径与 GPU、托管测试。原配置主对象引用的相关组件均禁用，原版运行时 Volume 参数待采样。公共 ABI 和宿主模式映射已发出请求。

### 第十九轮　对照工具

离线对比工具及合成测试已通过。原版同机位截图仍待采集，需保留相机、场景来源和渲染设置记录。详见 Tests/Rendering/Capture/COMPARE.md。

### 第二十轮　文字接线

屏幕文字层及字体回读已完成。请集成工作流映射 SceneScreenText，游戏工作流按原布局提交文字并打包字体及授权文件。具体字段见 Rendering-Requests.md。Unity TMP 画面对照仍待采集。

### 第二十一轮　采样能力

设备采样能力查询及降级选择已通过原生与托管测试。请集成工作流映射 GameContext，游戏工作流按能力显示设置选项。接口见 Rendering-Requests.md。


### 第二十二轮　环境光与画面对照

Unity 编辑模式固定机位参考图、天空浮点采样和环境探针已生成。原生探针、托管映射与 GPU 测试通过。诊断配置下的六视角误差和剩余差异见 Tests/Rendering/UnityEnvironment.md。

下一步请集成工作流合入公共声明及逐视图映射，请游戏工作流转换已核对的材质 RGB 并设置天空、镜面环境光和探针。接线完成后复核正式游戏数据及运行时画面。
### 第二十三轮　Test1 范围审计

Test1 的编辑模式采图及静态引用审计已完成。当前游戏目录无引用，原构建设置启用。请集成核定是否属于独立版可启动内容，请游戏工作流将证据关联 F12。视频和运行时切换待验证。正式游戏环境光接线及三关画面仍待跨模块验收。

### 第二十四轮　正式网格复测

正式导出数据已完成 RGB 转换。Unity 内置立方体和圆柱已接入，固定机位比较见 Tests/Rendering/UnityReference/Primitives.md。请集成合并逐视图探针接口后完成实际游戏宿主画面验收。

### 第二十五轮　方向光颜色

URP 提交值与 Light.color.linear 乘强度一致。游戏工作流需修正方向光导出颜色，随后按新关卡哈希复测。证据和命令见 Tests/Rendering/Lighting/Lighting.md。

### 第二十六轮　FXAA

FXAA 原生、托管及固定机位测试已完成。公共声明和 ScenePostProcess 映射已记入 Rendering-Requests.md。请集成合并后由游戏设置相应相机选项，再验证正式宿主画面。抖动及运行时覆盖仍待核对。

### 第二十七轮　正式导出复测

方向光正式导出已通过对照，六机位重新采集与比较完成。证据见 Tests/Rendering/Captures/UnityFormalFxaa-2026-12-20。请按 FXAA 接口请求继续宿主接线和运行时验收。

### 第二十八轮　输出抖动

原生、托管和蓝噪声生成测试通过。公共声明、ScenePostProcess 映射和根 CMake 头文件依赖已写入 Rendering-Requests.md。请集成合并后由游戏接入相机设置。运行时覆盖仍待验证。

### 第二十九轮　宿主采图

HostCapture 已构建并验证图像和源码哈希。当前严格检查返回 3，待探针、FXAA 和抖动接线后重测。实际宿主的动态相机与窗口操作仍需集成验收。

### 第三十轮　离屏投影比例

已提供托管视图比例选项并完成 GPU 双层合成检查。请集成映射 SceneRenderView.MatchMainViewportAspect，请游戏为每层门洞视图启用。实际场景验收待接线后进行。证据见 Tests/Rendering/ViewportProjection/README.md。

### 第三十一轮　实际门洞宿主回读

PortalLab 的生产宿主回读与强制校正对照已完成。4:3 和方形视口的实际误差分别约为 0.003612、0.005285，校正后约为 0.000183、0.000358。共享标志尚未启用，严格检查返回 3。接线后请运行 PortalHost --strict，命令见 Tests/Rendering/PortalHost/README.md。

### 第三十二轮　文字对照后续

12 组实际 TMP 样本和两组 GDI+ 结果已保存并验证。集成映射 ScreenText.BaselineOffsetEm 后，请游戏在批准字体的居中文字中评估 0.056 em。实际菜单布局、窗口交互和其他字体仍待验收。

### 第三十三轮　菜单颜色后续

五组 Unity Canvas 与原生颜色对照已保存并通过哈希检查。请在屏幕贴图接线时确认线性 RGB 和直通 alpha。游戏侧迁移原 Graphic 色值时需显式转换 RGB。实际菜单画面仍待验收。

### 第三十四轮　菜单图片后续

真实菜单图和图标的采样修复已通过图像比较及 GPU 回归。800 × 600 的少量高对比像素仍有差异，原因待验证。请游戏接入实际图片与布局，随后核对完整菜单和窗口缩放。

### 第三十五轮　菜单扩边后续

原组件与原生渐变合成在三种视口下通过比较。请集成映射屏幕贴图 DesignSize 和 FadeOutsideDesign，游戏侧已有 MenuArtwork 数据。完整菜单的宿主画面与交互仍待验证。

### 接线与复测顺序

请按 [合并清单](Rendering-Merge-Checklist.md)完成共享契约和游戏映射。接线后运行 HostCapture 与 PortalHost 的严格检查，补充窗口证据。

### 第三十六轮　菜单标记后续

七张透明标记贴图及来源校验已提供。请游戏将所需图片复制到游戏内容并核对品牌边框和选中行装饰。布局坐标见 Tests/Rendering/UnityReference/Marks.md。

### 第三十七轮　文字对齐后续

中线与顶左对齐已完成 36 组对照。请集成映射 SceneScreenText.Layout，游戏接线后复核实际菜单尺寸、缩字和多行正文。证据见 Tests/Rendering/UnityReference/Midline.md。

### 第三十八轮　菜单整页后续

请游戏接入选中行布局和品牌装饰，并同步命中区域。共享契约完成后更新 MenuHost 的游戏文字布局映射，复核宿主整页和窗口交互。见 Tests/Rendering/MenuHost/README.md。

### 第三十九轮　测量接线后续

请集成使用 Renderer.MeasureTextWidth 为游戏提供设计像素测量，并映射 MenuTextSpec.Layout 与 MenuSpriteSpec.Tint。新游戏布局的六组原生回读已复核，生产桥接和真实窗口仍待验证。

### 第四十轮　宽度测量后续

请集成将 MeasureTextWidth 传给游戏菜单的 Texts 和 TrailSprites。原 TMP 的 136 组宽度对照已完成。实际窗口的动画、鼠标和键盘仍待验收。见 Tests/Rendering/TextMeasure/README.md。

### 章节浏览裁剪后续

屏幕元素裁剪已实现并通过 GPU 回读。请集成映射 SceneScreenSprite 和 SceneScreenText 的 ClipRect 及公共 ABI，请游戏为滚动行设置分类和关卡视口裁剪框。搜索输入、滚轮、焦点与窗口尺寸变化仍待宿主验证。

最新宿主固定机位和门洞检查已重跑，严格检查均返回 3。来源与图像见 [宿主复测](../Tests/Rendering/Captures/RenderHostCheck-2026-12-20-r08/README.md)。

### HUD 接线后续

HUD 度量与离屏回读已完成。请集成按 [合并清单](Rendering-Merge-Checklist.md)映射游戏的物理像素布局，核对输入、暂停和菜单状态。请游戏保留布局测量与文字绘制框的区别。原版字体和运行时视觉基线仍待窗口验证。

### 生产桥接复测

集成合并契约后运行 [BridgeParity](../Tests/Rendering/BridgeParity/README.md)。先检查退出码 0，再重跑 HostCapture 与 PortalHost 严格检查。若画面不同，输出会指出探针、后处理、视口或屏幕元素用例。游戏配置和实际窗口仍需分别验收。

### 正交相机与主视图后续

请集成将可空 CameraState.OrthographicSize 映射到主视图、离屏视图和叠加相机。单位为垂直半高的世界单位，空值使用透视。接线后运行 BridgeParity、HostCapture 与 PortalHost。主视图回读在 Present 前采集，见 [BridgeParity](../Tests/Rendering/BridgeParity/README.md)。

Test1 为原版启用的构建场景。其正交投影已支持。是否作为独立版可启动内容，以及特殊材质和视频的实现范围，仍需集成按 F12 的来源证据核定。

### 共享补丁交接

集成方可审查 [ProposedIntegration.patch](../Tests/Rendering/BridgeParity/ProposedIntegration.patch)。补丁已经在隔离副本构建并通过桥接回读。合并后重建生产项目，运行真实 BridgeParity、HostCapture、PortalHost 和根验收。

### 下一步 · 视频与表面效果接线

1. 集成方按 [桥接说明](../Tests/Rendering/VideoBridgeParity/README.md)顺序合并两份补丁。重建并运行 BridgeParity、VideoBridgeParity、HostCapture 和 PortalHost 严格检查。
2. 集成方依据 [Test1 核查](../Tests/Rendering/UnityReference/Test1.md) 记录 F12 范围决定。若纳入，游戏提供场景对象、材质、纹理和视频资源，宿主维护视频与音频的生命周期。
3. 在实际场景验证透明排序、相机背景、缩放、循环、动态特性切换及音频设备输出。原版完整运行画面对照仍待采集。

### 宿主接线复测

请集成先审查两份共享补丁，游戏随后审查 [游戏配置补丁](../Tests/Rendering/BridgeParity/ProposedGameRenderConfiguration.patch)。隔离合并的 HostCapture 和 PortalHost 严格检查通过，生产文件尚未合并。见 [宿主证据](../Tests/Rendering/Captures/RenderHostProposed-2026-12-20-r01/README.md)。合并后重跑根构建、桥接和严格采图，再完成真实窗口及动态场景验收。

### Test1 接线复测

请集成和游戏按 [合并清单](Rendering-Merge-Checklist.md)审查七份补丁。游戏导出需保留灯光 XYZ 映射和透明高光属性。Test1 模块接入现有环境探针与天空反射。隔离测试已通过，生产合并后重跑根验收。实际音频输出、动态渲染特性与窗口操作仍待验证。

### Test1 动态开关后续

[特性引用审计](../Tests/Rendering/UnityReference/FeatureToggleEvidence-2026-12-20.json)确认开关目标不在已采集的 High Fidelity 管线中。请集成在实际窗口验收时核查质量和 Renderer 切换，游戏在 Test1 运行时核查视频循环、暂停和离开场景后的声音生命周期。若管线切换使 ScreenDisturb 生效，请记录具体设置与画面，渲染工作流据此处理。

### Test1 媒体时钟后续

请集成依据 [时钟证据](../Tests/Rendering/VideoClock/README.md)核查音频播放位置与失焦恢复。请游戏在共同媒体时钟可用后复核 Test1 的循环和暂停。现有视频大跨度跳时会等待解码，恢复窗口时需记录帧延迟。真实设备相位尚未验证。

### 非阻塞视频后续

请集成和游戏按 [合并清单](Rendering-Merge-Checklist.md)审查新增接线。非阻塞路径已通过 [真实视频与桥接验证](../Tests/Rendering/VideoClock/README.md)。仍需确认音频播放位置、失焦恢复、设备延迟及可见窗口效果。


### 2026-12-20 完整组合交接

[十七份补丁组合证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r03/manifest.json)通过根 Release、242 项游戏测试及严格 GPU 画面检查。游戏 PausedInput 已纳入，Test1 Escape 已补充。请按 [合并清单](Rendering-Merge-Checklist.md)审查生产接线。

生产合并后，渲染工作流重跑严格 HostCapture、PortalHost、视频桥接和 Test1。集成核验真实窗口、显示控制、音频与失焦恢复，游戏核验实际交互。阶段 C 尚待签收。

### 2026-12-20 · 音视频同步复测

Test1 源语音采样时钟的共享接口与游戏接线已形成建议补丁。隔离测试覆盖尾帧、循环、暂停与位置丢失回退，真实音轨静音设备测试跨循环通过。见[证据](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r05/manifest.json)。

待集成和游戏合并后复测可见窗口、失焦恢复、实际音频输出及设备延迟。渲染负责重跑严格图像检查。阶段 C 尚未签收。

### Test1 联合探针复测

[隔离联合探针](../Tests/Rendering/CombinedParity/Evidence-2026-12-20-r06/manifest.json)通过真实音轨采样、暂停恢复、循环和 GPU 回读。生产合并后应复跑联合探针和严格画面。可见窗口、失焦恢复、可听输出与设备延迟仍待集成验证。

### 生产复测交接

[生产验收脚本](../Tests/Rendering/CombinedParity/RunProduction.ps1)已在独立测试仓库跑通。来源变更检测和逐文件差异核对均已验证。待游戏工作流记录合并稳定后，使用新输出路径运行生产快照复测，保留实际窗口与设备输出的独立验收。

## R-FIRST-LEVEL-STATIC-R73-20261222-01 · 静态量化完成

[首关静态采集](../Out/R-FIRST-LEVEL-STATIC-R73-20261222-01/result.json)使用 r73 发布库和 640×360 固定相机。相机位置、FOV、近平面和远平面与封存 r05 参数吻合。回读 PNG 与 r66 一致。对 Unity 参考的平均绝对 sRGB 差为 0.00819268，14,019 个像素最大通道差超过 8，最大通道差为 103。

此前 r68 停批源于探针缺少游戏程序集。本批先校验发布依赖并复制到探针目录，源码及发布包前后核对通过。该结果适用于静态机位，运行中的相机可能不同，Unity 动态对照仍未验证。

## R-DEFERRED-HOST-R73-20261222-01 · 图形回归结果

[r73 六机位](../Out/ReleaseR73FixedGraphics-20261222-01/run.json)与 Unity 参考平均绝对 sRGB 差为 0.003473 至 0.004354。[抗锯齿和 Deferred](../Out/ReleaseR73AADeferred-20261222-01/run.json)离屏回归通过。

[DeferredHost](../Out/R-DEFERRED-HOST-R73-20261222-01/result.json)通过。DeferredSceneHost 旧场景基线比较未通过，六图各有 3,916 至 24,252 个像素的最大通道差超过 1，最大通道差为 53 至 91。见[逐图日志](../Out/R-DEFERRED-HOST-R73-20261222-01/host-audit/scene-parity.log)。首关静态与窗口相机采样分别见[静态采集](../Out/R-FIRST-LEVEL-STATIC-R73-20261222-01/result.json)和[运行时相机](../Out/G-CAMERA-POSE-R73-20261222-01/captures/results.json)。

## R-BASELINE-CONTEXT-R73-20261222-01 · 旧基线差异背景

[可复现对照](../Out/R-BASELINE-CONTEXT-R73-20261222-01/result.json)比较 r40、r73、旧场景基线和 Unity 编辑模式参考，六视角输入哈希保持稳定。r73 相对 r40 的 Unity 平均绝对 sRGB 差在六视角均降低。[旧基线严格检查](../Out/R-DEFERRED-HOST-R73-20261222-01/result.json)仍失败，旧基线未替换。动态对照仍待验证。
