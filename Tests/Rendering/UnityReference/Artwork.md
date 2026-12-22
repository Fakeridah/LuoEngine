# 实际菜单图片采样

隔离 Unity 编辑器使用原始菜单的 ApprovedMenuArtwork 和 HomeStage00 纹理，以 RawImage 覆盖画布。参考分别为 960 × 540、800 × 600、76 × 74 和 48 × 48。画布全幅拉伸用于检查纹理采样。实际菜单的设计区域、元素位置与点击仍需单独验收。

[证据目录](../Captures/UnityArtworkBaseline-2026-12-20)保存 Unity 参考、旧采样和第 0 层采样结果。九张已复制菜单图片与原文件的 SHA-256 相同。原导入设置均为 sRGB、双线性、边缘钳制，mipmap 关闭。两张采样图的 Unity 导入格式与设备信息记录在各参考清单。

## 修复和结果

屏幕贴图着色器现在显式采样第 0 层。原生通用纹理仍可生成 mipmap，三维材质继续按原有规则采样。固定画幅的 sRGB RGB 平均绝对误差如下。

| 样本 | 原采样 | 第 0 层 |
| --- | --- | --- |
| 菜单图 960 × 540 | 0.0046826 | 0.0000139 |
| 菜单图 800 × 600 | 0.0056809 | 0.0004738 |
| 图标 76 × 74 | 0 | 0 |
| 图标 48 × 48 | 0.0077251 | 0.0000755 |

800 × 600 样本仍有少量高对比位置的差异，最大通道差为 52。其具体采样差异原因待验证。其余三组最大通道差不超过 2。GPU 回归使用 16 × 16 纹理缩至 4 × 4 像素，验证保留第 0 层细节。替换为旧着色器时该测试按预期失败。

## 复核

~~~powershell
$e = 'Tests/Rendering/Captures/UnityArtworkBaseline-2026-12-20'
python -B Tests/Rendering/UnityReference/CompareUnityArtwork.py --reference "$e/Reference" --before "$e/Before" --after "$e/After" --textures Games/LUO/Content/UI --provenance "$e/provenance.json" --unity-source D:\Unity\LUO --check "$e/comparison.json"
~~~

无原项目时可省略 --unity-source。工具仍会核对游戏图片、证据哈希和误差。BeforeSnapshots 保留旧着色器，SourceSnapshots 保留修复后的来源。

## 重新采集

按 [隔离副本说明](README.md)准备标记副本，使用 LuoArtworkCapture.Run 与 -luoArtworkRun 指定新的运行名。隐藏编辑模式批处理命令见 [文字采集](Text.md)。

构建截图工具和测试用 LuoCaptureNative 后，对各参考目录执行以下命令。输出目录必须为空或不存在。

~~~powershell
dotnet <截图工具DLL> --sprite-fixture Engine/Shaders <LuoCaptureNative.dll> <参考目录>/reference.json <输出目录> srgb8 Games/LUO/Content/UI
~~~

修复前对照需将 BeforeSnapshots 中的 Sprite.hlsl 放入单独的临时着色器副本。其余着色器可从 Engine/Shaders 复制。GPU 回归可用根构建的 RunGpuTests 或 Tests/Rendering 的 RenderingReadback 执行。
