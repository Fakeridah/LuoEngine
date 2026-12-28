# 修复记录（FIXES）

> 用途：记录由实机反馈驱动的缺陷修复、根因与复现/验证步骤（按日期倒序，最新在上）。
> 可复用的硬规则同步固化到 `AGENTS.md`；任务完成记录仍写 `Workstreams/TASKS.md` + git commit。

---

## 2026-12-25 传送门连点卡顿 / 宿主输入对齐 / 武器粒子重写 / 粒子批清理

基线：`aec403f`（本次改动在工作区，尚未提交）。

### 1. 结论速览

| 问题（用户可见） | 根因 | 修复 | 验证 |
| --- | --- | --- | --- |
| 连点传送枪卡顿、点击次数 ≠ 传送门重新生成次数 | 窗口类样式 `0x00000008` 实际是 `CS_DBLCLKS`，指针锁定时连点被 Windows 合并成 `WM_LBUTTONDBLCLK`，宿主只处理 `*BUTTONDOWN`，第二次点击被吞 | 窗口样式改为 `CS_HREDRAW \| CS_VREDRAW`；`*BUTTONDBLCLK` 兜底按按下处理 | 用户实测通过；连点每次都有门生成 |
| 滚轮能切武器（Unity 没有） | `WeaponLoadout` 里残留 `CycleNext()`；宿主发 `WheelUp` 而旧代码等 `MouseWheelUp` | 删除滚轮切枪；滚轮只做跳跃（Unity `SurfCharacter.IsWheelUp`） | 编译通过；源码核对 |
| Alt+F4 关不掉窗口 | `WM_SYSKEYDOWN/UP` 一律 `return 0` 吞掉系统键 | `VK_F4` / `VK_MENU` 交 `DefWindowProcW`；Win 键抬起对称放行 | 编译通过 |
| 失焦回来误触发旧输入 | 失焦分支未清 `pressed` / `mouseLook` | 失焦时清空二者 | 编译通过 |
| 激光/磁力枪卡顿、特效是点阵和满地贴花 | 旧实现（Grok）`WeaponBeamVfx` 沿光束每 0.1m 一个方块、`LaserBeamDraw` 沿光束每 0.2m 一个 decal（250m ≈ 1250 个，每个都是一次全屏 decal pass） | 删除两文件；按 Unity 参数用 `SceneParticleEmitter` 重写为最简真粒子（`WeaponParticleSystems.cs`） | 离线抓图通过；实机待确认 |
| 粒子不消失 / 越积越多 / 剔除失效 | `ParticleBatches` 每帧只追加不清空，历史批次永久重复提交（`SceneRenderFeatures.Clear()` 只在诊断模块调用） | `LuoGameModule.Update` 开头 `context.Rendering.Main.ParticleBatches.Clear()` | 离线通过；实机待确认 |

### 2. 改动清单

| 文件 | 改动 |
| --- | --- |
| `Apps/Player/Win32Host.cs` | 窗口样式 `CS_HREDRAW \| CS_VREDRAW`（删 `CS_DBLCLKS`）；新增 `WmLButtonDblClk/WmRButtonDblClk/WmMButtonDblClk`，与 `*BUTTONDOWN` 同分支处理；`WM_SYSKEYDOWN` 对 `VK_F4(0x73)`/`VK_MENU` 走 `DefWindowProcW`；`WM_SYSKEYUP` 放行 Win 键与 `VK_MENU` |
| `Apps/Player/PlayerWindow.cs` | 失焦分支清空 `pressed` 和 `mouseLook` |
| `Games/LUO/Weapons/WeaponLoadout.cs` | 删除滚轮 `CycleNext()`；构造时创建 `WeaponParticleSystems Particles` 并注入磁力/激光枪；`Select` 切枪时 `Particles.ClearLaser()` + `SetMuzzle(false)`；`Update` 非菜单/非控制台时驱动 `Particles.Tick(dt, camera.Rotation, rendering.Main)` |
| `Games/LUO/Weapons/LaserWeapon.cs` | 不再调 `LaserBeamDraw.Emit`，改 `Particles.SetLaser(segments, impacts)`；未开火时 `ClearLaser()` |
| `Games/LUO/Weapons/MagnetWeapon.cs` | 不再调 `WeaponBeamVfx.EmitMagnetMuzzle`，改 `Particles.SetMuzzle(Muzzle(player), active)` / 松手 `SetMuzzle(Vector3.Zero, false)` |
| `Games/LUO/Weapons/WeaponParticleSystems.cs`（新增） | 最简 Unity 契约粒子系统：激光束 8 段世界空间 billboard quad（宽 0.07）+ 末端 marker、撞击 sparks burst、磁力波发射器 |
| `Games/LUO/Content/Vfx/Sparkle.png`、`Shockwave.png`（新增） | 由 Unity `Sparkle.tga` / `shockwave.tif` 转 PNG（468 B / 12.4 KB） |
| `Games/LUO/Weapons/WeaponBeamVfx.cs`、`LaserBeamDraw.cs`（删除） | 删除自造点阵假光束与沿光束 decal 泛滥 |
| `Games/LUO/LuoGameModule.cs` | `Update` 开头清空 `ParticleBatches` |
| `AGENTS.md` | 新增「自研宿主层输入对齐（Win32，Unity 权威）」硬规则章节 |

### 3. 修复步骤

#### 3.1 传送门连点卡顿：`CS_DBLCLKS` 吞掉第二次点击

1. 先做二分：只保留「点击即生成传送门特效」仍卡 → 排除传送门验证链、递归 RT、挖孔、VFX。
2. 计数对照：临时记录左键按下次数（`PlayerWindow.OnMouseDown`）与传送门成功放置次数。用户连点十多次，日志只有 8 次按下；但 8 次点击 → 8 次放置，说明**点击在宿主层就丢了**，不是放置门控/射线问题。
3. 定位：指针锁定时光标钉在窗口中心，Windows 把 500ms 内同位置的第二次按下合并为 `WM_LBUTTONDBLCLK`。检查窗口类注册 `Win32Host.cs` 的 `Style = 0x00000008 | 0x00000002`：注释写的是 `CS_HREDRAW | CS_VREDRAW`，但 `0x0008` 实为 `CS_DBLCLKS`（`CS_HREDRAW=0x0001`、`CS_VREDRAW=0x0002`）。`OnMessage` 只处理 `WM_*BUTTONDOWN`，双击消息被吞。
4. 修复：
   - `Style = 0x00000002 | 0x00000001`（即 `CS_VREDRAW | CS_HREDRAW`，不再带 `CS_DBLCLKS`）。
   - 兜底：`WmLButtonDblClk=0x0203`、`WmRButtonDblClk=0x0206`、`WmMButtonDblClk=0x0209` 与对应 `*BUTTONDOWN` 共用 `MouseDown` 分支。
5. 诊断用的计数日志与「点击即 paint」已全部 `git restore` 移除，只保留上述修复。
6. 用户实测确认：**连点卡顿已消失，点击一次门重新生成一次**。

#### 3.2 Win32 宿主层同类问题审计

按「宿主产出 vs 游戏层消费」逐项对照 Unity 运行时语义：

- **滚轮**：Unity `SurfCharacter.IsWheelUp` 只触发跳跃，不切武器。删掉 `WeaponLoadout.FixedUpdate` 的 `MouseWheelUp → CycleNext()`；武器切换仅 Tab 环菜单 + `D1/D2/D3`。同时记下宿主的 `WheelUp` 与旧代码的 `MouseWheelUp` 键名不一致（历史从未生效）。
- **系统键**：`WM_SYSKEYDOWN` 的 `VK_F4`（`0x73`）与 `VK_MENU` 交 `DefWindowProcW`，恢复 Alt+F4；`WM_SYSKEYUP` 对 Win 键（`0x5B/0x5C/0x5D`）和 `VK_MENU` 对称放行。
- **失焦**：`PlayerWindow.Frame` 失焦分支除 `ReleaseMouse(); accumulator = 0;` 外，补 `pressed.Clear(); mouseLook = Vector2.Zero;`，避免失焦期间输入在回焦时触发。
- 未改但已记录（见 `AGENTS.md` / 第 6 节）：侧键 `WM_XBUTTON*` 未处理、`WM_CHAR` 代理对截断、`RIDEV_INPUTSINK` 后台收 raw input、`DesktopMouseCapture` 受「提高指针精确度」影响。

#### 3.3 武器特效：删除自造假 VFX，改最简真粒子系统

1. 删除 `WeaponBeamVfx.cs`（每 0.1m 一个方块做假激光 + 20 点假枪口）、`LaserBeamDraw.cs`（沿光束每 0.2m 一个 yellow decal；Unity `LaserWeapon.cs` 根本不产生贴花；原生 `DecalPass` 每个贴花一次全屏 pass，是卡顿主因）。
2. 新增 `WeaponParticleSystems.cs`，用引擎自带 `SceneParticleEmitter`（时间演化、寿命、速度、重力、曲线、渐变、burst）按 Unity 参数实现：

| 项 | Unity 契约 | 实现 |
| --- | --- | --- |
| 激光束宽 | `LaserWeapon.cs:255-256` `startWidth=endWidth=.07f` | 每段 8 个连续世界空间 quad（`BeamWidth=0.07f`），camera 空间按投影方向旋转；正对射线时仍有投影长度 |
| 光束颜色 | `Trails.vfx` 青蓝 `{0, 0.68425417, 1}` | `BeamColor = (0, 0.68425417, 1, 0.6)`，Additive |
| 段末 marker | `crossoverVFX` | 段末 `0.18m` quad |
| 撞击火花 | `Sparks.vfx`：burst 10、寿命 0.2~0.5s、重力 -9.81、size 0.01~0.04、橙→白→透明 | `SparkSettings`，贴图 `Content/Vfx/Sparkle.png`，`MaxParticles=64`，冲击点移动/新增才 burst |
| 磁力波 | `MagnetWave.vfx`：rate 20、寿命 0.5s、灰 `0.311→0.217` | `MagnetSettings`，贴图 `Content/Vfx/Shockwave.png`，`MaxParticles=64`；枪口 0.4m 处尺寸取 0.05m（Unity 的 0.5 是世界尺度磁铁用，直接照搬会 additive 全屏过曝） |
| 切枪/松手 | 仅 active 武器收 `FixedUpdateWeapon` | `WeaponLoadout.Select` 立即 `ClearLaser()` + `SetMuzzle(false)`，避免旧武器粒子残留 |

3. 离线验证用临时 `--fire-weapons` 抓图，发现并修掉两个视觉坑后已删除该诊断开关与脚本改动。
4. 贴图来源：`D:\Unity\LUO` 的 `Sparkle.tga` / `shockwave.tif` 转 PNG，放在 `Games/LUO/Content/Vfx/`，**预览目录需同步该目录**（贴图按相对路径加载）。

#### 3.4 粒子批每帧清理（剔除恢复生效）

- 现象：用户反馈「粒子不消失 / 剔除没生效」。
- 根因：`context.Rendering.Main.ParticleBatches` 每帧只 `Add`，从未 `Clear`（`SceneRenderFeatures.Clear()` 仅 `Test1DiagnosticModule` 调用）。历史 batch 一直留在列表里，每帧重复提交，冻结粒子不消失，最终超过 `MaxParticlesPerView`。原生 `ParticleInView`（视锥 + 传送门裁剪面）与 `CullOccludedParticles`（Hi-Z）仍在，未动。
- 修复：`LuoGameModule.Update` 第一行 `context.Rendering.Main.ParticleBatches.Clear();`。

### 4. 验证步骤（本次实际执行）

```bash
# 1) 托管游戏程序集：0 警告 0 错误
dotnet build Games/LUO/LUO.Game.csproj -c Release

# 2) NativeAOT 发布播放器（只更新 DLL 不重发 exe 不会生效）
dotnet publish Apps/Player/LuoPlayer.csproj -c Release -r win-x64 --self-contained true -o Out/vfx-only-publish

# 3) 同步到预览目录（含新增资源 Content/Vfx/*.png）
cp Out/vfx-only-publish/LuoPlayer.exe D:/Unity/LuoEngine/LuoEngine-LUO-Preview-20261224-win-x64/
cp -r Games/LUO/Content/Vfx D:/Unity/LuoEngine/LuoEngine-LUO-Preview-20261224-win-x64/Content/

# 4) 三关回归（每次宿主/渲染改动后都跑）
LuoPlayer.exe --render-check --project Games/LUO/LUO.luoproject --level luo.first-level
LuoPlayer.exe --render-check --project Games/LUO/LUO.luoproject --level luo.portal-lab
```

结果：全部 `0 警告 0 错误`；`luo.first-level` / `luo.portal-lab` `--render-check` 通过。

### 5. 排查方法沉淀

- **先量化输入**：连点问题先对比「点击次数 vs 成功放置次数」；两者相等再查放置链路，不相等查宿主输入（本次点击 8 / 放置 8 却低于用户实际点击，直接指向宿主丢点击）。
- **不要凭常量注释猜**：`0x0008` 被写成 `CS_DBLCLKS` 却注释成 `CS_VREDRAW`；核 Win32 常量要查值不查注释。
- **Win32 宿主是 Unity 运行时窗口层的替代品**：指针锁定、双击合并、失焦、系统键都是 Unity 帮你处理过的语义，自研宿主必须逐项补。
- **Unity 没有的视觉效果不能自造**：光束用 Unity `LineRenderer` 参数，撞击/磁力用 Unity VFX 参数；贴图取 Unity 原件。
- **NativeAOT 产物必须重发 exe**：只拷 DLL 到预览目录不生效。

### 6. 待确认与后续

- 待用户实机确认：武器粒子观感、切枪无残留、粒子消失/剔除正常。
- 尚未提交 git（基线 `aec403f`；工作区另有未跟踪的 `Games/LUO/Tools/package_minimal.py` 与预览目录 `LuoEngine-LUO-Preview-20261224-win-x64/`）。
- 宿主层已知未改边缘项：`WM_XBUTTONDOWN/UP` 侧键未处理；`WM_CHAR` 单 char 截断 UTF-16 代理对；`RIDEV_INPUTSINK` 后台收 raw input；`DesktopMouseCapture` 受系统指针加速影响。
- 粒子为最简 `SceneParticleEmitter` 实现，非 Unity VFX Graph 资源原样复用（光束 = 8 段 quad 近似 `LineRenderer`）。

## 7. 传送门重叠颜色取色链对齐（2026-12-27 20:23）

- 现象：`UnityGunPortalRenderer.GetMainOverlapColor` 按枪门 slot 0 白 / slot 1 黑、关卡门 11 黑 / 12 白写死颜色，未走 Unity 取色链。
- Unity 真源：`PortalApertureRendererFeature.cs:202-205` → `RecursivePortalCamera.cs:482-492,603-617` → `Portal.cs:400-425,647-665`；优先级 `portalColour` → `outlineRenderer.sharedMaterial._OutlineColour` → `Renderer.sharedMaterial._BaseColor`/`_Color`/`_Colour` → `overlapFallbackColor (0, 0.58431375, 1, 1)`，`HasUsableColor = a > 0.01`（白/黑均有效）。选门按 `PlacementSequence` 最大者（相等 tie-break 1）。
- 真源颜色出处：`Player.prefab:11624-11662` + `RecursivePortalPair.prefab:613/745` + `PortalOutline.mat`/`PortalOutline 1.mat`；`PortalDoorPair 1.prefab:168/496-497` + `PortalOutline 2.mat`/`RecursivePortalMask.mat`。
- 修复：
  1. 新增 `Games/LUO/Gameplay/PortalOverlapColor.cs`，逐条实现 `PortalColorSources.GetOverlapMaterialColor` 与 `HasUsableColor`，从 `SceneObject.Properties` 读取 Unity 同名属性。
  2. `PortalNetwork` 注册武器门真源色并从关卡 marker 读取门颜色，提供 `GetOverlapMaterialColor(uint portalId)`。
  3. `UnityGunPortalRenderer.GetMainOverlapColor` 委托 `PortalNetwork`；`PortalViews` 仍按 `latestPlaced` / Unity tie-break 1 选门，去掉硬编码槽位色；`PortalLab.json` 的 Portal 11/12 补 Unity 颜色属性。
- 验证：`dotnet build Games/LUO/LUO.Game.csproj -c Release` 0 警告 0 错误；NativeAOT 发布需带 `LIB` 指向 MSVC + Windows SDK `um/x64`、`ucrt/x64`；重发 `LuoPlayer.exe` 与 `PortalLab.json` 至预览目录；`luo.first-level`、`luo.portal-lab` 两关 `--render-check` 通过。
