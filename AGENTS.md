# LuoEngine · 常驻工作规则

本文件是所有 Codex / Grok / 其他工作流的常驻硬规则（目标 ≤100 行）。
唯一总方案：`MASTER_PLAN.md`（范围、架构、lane 分工、里程碑、需求池）。细节只在 `MASTER_PLAN.md` 写一份，本文件只引用章节，不重复正文。

## 硬性规则

- **禁止往本文件追加交接、批次结果、时间戳流水。** 完成记录只写 `Workstreams/TASKS.md` 任务行 + git commit。
- 本文件上限 **100 行**。超限时先合并重复条目或把细节下沉到 `MASTER_PLAN.md`；**禁止为腾行数删除仍有效的规则**，仅可删除已明确过时或被新规则覆盖的条目。
- 冲突优先级：**用户当轮指令 > `MASTER_PLAN.md` §9 需求池 > `MASTER_PLAN.md` 其余 > 本文件**（用户点名移植/武器时，覆盖 §1.1「武器暂缓」默认不做）。

## 多窗口与分工（细节见 `MASTER_PLAN.md` §0/§3/§9）

- **一个窗口 = 一个 lane**。只做 `Workstreams/TASKS.md` 本 lane 第一条 `[ ]`；已是 `[~]` 则停下。
- 开工只读：§0 + §9、`TASKS.md` 本 lane、任务 `读:`，以及下节 Unity/Source 权威入口的对应专题文档与源码。**不读**本仓库 `ThirdParty/`（Jolt）、git 历史、他 lane 细节；`Out/` 仅允许**写入**任务指定的预览包同步产物，不做探索/证据。
- 共享文件令牌见 §3；一轮一条任务；`[x]` + 隔离 commit；**一条任务 = 一个对话**。
- 同一时刻只允许一个窗口做 V1/V2 编译/打包，避免互踩 `bin/obj`。

## 验证与交付（细节见 `MASTER_PLAN.md` §5）

- **V0（默认）**：静态审查 + 任务「审查清单」；Unity 移植类见下「契约层」对照表。
- **V1**：`dotnet build` 改动工程 `-c Release -v q --nologo`。**Unity 移植类任务交付必须 V1**，不要求用户在场编译。
- **V2**：仅用户点名或任务写「运行/打包/离席 capture」；**不**代用户声明「体验验收通过」。
- **离席可独立完成（默认）**：V1 后把 `LUO.Game.dll` 等（及本次 `Content/` 资源）**复制到固定安装根 `D:\Unity\LuoEngine\EXE\`**（与 `LuoPlayer.exe` 同目录），汇报 **commit + dll 时间戳 + 安装路径**；**禁止**把「请用户手动拷 dll」作为交付步骤。
- 未经点名不启动试玩；**例外**：任务/用户写「离席验收」时可跑 `LuoPlayer.exe --render-check`/`--capture` 一次，不写 `Out/` 证据目录、不入库截图。
- **禁止**：`.bak` 快照、自动化测试项目、为尝试新建 md；回滚用 `git revert`。

## 来源与边界（细节见 `MASTER_PLAN.md` §1.1/§2）

- Unity 来源工程路径按环境映射：家用 `D:\Unity\LUO`，公司 `E:\Ridah\Unity\Projects\LUO`；下文 `D:\Unity\LUO` 均按当前机器映射解析。来源优先级：Unity（只读）> Source > `MASTER_PLAN.md` > 当前代码。不改 Unity 工程；游戏逻辑不写 JS。
- 依赖边界见 §2；桌面与 Web 共用 `Luo.Engine` / `Luo.Runtime` / `Luo.ProcMesh` / `SourceBrushWorld`。

## Unity / Source 权威入口（只读，移植必读）

- **专题文档**：入口 `D:\Unity\LUO\Docs\README.md`（16 篇 4657 行）。武器/门/激光/磁力→`WEAPONS.md`；运动→`MOVEMENT.md`；玩家功能→`PLAYER_FEATURES.md`；UI/菜单→`UI_AND_SETTINGS.md`；渲染/音频→`RENDERING_AND_AUDIO.md`；场景事件→`GAMEPLAY_AND_EVENTS.md`；控制台→`CONSOLE.md`；移植蓝图→`CUSTOM_ENGINE_PORT_CHECKLIST.md`（436 行）。第一版范围总结：`D:\Unity\第一版总结_20261221\FIRST_VERSION_SUMMARY_20261221.md`。
- **Unity 源码**：`D:\Unity\LUO\Assets\Ridah\`（`RidahWeapons`、`RidahPlayer`、`RidahUI`）；`.prefab` 序列化字段与 `Image.fillAmount` 常是契约真相所在，别只看 `.cs`。
- **Source 引擎源码**：`D:\Unity\LUO\ThirdParty\cstrike15_src-master`（`engine/cmodel.cpp` 的 `CM_ClipBoxToBrush`/`CM_TestBoxInBrush` 等为碰撞权威）、`D:\Unity\LUO\ThirdParty\gokz-master`。这是 Unity 工程的参考快照，**允许只读核对**，与上条「不读本仓库 `ThirdParty/`（Jolt）」不是同一目录。
- **查询工具**：`luo_project` MCP（`D:\Unity\LUO\Tools\LUOProjectMCP\server.py`：`search_code`/`trace_symbol`/`find_asset_references`/`read_source`/`find_feature`）；Unity CLI（`unity command "script run" --project-path "D:\Unity\LUO" --file ... --entry ... --json`、`script recompile_status`、`build get_settings`，详见 `Docs/INTEGRATIONS.md`）。均为只读核对用途，不改 Unity 工程。
- **硬规则**：移植类任务开工必读对应专题文档 + 点名源码，再贴契约表草稿；禁止凭类名自造常量、角度、公式、掩码。

## 契约层审查（Unity 移植类）

- **契约 vs 实现**：数值、角度基准（**屏上为 0°、顺时针为正**）、命中公式、HU↔UU、门控、输入时序、资源尺寸/UV/alpha 必须对齐 Unity；实现层（文件拆分、用楔形 mesh 代替 `Radial360`）可重写。
- **读序**：①任务 Unity `读:` → ②桌面同类（UI→`MenuArtwork`/`DesignSize`+`FitStage`；门→`SpatialPortal`；输入→`InputState`）→ ③若已有 stub：**替换/删旧逻辑**，禁止只在 stub 上叠补丁。
- **UI 坐标契约**：指针须在 **design 空间**算命中（先 `FitStage` 再角度）；`ScreenSprite` 带 `DesignSize` 与菜单同型；禁止全屏归一化坐标直接当真画布。
- **开工贴契约表草稿**（~10 行，Unity `文件:行号`）；**交付对照表**（≤20 行）：`契约项 | Unity | 桌面 | 一致?(是/部分/否)`；「部分/否」须注明有意简化或阻塞，不得用 stub 冒充。
- **Agent 契约验收 ≠ 用户试玩**：表上契约过即可交差；像素/手感仍用户可选试玩。
- **高频坑（grep 抽查）**：①绘制/命中/图标同角 ②`Uv` 整图叠 AABB ③alpha×资源真实尺寸 ④HU ⑤`SignedAngle-step/2` ⑥`lockShoot` 等同名**极性** ⑦点击当帧重算命中（非仅 hover）⑧指针 design 变换。
- **角度自检表**：每段 i 列「命中中心 / 弧起止 / 图标」三列，单位一致。

## 自研宿主层输入对齐（Win32，Unity 权威）
- `Apps/Player/Win32Host.cs` / `RawInputMouseCapture.cs` / `PlayerWindow.cs` 替代 Unity 窗口层；**窗口类样式、系统消息、按键名、输入边沿必须与 Unity 运行时的游戏可见语义逐项对齐**，禁止凭常量直觉自造。
- `CS_*` 必须写命名常量并核值：`CS_HREDRAW=0x0001`、`CS_VREDRAW=0x0002`、`CS_DBLCLKS=0x0008`。**禁止 `CS_DBLCLKS`**（指针锁定时连点被合并成 `WM_LBUTTONDBLCLK` 吞掉，曾导致传送门连点卡顿），并须兜底 `*BUTTONDBLCLK` 按按下处理。
- 宿主产出与游戏层消费的 `InputState.Pressed` 键名必须一一对应（历史坑：宿主 `WheelUp` vs 游戏层 `MouseWheelUp` 不一致）；改任一侧须全局 grep 校验。
- **滚轮 = 跳跃**（Unity `SurfCharacter.IsWheelUp` / `playerInput.actions["Jump"]`），只由 `SourcePlayer` / `PlayerHud` 消费；**禁止**绑定切武器或任何武器切换（历史错误：`WeaponLoadout` 用滚轮 `CycleNext`）。武器切换仅走 Tab 环菜单与数字键。
- `WM_SYSKEY*` 中 `VK_F4`/`VK_MENU` 交 `DefWindowProcW`（保留 Alt+F4）；失焦/切菜单清空未消费 `pressed` 与 `mouseLook`，避免旧输入在回焦时触发。
- 宿主层修复必须重发 NativeAOT `LuoPlayer.exe` 并跑 `--render-check`；连点/失焦/滚轮/系统键等手感问题以 Unity 源码为准，不得仅凭日志推断语义。

## 验收闸门与产物硬约束（细节见 `MASTER_PLAN.md` §14）

- **完成不许自报**：只认 `Workstreams/PORTAL_PARITY_AUDIT.md` §1–§7 逐行 `[x] + 证据`；仍有 `[ ]` 时禁止写「已对齐 / 完成 / 通过」，违者按未完成返工。
- **批次粒度**：「继续对齐」这类开放指令无效；每轮只关闭清单中 2–3 条指定项并附运行证据，未过闸门不收尾。
- **C 盘禁写项目产物**：`TEMP`/`TMP` 指向 `D:\Unity\LuoEngine\Out\tmp`，抓图落 `D:\Unity\LuoEngine\Out\captures`；禁止在 C 盘生成 capture / 备份 / 临时脚本（Codex 自身 `~/.codex` 状态库除外）。
- **最小安装包**：预览目录只允许 `MASTER_PLAN.md` §14 白名单；同步后跑 `powershell -File Tools/VerifyGates.ps1 -All`，退出码非 0 即判同步失败。
- **禁垃圾**：禁止 `.bak`/`.tmp`/`.pdb`/日志/临时文档入库或进预览包；Git stash 不得长期挂账；存量 C 盘文件只报告、不擅自删除。

## 省 token

- 汇报 ≤8 行：改动 / 文件 / 契约表结论 / 预览同步路径 / **待试玩（可选）** / 下一条。
- 命令 `2>&1 | tail -20`；不大段贴 diff/源码。

## 指针

- 总方案 + 需求池：`MASTER_PLAN.md` · 任务：`Workstreams/TASKS.md` · 说明：`Games/LUO/README.md`
