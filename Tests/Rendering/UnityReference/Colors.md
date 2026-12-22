# Unity 菜单颜色与贴图对照

在隔离 Unity 6000.6.8f1 编辑器中，使用线性项目、屏幕空间相机 Canvas 和 RawImage 采集五组图像。常规白、主页橙和禁用灰来自 LuoApprovedMenuView 的静态颜色。另两组覆盖半透明白色叠加和带透明度的彩色贴图。后两组为独立测试样本。

[证据目录](../Captures/UnitySpriteBaseline-2026-12-20)保留参考图、纹理、三种原生着色结果、原菜单色值来源哈希和源码快照。像素误差在 sRGB RGB 码值上计算。透明度通过不透明背景上的合成颜色验证。

## 结果

Unity 菜单 Graphic 的颜色在本组条件下按 sRGB 值解释。直接将源 RGB 作为线性着色会明显偏亮。以禁用灰为例，Unity 为 138，直接着色为 194，转换后为 138。将 RGBA 量化到 8 位并解码 RGB 后，五组图像的最大通道差为 0 至 2 个码值。半透明白叠加样本在此模式下逐像素相同。贴图过滤、顶点颜色量化及 Unity 着色实现可能带来小差异。

ScreenSprite.Color 接收线性 RGB 和直通 alpha。ScreenColor.FromSrgb 可显式转换归一化 sRGB，第二个参数可启用 RGBA 字节量化。对已在 sRGB 视图中加载的 PNG，纹理 RGB 由渲染器解码。alpha 保持线性。该辅助方法仅在调用方明确使用时执行。

## 复核

~~~powershell
$e = 'Tests/Rendering/Captures/UnitySpriteBaseline-2026-12-20'
python -B Tests/Rendering/UnityReference/CompareUnitySprites.py --reference "$e/Reference" --direct "$e/direct" --srgb "$e/srgb" --srgb8 "$e/srgb8" --provenance "$e/provenance.json" --unity-source D:\Unity\LUO --check "$e/comparison.json"
~~~

没有原 Unity 项目时可省略 --unity-source。工具仍会核对参考图、候选图和来源记录的哈希及误差。

## 重新采集

用 [隔离副本工具](README.md)创建标记副本，随后对副本执行 LuoSpriteCapture.Run。参数 -luoSpriteRun 可指定新的输出名称。使用隐藏的编辑模式批处理，命令结构与 [文字采集](Text.md)相同。

构建 Luo.Rendering.Capture 和测试用 LuoCaptureNative 后，分别以 direct、srgb、srgb8 为末尾参数运行以下命令。输出目录必须为空或不存在。

~~~powershell
dotnet <截图工具DLL> --sprite-fixture Engine/Shaders <LuoCaptureNative.dll> <副本输出目录>/reference.json <候选目录> srgb8
~~~

实际菜单的层级、字体、图片导入设置及不同 Canvas 配置仍需单独验收。

## 后续采样复核

屏幕贴图改为第 0 层采样后，三种颜色模式共 15 张候选图重新生成，与保存的图像逐字节相同。
