# 传送门契约索引（Unity → LuoEngine）

> 用途：让后续每轮只读「差异 ±30 行」，不再全量扫 Unity 6000 行 `Portal.cs`。
> 快照：2026-12-27 12:55；Codex T-M14 仍在推进，行号以**符号名**为锚，改动后更新对应行。
> 真源只读：`D:\Unity\LUO`；桌面工作区：`D:\Unity\LuoEngine`（基线 `aec403f`，当前有未提交改动）。

## 0. 读序与 MCP 用法

1. 先查本表定位 `Unity 文件:行号` 与 `桌面 文件:行号`；**禁止** `rg`/`Get-Content` 全目录扫 Unity 源码。
2. 用只读 `luo_project` MCP 精确取片段（已注册到全局 `~/.codex/config.toml`，`cwd` 写死 `D:\Unity\LUO`，重启 Codex 生效）：
   - `find_feature(query="传送门重叠颜色")` → 定位文件
   - `search_code(query="GetOverlapMaterialColor", scope="ridah", limit=20)` → 定位行号
   - `read_source(path="Assets/Ridah/RidahWeapons/Portal/Scripts/Portal.cs", start_line=390, end_line=415)` → 只读 25 行
   - `trace_symbol(symbol="GetMostRecentlyPlacedPortalColor", scope="ridah")` → 调用链
   - `find_asset_references(path=".../PortalWrite.mat")` → 资源引用
3. 桌面侧只读对应文件差异段；改完必须 `dotnet build` + 重发 NativeAOT `LuoPlayer.exe` + 两关 `--render-check`，再交用户肉眼验。
4. 对照表结论写回本文件；「部分/否」须写清阻塞，**不得用 stub 冒充对齐**。

## 1. 契约索引表

| # | 契约项 | Unity 权威（文件:行号） | 桌面实现（文件:行号） | 状态 | 差异 / 定点入口 |
|---|---|---|---|---|---|
| A | 放置门控、射线、0.01→1.25 生长 | `PortalPlacement.cs:27-69`（五道门控）、`:101-136`（cooldown + `vfx.localScale=0.01`）、`:143-206`（`raycastMask\|PlacementMask`、250m、layer 8） | `Weapons/PortalPlacementWeapon.cs:35,40,52-63`；`Weapons/PlayerPortalPlacement.cs:16,57-73,88,125` | 是 | 数值与门控已对齐；`ResetVfxScale` 在射线前，失败也长大 |
| B | 放置成功/失败回滚、序列 | `Portal.cs:229,239,833-990`（`PlacePortal` 完整回滚，`isPlaced`/`PlacementSequence` 仅成功时变） | `Weapons/PlayerPortalPlacement.cs:145-175`；`Gameplay/PortalNetwork.cs` | 部分 | 回滚分支未逐条对照；T-M14 工作区未提交 |
| C | 门面视觉：fringe 网格/偏移/强度 | `Player.prefab` portalWhite/portalBlack local z `-0.005`；`PortalWrite.mat:111 _Intensity=6.31`；`PortalWhite.shadergraph`、`PortalBlack.shadergraph`、`Portal.vfx`、`PortalDistortion.shadergraph` | `Gameplay/PortalViews.cs:23-25,240-241,249-259,286-316`；`Engine/Shaders/PortalFringe.hlsl`、`PortalAperture.hlsl`、`Content/Meshes/portal-fringe.obj` | 否 | 偏移/强度常量已对齐，但 shadergraph 与 `Portal.vfx` 未移植；fringe shader 本轮未动 |
| D | **重叠颜色（用户点名不对）** | `PortalApertureRendererFeature.cs:16,30,189-205`（`_OverlapColor` + 组合遮罩）→ `RecursivePortalCamera.cs:482-492`（`GetMostRecentlyPlacedPortalColor` / `GetCoincidentFrontPortalIndex`）→ `Portal.cs:400-425,647-665`（`GetOverlapMaterialColor`：`portalColour` → `_OutlineColour` → `_BaseColor`/`_Color`/`_Colour` → fallback 蓝 `(0,0.58431375,1)`；`HasUsableColor` = `a > 0.01`） | `Gameplay/PortalOverlapColor.cs`（`PortalColorSources.GetOverlapMaterialColor`）；`Gameplay/PortalNetwork.cs`（`GetOverlapMaterialColor` + 武器门 `Player.prefab` 真源色）；`Gameplay/UnityGunPortalRenderer.cs:265`（`GetMainOverlapColor`）；`Gameplay/PortalViews.cs:720,734`（按 `latestPlaced` / Unity tie-break 1 选门）；`Levels/PortalLab.json` Portal 11/12 颜色属性 | **是** | 取色优先级与 `HasUsableColor` 逐条一致；武器门色来自 `Player.prefab:11624-11662` + `PortalOutline.mat`/`PortalOutline 1.mat`，关卡门 11/12 来自 `PortalDoorPair 1.prefab` + `PortalOutline 2.mat`/`RecursivePortalMask.mat`，不再按 slot 写死 |
| E | 完全重合抑制与绘制顺序 | `RecursivePortalCamera.cs:603-617,796-835`；`Portal.cs:433,468` | `Gameplay/PortalViews.cs:656-710,723-747,757-764`；`Engine/Native/src/renderer.cpp:1941-1960,2070-2072` | 部分 | 抑制背门 fringe + 顺序 baseline + 单前门合成已实现；颜色取色链见 D 已对齐 |
| F | 递归视图相机与 RT | `RecursivePortalCamera.cs:17-32`（深度 2/10、near clip `0.01905`、`ExitClipOffset 0.0381`、`ClipCameraClearance 0.01905`、NearCap 常量）、`:60`（`portalTextureScale=0.75`）、`:125-145`、`:715-749`、`:918`、`:1128` | `Gameplay/PortalViews.cs:30,329-342`；`Gameplay/UnityGunPortalRenderer.cs:10-14,116,282` | 部分 | RT 0.75 与 near clip 常量已对齐；穿越帧 pose/cap/viewmodel 同步见 G |
| G | **穿越闪烁（用户点名）** | `RecursivePortalCamera.cs:125-138`（穿越时相机映射位姿 + viewmodel root render-only delta）、`:246-340`（NearPlaneCap）、`:838-899`（`ApplyMainCameraPortalPose`/`RestoreMainCameraAfterRender`）；`Scripts/ViewModelRendererFeature.cs` | `Movement/SourcePlayer.cs:1542` 附近（`portalEyeOffsetWorld` 0.2s 衰减）；`PortalViews.cs`/`UnityGunPortalRenderer.cs` 穿越帧 clip plane / near cap / viewmodel 同步未逐帧核 | **否** | Codex 会话查过 `viewmodel`/`NearCap`/`ApplyMainCameraPortalPose` 但未改代码；先核穿越帧的 cap 与 pose 切换 |
| H | 玩家/物体过门、碰撞与回滚 | `Portal.cs:209-210`（`SourceExitClearanceMargin 0.02f`）、`:1216`（CheckOverlap）、`:1443`（TrySlideOutOfOverlap）、`:4040-4107`、`:4209-4249`、`:4554`（settledBehindPlane）；`PortalableObject.cs:448-453` | `Gameplay/PortalNetwork.cs:197,212,250,312,623,692-693,816`；`Gameplay/PortalObjectTransport.cs`；`Movement/SourcePlayer.cs` | 部分 | T-M14 主要工作量（重力 9.81、contact offset 0.01、ExitClear、触发器 64×112×4 HU、hull 拟合）；肉眼不可见，未提交 |
| I | 挖洞结果（底层实现例外） | `Portal.cs:133-138`（SourceHoleCarveHu/SourceAabbCarveHu）、`:1895`（`RebuildCarvedWall`）、`:2890`、`:2938`（hole-union cap）、`:3684/3708/3763`（HoleCapA/B/BackCap）；`PortalCarveDebugGizmo.cs` | `Gameplay/PortalHostBrushCarve.cs`、`PortalHostBoxCarve.cs`、`PortalHostMeshCarve.cs`、`PortalHostWorldCarve.cs`、`PortalCarvePolygonClip.cs` | 部分 | 保留 Source brush 实现；洞形/凹槽/hole-union cap/盲面背盖的结果须一致 |
| J | 武器联动、准星、输入边界 | `WeaponController.cs`、`Crosshair.cs`、`PortalPair.cs`、`PortalTransformMath.cs`、`SurfCharacter.IsWheelUp` | `Weapons/PortalWeaponCrosshair.cs`、`LaserBeamTrace.cs`、`MagnetWeapon.cs`；`Apps/Player/Win32Host.cs`、`PlayerWindow.cs` | 部分 | 宿主输入已按 Unity 修（禁 `CS_DBLCLKS`、滚轮=跳跃、系统键放行、失焦清输入），见 `AGENTS.md`、`Workstreams/FIXES.md` |

## 2. 当前待定点修的可见问题（用户逐条点名）

1. **重叠颜色不对** → 入口 D 已接通 Unity `GetOverlapMaterialColor` 取色链（2026-12-27 20:23 重发 `LuoPlayer.exe`，两关 `--render-check` 通过，待用户肉眼确认）。
2. **穿过去闪一下** → 入口 G（穿越帧 `ApplyMainCameraPortalPose` / NearPlaneCap / viewmodel delta）。
3. 用户明确还有更多现象未列；列齐后按本表逐条定点修，禁止零散发看不见的碰撞数值改动。

## 3. 相关文档

- 任务与范围：`MASTER_PLAN.md` §T-M14、`Workstreams/TASKS.md`（`procmesh@22:45 T-M14` 仍 `[~]`）
- 修复记录与验证口径：`Workstreams/FIXES.md`
- Unity 专题文档：`D:\Unity\LUO\Docs\WEAPONS.md`（传送门子系统）、`RENDERING_AND_AUDIO.md`、`CUSTOM_ENGINE_PORT_CHECKLIST.md`
- 硬规则：`AGENTS.md`（契约层审查、Win32 输入对齐、省 token）
