# 菜单文字对齐对照

原菜单首页和列表标签使用 TMP 的 MidlineLeft，数值与部分标注使用 MidlineRight，预览正文使用 TopLeft。来源为 LuoApprovedMenuBuilder、LuoApprovedMenuView 和 LuoApprovedMenuItem。原文件位置与 SHA-256 保存在证据的 provenance.json。

## 实现与限制

ScreenText.Layout 默认使用 ScreenTextLayout.Default。Typographic 使用 GDI+ 排印格式，去除普通格式的左右留白。Midline 使用排印格式，并将可见字形的垂直范围放到矩形中线。该模式要求 Vertical 为 Center。BaselineOffsetEm 仍表示向下的字号比例。

中线按透明度达到 128 的像素范围测量。TMP 使用自身字形几何与距离场，两者边缘和字距仍有差异。空文字不执行中线移动。多行、自动换行、超出矩形的文字和其他字体仍需单独验证。

## 对照结果

隔离 Unity 编辑模式采集原 TMP 字体，覆盖常规、粗体、中英混排、中文、拉丁文字和两种尺寸。36 组参考均校验字体资产与打包字体来源。粗体资产在编辑器中可能动态扩充字形图集，采集器记录加载前的输入资产哈希。

在白字 sRGB 红通道 128 阈值下，左中线 12 组平均字形交并比由 0.2232 提升到 0.8277，右中线由 0.2186 提升到 0.8279。顶左 12 组使用 Typographic，平均由 0.2375 提升到 0.8349。中线采用 0 em 偏移。居中标题先前的 0.056 em 结论仅适用于其已测布局。

[证据](../Captures/UnityMidlineBaseline-2026-12-20-r02)包含原版、默认、排印、选用布局、0.056 em 偏移图、源码快照和逐项指标。首次暂存因隔离副本的粗体图集已更新而未通过来源检查，第二轮从原资产恢复隔离副本并重新采集。

## 复核

~~~powershell
$e = 'Tests/Rendering/Captures/UnityMidlineBaseline-2026-12-20-r02'
python -B Tests/Rendering/UnityReference/CompareUnityMidline.py --evidence $e --unity-source D:\Unity\LUO --check "$e/comparison.json"
~~~

没有原项目时可省略 --unity-source。工具仍核对证据中的源码快照、图像和打包字体。

重新采集时用 [隔离副本工具](README.md) 创建新的标记副本，在图形可用的隐藏编辑模式批处理中调用 LuoMidlineCapture.Run，并传入 -luoMidlineRun 和唯一运行名。原项目保持只读。构建截图工具后，按 reference.json 生成原生候选。

~~~powershell
dotnet <截图工具DLL> --text-fixture <Shaders目录> <LuoCaptureNative.dll> <reference.json> <空输出目录> <常规OTF> <粗体OTF> <偏移em> <布局>
~~~

布局 0 为默认，1 为排印，2 为中线。顶左样本在布局 2 时使用排印。选用组使用偏移 0 和布局 2。偏移组使用 0.056 和布局 2。StageUnityMidline.py 可将各目录与源码快照归档到一个新目录。
