# HUD 字体度量与回读

HudHost 直接读取游戏的 HudScreenPresentation.Build 结果，在隐藏窗口中用原生渲染器回读。覆盖中心面板、空中状态、底部速度、检查点和跳跃摘要。三种视口共保存 15 张图，其中 airborne-cjk 使用游戏打包的中文字体。测试使用构造的 HUD 状态，尚未经过生产宿主输入与暂停流程。

[最新证据](../Captures/HudHost-2026-12-20-r16/README.md)包含图像、原版 Unity 字体测量、逐项误差和来源快照。原版测量使用 Unity UI Text 的 preferredWidth 和 preferredHeight。编辑模式请求 Arial.ttf 失败后使用 LegacyRuntime.ttf。原版运行时字体与画面仍需核对。

## 测量结果

70 组样本中，原生 Arial 字宽平均绝对误差为 2.648 像素，最大为 20.820 像素。55 组 ASCII 样本平均误差 1.026 像素。15 组中文样本使用游戏自带 Noto Sans CJK SC 后，字宽与参考一致。Arial 行进高度平均误差为 0.173 像素。

Noto 的行进高度较大。airborne-cjk 测试用 Noto 测宽和绘字，保留 Arial 行进高度，并将 Noto 绘制框按行高差的一半向上移动。此处理的原版字形与基线仍需窗口对照。

绘制左上对齐的短文字时，保留测得的起点，绘制框宽高分别向上取整后增加 2 像素。五组样本中，该方式与宽松绘制框逐像素一致。直接使用小数字宽高时，差异为 309 至 690 像素。布局计算继续使用原始测量值。

## 接线

调用 BuildHudScreen 时，测量回调可使用 Renderer.MeasureText。返回值为排印宽度与字体行进高度，单位与字号相同，保留尾随空格。该方法须在渲染器所属线程调用。

将游戏返回的物理像素坐标除以视口宽高传给屏幕元素。文字使用 Arial、Near 水平对齐、Near 垂直对齐和 Typographic 布局。绘制框按上述方式留余量。中文样本的字体与行高处理见 HudHost/Program.cs 的 Measure 和 Map。单独绘制 HudScreenView.SupplementalLines，避免重复绘制对应的 HudLines。

## 复现

在 Windows x64 MSVC 开发者命令行运行。使用新的输出目录。

~~~powershell
$native = 'Out/HudHost/native'
$bin = 'Out/HudHost/bin'
$artifacts = 'Out/HudHost/artifacts'
$e = 'Tests/Rendering/Captures/HudHost-2026-12-20-r16'
cmake -S Tests/Rendering -B $native -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build $native --target LuoCaptureNative
dotnet build Tests/Rendering/HudHost/Luo.Rendering.HudHost.csproj -c Release --artifacts-path $artifacts -o $bin
dotnet "$bin/Luo.Rendering.HudHost.dll" . "$native/LuoCaptureNative.dll" Out/HudHost/capture "$e/UnityReference.json"
python -B Tests/Rendering/HudHost/VerifyHudHost.py --capture Out/HudHost/capture --source-root . --reference "$e/UnityReference.json"
~~~

重新采集 Unity 参考须在 [隔离副本](../UnityReference/README.md)中使用 LuoHudMeasureCapture.Run，传入唯一的 -luoHudMeasureRun。工具仅接受标记的批处理编辑模式副本。

## 首版 HUD 状态变化

HudHost 在三个视口额外回读计时、速度、暂停和隐藏状态。测试检查格式化时间未变化时的画面稳定性，并限制每次变化的像素范围。截图和指标写入输出目录的 manifest.json。该检查使用构造状态，真实输入仍由窗口探针验证。

构建后运行 HudHost 时使用新的输出目录，并传入现有 UnityReference.json。随后执行以下核对，替换输出路径。

~~~powershell
python -B Tests/Rendering/HudHost/VerifyHudHost.py --capture Out/HudTransition-20261220-r01/capture --source-root . --reference Tests/Rendering/Captures/HudHost-2026-12-20-r16/UnityReference.json --require-transitions
~~~

核对器会独立重算截图中的变化像素与范围。旧版截图可继续使用原命令核对。
