# 批准菜单整页对照

隔离 Unity 编辑模式实例化原 LuoApprovedMenuView 预制体，调用 ShowHome 并启用减少动态效果。采集中英文各三种视口，固定选中第二项。测试传入游戏标签，菜单结构、颜色和排版来自原预制体及组件。

[最新证据](../Captures/UnityHomeMenu-2026-12-20-r02)包含参考、八组原生布局变体、源码快照和比较报告。MenuHost 直接读取游戏的 HomeMenuPresentation、MenuArtwork 和渲染器文字测量。GPU 回读在隐藏窗口的离屏目标完成。生产 RendererBridge 尚未接入屏幕契约，真实窗口交互仍待验收。

## 最新结果

游戏已接入品牌、边框、方块、选中装饰、中线文字和选中行布局。渲染器的 MeasureTextWidth 使用 GDI+ 排印宽度，单位与字号相同。游戏可在 Texts 和 TrailSprites 的测量回调中传入设计像素宽度。

六组当前布局的整页 sRGB MAE 为 0.00269 至 0.00442，导航区域为 0.0122 至 0.0175。原版坐标诊断与当前导航误差相同。中文选中字号为 67，测得装饰起点 349，原版约 349.01。英文选中字号为 41.408，原版约 41.4066，装饰起点均为 381。

[首轮证据](../Captures/UnityHomeMenu-2026-12-20)记录接线前布局，整页误差为 0.0115 至 0.0138。首轮和最新证据均保留源码快照。

底部标题仍有字形和基线差异。Typographic 加 0 em 在多数样本中降低标题区域误差，英文 800 × 600 的 0.056 em 方案更接近原图。请在游戏接线后复核更多尺寸。固定偏移应按字体、字号和布局验证。

## 复核

~~~powershell
$e = 'Tests/Rendering/Captures/UnityHomeMenu-2026-12-20-r02'
python -B Tests/Rendering/MenuHost/CompareMenuHost.py --evidence $e --unity-source D:\Unity\LUO --check-current --check "$e/comparison.json"
~~~

省略 --unity-source 可在没有原项目时校验快照。省略 --check-current 可核对历史证据，即使游戏源码或素材已更新。对照按 sRGB 通道绝对差求均值并除以 255。区域使用适配视口后的设计坐标。

## 重新采集

先用 [隔离副本工具](../UnityReference/README.md)创建新的标记副本。隐藏 Unity 编辑模式批处理调用 LuoHomeMenuCapture.Run，传入 -luoHomeMenuRun 和唯一运行名。原项目保持只读。以下构建命令在 x64 MSVC 开发环境中执行。

~~~powershell
$root = 'D:\Unity\LuoEngine'
$build = '<新的临时原生构建目录>'
cmake -S "$root\Tests\Rendering" -B $build -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build $build --target LuoCaptureNative
dotnet build "$root\Tests\Rendering\MenuHost\Luo.Rendering.MenuHost.csproj" -c Release --artifacts-path '<临时托管构建目录>' -o '<临时输出目录>'
dotnet '<临时输出目录>\Luo.Rendering.MenuHost.dll' $root "$build\LuoCaptureNative.dll" '<隔离副本>\LuoHomeMenuOutput-r01\reference.json' '<新的回读目录>'
python -B Tests/Rendering/MenuHost/StageMenuHost.py --root $root --unity-source D:\Unity\LUO --capture-project '<隔离副本>' --reference '<隔离副本>\LuoHomeMenuOutput-r01' --host '<新的回读目录>' --output '<新的证据目录>'
python -B Tests/Rendering/MenuHost/CompareMenuHost.py --evidence '<新的证据目录>' --output '<新的证据目录>\comparison.json'
~~~

MenuHost 将游戏布局枚举映射至 Luo.Rendering。生产宿主需要完成共享契约、色值与布局映射，并向游戏提供设计像素测量回调。图形与输入接线后仍需核对动态焦点和实际窗口。

## 字体宽度复核

[文字测量](../TextMeasure/README.md)记录 136 组 TMP 与原生宽度对照。菜单标签最大误差约 3.06 设计像素。整页复测使用游戏的测量回调。
