# Test1 渲染诊断

Test1Host 读取游戏工作流导出的 scene.json，使用隐藏 D3D11 窗口和正交相机绘制三个平面、Distort、Glitch 与可选视频。时间样本为 0、1.25、3.33 游戏秒，视频样本为 0.5 秒。此工具用于局部诊断，完整环境与游戏生命周期由隔离合并后的 Test1Capture 检查。

~~~powershell
dotnet build Tests/Rendering/Test1Host/Luo.Rendering.Test1Host.csproj -c Release -o Out/Test1HostBin
dotnet Out/Test1HostBin/Luo.Rendering.Test1Host.dll Games/LUO/Diagnostics/Test1/scene.json Engine/Shaders Out/TransparencyCheck/LuoCaptureNative.dll Out/Test1HostCapture
python -B Tests/Rendering/Test1Host/VerifyEvidence.py
~~~

输出目录必须不存在。采集库按 [透明测试](../Transparency/README.md)构建。完整隔离合并、画面指标和限制见 [Test1 集成证据](../Captures/Test1Integrated-2026-12-20-r01/README.md)。
