# 组合接线与严格视觉验收

[Prepare.py](Prepare.py)按顺序在新的 Out 子目录复制源码并检查、应用二十份建议补丁。生产文件保持原状。集成工作流负责审查共享契约与宿主，游戏工作流负责游戏侧接线。

最新[组合证据](Evidence-2026-12-20-r06/manifest.json)对应隔离快照。根 Release 验收返回 0，243 项游戏测试通过，原生 GPU 与托管渲染检查通过。三关六机位、六个门洞视图、Test1 静态与视频共 14 张 PNG 与既有参考逐字节一致。门洞实际与校正图最大通道差为 0。视频桥接使用生成的 0.8 秒循环夹具，Test1 视频截图使用实际资源。

真实 Test1 立体声音轨以零音量通过设备语音跨循环采样。该次记录的源位置为 485760 帧，音轨为 480256 帧、48000 Hz。音频处理位置与测试计时接近。实际可听输出延迟尚未测量。

隐藏窗口联合探针以真实零音量语音驱动 Test1 视频和 GPU 渲染。313 帧中，循环前后稳定区间的最大所测滞后为 0.040 秒。循环后 GPU 回读相位为 0.764667 秒，视频帧时间为 0.760000 秒。

实际窗口、键鼠焦点、显示设备设置、可听输出与声画相位仍待集成验收。阶段 C、D、E、F 尚未签收。

## 复现

在 Windows x64、Visual Studio C++、CMake、.NET 8 和 Python 可用的环境运行。输出目录必须是新的路径。

~~~powershell
$stage = Join-Path (Resolve-Path Out).Path 'CombinedStage-new'
$visual = Join-Path (Resolve-Path Out).Path 'CombinedVisual-new'
python -B Tests/Rendering/CombinedParity/Prepare.py $stage
if ($LASTEXITCODE -ne 0) { throw '准备失败' }
& (Join-Path $stage 'Build.ps1') -RunGpuTests -RequireGame -RequireRenderer
& Tests/Rendering/CombinedParity/RunVisual.ps1 -StageRoot $stage -OutputRoot $visual
$scene = Get-Content (Join-Path $stage 'Games/LUO/Diagnostics/Test1/scene.json') -Raw | ConvertFrom-Json
$media = Join-Path (Join-Path $stage 'Games/LUO/Diagnostics/Test1') $scene.video.asset.path
dotnet (Join-Path $stage 'Out/tests/Audio/Luo.Audio.Tests.dll') --clock-media $media
& Tests/Rendering/CombinedParity/RunMediaClock.ps1 -StageRoot $stage -OutputRoot (Join-Path (Resolve-Path Out).Path 'CombinedMedia-new')
python -B Tests/Rendering/CombinedParity/VerifyEvidence.py
~~~

核对历史快照及其当前源文件时，可运行以下命令。源文件变化时检查会返回失败，需重新准备与验收。

~~~powershell
python -B Tests/Rendering/CombinedParity/VerifyEvidence.py --check-inputs --stage $stage
~~~

`--stage` 核对已记录的历史阶段树。新建阶段若包含后续变更，会与历史指纹不同。仅核验证据可省略这两个选项。

## 接线顺序与限制

- 1 至 7 为渲染基础、Test1、透明光照与环境。第 8 份提供 Held 和宿主快照，第 9 至 12 份依次处理控制、显示契约、显示游戏页与 Test1 时钟。
- 第 13、14 份接入非阻塞视频。第 14 份使用时钟补丁之后的上下文。第 15、16 份接入滚轮和游戏工作流的暂停分派，第 17 份补充 Test1 Escape 行为，第 18 份处理加载失败恢复。
- 第 19 份提供音频语音采样位置，第 20 份将 Test1 视频接到该时钟。位置不可用时保留未缩放时钟回退。真实音轨的设备测试需要可用的音频设备，使用零音量。
- 先检查每份补丁。脚本优先执行原始 git apply 检查，必要时使用 --ignore-space-change 并再次检查。原非阻塞游戏补丁与第 14 份二选一。组合顺序使用第 14 份。
- [旧暂停分派建议](ProposedPausedInputDispatch.patch)由游戏工作流的 PausedInput 方案替代。历史证据 r02 保留旧方案。两份暂停分派补丁不能同时应用。
- HeldInput 提供输入快照和 Escape 分派建议。真实窗口输入、显示控制实现及第 19 份音频接口的生产合并仍由集成工作流完成。
## 生产合并后的复测

[AuditProduction.py](AuditProduction.py)对照[预期文件哈希](ProductionExpected-2026-12-20-r01.json)，输出 matches、unmerged、different、missing 或 unexpected。比较忽略 UTF-8 BOM 和换行格式。语义相同的手工合并可能显示 different，需结合源码和运行结果复核。可用 --report 将时间与文件哈希写入新文件。

~~~powershell
python -B Tests/Rendering/CombinedParity/AuditProduction.py check
& Tests/Rendering/CombinedParity/RunProduction.ps1 -OutputRoot (Join-Path (Resolve-Path Out).Path 'ProductionAcceptance-new')
~~~

[RunProduction.ps1](RunProduction.ps1)从当前生产文件复制快照，不应用建议补丁。它运行根构建、严格 GPU 画面、真实音轨驱动的隐藏窗口探针，最后验证来源未变化。输出路径及其 stage、visual、media 后缀路径都必须是新的。测试脚本不代替总体计划中的实际生产根构建和可见窗口验收。

### 验收脚本自身的验证

[独立测试仓库证据](ProductionHarnessEvidence-2026-12-20-r01/manifest.json)记录了生产验收脚本的端到端运行。测试仓库取自 r06 的隔离合并源码，51 个文件匹配预期，根构建、严格画面与联合探针通过。实际生产工作区仍需单独运行。

~~~powershell
python -B Tests/Rendering/CombinedParity/VerifyProductionHarness.py --check-tools
~~~

### 真实菜单画面

[生产菜单探针](../ProductionMenuProbe/RunProductionMenuProbe.ps1)从 GameSession 经 RendererBridge 回读真实主视图，覆盖主菜单、章节和设置。探针会检查可见像素、文字和精灵贡献以及页面间画面差异。此前合并阶段三个页面均为黑色，详见[失败基线](../ProductionMenuProbe/Evidence-2026-12-20-r01/manifest.json)。主窗口交互及游戏内 HUD 仍需独立验收。
