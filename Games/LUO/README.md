# LUO 游戏（`Games/LUO`）

LuoEngine 的桌面游戏内容与玩法模块（.NET 8，目标框架 `net8.0`）。原 Unity 工程 `D:\Unity\LUO` 只作为只读导出/核对来源，运行时不需要 Unity。

## 关卡

`LUO.luoproject` 定义入口、128 Hz tick 与关卡路径：

| 关卡 ID | 文件 | 说明 |
| --- | --- | --- |
| `luo.main-menu` | `Levels/MainMenu.json` | 主菜单（入口） |
| `luo.first-level` | `Levels/FirstLevel.json` | 第一关，正式游戏内容 |
| `luo.portal-lab` | `Levels/PortalLab.json` | 传送门实验场（固定门对 + 观察角色） |
| `test.coordinate.start` / `.checkpoint` / `.finish` | `Levels/Test_A/B/C.json` | 早期导出的回归测试关 |

`PortalLab.luoproject` 是实验场/测试关的独立工程；`Test1.luoproject` 依赖本地 `Diagnostics` 媒体，仅开发诊断用，不随预览包分发。

## 操作

- WASD / 方向键移动，鼠标控制视角
- Space 跳跃，Ctrl 或 C 蹲下，Shift 加速
- Esc 暂停 / 返回上级菜单；菜单内用方向键、Tab、Enter 或鼠标操作；滚轮滚动菜单与列表
- **第一关 / 传送门实验室**：**Tab** 打开武器环菜单（鼠标移入选扇区，**左键**确认）；默认 **传送枪** — **左键蓝门 / 右键橙门**（两面都放后才能互穿）；**1/2/3** 仍可直接切枪
- 灵敏度、按键绑定、音量、显示等可在游戏内设置中调整或重置

## 模块入口与当前实现

- `LuoGameModule.cs`：游戏模块入口（`IGameModule`）；`Model.cs` 为存档/设置数据模型。
- `Movement/SourcePlayer.cs`：角色状态机与运动规则（128 Hz 固定步）。
- `Movement/SourceBrushWorld.cs`：静态 / 动态 / 运动学 / 不规则物体统一走 Source brush 碰撞与查询（实现 `IHullQuery`，供玩家、传送门、喷漆、传感器/水体使用）；Jolt 只负责动态刚体求解，动态网格由原生 `LuoPhysicsAddMeshEx` 接入。
- `Movement/MeshShellRecovery.cs`：静态 Mesh shell 位姿直接从 `SceneObject` 读取，不查 Jolt。
- `Gameplay/PortalNetwork.cs`、`PortalSpace.cs`、`PortalViews.cs`：固定门对的穿越、开口/远端碰撞与递归视图。
- `Gameplay/` 其余：跑图计时（`RunClock`）、检查点与存档、回放、跳跃统计（`JumpStatistics`）、涂鸦（`PaintTool`）、HUD、设置/按键、目录浏览器与图鉴（`Atlas`）、竞速（`RaceSession`）等。
- `Content/`：`catalog.json`、第一关程序化烘焙贴图、SDF 字体与完整 Noto Sans CJK 字体原件（仓库保留完整原件；预览包内为 GB2312 + 游戏用字的子集，见 `MASTER_PLAN.md` §5）。

## 音频

`Audio/` 三个 WAV：`ui.wav`（菜单/界面）、`notification.wav`（检查点/通知）、`landing.wav`（跳跃落地）。音量按 UI 与效果两条总线在设置中控制。

## 导出与审计脚本

`Tools/` 下为只读导出/审计 Python 脚本（需要原参考工程 `D:\Unity\LUO`）：

```powershell
python -B Games\LUO\Tools\export_first_level.py --unity-root D:\Unity\LUO --check
python -B Games\LUO\Tools\audit_menu.py --unity-root D:\Unity\LUO --check
```

其余脚本（`export_unity.py`、`export_atlas.py`、`export_test1.py`、`audit_*.py` 等）用途见文件名。旧的根目录 `Build.ps1`、`Publish.ps1`、`Tests/` 已删除；桌面预览打包见 `MASTER_PLAN.md` §5。

## 已知差异与未实现（现状）

- 传送门：任意角度门对与玩家放门（PortalGun）、玩家穿越（含 Unity `ShouldForcePortalCrouch` 强制蹲伏）、动态刚体跨门（`PortalObjectTransport`，位姿/线速度变换 + 最小出口速度 + 出口穿透恢复）已对齐 Unity `Portal.cs` / `PortalableObject.cs` 核心语义；与 Unity 仍差：跨门物体远端碰撞预演（ObjectSpaceCollision）、门内物体视觉克隆、远端平台携带与跨门克隆。
- 武器（第一关 / PortalLab）：Tab **RingMenu**（800 设计画布）、**PortalGun**（32×56 HU、`FixOverhangs`/交叠/地板吸附、**静态 Box 墙 Source brush 框雕孔**〔`PortalHostBrushCarve` / Unity `RebuildCarvedWall` 常数〕+ 门网格忽略）、**MagnetGun**（`role=magnet` 或动态刚体 + Gilbert + 枪口粒子）、**LaserGun**（≤500 段、全部门对、开口射线、反射/接收器标签 + 加法粒子光束）。与 Unity 仍差：Mesh 墙雕孔、预制 VFX、`LineRenderer` 网格。
- 菜单 / HUD 的屏幕内布局与鼠标直接操作部分仍由宿主侧栏回退；与 Unity 原版的逐像素画面对照尚未完成。
- 导出器只覆盖当前已导出场景；更多嵌套 Prefab、场景脚本、完整输入重绑定未迁移。

范围以 `MASTER_PLAN.md` 为准；本文件只描述关卡、操作、目录与已知差异，不定义里程碑范围。
