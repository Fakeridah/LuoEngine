# 原菜单图片扩边对照

隔离 Unity 编辑器在屏幕空间相机 Canvas 上加载原始 LuoMenuArtworkBleed 组件。组件使用实际 ApprovedMenuArtwork 和 1672 × 941 设计区域。参考在 960 × 540、800 × 600、1200 × 540 三个目标中采集，覆盖宽高比接近设计区域、上下扩边及左右扩边。

独立版使用 ScreenSpriteLayout.FitWithBleed 和原生四角透明度合成。候选使用游戏目录内的图片。三个视口的 sRGB RGB 平均绝对误差分别为 0.0000147、0.0000839、0.0000776。最大通道差为 3。实际菜单的其他元素和窗口点击仍需宿主验证。

[证据目录](../Captures/UnityBleedBaseline-2026-12-20)保留参考、候选、原组件源码和独立版源码快照。原组件与图片的 SHA-256 记录在参考清单。

## 复核

~~~powershell
$e = 'Tests/Rendering/Captures/UnityBleedBaseline-2026-12-20'
python -B Tests/Rendering/UnityReference/CompareUnityBleed.py --reference "$e/Reference" --candidate "$e/Candidate" --artwork Games/LUO/Content/UI/ApprovedMenuArtwork.png --unity-source D:\Unity\LUO --check "$e/comparison.json"
~~~

无原项目时可省略 --unity-source。工具仍核对游戏图片与参考清单中的哈希，并重算图像误差。

## 重新采集

按 [隔离副本说明](README.md)准备标记副本。以隐藏编辑模式批处理执行 LuoBleedCapture.Run，使用 -luoBleedRun 指定新的运行名。命令格式见 [文字采集](Text.md)。

构建截图工具和 LuoCaptureNative 后，分别对三个视口执行以下命令。

~~~powershell
dotnet <截图工具DLL> --sprite-bleed Engine/Shaders <LuoCaptureNative.dll> Games/LUO/Content/UI/ApprovedMenuArtwork.png <输出PNG> 1672 941 <宽> <高>
~~~
