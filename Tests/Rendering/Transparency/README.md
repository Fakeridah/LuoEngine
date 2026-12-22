# URP 透明材质保留高光

Test1 的 New Material 1 使用 Universal Render Pipeline/Lit，启用了 _ALPHAPREMULTIPLY_ON。原材质的源混合因子为 One，目标为 OneMinusSrcAlpha。URP 的 BRDF.hlsl 在该关键字下给漫反射乘 alpha，保留高光。源材质位于原 Unity 工程 Assets/Ridah/RidahRendering/PostProcessing/Test/New Material 1.mat。参考版本为 Unity 6000.6.8f1 的 URP 包。

## 实现

场景对象的 Properties 中可将 transparentBlend 设为 premultipliedSpecular。材质须启用 Transparent，且不能同时启用 AlphaClip、Unlit、屏幕纹理或表面效果。未设置时保持原有直通 alpha 混合。

LuoPreserveTransparentSpecular 在 renderer_transparency.h 中定义为标志位 64。Lit.hlsl 为漫反射及环境漫反射应用 alpha，保留高光与自发光。原生渲染器使用 One 和 OneMinusSrcAlpha 混合，透明物体仍按原顺序排序。颜色以线性 RGB 计算，alpha 范围为 0 至 1。GGX 与环境反射仍使用现有近似实现。

## 验证

在 Windows x64 的 MSVC 开发者 PowerShell 中从引擎根目录执行，使用新输出路径。

~~~powershell
cmake -S Tests/Rendering -B Out/TransparencyCheck -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/TransparencyCheck --target LuoCaptureNative LuoRenderingTests
ctest --test-dir Out/TransparencyCheck --output-on-failure
dotnet build Tests/Rendering/Transparency/Luo.Rendering.Transparency.csproj -c Release -o Out/TransparencyBin
dotnet Out/TransparencyBin/Luo.Rendering.Transparency.dll Engine/Shaders Out/TransparencyCheck/LuoCaptureNative.dll Out/TransparencyCheck/pixels.json
python -B Tests/Rendering/Transparency/MutationChecks.py --shaders Engine/Shaders --exe Out/TransparencyBin/Luo.Rendering.Transparency.dll --capture Out/TransparencyCheck/LuoCaptureNative.dll --output Out/TransparencyMutations
~~~

测试覆盖 alpha 为 0、0.5 和 1 的直通与保留高光路径、环境漫反射、非法组合。三项着色器错误注入均须失败。测试像素和错误注入记录见 [Test1 集成证据](../Captures/Test1Integrated-2026-12-20-r01/README.md)。
