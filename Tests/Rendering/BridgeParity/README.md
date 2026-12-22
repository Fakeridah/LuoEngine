# 生产渲染桥接回读

此检查编译实际 `Apps/Player/RendererBridge.cs`，使用隐藏窗口和测试版原生库。每个用例将同一场景提交到生产桥接与直接渲染器，逐字节比较主视图和离屏目标。主视图由测试库在 Present 前按需采集。基线使用现有契约。扩展用例覆盖探针、FXAA、抖动、辉光滤镜、视口比例、正交相机、贴图扩边、贴图与文字裁剪及组合。每项扩展还要求直接渲染结果相对基线发生变化。

构建示例使用单独的临时目录，避免改动宿主发布目录。

```powershell
cmake -S Tests/Rendering -B Out/RenderingTests -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/RenderingTests --target LuoCaptureNative
$captureDll = (Resolve-Path .\Out\RenderingTests\LuoCaptureNative.dll).Path
dotnet build .\Tests\Rendering\BridgeParity\Luo.Rendering.BridgeParity.csproj -c Release --artifacts-path "$env:TEMP\LuoBridgeParity\artifacts" -o "$env:TEMP\LuoBridgeParity\bin"
& "$env:TEMP\LuoBridgeParity\bin\Luo.Rendering.BridgeParity.exe" .\Engine\Shaders $captureDll
```

测试版 DLL 按 [渲染测试](../README.md) 的 GPU 构建方式生成。退出码 0 表示全部用例通过，3 表示共享契约尚未齐备，1 表示运行或画面比较失败。检查只覆盖合成视图的桥接映射，游戏配置、实际窗口和菜单交互另见宿主测试。

[记录](Evidence-2026-12-20-r01.json)包含源码哈希、真实契约结果、临时模拟结果与九项错误注入结果。

[最新记录](Evidence-2026-12-20-r02.json)覆盖主视图和离屏视图。临时映射通过，15 项错误注入均被检测。真实共享契约仍待合并。

## 集成补丁

[拟合并补丁](ProposedIntegration.patch)供集成方审查。先运行 `git apply --check Tests/Rendering/BridgeParity/ProposedIntegration.patch`。来源变化时按合并清单手动合并。补丁未应用到生产文件。

[隔离验证](ProposedIntegrationEvidence.json)记录原生 CTest 1/1、23 组桥接回读和错误注入。合并后请用真实项目重跑。
