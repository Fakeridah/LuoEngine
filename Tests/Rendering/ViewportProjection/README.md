# 离屏视图与主视口比例

屏幕投影使用目标像素坐标除以目标宽高。门洞的虚拟相机与主相机共享垂直视场角，离屏目标的宽高比与主视口不同时，按离屏尺寸计算投影会改变画面中物体的位置。

RenderOptions.MatchMainViewportAspect 默认为 false。设为 true 后，离屏视图及其三维叠加相机使用渲染器当前主视口的宽高比。目标的实际像素尺寸、屏幕投影采样和裁剪保持原有行为。Resize 后使用新比例。普通离屏相机可继续按目标尺寸计算投影。

## 回读验证

在 Windows x64 的 MSVC 开发者命令行中运行。以下命令使用测试专用原生库，GPU 读回不进入发布 ABI。

~~~powershell
cmake -S Tests/Rendering -B Out/ViewportProjection/native -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/ViewportProjection/native --target LuoCaptureNative
dotnet build Tests/Rendering/ViewportProjection/Luo.Rendering.ViewportProjection.csproj -c Release --artifacts-path Out/ViewportProjection/artifacts -o Out/ViewportProjection/bin
dotnet Out/ViewportProjection/bin/Luo.Rendering.ViewportProjection.dll Engine/Shaders Out/ViewportProjection/native/LuoCaptureNative.dll
~~~

测试渲染同一红色物体，再通过屏幕投影经两层不同尺寸目标合成，与直接绘制的像素质心比较。每组同时测试恒等变换和旋转平移后的虚拟相机，并用世界裁剪平面排除前景遮挡物。主视口从 800 × 600 调整至 1280 × 720 和 900 × 900，第一层目标为 320 × 180，第二层为 256 × 256。校正后允许的质心误差为 5 像素。

2026-12-20 在 RTX 4070 Ti SUPER 上通过。800 × 600 的默认投影误差为 26.11 像素，双层校正后为 0.64 像素。1280 × 720 分别为 0.55 和 0.56 像素。900 × 900 分别为 67.23 和 0.83 像素。托管渲染回归检查通过，构建均为 0 警告和 0 错误。

此测试验证合成相机的投影、世界裁剪和递归采样。实际门洞相机变换、窗口交互与场景布局仍由游戏及集成工作流验收。
