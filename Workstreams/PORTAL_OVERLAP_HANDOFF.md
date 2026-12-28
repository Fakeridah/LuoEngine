# 传送门重叠问题 — Codex 交接任务（2026-12-28）

## 0. 投递目标与范围

- **目标会话（唯一）**：`01a28e3c-3b85-7fa0-9814-dcd465154357`（Codex 进程 PID 29484，2026-12-26 20:07 启动，引擎迁移 / 传送门实现主对话）。
- **不要投递到**：`01a2b26f-537d-7470-b410-8b215d0d3f8b`（PID 50848，粒子系统对话）。
- **唯一工作范围**：传送门「重叠区颜色/前后顺序、完全重合显示场景、穿越闪烁」。**其他传送门功能、粒子、武器、输入、文档一律不动。**
- 仓库：`D:\Unity\LuoEngine`；Unity 真源：`D:\Unity\LUO\Assets\Ridah\`、`D:\Unity\LUO\Docs\`；只读 MCP `luo_project` 已在全局 `~/.codex/config.toml` 配置（重启 Codex 后生效）。

## 1. 一天没解决的根本原因（Codex 自己承认的事实）

传送门会话 2026-12-27 22:xx 的 final_answer 原文：

> 「目前代码侧的颜色、混合和绘制顺序链都对上了；实际交叠像素仍缺可复现的 capture。现有 capture 轨迹不会生成交叠门，这部分没有新的画面证据。」

- 现有 `Apps/Player/RenderCheck.cs:41-99` 的 `--capture --shoot-portals --no-ring` 打出的两扇门**落点分开，不重叠**（见 `C:\Users\Administrator\WorkBuddy\2026-12-22-18-55-19\_overlap_after_fix_2244.png`）。
- 12-24 用过的 `DIAG_OVERLAP=black_last / white_last` 临时诊断代码已删除。
- 因此过去一天所有改动都是静态代码核对，**没有任何一次改动拿到过重叠画面的前后像素证据**，用户实测「一点区别都没有，重叠一直就没改好过」。

**第一条铁律**：本轮不许再以「代码核对通过 / 颜色链对上 / --render-check 通过」作为完成结论。必须先做出可复现的重叠 capture，用前后像素差异证明修复。

## 2. 用户红线与验收标准

1. 按 Unity 真源逐实现对齐，底层允许不同（Source brush / Jolt / D3D11 / Win32 宿主），**不得自造常量、公式、排序规则**。
2. 必须产出**确定性重叠抓图**（见 §5 步骤 1），修改前后像素哈希/图像对比，证明画面确实变化且朝 Unity 收敛。
3. 必须编译托管 + 原生 `LuoNative.dll` + NativeAOT `LuoPlayer.exe`，同步到预览目录 `D:\Unity\LuoEngine\LuoEngine-LUO-Preview-20261224-win-x64\`，并跑两关 `--render-check`。
4. **禁止**：生成无谓备份、auto-review、写新文档、改粒子/武器/输入、只跑静态核对就汇报「已对齐」。
5. **视觉基准（用户提供的四张实拍，必须直接打开看图）**，目录 `C:\Users\Administrator\WorkBuddy\2026-12-22-18-55-19\`：
   - `_zoom_img1_luo_black_on_white.png`：桌面「黑在白上」——中间交叠带为黑色羽状 fringe，白门左外圈白色、黑门右外圈黑色；
   - `_zoom_img2_unity_black_on_white.png`：Unity「黑在白上」**正确答案**——中间交叠带为黑色羽状 fringe 压住白门，与 img1 形态接近但更饱满；
   - `_zoom_img3_luo_white_on_black.png`：桌面「白在黑上」**错误**——中间交叠带仍是黑色羽状 fringe，黑门压住白门；
   - `_zoom_img4_unity_white_on_black.png`：Unity「白在黑上」**正确答案**——中间交叠带是**白色羽状 fringe 压住黑门**。
   - 每扇门结构 = 外圈羽状 fringe（白门白毛刺 / 黑门黑毛刺）+ 内部远端视图（蓝天、橙色地面）。**正确规则：两门部分重叠时，中间交叠带的羽状 fringe 永远属于最后放置的那扇门**（黑在白上→黑毛刺在前；白在黑上→白毛刺在前）。桌面则是黑门 fringe 恒定压白门，与点击顺序无关。
   - 这四张是用户提供的实拍（AI 只做了局部放大和命名），AI 从未自动截过 Unity 画面；桌面 `_diag_*.png` / `_coincident_*.png` / `_fixed_coincident_*.png` 才是引擎离线帧缓冲抓图。

## 3. Unity 真源权威实现（逐文件逐行）

### 3.1 三条独立判定，不能混为一谈

| 判定 | 出处 | 规则 |
|---|---|---|
| 渲染顺序 `GetPortalRenderOrder` / `GetFrontPortalIndex` | `RecursivePortalCamera.cs:429-436, 570-601` | 先比相机 forward 深度 `dot(view.forward, portalPos - camPos)`（差 `0.0001`），再比正对度（差 `0.001`），再稳定 tie→0；`far = 1 - near`，合成 far→near |
| 完全重合 `ArePortalAperturesCoincident` | `RecursivePortalCamera.cs:438-480` | 四角一一匹配容差 `0.001`，且门对有效 |
| 同面部分重叠 `ArePortalAperturesOverlappingOnSamePlane` | `RecursivePortalCamera.cs:499-568` | `\|dot\| >= 0.999`、共面容差 `0.01`、投影重叠 `> 0.0001` |
| 重合前门 / 最近放置 `GetCoincidentFrontPortalIndex` | `RecursivePortalCamera.cs:482-492, 603-617` | 按 `PlacementSequence` 大者胜；相等时稳定 tie→**1** |

### 3.2 「哪个在前显示哪个颜色」的真实含义

`PortalApertureRendererFeature.cs:202-205` 把 `_OverlapColor` 设为 `GetMostRecentlyPlacedPortalColor` → `Portal.GetOverlapMaterialColor`（`Portal.cs:400-425, 647-665`）：

`portalColour` → `outlineRenderer.sharedMaterial._OutlineColour` → `Renderer.sharedMaterial._BaseColor`/`_Color`/`_Colour` → fallback 蓝 `(0, 0.58431375, 1, 1)`，`HasUsableColor = alpha > 0.01`。

- **交叉区（stencil == 12）纯色 = 最近放置那扇门的颜色**，不是相机更近那扇门的颜色。
- 着色由 `PortalApertureComposite.shader:271-317` `CompositePortalOverlapColor`（stencil Comp Equal ref 12）完成。
- 「哪个在前」体现在另三处：near 门后合成覆盖非交叉区、旧门 outline+VFX 抑制、fringe 的 `sortingOrder`。

### 3.3 `PortalApertureRendererFeature.ExecutePass` 六步（`PortalApertureRendererFeature.cs:239-345`）

1. `ClearPortalStencilBits`：ref 0 / readmask 12 / writemask 12 / Always+Replace。
2. far→near 各画 `MarkAperture`（**Cull Back**，ZTest LEqual，Offset -1,-1，ref=bit 4/8，readmask 12，writemask bit，Always+Replace）+ `MarkNearPlaneCap`（Cull Off，ZTest Always）。
3. far→near 各画 `ClearApertureDepth`（ref=bit，readmask=bit，Comp Equal，SV_Depth=0/1）。
4. far→near 各画 `CompositeAperture`（ref=bit，**readmask = 完全重合时该门单 bit、否则 12**，Comp Equal，采样 `_MainTex`）。
5. **仅 `!fullyCoincident`** 画 `CompositePortalOverlapColor`（ref 12，readmask 12，Comp Equal，输出 `_OverlapColor`）。
6. far→near（**完全重合时 `continue` 跳过非前门**）画 `RestoreAperturePlaneDepth` + `DepthFixCap`（`:327-344`）。

配套视觉：`UpdateCoincidentPortalVisuals`（`RecursivePortalCamera.cs:796-821`）→ `SetCoincidentOverlapVisualsSuppressed`（`Portal.cs:433-461`，隐藏旧门所有 `coincidentOverlapRenderers`：outlineRenderer + vfx）+ `SetPortalEffectRenderOrder`（`Portal.cs:468-494`，重叠时后放置门 `sortingOrder` +0、先放置门 -1）。

**最终效果**：部分重叠 = 交叉区纯色（最近放置门色）+ 两圈 fringe；完全重合 = 只合成前门远端画面、不画重叠色、隐藏旧门描边/VFX（即「只显示一扇门的场景」）。

## 4. 桌面现状与已确认差异

托管侧：`Games/LUO/Gameplay/PortalViews.cs` `ApplyCoincidentMainVisuals`（:656-755）、`UnityGunPortalRenderer.cs`、`PortalOverlapColor.cs`、`PlayerPortalPlacement.cs`；由 `LuoGameModule.cs:1611` 每帧传入 `blueSeq/orangeSeq`。
原生侧：`Engine/Native/src/renderer.cpp` `PortalPass::runPairComposite`（:1984-2160）、`Engine/Shaders/PortalAperture.hlsl`。

| # | 差异 / 现状 | 证据与状态 |
|---|---|---|
| A | **核心可见 bug**：桌面「白在黑上」重叠区为**黑色毛刺**，Unity 同操作为**白色毛刺**；「黑在白上」两者基本一致 → 桌面黑门 fringe 恒定压在白门上，与点击顺序无关 | `_zoom_img3_luo_white_on_black.png` vs `_zoom_img4_unity_white_on_black.png`；正确基准见 §2.5 |
| B | 取色链已接 Unity `GetOverlapMaterialColor`（`PortalOverlapColor.cs`），但真源值与旧写死值**逐项相同**（白门 `(1,1,1,1)`、黑门 `(0,0,0,1)`、关卡门 11 黑、12 白）→ 零像素变化 | 已证实无效方向，**不要再在取色链上打转** |
| C | `portalMarkRaster` 用 `D3D11_CULL_NONE`，Unity `MarkAperture` 是 `Cull Back` | **未改**，背面也写 stencil，重叠掩码会脏 |
| D | `CompositeSample` 在 UV 越界/NaN 时吐 `overlapColor`，Unity 直接采样 | **未改** |
| E | far/near 排序用 NDC `z/w`（`Distance`），Unity 用 `dot(view.forward, ...)` | 通常同序，不严格一致 |
| F | 完全重合深度恢复循环缺 `fullyCoincident && slot != frontSlot` 跳过 | 22:41 已改，无画面证据 |
| G | fringe 排序原先只在严格共面 `overlapping` 时按放置序排，否则回退固定 baseline（黑压白） | 22:43 已改 `else` 分支，但 `overlapping == true` 路径逐字未变，故用户看不到差异 |
| H | **穿越闪烁**：Unity `ApplyMainCameraPortalPose` / NearPlaneCap / viewmodel delta | **完全未动** |

## 5. 本轮必须执行的步骤（按顺序，不许跳）

1. **先做确定性重叠 capture（最高优先级）**：在 `Apps/Player/RenderCheck.cs` 增加固定两次开火落点的抓图路径（不改游戏运行逻辑），可复现四种形态：
   - 部分重叠（微偏落点）：黑在白上 / 白在黑上；
   - 完全重合（同一落点）：黑最后 / 白最后。
   同时输出运行态诊断：`overlapping`、`fullyCoincident`、`latestPlaced`、`front`、`PortalOverlapFlags`、`_OverlapColor`、两门 fringe 在 `Level.Objects`/draw list 中的索引顺序、`TryGetWeaponGunFrames` 是否成功。
2. **抓基线并定位**：用当前 exe 跑这四条 capture，与 `_zoom_img1..4.png` 并排比对，找出到底是 fringe 顺序、stencil 掩码、`MarkAperture` 剔除还是合成顺序导致黑毛刺压白毛刺。**先拿证据再动代码。**
3. **按 Unity 逐 pass 对齐**：至少覆盖 C（`Cull Back`）、G（fringe 顺序，含 `overlapping == true` 分支）、F（完全重合跳过）、C/D 中的 stencil 读掩码与深度恢复，以及 H（穿越帧相机位姿 / NearPlaneCap / viewmodel delta）。每改一处用同一 capture 复抓，记录像素哈希变化，证明朝 Unity 收敛。
4. **编译与发布**（已验证命令）：
   - 原生：`"D:/WeGameApps/VisualStudio/Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe" --build "D:/Unity/LuoEngine/build-native" --config Release --target LuoNative -- -m`
   - 托管/NativeAOT：`cd D:/Unity/LuoEngine && LIB='D:\WeGameApps\VisualStudio\VC\Tools\MSVC\14.44.35207\lib\x64;C:\Program Files (x86)\Windows Kits\10\Lib\10.0.26100.0\um\x64;C:\Program Files (x86)\Windows Kits\10\Lib\10.0.26100.0\ucrt\x64' dotnet publish Apps/Player/LuoPlayer.csproj -c Release -r win-x64 --self-contained true -o Out/portal-publish`
   - 同步 `LuoPlayer.exe` + `LuoNative.dll` 到 `D:\Unity\LuoEngine\LuoEngine-LUO-Preview-20261224-win-x64\`；两关 `--render-check`（`luo.first-level`、`luo.portal-lab`）+ 四条重叠 capture 全通过。
5. **汇报格式**：改动文件与行号；四条 capture 的基线 vs 修复后像素差异证据；与 Unity 对照结论；未解决项如实列出，不得写「已全部对齐」。

## 6. 额度窗口、目标与续跑

- Codex 会话 `01a28e3c-...` 最近一次 usage limit 报错在 `2026-12-27 21:02:51`（北京时间），提示 `try again at 9:48 PM`；按 5 小时滚动窗口推算，下一个重置点约 **2026-12-28 02:48**。
- 用户在本会话设置了持续目标 `856637e5-30ef-41c9-bd0b-cff78c86cf5d`（status active）：「持续完成传送门子系统与 Unity 只读真源逐项对齐，直到所有玩家可见行为、数值、时序和渲染结果一致」。该目标原文含「当前先不编译、不打包、不运行游戏，直到用户另行要求」——**用户已于 2026-12-28 00:13 明确另行要求编译、打包、运行重叠 capture 并同步预览目录，覆盖这条限制**，目标其余内容不变。
- 额度暂停后恢复入口：Codex 会话界面的「继续 / Continue」按钮（恢复带目标的会话），或向目标会话 `codex queue` 投递续跑指令。若中途再次因额度暂停：**额度恢复后不要重新核对代码**，直接从 §5 步骤 1/2（确定性重叠 capture 与基线比对）继续。
