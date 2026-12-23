# LuoEngine · 常驻工作规则

本文件是所有 Codex / Grok / 其他工作流的常驻指令。保持精简（≤100 行）。
总方案（最高优先级）：`MASTER_PLAN.md`。本文件只放硬规则，细节一律指向它，不在此复述。

## 硬性规则（不可追加历史）

- **禁止往本文件追加交接、批次结果、时间戳流水。** 记录只进 `Workstreams/PROGRESS.md`（每任务 ≤1 行）。
- 本文件目标上限 **100 行**。新增规则必须先删一条旧的。
- 冲突优先级：**用户当轮指令 > `MASTER_PLAN.md` > 本文件 > 旧文档**。`Workstreams/COORDINATION.md`、`FINAL_ENGINE_PLAN.md`、`*-Batches.md` 只作历史参考，**默认不读**。

## 多窗口与分工（开工必看）

- **一个窗口 = 一个 lane**（`procmesh` / `webcore` / `webfront` / `steward`）。只做 `Workstreams/TASKS.md` 里自己 lane 第一条 `[ ]`；本 lane 已有 `[~]` 说明别的窗口在做：不动手，直接说明后停下。
- 开工只读：`MASTER_PLAN.md` 第 0 节（别通读全文）、`Workstreams/TASKS.md` 本 lane 段、任务 `读:` 列出的 ≤5 个文件。不读 `Out/`、`ThirdParty/`、历史日志、`COORDINATION.md`。
- 共享文件（`Contracts.cs`、`GameSession.cs`、`LuoGameModule.cs`、`Build.ps1` 等）按 TASKS 顶部令牌：只有任务 `写:` 列出的能改；令牌被别人占用就换本 lane 下一条不冲突任务。
- 一轮只做一条任务。完成后更新 TASKS 本行（`[x] <commit>`）、`PROGRESS.md` 追加一行、`git add` 仅本次文件、`git commit -m "T-<ID>: …"`，用 **≤8 行**汇报并提示“下一条请开新对话”，**本对话到此结束**。
- **一条任务 = 一个对话**：同一对话不接第二条任务，用户说“继续”也要先开新对话再粘贴开场白。理由：新对话只需读 AGENTS + §0 + 本 lane（约 100 行），长对话每轮重发全部历史。
- 用户说“加功能：…”或直接写 `Workstreams/REQUESTS.md`：窗口代写成该文件规定的一行格式并并入本 lane 队列（或留给 steward）。

## 验证与交付（覆盖旧证据分级 L0/L1/L2）

- **默认 V0 静态审查**：读自己改的代码，对照任务「审查清单」；不编译、不运行、不测试。
- V1 编译检查：仅用户明确说“编译一下/可编译核对”时，对改动工程跑一次 `dotnet build <proj> -c Release -v q --nologo 2>&1 | tail -20`。不运行。
- V2 运行/打包/截图/测试：仅用户明确点名（“运行/打包/验收/跑测试”）才做。
- **功能验收由用户本人试玩**。Agent 不得启动 `LuoPlayer.exe`、`--verify`、`--render-check`、网页服务器、GPU/渲染测试、自动化测试，除非用户明确要求。
- **禁止**：备份/副本/源码快照（`.bak`、`.orig`、`Out/*-stage`）、截图、渲染回读、`Out/` 批次/证据目录、为尝试新建 md 文档。回滚用 `git revert`；不要 `git reset --hard`。
- 不写自动化测试除非用户点名；原方案 T1–T10/W1–W10 已转为任务审查清单 + 用户人工验收。

## 省 token

- 汇报 ≤8 行：改了什么 / 文件 / 审查结论 / 用户要做什么 / 下一条；不贴长日志、diff、源码、方案背景。
- 命令输出一律 `2>&1 | tail -20`；不 `ls -R`，不整读大文件（用 Grep / 局部 Read），同一轮不重复读同一文件。
- 不重跑别人已 `[x]` 的验证，不重复结论；小改动用定点 Edit，不整文件重写；不新建非任务要求的文件。

## 来源与模块边界（保留）

- 来源优先级：原 Unity 工程 `D:\Unity\LUO`（只读）> Source 源码 > 本文档/`MASTER_PLAN.md` 决策 > 当前代码。冲突回来源核对，不猜默认值。
- 依赖边界见 `MASTER_PLAN.md` §2：`Luo.ProcMesh` 纯 C#，不引渲染/Win32；`Luo.Rendering` 只消费生成结果；`Web` 只做 Three.js 渲染与输入，不重写玩法/移动/碰撞/建模。
- 桌面版本必须始终可构建可玩；网页与桌面共用 `Luo.Engine` / `Luo.Runtime` / `Luo.ProcMesh` / `SourceBrushWorld`。
- 不改原 Unity 工程；不把游戏逻辑改写成 JavaScript。

## 指针

- 总方案（架构 / 轨道 M 程序化建模 / 轨道 W 网页 / 验收门）：`MASTER_PLAN.md`
- 任务板：`Workstreams/TASKS.md` · 需求：`Workstreams/REQUESTS.md` · 进度：`Workstreams/PROGRESS.md`
- 细节源：`PROC_MESH_PLAN.md`、`THREEJS_WEB_PLAN.md`（已并入总方案，按需局部查）
