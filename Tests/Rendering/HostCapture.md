# 宿主固定机位采图

HostCapture 通过 GameSession 加载 LUO 的实际关卡和游戏模块，编译链接当前 Apps/Player/RendererBridge.cs。工具创建隐藏窗口，在计划中添加临时离屏视图，复制主视图的特征、裁剪面和后处理设置。相机姿态与投影来自 Unity 参考图的记录。工具通过测试专用 LuoCaptureNative 读取离屏像素。物理和音频使用完整 LuoNative。

场景只执行初始化和一次零时长 Update。采图不执行固定步、交互或运行时相机变化。镜像视图与主视图共享配置，时间抖动的采样偏移可能不同。真实窗口、输入、动态视角与 UI 仍需各自验收。

## 构建和运行

在 Windows x64 MSVC 开发者命令行中运行。输出目录应为新目录。以下示例使用已采集且与当前关卡哈希匹配的 Unity 参考。

~~~powershell
$bin = 'Out/HostCapture/bin'
$artifacts = 'Out/HostCapture/artifacts'
cmake -S . -B Out/HostCapture/native -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/HostCapture/native --target LuoNative
cmake -S Tests/Rendering -B Out/HostCapture/render -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/HostCapture/render --target LuoCaptureNative
dotnet build Games/LUO/LUO.Game.csproj -c Release --artifacts-path $artifacts -o $bin
dotnet build Tests/Rendering/HostCapture/Luo.Rendering.HostCapture.csproj -c Release --artifacts-path $artifacts -o $bin
Copy-Item Out/HostCapture/native/LuoNative.dll "$bin/LuoNative.dll"
$evidence = 'Tests/Rendering/Captures/UnityFormalFxaa-2026-12-20'
dotnet "$bin/Luo.Rendering.HostCapture.dll" Games/LUO/LUO.luoproject "$evidence/Reference/reference.json" Out/HostCapture/render/LuoCaptureNative.dll Engine/Shaders Out/HostCapture/capture --strict
python -B Tests/Rendering/HostCapture/VerifyHostCapture.py --capture Out/HostCapture/capture --root . --reference "$evidence/Reference/reference.json" --export-report "$evidence/export-report.json" --capture-native Out/HostCapture/render/LuoCaptureNative.dll --physics-native "$bin/LuoNative.dll" --game-assembly "$bin/LUO.Game.dll" --strict
python -B Tests/Rendering/Capture/CompareCaptures.py --candidate Out/HostCapture/capture --reference "$evidence/Reference" --export-report "$evidence/export-report.json" --levels Games/LUO/Levels --unity-root D:\Unity\LUO --variant default --out Out/HostCapture/comparison
~~~

关卡哈希变化时，先按 [Unity 采图说明](UnityReference/README.md) 生成匹配的新参考。严格模式要求三个场景具有九项探针、天空、图像环境光、FXAA 和抖动。配置未满足时返回 3，已生成的图片和诊断仍保留。配置检查通过后仍需核对宿主映射和图像误差。

## 已测基线

[宿主基线](Captures/UnityHostBaseline-2026-12-20)记录当时的宿主、契约、游戏和原生源码哈希、图像及来源快照。三个场景的天空与图像环境光已设置，探针数量为 0，后处理为空。严格模式返回 3。六视角 sRGB MAE 为 0.003572 至 0.004491。原参考的编辑模式 URP MSAA 为 1，当时游戏计划请求 2。运行时设置覆盖仍待验证。

## 隔离合并验证

[宿主证据](Captures/RenderHostProposed-2026-12-20-r01/README.md)使用两份共享补丁和游戏配置补丁的隔离副本。三关六机位严格检查通过。原生产游戏配置的严格检查返回 3。采图镜像已支持特征字典与正交尺寸。
