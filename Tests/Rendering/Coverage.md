# 当前项目渲染覆盖矩阵

## r40 固定画面证据

[r40 验收](../../Out/RenderingReleaseR40-20261221-r01/run.json)四组通过。[32 张封存对照](../../Out/ReleaseR40FixedRegistration-20261221-01/seal.json)与 r39 逐字节一致。[GPU 回归](../../Out/ReleaseR40Rendering-20261221-01/run.json)和[纹理过滤](../../Out/ReleaseR40Rendering-20261221-01/filter/run.json)通过。

首关与 Unity 编辑参考的 sRGB MAE 为 0.008607，15,758 个像素最大通道差超过 8，峰值为 103。动态时域等价性仍未验证。历史记录保留各阶段证据范围。


## R39-CURRENT-RENDERING · 当前首版证据

[r39 固定机位回归](../../Out/RenderingReleaseR39-20261221-r01/evidence-vs-r34.json)涵盖第一关 1 张、固定机位 6 张、抗锯齿 6 张、Deferred 19 张，与封存参考逐字节一致。
[r39 合成 Deferred](../../Out/ReleaseR39Deferred-20261221-01/run.json)和[反馈恢复](../../Out/ReleaseR39Feedback-20261221-01/run.json)通过。当前 63 项选定渲染来源、584 个包文件及 117 个固定机位归档文件的哈希核对见[当前核对](../../Out/RenderR39CurrentIdentity-20261221-01/analysis.json)。

[第一关与 Unity 编辑模式参考](../../Out/RenderingReleaseR39-20261221-r01/first-level/run.json)的 sRGB MAE 为 0.008607，15,758 个像素的最大通道差超过 8，峰值为 103。原因仍待验证。真实动态时域等价性尚未签收。下列历史记录保留各阶段的证据边界。


范围对应 [功能清单](../../Workstreams/FEATURE-INVENTORY.md) 的 A02、A03、A04。下列证据区分原版保存状态、独立实现与宿主接线。编辑模式采图不执行游戏运行时覆盖。阶段 C 仍需核对共享接线并完成实际场景验收。

| 项目 | 原版或当前场景证据 | 独立实现与验证 | 当前状态 |
| --- | --- | --- | --- |
| A02 相机抗锯齿 | RidahFPS 相机启用 FXAA，三关编辑模式均采到同一设置。见 [FXAA](Fxaa.md) | Post.hlsl 的 FXAA、GPU 与托管检查。六视角对照见 [正式参考](Captures/UnityFormalFxaa-2026-12-20) | 原生通过。共享后处理映射和游戏相机接线待验 |
| A02 输出抖动 | 同一相机启用抖动。见 [输出抖动](Dithering.md) | 8 位 sRGB 抖动、蓝噪声生成与 GPU 回读通过。噪声序列与 URP 不同 | 原生通过。共享映射和运行时覆盖待验 |
| A02 画质与采样 | 原保存的 High 管线 MSAA 为 1。原设置脚本和关卡可覆盖采样数 | [采样能力](Samples.md)覆盖设备查询、解析和非法输入。游戏当前默认请求 2，Test_A 有关卡覆盖 | 设备与实际运行覆盖待窗口验收 |
| A02 后处理 Volume | 配置列出辉光、SSAO 等。默认资产的被引用辉光组件未激活，运行时脚本可覆盖强度。见 [辉光](Bloom.md) | 原生辉光、SSAO、曝光、暗角和色调映射已有 GPU 检查。辉光默认高斯路径有单独测试 | 实际运行时 Volume 混合和覆盖待采样。自定义滤镜仅在配置存在时纳入 |
| A02 主菜单画面 | 批准视图存在时使用黑色清屏，包含图像、文字与设计区域。备用三维背景为条件路径 | 原生屏幕贴图、文字、渐变及等比布局有 GPU 或托管检查。[实际菜单图片](UnityReference/Artwork.md)已完成采样对照。[文字](UnityReference/Text.md)已有批准字体的居中 TMP 对照。见 [贴图](ScreenSprites.md)、[文字](ScreenText.md) | 游戏布局、宿主绘制映射与原版页面对照待验 |
| A03 网格与材质 | 三关 29 个立方体和 1 个圆柱。材质 RGB 按线性空间导出。见 [内置网格](UnityReference/Primitives.md) | 采样的 Unity 网格与 URP Lit 直射、环境着色。正式关卡六视角对照保留来源 | 静态对照通过。运行时素材和状态变更待验 |
| A03 方向光与阴影 | 三关方向光禁用投影，URP 提交色与线性化光色相符。见 [光色](Lighting/Lighting.md) | GPU 阴影测试通过。游戏将禁用投影对象传入主视图与门洞视图 | 固定机位使用无阴影场景配置。宿主接线按 [宿主采图](HostCapture.md) 复测 |
| A03 天空与环境 | 三关使用同一套天空与探针数据。见 [环境采样](UnityEnvironment.md) | HDR 天空、图像环境光与九项探针有 GPU 检查。光照与反射分开设置 | 正式游戏已有天空与图像环境光。探针的宿主映射待验 |
| A04 多视图与屏幕投影 | PortalLab 是独立版场景，游戏构建递归视图和裁剪平面 | [视口投影](ViewportProjection/README.md)覆盖旋转、平移、世界裁剪和双层合成。[实际宿主](PortalHost/README.md)验证两个顶层视图 | 主视口比例的共享标志待映射。严格宿主检查当前返回 3 |
| A04 其他场景行为 | 固定门对、出口阻挡、角色碰撞由游戏工作流维护 | 原生渲染不处理碰撞和运动 | 跨门动态物体、远端平台和任意倾斜门仍由游戏工作流核对 |

## 固定机位证据

[正式 FXAA 对照](Captures/UnityFormalFxaa-2026-12-20/ComparisonFxaa/comparison.json)记录三关六视角的 sRGB MAE。关闭阴影并启用 FXAA、探针和天空时约为 0.003199 至 0.004209。[抖动对照](Captures/UnityDither-2026-12-20/Comparison/comparison.json)约为 0.003493 至 0.004408。两组均使用显式诊断配置，实际宿主见 [HostCapture](HostCapture.md)。

[Test1 审计](UnityReference/Test1.md)记录原项目启用的独立渲染测试场景和静态引用。当前游戏目录未引用该场景。是否纳入独立版可启动内容仍待集成核定。视频播放、专用效果及动态加载需要单独证据。

## 阶段 C 待办

- 集成工作流合并探针、FXAA、抖动、屏幕元素和视图比例契约，核对根构建。
- 游戏工作流接入实际相机设置及每层门洞视图的比例标志。
- 渲染工作流在接线后重跑 HostCapture 与 PortalHost 的严格检查，保存新图与来源。真实窗口、动态相机和菜单画面由对应工作流提供运行证据。

## 整页菜单对照

[整页菜单对照](MenuHost/README.md)覆盖中英文和三种视口。游戏当前布局整页 sRGB MAE 为 0.0115 至 0.0138，原版坐标诊断布局为 0.0027 至 0.0045。导航和品牌仍需游戏接线，生产宿主与交互待验。

## 菜单新布局复测

游戏的新布局、品牌和装饰已通过 [六组整页回读](MenuHost/README.md)。渲染器提供文字宽度测量。当前验证使用游戏布局直接提交，生产桥接与窗口交互仍待验。

## 2026-12-20 屏幕裁剪与宿主复测

[屏幕裁剪](ScreenClip/README.md)已覆盖三种视口下的渐变、扩边与文字。共享屏幕契约的 ClipRect 映射待集成。章节浏览的滚动和输入仍待宿主接线。

[最新宿主复测](Captures/RenderHostCheck-2026-12-20-r08/README.md)已验证来源与图像。三关探针数量仍为 0，后处理为空，门洞比例标志未启用。两项严格检查返回 3，阶段 C 尚未签收。

## 2026-12-20 HUD 度量

[HUD 测试](HudHost/README.md)使用游戏布局和原生字体度量，完成三种视口的 15 张离屏回读。70 组 Unity UI Text 样本记录了字体差异。中文 Noto 样本字宽匹配，实际字体基线与窗口操作待验证。生产宿主接线尚未完成。

## 生产桥接回读

[BridgeParity](BridgeParity/README.md)编译生产桥接并比较合成视图。真实契约基线逐字节一致，扩展检查返回 3。临时合并模拟的九个用例逐字节一致，九项错误注入均被检测。此结果不代表真实公共契约或游戏接线已完成。详见[记录](BridgeParity/Evidence-2026-12-20-r01.json)。

## 正交投影与生产桥接

[正交投影](Orthographic/README.md)验证不同深度、相机旋转、裁剪、平行视线及遮蔽。真实着色通过，两个临时着色错误均被检测。Test1 的保存相机使用正交 Size 5，生产相机契约仍待映射。

[桥接回读](BridgeParity/README.md)比较主视图与离屏视图。真实契约基线通过，扩展返回 3。临时映射的 21 组画面逐字节一致，15 项错误注入均被检测。见[来源与结果](BridgeParity/Evidence-2026-12-20-r02.json)。实际场景和窗口仍待验。

## 2026-12-20 视频与表面效果

Test1 的 Distort、Glitch、视频背景及视频纹理已通过 [表面回读](SurfaceEffects/README.md) 和 [视频回读](VideoTexture/README.md)。原视频为 1920 × 1080、10 秒，帧变化已验证。60 Hz 更新测量仅代表此次设备与运行条件。

[隔离桥接](VideoBridgeParity/README.md)四组画面零差异，基础桥接 23 组通过。生产公共契约仍缺字段，两个严格桥接测试返回 3。实际 Test1 场景、动态特性、音频同步与窗口运行仍待验收。见 [证据](VideoSurfaceEvidence-2026-12-20-r01.json)。

### Glitch 原始片元 GPU 对照

[源片元对照](GlitchReference/README.md)覆盖两种目标尺寸与六组时间。12 组回读零差异，三项错误注入均被识别。来源、阈值和控制指标见 [证据](GlitchReference/Evidence-2026-12-20.json)。完整场景运行仍待验收。

### Distort 原始片元 GPU 对照

[源片元对照](DistortReference/README.md)覆盖两种目标和六组时间，12 组回读零差异。缩放、时间和透明度的三项错误注入均被识别。见 [证据](DistortReference/Evidence-2026-12-20.json)。

### 隔离宿主接线复测

[宿主证据](Captures/RenderHostProposed-2026-12-20-r01/README.md)中两份共享补丁与游戏配置补丁依次合并，三关与门洞严格检查通过。六视角 sRGB MAE 为 0.003649 至 0.004693。生产接线尚待各工作流审查，运行时和窗口验收仍待完成。

## Test1 平面与透明高光

[隔离集成证据](Captures/Test1Integrated-2026-12-20-r01/README.md)覆盖 Unity 平面采样、URP 保留高光透明混合、Test1 灯光颜色与环境光接线。七份补丁在隔离副本中通过桥接、视频、三关和门洞检查。静态图仍有动态着色器时间与采样差异。生产合并、窗口操作、声音和动态渲染特性待验收。

## Test1 开关引用复核

[静态证据](UnityReference/FeatureToggleEvidence-2026-12-20.json)确认 Test1 的 ScreenDisturb 开关指向未列入所采集 High Fidelity 管线的 Renderer。该结论适用于已记录的序列化资源和编辑器设置。运行时质量切换与脚本修改仍待验证。静态画面与七份补丁的隔离验收见 [Test1 集成证据](Captures/Test1Integrated-2026-12-20-r01/README.md)。


## 2026-12-20 十七份补丁组合复测

| 清单项 | 隔离验证 | 剩余验收 |
| --- | --- | --- |
| A02 | FXAA、抖动、屏幕元素及后处理经共享接线后通过 GPU 和托管检查 | 生产接线、窗口缩放与输入、运行时 Volume 覆盖 |
| A03 | 三关六机位通过严格检查，图像与既有宿主参考逐字节一致 | 生产接线、动态材质与实际相机状态 |
| A04 | 六个门洞视图通过严格检查，实际与校正图最大通道差为 0 | 生产接线及实际窗口中动态门洞行为 |
| F12 | Test1 静态与视频参考、非阻塞桥接通过；r26 发布包的[视频时钟](Test1VideoReleaseAudit/README.md)、[真实零音量音频](Test1AudioReleaseAudit/README.md)、[停顿恢复](Test1StallReleaseAudit/README.md)与[尺寸适配](Test1ResizeReleaseAudit/README.md)通过 | 实际可听输出、扬声器延迟、失焦及可见窗口，Unity 运行画面 |

[组合证据](CombinedParity/Evidence-2026-12-20-r03/manifest.json)关联源文件指纹、补丁顺序、根构建日志和图像来源。隔离 Release 验收含 242 项游戏测试。当前生产源码仍待合并，阶段 C 尚未签收。


### 加载恢复后的组合复测

[十八份补丁证据](CombinedParity/Evidence-2026-12-20-r04/manifest.json)通过严格三关、门洞和 Test1 画面检查，14 张 PNG 与参考逐字节一致。根 Release 243 项游戏测试通过。实际生产合并与窗口、设备验收仍待完成。


### r29 模块加载回归

[r29 Test1 音频回归](../../Out/Test1AudioReleaseR29-20261221-r01/run.json)通过真实项目模块、零音量源语音和生产 GPU 桥接。真实扬声器与可见窗口仍待验证。

## 静态 SDF 文字候选

[18 个常规单行 GPU 对照](../../Out/SdfFontVerification-20261221-03/report.json)平均 IoU 为 0.999791，灰度 MAE 为 0.009011。现有字体路径保持不变，游戏尚未选择 .luofont。范围与限制见 [SDF 字体](SdfFonts.md)。

## SDF 接入状态

[游戏固定窗口对照](../../Out/MenuSdfIntegration-20261221-01/comparison.json)显示设置页平均 sRGB 绝对差降至 0.016845。当前游戏源码已选择覆盖范围内的常规标签。[字符表检查](../../Out/MenuFontCoverageCurrent-20261221-01.json)通过，r41 快照尚未纳入该游戏接入。发布后需核对字体及许可。

## r42 固定画面

[r42 验收](../../Out/ReleaseR42Rendering-20261221-01/run.json)四组通过，[32 张图](../../Out/ReleaseR42Rendering-20261221-01/evidence-vs-r41.json)与 r41 一致。首关与 Unity 编辑参考的 sRGB MAE 为 0.008607，动态时序仍未验证。

## 时域视图隔离

[原生回归](../../Out/TemporalTargetIsolation-20261221-01/native-after.log)检查主视图尺寸和比例变化时仅释放主历史，并比较离屏后续帧。 [托管回归](../../Out/TemporalTargetIsolation-20261221-01/managed-after.json)中两种变化均为 0 个不同像素，显式重置为 118 个。使用合成场景与隐藏窗口，未验证真实动态场景。

## r43 抗锯齿与 Deferred

[r43 合成回读](../../Out/ReleaseR43Graphics-20261221-01/run.json)共 25 张，与 r42 逐字节一致。[时域隔离发布验证](../../Out/TemporalViewIsolationR43-20261221-01/audit-verified.json)通过。真实动态场景仍待验证。

## 天空时域重投影

[r43 发布库与候选着色器](../../Out/TemporalSkyReleaseR43-20261221-01/audit.json)对照合成天空的旋转和平移。TAA 与时域升频的最大 RGB 通道差均由候选控制在 1。真实场景动态画面仍待验证。

## 天空设置历史

[生产候选专项](../../Out/TemporalSkySettingsAuditR43-20261221-01/audit.json)验证天空旋转后不复用旧背景，重复设置保留历史。TAA 与升频的候选画面均与显式重置逐像素一致。原生测试另检查前景运动历史及独立视图。

## r44 天空回归

[r44 发布包](../../Out/TemporalSkyR44-20261221-01/audit.json)通过天空重投影和设置历史测试。包内库与着色器哈希已核对。真实关卡动态画面仍待验证。

## 无天空 Deferred 回归

[r44 差异与候选](../../Out/TemporalSkyDeferredFix-20261221-01/audit.json)记录四像素诊断。候选的 19 张 Deferred 回读与 r43 一致，天空时域专项继续通过。

## r45 天空与 Deferred

[r45 发布专项](../../Out/TemporalSkyR45-20261221-01/audit.json)确认 19 张 Deferred 回读与 r43 相同，天空重投影和设置历史均通过。真实动态场景仍待验证。

## r45 独立复核入口

[复核结果](../../Out/TemporalSkyR45-20261221-01/audit-independent-v2.json)核对 19 张原始回读、13 项归档比较、天空重投影图像和设置历史结果。错误清单哈希被拒绝。命令见 [核验说明](TemporalSkyDeferredAudit/README.md)。真实关卡动态画面仍待同输入对照。

## r45 命名宿主

[DeferredHost 与 DeferredSceneHost](../../Out/DeferredHostR45-20261221-02/run.json)使用 r45 冻结来源及固定机位。13 个合成案例通过。六机位旧基线比较退出 1，B/C 差异与 r40 相同。命令见 [DeferredHost 说明](DeferredHost/README.md)。

## r45 原生与第一关缓冲

[原生 GPU 回归](../../Out/NativeF5R45-20261221-01/run.json)通过，旧六机位基线仍有四张超出阈值。第一关直接检查的[首次](../../Out/FirstLevelGBufferR45-20261221-01/run.json)选错库，[第二次](../../Out/FirstLevelGBufferR45-20261221-02/run.json)链接缺少媒体实现。按 D28 停止本批，直接测量尚未完成。见 [F5 汇总](../../Workstreams/Rendering-F5-R45.md)。

## r45 第一关 GBuffer 直接检查

[直接检查](../../Out/FirstLevelGBufferR45-20261221-04/run.json)测得 640×360、单样本、高精度和 9 次网格提交，RGBA 与发布帧一致。历次失败与修正见 [F5 汇总](../../Workstreams/Rendering-F5-R45.md)。

## r45 固定采样受控检查

[受控 2× 采样](../../Out/ControlledSamplesR45-20261221-02/run.json)六张图与 r17 逐字节一致，旧基线比较最大差为 1。默认 A/B/C 为 2/1/1，B/C 默认图的旧基线差异保留。命令见 [DeferredSceneHost](DeferredSceneHost/README.md)。

## r46 天空专项

[发布库专项](../../Out/TemporalSkyR46-20261221-01/run.json)的 TAA、时域升频和设置历史检查通过。四组固定画面见 [r46 发布记录](../../Out/ReleaseR46Rendering-20261221-01/run.json)。完整边界见 [F5 交接](../../Workstreams/Rendering-F5-R46.md)。

## r47 发布渲染

[天空](../../Out/TemporalSkyR47-20261221-01/run.json)、[第一关缓冲](../../Out/FirstLevelGBufferR47-20261221-01/run.json)和[受控采样](../../Out/ControlledSamplesR47-rendering-20261221-01/run.json)通过。默认旧基线差异及验证边界见 [F5 交接](../../Workstreams/Rendering-F5-R47.md)。

## R-F5-NATIVE-R47-20261221-01 · 原生回归

[冻结源码回归](../../Out/NativeF5R47-rendering-20261221-01/run.json)通过原生测试和 Deferred 回读。默认旧场景基线仍有 B/C 差异。复跑见[说明](FrozenDeferredAudit/README.md)。

## R-F5-TIMING-R47-20261221-01 · 第一关耗时

[发布包测量](../../Out/FirstLevelRenderTimingR47-rendering-20261221-01/run.json)覆盖两种分辨率和两种比例。[运行说明](FirstLevelRenderTiming/README.md)说明 CPU 提交与回读的边界。

## R-F5-R49-GATES-20261221-01 · r49 画面覆盖

[发布四组](../../Out/ReleaseR49Rendering-20261221-01/run.json)、[天空](../../Out/TemporalSkyR49-20261221-01/run.json)、[首关缓冲](../../Out/FirstLevelGBufferR49-20261221-01/run.json)和[命名宿主](../../Out/DeferredHostR49-rendering-20261221-01/run.json)各有独立证据。旧场景默认基线失败，[受控 2×](../../Out/ControlledSamplesR49-rendering-20261221-01/run.json)通过。门槛和差异见[画面证据](../../Workstreams/Rendering-F5-Evidence.md)。
