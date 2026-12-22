# 菜单文字宽度测量

Renderer.MeasureTextWidth 使用 GDI+ 排印格式测量未换行文字，返回值与字号使用相同单位。游戏传入设计像素字号时，返回设计像素宽度。字体文件路径需先相对游戏内容根目录解析。方法限渲染器所属线程，缓存最多 512 项。

游戏的 HomeMenuPresentation.Texts 和 TrailSprites 接受测量回调。集成可将 MenuTextSpec 的 Text、FontSize、FontFile、Bold 传给该方法。选中标签按宽度缩字，装饰按文字末端定位。

## 对照结果

原 Unity TMP 的 GetPreferredValues 在两份批准字体、四种字号、十四个菜单标签和三个补充样本上共采集 136 组。源资产和打包字体哈希已核对。

菜单标签 112 组的平均绝对误差为 0.2196 设计像素，最大为 3.0570。粗体菜单标签的最大误差为 0.0221。包含补充拉丁样本时最大误差为 7.1690，出现在常规字体的 AV To Wa。字距与字体排印实现仍有差异。

[证据](../Captures/UnityMenuMeasure-2026-12-20)保存参考、原生测量、来源和逐项结果。

## 复核

~~~powershell
$e = 'Tests/Rendering/Captures/UnityMenuMeasure-2026-12-20'
python -B Tests/Rendering/TextMeasure/CompareUnityMeasure.py --evidence $e --unity-source D:\Unity\LUO --check-current --check "$e/comparison.json"
~~~

没有原项目时可省略 --unity-source。省略 --check-current 可核对历史源码快照。

## 重新采集

用 [隔离副本工具](../UnityReference/README.md)创建新的标记副本。隐藏 Unity 编辑模式批处理调用 LuoMenuMeasureCapture.Run，传入 -luoMeasureRun 和唯一运行名。原项目保持只读。

在 x64 MSVC 开发环境构建 TextMeasure。原生 DLL 可按 [菜单整页对照](../MenuHost/README.md)构建。

~~~powershell
$root = 'D:\Unity\LuoEngine'
dotnet build "$root\Tests\Rendering\TextMeasure\Luo.Rendering.TextMeasure.csproj" -c Release --artifacts-path '<临时构建目录>' -o '<临时输出目录>'
dotnet '<临时输出目录>\Luo.Rendering.TextMeasure.dll' $root '<LuoCaptureNative.dll>' '<隔离副本>\LuoMenuMeasureOutput-r01\reference.json' '<新的候选文件>'
python -B Tests/Rendering/TextMeasure/StageUnityMeasure.py --root $root --reference '<隔离副本>\LuoMenuMeasureOutput-r01\reference.json' --candidate '<新的候选文件>' --output '<新的证据目录>'
python -B Tests/Rendering/TextMeasure/CompareUnityMeasure.py --evidence '<新的证据目录>' --output '<新的证据目录>\comparison.json'
~~~
