# Unity 菜单文字对照

隔离 Unity 6000.6.8f1 编辑器使用菜单原始 TMP 字体，在黑底上绘制居中白字。常规和粗体各采集 320 × 100、480 × 150 两种画幅，覆盖中英混排、中文和拉丁文字。采集未进入 Play Mode。每个可见字形的字体资产与预期一致。

[证据目录](../Captures/UnityTextBaseline-2026-12-20)包含 12 组参考、默认 GDI+ 和校正 GDI+ 图像。provenance.json 记录 TMP 资产及原始字体的 GUID 和 SHA-256。游戏内两份 OTF 与原字体哈希相同。comparison.json 记录图像哈希、字体表数值、像素边界、质心与字形重叠率。

## 基线校正

对两份字体读取 hhea 上升值 1160、下降值 -288，OS/2 排印上升值 880、下降值 -120，单位每 em 为 1000。两种度量的中心差为 0.056 em。GDI+ 居中文字在本组样本中偏上，ScreenText.BaselineOffsetEm 可显式向下移动。默认值为 0，正值表示向下，偏移随字体大小缩放。

在 128/255 阈值的白字掩码上，默认交并比为 0.350 至 0.569，校正后为 0.526 至 0.756。12 组均有提升。字距、字形边缘、TMP 距离场、字形尺寸和换行仍可能不同。该校正只在上述居中样本中验证，其他对齐方式及字体需要单独测量。

## 复核保存的图像

在仓库根目录运行

~~~powershell
$e = 'Tests/Rendering/Captures/UnityTextBaseline-2026-12-20'
$f = 'Games/LUO/Content/UI'
python -B Tests/Rendering/UnityReference/CompareUnityText.py --reference "$e/Reference" --baseline "$e/Baseline" --adjusted "$e/Adjusted" --regular-font "$f/NotoSansCJKsc-Regular.otf" --bold-font "$f/NotoSansCJKsc-Bold.otf" --provenance "$e/provenance.json" --check "$e/comparison.json"
~~~

工具校验字体哈希、采集资产身份、可见字形来源、PNG 内容及比较结果。源代码快照位于 SourceSnapshots。

## 重新采集

先用 [隔离副本工具](README.md)准备一个新的标记副本。原项目只读。以下命令仅启动隔离副本的隐藏编辑模式批处理，要求图形设备。

~~~powershell
$sandbox = 'D:\Unity\LuoEngine\Out\UnityTextReference-New'
.\Tests\Rendering\UnityReference\PrepareSandbox.ps1 -UnitySource 'D:\Unity\LUO' -SandboxPath $sandbox
$unity = 'D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe'
$arguments = @('-batchmode','-force-d3d11','-projectPath',('"'+$sandbox+'"'),'-executeMethod','LuoTextCapture.Run','-luoTextRun','text01','-logFile',('"'+$sandbox+'\text01.log"'))
$process = Start-Process -FilePath $unity -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
if ($process.ExitCode -ne 0) { throw '采集失败，请检查副本日志。' }
~~~

构建 Luo.Rendering.Capture 与测试用 LuoCaptureNative 后，逐项运行截图工具的 --text 模式。末尾参数依次为字体文件、粗体标志和 em 偏移。两个候选目录分别使用 0 和 0.056。独立渲染器依赖 Windows GDI+ 和 D3D11。

~~~powershell
dotnet <截图工具DLL> --text Engine/Shaders <LuoCaptureNative.dll> <输出PNG> <宽> <高> <字号> <文字> <字体OTF> <true或false> <偏移>
~~~

采集参数与样本名称记录在副本输出的 reference.json 中。对新字体或新样本，先重新核对来源和校正依据，再生成对应的 provenance.json。比较工具的 --output 要求目标文件不存在。

## 后续采样复核

屏幕贴图改为第 0 层采样后，24 张默认和校正文字候选图重新生成，与保存的图像逐字节相同。

## 左右对齐补充

原菜单常用中线和顶左布局另有 [36 组对照](Midline.md)。这组数据采用独立的布局选项。
