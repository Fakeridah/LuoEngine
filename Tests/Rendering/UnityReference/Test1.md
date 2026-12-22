# Test1 渲染测试场景核查

## 来源与范围

原场景位于 Assets/Ridah/RidahRendering/PostProcessing/Test/Test1.unity。SHA256 为 b82c1be700c3244ca59a313011a9c5976d6d8cc6fd38480f7465dac610cd291f。原工程保持只读。

原构建设置启用了 Test1。静态扫描 Assets 和 ProjectSettings 中可读的文本资源，场景 GUID 仅出现在构建设置。选定的 C# 场景名和着色器名也没有字面引用。两份二进制 LightingData.asset 未参与文本扫描。动态加载和外部代码无法由此排除。游戏目录没有引用 Test1。

Distort 和 Glitch 材质仅被 Test1 直接引用。两份自定义着色器分别由这两份材质引用。cp1.mp4 仅被 Test1 直接引用。独立的新 URP 资产没有找到文本入站引用。其 Renderer 资产由 Test1 和该 URP 资产引用。完整结果见 [references.json](../Captures/Unity-Test1-2026-12-20/references.json)。

## 编辑模式画面

在标记的隔离副本中使用 Unity 6000.6.8f1、D3D11、High Fidelity 质量档和 RTX 4070 Ti SUPER 采集。相机位于 (0, 1, -10)，为正交相机，Size 为 5，近远裁剪面为 0.01 和 1000。相机启用后处理，抗锯齿为 None。相机 Renderer 索引为 -1，使用 High Universal Render Pipeline Asset 的默认 Renderer。

场景有 1 个相机、10 个 MeshRenderer、1 个方向光、画布、TMP 和视频播放器。编辑器解析到 5 个材质条目，其中 4 个处于激活对象上。激活条目分别使用 URP Lit、Unlit/Distort、Unlit/Glitch 和 TMP 字体着色器。另一个 2D Sprite Lit 条目位于未激活对象。Global Volume 的 sharedProfile 在副本中解析为空，序列化 GUID 未在原项目 Assets 中找到对应资源。

默认 Renderer 的活动特性包含 Ridah_PostProcess、Decal、Stencil 和门户及视模型特性。Test1 引用的 ScreenDisturbRendererFeature 所在 Renderer 没有出现在当前 High 管线的 Renderer 列表中。ToggleRenderFeature 仍可能在运行时修改其引用资源，动态结果待验证。

[启用后处理的画面](../Captures/Unity-Test1-2026-12-20/Test1.png)呈现黑底、彩色扭曲区域及文字。另存了[关闭后处理的画面](../Captures/Unity-Test1-2026-12-20/Test1-no-post.png)。两次请求的 sRGB MAE 为 0.000862，单通道差值超过 13 的像素为 1000。着色器可能依赖时间，不能将全部差异归因于后处理。编辑模式没有验证视频播放、开关交互和运行时脚本效果。

## 验收建议

Test1 是构建中启用的独立视觉测试。现有游戏目录和三个关卡没有引用它。建议把它单列为测试场景，并按集成工作流确定的发布范围处理 F12。三个游戏关卡已有各自的固定机位对照。若要求在独立版启动并复现 Test1，还需实现或验证自定义扭曲着色器、视频播放、特性切换和时间行为。

集成工作流核定 Test1 是否属于本期可启动内容。游戏工作流可将本报告与 F12 关联。阶段 C 的签收仍需依据完整清单和正式游戏接线。

## 重现

按 [UnityReference](README.md) 准备一个尚不存在的隔离副本。当前准备脚本会将 LuoTestSceneAudit.cs 一并复制到副本。使用相同 Unity 程序和图形参数运行编辑器方法 LuoTestSceneAudit.Run，输出到副本的 LuoTestSceneAuditOutput。原工程不需要打开或修改。

静态检查读取原项目和编辑器审计。输出文件必须尚不存在。

~~~powershell
python -B Tests/Rendering/UnityReference/AuditTestScene.py --unity-root 'D:\Unity\LUO' --audit <副本>\LuoTestSceneAuditOutput\audit.json --output <新报告路径>
python -B Tests/Rendering/UnityReference/CompareTestScene.py --evidence Tests/Rendering/Captures/Unity-Test1-2026-12-20 --verify
~~~

原始采集记录和参考图的哈希保存在 [metrics.json](../Captures/Unity-Test1-2026-12-20/metrics.json)。

## 正交投影进展

[渲染器正交支持](../Orthographic/README.md)已覆盖投影、平行视线着色和遮蔽。原版 Test1 相机的 Orthographic Size 为 5。共享 CameraState 与宿主映射尚未合并，实际 Test1 场景仍未在独立版启动。

原场景的 Distort、Glitch 材质处于激活对象上，视频播放器配置了自动播放和循环。相关资源与动态结果需要在 F12 范围核定后验证。当前编辑模式画面未证明视频播放。

## 视频与表面效果进展

Test1 的 Distort 与 Glitch 已有原生 HLSL 实现和 [表面回读](../SurfaceEffects/README.md)。视频的 CameraFarPlane、FitHorizontally、UnscaledGameTime、Direct 音频和水平翻转已按原序列化设置核对。原始 cp1.mp4 已完成解码、帧变化和音频元数据检查。详见 [视频测试](../VideoTexture/README.md) 和 [证据](../VideoSurfaceEvidence-2026-12-20-r01.json)。

[共享桥接](../VideoBridgeParity/README.md)在隔离副本通过。Test1 是否作为独立版可启动场景仍需集成核定。若纳入，游戏需提供场景变换、网格、材质与媒体资源，宿主需接入播放时钟和音频。ToggleRenderFeature 的动态行为、完整运行画面及声音输出仍待验证。

## 平面、光照与文字复核

Unity 平面采样确认旧 U 方向相反，现已使用原网格。Test1 的灯光导出曾将 RGB 写入需要 XYZ 的字段，导致宿主直射光为零。原版直射与环境光分离采样确认灯光方向和强度。修正导出、接入环境探针与天空反射后的隔离静态图见 [Test1 集成证据](../Captures/Test1Integrated-2026-12-20-r01/README.md)。

原版 TMP 的有效顶点在编辑模式相机后方，且与相机方向垂直。包围盒包含未使用顶点，包围盒相交为真。游戏模块的现有文字处理仍须在运行时发生变化时重新核对。视频声音、动态渲染特性和实际窗口仍待验收。

## ScreenDisturb 开关核查

[引用审计](FeatureToggleEvidence-2026-12-20.json)确认 Test1 的 ToggleRenderFeature 修改 New Universal Render Pipeline Asset_Renderer 中的 ScreenDisturb。该组件和目标对象在序列化层级均启用。编辑器采集的 High Fidelity 管线包含两个 UniversalRendererData，均无此特性，默认相机使用索引 0。

[复核脚本](AuditTest1FeatureToggle.py)检查场景、脚本、资源 GUID、目标特性与编辑器审计的对应关系，并校验来源哈希。当前不将 ScreenDisturb 作为已捕获的 High Fidelity 画面效果。运行时质量切换、反射及脚本修改仍待实际运行验证。

~~~powershell
python -B Tests/Rendering/UnityReference/AuditTest1FeatureToggle.py --unity-root 'D:\Unity\LUO' --audit Tests/Rendering/Captures/Unity-Test1-2026-12-20/audit.json --verify Tests/Rendering/UnityReference/FeatureToggleEvidence-2026-12-20.json
~~~

## 视频时间与声音

[时间戳诊断](../VideoClock/README.md)测得 Test1 视频为 10.000000 秒，当前解码音轨为 10.005333 秒。独立循环的时长差、宿主更新间隔上限与失焦路径需要在实际播放时复核。
