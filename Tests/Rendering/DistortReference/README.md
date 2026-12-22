# Distort 原始片元对照

测试从 Unity 的 `Assets/Ridah/RidahRendering/PostProcessing/Test/Distort.shader` 提取噪声和片元逻辑，校验 SHA256 后转换为 D3D11 HLSL。原版的单纯形噪声、UV 扭曲与透明输出在参考着色器中保留。

测试使用带渐变 alpha 的纹理、相同网格、相机和 UV。256 × 256 与 317 × 181 两种目标分别采集六组时间，交替使用原始 UV 与缩放偏移。比较实际透明混合结果，检查有效像素和时间变化。每通道平均误差阈值为 0.5 字节。

## 复现

先按 [表面效果](../SurfaceEffects/README.md) 构建 LuoCaptureNative。需要 Windows x64、.NET 8、Python、D3D11 测试库和同版本 Unity 源文件。使用尚不存在的输出目录。

~~~powershell
dotnet build Tests/Rendering/DistortReference/Luo.Rendering.DistortReference.csproj -c Release --artifacts-path Out/DistortBuild/artifacts -o Out/DistortBuild/bin
$source = 'D:\Unity\LUO\Assets\Ridah\RidahRendering\PostProcessing\Test\Distort.shader'
$exe = (Resolve-Path Out/DistortBuild/bin/Luo.Rendering.DistortReference.exe).Path
$capture = (Resolve-Path Out/RenderingVideo/LuoCaptureNative.dll).Path
python -B Tests/Rendering/DistortReference/CompareSource.py --source $source --shaders Engine/Shaders --exe $exe --capture $capture --output Out/DistortComparison-new
python -B Tests/Rendering/DistortReference/MutationChecks.py --source $source --shaders Engine/Shaders --exe $exe --capture $capture --output Out/DistortMutations-new
~~~

此次 12 组回读零字节差异，缩放、时间和透明度的三项错误注入均被识别。见 [证据](Evidence-2026-12-20.json)。比较使用同一 D3D11 环境，完整 Unity 场景的排序和运行时画面仍待验证。
