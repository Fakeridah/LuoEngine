# Unity 固定机位参考图与环境采样

采图工具使用隔离副本中的原场景、材质和 RidahFPS 预制体的 URP 相机设置。相机姿态与投影取自独立版 capture.json。工具输出实际相机值和来源哈希。编辑模式不会执行游戏运行时对相机、Volume 和场景的动态修改。

## 安全边界

PrepareSandbox.ps1 只读取原项目，要求一个尚不存在且位于原项目外的目标目录。它复制 Assets、Packages、ProjectSettings、ExternalPackages 和 Library/PackageCache，跳过目录联接。仅在副本中安装编辑器工具并写入标记。脚本不会启动 Unity，也不会清理目录。

批处理需要图形设备。编辑器可能导入大量资源并执行项目的编辑器脚本。只在标记副本中运行，不使用 -nographics，不进入 Play Mode。副本及日志由操作者保留或自行处置。

## 固定机位

以下示例假设独立版位于 D:\Unity\LuoEngine，原项目位于 D:\Unity\LUO。每次准备使用新的副本目录。先进入独立版根目录。

~~~powershell
$root = 'D:\Unity\LuoEngine'
$sandbox = 'D:\Unity\LuoEngine\Out\UnityReferenceSandbox-20261220'
.\Tests\Rendering\UnityReference\PrepareSandbox.ps1 -UnitySource 'D:\Unity\LUO' -SandboxPath $sandbox
$unity = 'D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe'
$argsList = @(
    '-batchmode', '-quit', '-force-d3d11',
    '-projectPath', ('"'+$sandbox+'"'),
    '-executeMethod', 'LuoReferenceCapture.Run',
    '-luoDiagnostics',
    '-luoCaptureManifest', ('"'+$root+'\Tests\Rendering\Captures\2026-12-20\capture.json"'),
    '-luoExportReport', ('"'+$root+'\Games\LUO\Content\export-report.json"'),
    '-luoLevels', ('"'+$root+'\Games\LUO\Levels"'),
    '-logFile', ('"'+$sandbox+'\LuoReferenceEditor.log"')
)
$process = Start-Process -FilePath $unity -ArgumentList $argsList -WindowStyle Hidden -PassThru -Wait
if ($process.ExitCode -ne 0) { throw '采图失败，请检查副本日志。' }
~~~

成功后 LuoReferenceOutput 含六张 PNG 和 reference.json。可选的 -luoDiagnostics 还会输出无后处理图和材质、光照、Volume 信息。额外传入 -luoAmbientOnly 会在副本内禁用灯光和反射，输出到单独的 LuoReferenceAmbientOnlyOutput。该模式仅用于环境光诊断。非空输出不会被覆盖。

~~~powershell
python Tests/Rendering/Capture/CompareCaptures.py `
    --candidate Tests/Rendering/Captures/2026-12-20 `
    --reference "$sandbox\LuoReferenceOutput" `
    --export-report Games/LUO/Content/export-report.json `
    --levels Games/LUO/Levels --unity-root 'D:\Unity\LUO' `
    --out "$sandbox\Comparison"
~~~

## 天空采样

使用同一 Unity 命令，将 -executeMethod 改为 LuoEnvironmentCapture.Run。去掉固定机位参数，保留 -luoExportReport，并传入 -luoEnvironmentScene Test_A。可依次采集 Test_B 和 Test_C。输出目录分别为 LuoEnvironmentOutput-Test_A 等。每个目录含六张线性 RGB float32 面和 environment.json。

重投影、探针拟合和验证见 [UnityEnvironment](../UnityEnvironment.md)。离线编译验证编辑器和 URP API。实际采图已在 Unity 6000.6.8f1 的隔离副本中运行。

## Test1 专项审计

准备隔离副本后，使用 Unity 的 -executeMethod LuoTestSceneAudit.Run 采集 Test1 的相机画面和渲染配置。该方法要求图形设备和编辑模式。详细命令、静态引用检查及范围建议见 [Test1 核查](Test1.md)。



## 内置网格采样

运行 LuoPrimitiveCapture.Run 会在隔离副本根目录生成 LuoPrimitiveOutput.json，记录 Unity 版本、立方体和圆柱顶点、法线、UV 及索引。采样要求编辑模式和标记副本，已有输出不会被覆盖。生成与验证见 [内置网格对照](Primitives.md)。

LuoReferenceCapture.Run 可通过 -luoOutputName 指定以 LuoReferenceOutput- 开头的安全名称，保留已有参考图。该选项不能和 -luoAmbientOnly 同时使用。


## 方向光提交值

运行 LuoLightingCapture.Run 并传入 -luoLightingReference 和参考图 reference.json，可读取 URP 的 VisibleLight.finalColor。输出为隔离副本的 LuoLightingOutput.json。校验与结果见 [方向光对照](../Lighting/Lighting.md)。

## 菜单文字对照

LuoTextCapture.Run 在标记副本中采集批准菜单的 TMP 字体。采集命令、来源校验、候选文字生成与比较见 [Unity 文字对照](Text.md)。

## 菜单颜色对照

LuoSpriteCapture.Run 采集 Canvas 颜色、透明叠加及纹理着色。来源、命令和比较见 [Unity 菜单颜色对照](Colors.md)。

## 实际菜单图片

LuoArtworkCapture.Run 采集原项目的菜单图和图标。采样修复、误差与来源见 [实际菜单图片](Artwork.md)。

## 原菜单扩边

LuoBleedCapture.Run 使用原菜单扩边组件和真实图片采集三个视口。原生渐变合成的比较见 [扩边对照](Bleed.md)。

## 菜单标记

LuoMarkCapture.Run 采集原自定义网格标记。贴图生成、轮廓比较与品牌布局来源见 [菜单标记](Marks.md)。

## 文字中线

原菜单中线与顶左文字的排印对照见 [菜单文字对齐](Midline.md)。

## 批准菜单整页

LuoHomeMenuCapture.Run 采集原批准预制体。整页对照与布局来源见 [MenuHost](../MenuHost/README.md)。
