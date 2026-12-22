# 时域视图隔离

本测试使用合成几何、隐藏窗口和生产渲染封装。离屏视图连续渲染四帧后，修改主视图比例或调整窗口，再渲染离屏第五帧。通过主视图采样离屏纹理，比较连续渲染的像素。显式重置离屏历史作为正对照。

原生回归位于 [RenderingTests.cpp](../RenderingTests.cpp)，同时检查主视图历史确实失效。测试不覆盖真实游戏场景、显示延迟或可见窗口交互。

## Windows x64 运行

需要 Visual Studio C++、CMake 和 .NET 8 SDK。以下命令从仓库根目录运行，输出目录需使用未占用的名称。

\`\`\`powershell
cmake -S Tests/Rendering -B Out/TemporalViewIsolation/native -G "Visual Studio 17 2022" -A x64
cmake --build Out/TemporalViewIsolation/native --config Release --target LuoRenderingTests LuoCaptureNative
& Out/TemporalViewIsolation/native/Release/LuoRenderingTests.exe (Resolve-Path Engine/Shaders).Path
dotnet build Tests/Rendering/TemporalViewIsolation/TemporalViewIsolation.csproj -c Release --artifacts-path Out/TemporalViewIsolation/dotnet
dotnet Out/TemporalViewIsolation/dotnet/bin/TemporalViewIsolation/release/TemporalViewIsolation.dll Out/TemporalViewIsolation/native/Release/LuoCaptureNative.dll Engine/Shaders/Lit.hlsl Out/TemporalViewIsolation/result.json
\`\`\`

每条命令应返回 0。结果文件已存在时托管测试会拒绝覆盖。

## 生产原生库复核

也可构建根项目的 LuoNative，并将托管测试的第一个参数指向生成的 LuoNative.dll。使用新的输出文件。

\`\`\`powershell
cmake -S . -B Out/TemporalViewIsolation/production -G "Visual Studio 17 2022" -A x64
cmake --build Out/TemporalViewIsolation/production --config Release --target LuoNative
dotnet Out/TemporalViewIsolation/dotnet/bin/TemporalViewIsolation/release/TemporalViewIsolation.dll Out/TemporalViewIsolation/production/Release/LuoNative.dll Engine/Shaders/Lit.hlsl Out/TemporalViewIsolation/production-result.json
\`\`\`

## 发布包复核

构建时用 \`-p:PackageRoot=<发布目录>\` 引用发布托管程序集，运行时传入包内 LuoNative.dll 和 Shaders/Lit.hlsl。报告包含实际加载文件的哈希。使用 [VerifyRelease.py](VerifyRelease.py) 核对报告、源码清单与发布文件。参数可通过 \`python VerifyRelease.py --help\` 查看。

[r43 核对](../../../Out/TemporalViewIsolationR43-20261221-01/audit-verified.json)通过，混用原生库哈希的负例被拒绝。
