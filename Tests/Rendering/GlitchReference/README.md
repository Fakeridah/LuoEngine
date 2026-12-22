# Glitch 原始片元对照

此测试从 Unity 的 `Assets/Ridah/RidahRendering/PostProcessing/Test/Glitch.shader` 提取片元逻辑，校验源文件 SHA256 后转换为 D3D11 HLSL。转换替换时间、屏幕尺寸、采样入口和着色器函数名称。原版片元的随机数、噪声、分形循环和颜色计算保留在生成的参考着色器中。

测试程序分别加载生产着色器和生成的参考着色器，使用相同网格、纹理、相机与 UV。256 × 256 和 317 × 181 两种目标各采集六组时间，交替使用原始 UV 与缩放偏移。输出检查平均 RGB 字节误差、有效像素和时间变化。阈值为每通道平均误差 0.5 字节。三项独立错误注入覆盖时间、噪声输入和透明度。

## 复现

需要 Windows x64、.NET 8、Python、D3D11 测试库和相同版本的 Unity 来源文件。先按 [表面效果](../SurfaceEffects/README.md) 构建 LuoCaptureNative。以下输出目录须尚不存在。

~~~powershell
dotnet build Tests/Rendering/GlitchReference/Luo.Rendering.GlitchReference.csproj -c Release --artifacts-path Out/GlitchBuild/artifacts -o Out/GlitchBuild/bin
$source = 'D:\Unity\LUO\Assets\Ridah\RidahRendering\PostProcessing\Test\Glitch.shader'
$exe = (Resolve-Path Out/GlitchBuild/bin/Luo.Rendering.GlitchReference.exe).Path
$capture = (Resolve-Path Out/RenderingVideo/LuoCaptureNative.dll).Path
python -B Tests/Rendering/GlitchReference/CompareSource.py --source $source --shaders Engine/Shaders --exe $exe --capture $capture --output Out/GlitchComparison-new
python -B Tests/Rendering/GlitchReference/MutationChecks.py --source $source --shaders Engine/Shaders --exe $exe --capture $capture --output Out/GlitchMutations-new
~~~

此次 12 组回读均为零字节差异。两种目标的动画变化分别覆盖 10823 和 5856 个像素。三项错误注入均被识别。见 [证据](Evidence-2026-12-20.json)。

比较使用同一 D3D11 编译与运行环境，检验移植片元的计算和采样。完整 Unity 场景的透明排序、相机配置、运行时画面及其他 GPU 的浮点差异仍待验证。
