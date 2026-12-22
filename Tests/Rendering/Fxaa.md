# FXAA 与 Unity 固定机位

原 RidahFPS.prefab 的 Main Camera 开启后处理、FastApproximateAntialiasing 和抖动。三个参考场景的编辑模式采集均记录 AA 为 FastApproximateAntialiasing。相机质量值为 2。URP 的 Common.hlsl 使用 FXAA 3.11 的 preset 12，阈值为 0.15 和 0.03，子像素混合为 0.65。参考代码位于隔离副本的 URP Shaders/PostProcessing/Common.hlsl 与 FXAA3_11.hlsl。

Post.hlsl 的 PSFxaa 实现基于 Timothy Lottes 的 FXAA 3.11，使用相同阈值和搜索距离。渲染器先完成 HDR 合成，再执行 FXAA，最后绘制屏幕精灵和文字。中间颜色使用浮点纹理，输出目标执行 sRGB 编码。实现的取样、浮点精度及中间格式与 URP 可能有差异。抖动尚未接入。

LuoRendererSetFastApproximateAntialiasing 只接受 0 或 1，需在所属线程的帧外调用。非法值和帧内调用保留现有状态。关闭后处理同时关闭 FXAA。托管入口为 PostSettings.FastApproximateAntialiasing。公共声明和宿主映射见 Workstreams/Rendering-Requests.md。

## 图像证据

[基线](Captures/UnityLightLinearComparison-2026-12-20)与[FXAA 对照](Captures/UnityFxaaComparison-2026-12-20)使用同一关卡、天空、探针、方向光解码和 Unity 参考图。六个无阴影视角的 sRGB MAE 从 0.003422 至 0.004410 降至 0.003199 至 0.004209。各视角分别见 comparison.json。[截图和来源](Captures/UnityFxaa-2026-12-20)保留原关卡、导出报告、工具源码和开关。场景内运行时的相机及 Volume 覆盖仍待验证。

## 复现

先构建 LuoCaptureNative 和托管截图工具。在项目根目录运行下列命令。历史快照含尚未解码的方向光，因此使用 --srgb-light。正式导出光色已线性化时应省略该参数。

~~~powershell
$evidence = 'Tests/Rendering/Captures/UnityFxaa-2026-12-20'
dotnet run --project Tests/Rendering/Capture/Luo.Rendering.Capture.csproj -c Release -- Engine/Shaders Out/RenderingCapture/LuoCaptureNative.dll "$evidence/SourceLevels" Out/FxaaCapture Engine/Assets/Skies/UnityProcedural.hdr Engine/Assets/Skies/UnityAmbientProbe.json --srgb-light --fxaa
python -B Tests/Rendering/Capture/VerifyCaptures.py Out/FxaaCapture "$evidence/SourceLevels" --shaders Engine/Shaders --sky Engine/Assets/Skies/UnityProcedural.hdr --probe Engine/Assets/Skies/UnityAmbientProbe.json --geometry Engine/Managed/Luo.Rendering --material-conversion none --native Engine/Native/src/renderer.cpp --fxaa on --light-conversion 'sRGB to linear, directional RGB only'
python -B Tests/Rendering/Capture/CompareCaptures.py --candidate Out/FxaaCapture --reference Tests/Rendering/Captures/UnityGeometryReference-2026-12-20 --export-report "$evidence/export-report.json" --levels "$evidence/SourceLevels" --unity-root D:\Unity\LUO --out Out/FxaaComparison
~~~

GPU 回读覆盖平坦颜色、斜边、MSAA 组合、非法值、帧内调用和关闭后处理。托管测试通过 PostSettings 启用 FXAA。

## 正式导出复测

正式关卡已完成方向光解码。使用新关卡哈希、无 --srgb-light 的发布渲染器截图，在隔离 Unity 编辑模式重新采集六个参考视角。新证据见 [UnityFormalFxaa](Captures/UnityFormalFxaa-2026-12-20)，含源关卡、导出报告、参考图、FXAA 开关截图和两组误差报告。六个无阴影视角 FXAA 开启时 sRGB MAE 为 0.003199 至 0.004209。根目录原生 Release、GPU CTest 和生产 DLL 托管检查均通过。

## 抖动更新

原生抖动已实现，见 [8 位输出抖动](Dithering.md)。FXAA 后执行抖动。公共声明和逐视图映射仍需集成。
