# Test1 静态画面回读

[measurements.json](measurements.json) 保存两次 960×540 隐藏 D3D11 窗口的误差和文件哈希。GPU 为 NVIDIA GeForce RTX 4070 Ti SUPER。参考是 [Unity 编辑器无后处理画面](../../../Rendering/Captures/Unity-Test1-2026-12-20/Test1-no-post.png)。场景 SHA256 在参考审计与导出清单中一致。

两次均使用隔离合并后的宿主、正交相机、两个表面效果，效果时间为 0。静态模式关闭视频画面以接近编辑器参考。unflipped 使用当时的平面 UV，flipped 只在隔离副本的 MeshGeometry.Plane 中执行 U = 1 - U。生产渲染代码尚未由游戏工作流修改。sRGB 平均绝对误差分别为 0.024472 和 0.002652，超过 13/255 的像素分别为 32510 和 13101。

回读用的 LuoCaptureNative.dll SHA256 为 9affaa22a9ba52875ce66ad8dfe08b9dbb25f1de2e5a0463b909043d277aa1a2。宿主使用渲染工作流的 ProposedIntegration.patch 与 ProposedVideoSurfaceIntegration.patch，以及本工作流的 ProposedTest1Game.patch。原生捕获库的构建方法见 [渲染测试](../../../Rendering/README.md) 和 [SurfaceEffects](../../../Rendering/SurfaceEffects/README.md)。

核对已保存图像和参考哈希、误差。

    python -B Tests/Gameplay/BridgeParity/Test1Compare.py

合并契约后，可用实际捕获库重新生成画面。输出请使用新文件路径。

    $env:LUO_SHADER_PATH = (Resolve-Path Engine/Shaders/Lit.hlsl).Path
    dotnet run --project Tests/Gameplay/BridgeParity/Test1Capture.csproj -c Release -- <LuoCaptureNative.dll> (Resolve-Path Games/LUO).Path <new.png> static

将末项改为 video 会播放视频画面。静态比较没有验证运行时视频、音频、时间同步、动态 Renderer 特性与文本布局。图像的时间依赖着色器也可能与编辑器参考存在差异。请渲染工作流核查平面 UV，并复核首个透明材质的光照与混合。静态误差仍非零。
