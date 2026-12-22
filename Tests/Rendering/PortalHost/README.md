# PortalLab 宿主视图回读

PortalHost 使用实际 GameSession、游戏模块和生产 RendererBridge，在隐藏窗口加载 PortalLab。工具设置固定主相机，并更新游戏创建的门洞视图。每个视口比例都读取两个顶层离屏目标。

参考图使用同一个虚拟相机、裁剪平面、场景与渲染选项，直接按主视口宽高绘制。校正图使用 MatchMainViewportAspect 绘制到原离屏尺寸。实际图来自生产宿主。离屏图按线性光采样缩放后，计算 0 至 1 范围的 sRGB RGB 平均绝对误差。此工具验证独立版内部投影关系，参考图来自独立渲染器。

严格模式要求每个门洞视图显式启用主视口比例，且宿主目标与校正目标的最大通道差不超过 1 个码值。当前工具要求门洞视图没有单独的后处理。动态移动、真实窗口交互和完整游戏画面仍需单独验收。

## 复现

在 Windows x64 MSVC 开发者命令行中运行。输出目录必须为空或不存在。

~~~powershell
$bin = 'Out/PortalHost/bin'
$artifacts = 'Out/PortalHost/artifacts'
cmake -S . -B Out/PortalHost/native -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/PortalHost/native --target LuoNative
cmake -S Tests/Rendering -B Out/PortalHost/render -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/PortalHost/render --target LuoCaptureNative
dotnet build Games/LUO/LUO.Game.csproj -c Release --artifacts-path $artifacts -o $bin
dotnet build Tests/Rendering/PortalHost/Luo.Rendering.PortalHost.csproj -c Release --artifacts-path $artifacts -o $bin
Copy-Item Out/PortalHost/native/LuoNative.dll "$bin/LuoNative.dll"
dotnet "$bin/Luo.Rendering.PortalHost.dll" Games/LUO/PortalLab.luoproject Out/PortalHost/render/LuoCaptureNative.dll Engine/Shaders Out/PortalHost/capture --strict
python -B Tests/Rendering/PortalHost/VerifyPortalHost.py --capture Out/PortalHost/capture --source-root . --strict
~~~

严格检查未满足时返回 3。采图仍会保存。省略 --strict 可获取接线前的诊断结果。

## 2026-12-20 基线

[宿主基线](../Captures/PortalHostBaseline-2026-12-20)保留六个视图结果、六张图和 29 个来源文件快照。通过以下命令核对快照与图像。

~~~powershell
$evidence = 'Tests/Rendering/Captures/PortalHostBaseline-2026-12-20'
python -B Tests/Rendering/PortalHost/VerifyPortalHost.py --capture "$evidence/Capture" --source-root "$evidence/SourceSnapshots"
~~~

两个顶层视图在 960 × 540 下与参考一致。800 × 600 下实际误差约 0.003612，校正后约 0.000183。900 × 900 下实际误差约 0.005285，校正后约 0.000358。图中保存了第一个顶层视图的实际、校正和参考画面。

基线的契约标志尚未启用。严格采图和严格验证均返回 3。请在集成与游戏工作流完成视图标志接线后重建游戏与宿主，重新采图并运行严格检查。

## 隔离合并验证

[宿主证据](../Captures/RenderHostProposed-2026-12-20-r01/README.md)记录共享与游戏配置补丁的隔离合并。三种视口、六个门洞视图严格检查通过，实际图与校正图的最大通道差为 0。生产游戏配置合并前的严格检查返回 3。
