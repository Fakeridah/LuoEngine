# 原菜单标记贴图

原 LuoMenuMark 使用自定义网格绘制品牌、左右箭头、回车、键框、圆点和勾选。生成器按原源码的矩形、线段和圆弧生成 2 倍设计尺寸的白色直通 alpha PNG。图片供屏幕贴图着色使用。原菜单几何在缩放时保持矢量边缘，生成图的边缘经过超采样。

[生成贴图](../Fixtures/MenuMarks)和 manifest.json 可供游戏工作流复制到游戏内容目录。品牌画布为 320 × 108，其他标记为 80 × 64。贴图使用白色 RGB，调用方可传线性颜色着色。原素材来源与 SHA-256 记录在清单。

## 对照

隔离 Unity 编辑器使用原 LuoMenuMark 组件采集七种标记及四个菜单显示尺寸。参考与候选轮廓的交并比为 0.9688 至 1.0000。比较将 Unity 参考的 sRGB 128 与候选的 sRGB 188 作为掩码阈值。边缘抗锯齿和像素级颜色仍有差异。

[证据目录](../Captures/UnityMarksBaseline-2026-12-20)保留原组件、参考、原生贴图回读与源码快照。

~~~powershell
$e = 'Tests/Rendering/Captures/UnityMarksBaseline-2026-12-20'
$f = 'Tests/Rendering/Fixtures/MenuMarks'
python -B Tests/Rendering/Tools/GenerateMenuMarks.py --verify $f --unity-source D:\Unity\LUO
python -B Tests/Rendering/UnityReference/CompareUnityMarks.py --reference "$e/Reference" --candidate "$e/Candidate" --fixtures $f --unity-source D:\Unity\LUO --check "$e/comparison.json"
~~~

无原项目时可省略 --unity-source。使用 --output 可将生成图写入空目录。参考采集通过标记隔离副本中的 LuoMarkCapture.Run 完成。

## 菜单布局来源

原 LuoApprovedMenuBuilder 在设计区域的 (72, 91, 145, 49) 放置品牌标记。两个白色边框分别位于 (231, 74, 23, 23) 与 (244, 64, 22, 22)，线宽为 1.5。橙色方块位于 (245, 75, 9, 9)。坐标以左上为原点，设计尺寸为 1672 × 941。

选中行的装饰由 LuoApprovedMenuItem.HomeTrailPixel 给出 12 个矩形。LuoApprovedMenuView.RefreshFocus 按文字宽度放置装饰，LuoApprovedMenuItem.UpdateTrail 控制透明度和水平偏移。完整交互由游戏工作流接入。
