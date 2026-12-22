# 视频与表面效果桥接回读

此测试编译生产 RendererBridge，比较主视图和离屏视图与直接渲染的结果。覆盖视频时间变化、循环、相机背景和 Distort 对象映射。测试也检查清空特征后的画面。

## 共享补丁

集成工作流先审查 [基础补丁](../BridgeParity/ProposedIntegration.patch)，再审查 [视频与表面效果补丁](../BridgeParity/ProposedVideoSurfaceIntegration.patch)。后者以基础补丁为前提。两份补丁尚未合入生产共享文件。集成方可依次执行以下检查和合并，来源变化时按 [合并清单](../../../Workstreams/Rendering-Merge-Checklist.md) 手动处理。

~~~powershell
git apply --check --whitespace=nowarn Tests/Rendering/BridgeParity/ProposedIntegration.patch
git apply --whitespace=nowarn Tests/Rendering/BridgeParity/ProposedIntegration.patch
git apply --check --whitespace=nowarn Tests/Rendering/BridgeParity/ProposedVideoSurfaceIntegration.patch
git apply --whitespace=nowarn Tests/Rendering/BridgeParity/ProposedVideoSurfaceIntegration.patch
~~~

两份补丁均在隔离目录通过检查和应用。12 个文件与已构建的隔离副本逐字节一致。基础桥接 23 组回读通过，视频与表面效果的四组回读均为零差异。生产共享契约在合并前返回 3。见 [证据](../VideoSurfaceEvidence-2026-12-20-r01.json)。

## 合并后复测

先按 [视频纹理测试](../VideoTexture/README.md) 构建原生库并生成项目目录内的夹具。随后从 LuoEngine 根目录运行。

~~~powershell
dotnet build Tests/Rendering/VideoBridgeParity/Luo.Rendering.VideoBridgeParity.csproj -c Release --artifacts-path Out/RenderingVideo/bridge-artifacts -o Out/RenderingVideo/bridge-bin
$capture = (Resolve-Path Out/RenderingVideo/LuoCaptureNative.dll).Path
$fixture = (Resolve-Path Out/RenderingVideo/fixture-new.mp4).Path
& Out/RenderingVideo/bridge-bin/Luo.Rendering.VideoBridgeParity.exe Engine/Shaders $capture $fixture
~~~

退出码 0 表示通过，3 表示缺少共享契约，1 表示测试失败。集成方还需重跑 BridgeParity、HostCapture、PortalHost 严格检查和根验收。实际场景与窗口操作按总体计划验收。
