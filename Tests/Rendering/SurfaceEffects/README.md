# 表面效果回读

原版 Test1 的激活对象使用 `Assets/Ridah/RidahRendering/PostProcessing/Test/Distort.shader` 和 `Glitch.shader`。材质分别为 Distort.mat 与 glitch.mat。源文件和实现的 SHA256 见 [回读证据](../VideoSurfaceEvidence-2026-12-20-r01.json)。

## 实现与约束

- `Engine/Shaders/SurfaceEffects.hlsl` 实现 Distort 的单纯形噪声、UV 扭曲及透明度，以及 Glitch 的分段时间、分形噪声和颜色偏移。UV 使用 Unity 左下原点和材质缩放偏移。时间以缩放后的游戏秒数传入。
- `Renderer.RenderView` 的 `RenderOptions.SurfaceEffects` 按场景对象 ID 指定 `SurfaceEffect`。未指定的对象仍使用原材质路径。原生函数 `LuoRendererDrawSurfaceEffect` 将对象加入透明队列，使用双面、深度测试和直通 alpha 混合。
- Glitch 的屏幕比例使用实际目标宽高，时间按 `floor(seconds × 20) / 10` 分段。Distort 的噪声与采样受 GPU 浮点精度和纹理过滤影响。原版完整运行画面、透明排序与其他对象组合仍需场景验证。

## 验证

在 Windows x64 的 Visual Studio 开发者 PowerShell 中，确保 CMake、Ninja 和 .NET 8 可用。从 LuoEngine 根目录执行。输出目录使用尚未使用过的名称。

~~~powershell
cmake -S Tests/Rendering -B Out/RenderingVideo -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/RenderingVideo --target LuoCaptureNative LuoRenderingTests LuoVideoFixture
dotnet build Tests/Rendering/SurfaceEffects/Luo.Rendering.SurfaceEffects.csproj -c Release --artifacts-path Out/RenderingVideo/surface-artifacts -o Out/RenderingVideo/surface-bin
$capture = (Resolve-Path Out/RenderingVideo/LuoCaptureNative.dll).Path
& Out/RenderingVideo/surface-bin/Luo.Rendering.SurfaceEffects.exe Engine/Shaders $capture Out/RenderingVideo/surface-fixtures
python -B Tests/Rendering/SurfaceEffects/MutationChecks.py --shaders Engine/Shaders --exe Out/RenderingVideo/surface-bin/Luo.Rendering.SurfaceEffects.exe --capture $capture --output Out/RenderingVideo/mutations-new
~~~

测试比较零时刻、同一和相邻 Glitch 时间段、Distort 动画、1284 个 CPU 参考采样及透明混合。此次 GPU 回读的 Distort 平均线性误差为 0.001954，最大为 0.010235，alpha 混合平均字节误差为 0.23227。三项隔离着色器错误均被检测。源码位置和运行输出见 [证据](../VideoSurfaceEvidence-2026-12-20-r01.json)。

## Glitch 原始片元对照

[Glitch 对照](../GlitchReference/README.md)从原版源文件生成独立 D3D11 参考。两种目标、六组时间的 12 次回读零差异。时间、噪声输入和透明度的三项错误注入均被识别。此检查使用移植后的参考片元，完整 Unity 运行画面仍待验证。

## Distort 原始片元对照

[Distort 对照](../DistortReference/README.md)使用原版片元和带透明度的纹理比较两种目标、六组时间。12 组回读零差异，缩放、时间和透明度的三项错误注入均被检测。
