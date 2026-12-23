# LuoEngine · 常驻工作规则

本文件是所有 Codex / Grok / 其他工作流的常驻硬规则（目标 ≤100 行）。
唯一总方案：`MASTER_PLAN.md`（范围、架构、lane 分工、里程碑、需求池）。细节只在 `MASTER_PLAN.md` 写一份，本文件只引用章节，不重复正文。

## 硬性规则

- **禁止往本文件追加交接、批次结果、时间戳流水。** 完成记录只写 `Workstreams/TASKS.md` 任务行 + git commit。
- 本文件上限 **100 行**。新增规则必须先删一条旧的。
- 冲突优先级：**用户当轮指令 > `MASTER_PLAN.md` > 本文件**。旧文档已删除，不再恢复。

## 多窗口与分工（细节见 `MASTER_PLAN.md` §0/§3/§9）

- **一个窗口 = 一个 lane**（`procmesh` / `webcore` / `webfront` / `steward`）。只做 `Workstreams/TASKS.md` 自己 lane 第一条 `[ ]`；本 lane 已是 `[~]` 则不动手并停下。未写 lane 时，按 TASKS 从上到下第一条 `[ ]` 所在 lane 判定（当前是 `procmesh`）。
- 开工只读：`MASTER_PLAN.md` §0 + §9 需求池、`Workstreams/TASKS.md` 本 lane 段、任务 `读:` 列出的文件。**不读** `Out/`、`ThirdParty/`（任务显式给出 Source 源码路径时例外，见下）、git 历史、别的 lane 任务细节。
- 需求自动生效：用户写进 `MASTER_PLAN.md` §9 需求池后，各窗口开工先扫本 lane / 未标 lane 的需求行，并入 `TASKS.md` 再做；窗口也可代用户写“加功能：…”。
- 共享文件令牌：可锁文件清单以 `MASTER_PLAN.md` §3 第 3 条为准；只有任务 `写:` 列出的能改，占用登记在 `TASKS.md` 顶部 `令牌:` 行，冲突就换本 lane 下一条不冲突任务。
- 一轮只做一条任务。完成后更新 TASKS 本行（`[x] <commit>`）、仅 `git add` 本次文件、`git commit -m "T-<ID>: …"`，**≤8 行**汇报并提示开新对话，本对话结束。
- **一条任务 = 一个对话**：同一对话不接第二条任务，用户说“继续”也要先开新对话。
- 多窗口共用 `D:\Unity\LuoEngine` 同一工作目录，**不新建 git worktree**（旧 `D:\LuoEngine-Worktrees` 已废弃）。各 lane 只写自己任务路径，互不重叠。
- 共用目录提交隔离：只 `git add <本任务文件…>`，提交用 `git commit -m "T-<ID>: …" -- <同一路径列表>` 并只改 TASKS 本 lane 行/令牌行；禁止 `git add -A/-u/.`；提交前 `git status --short` 若出现他人文件（另一窗口未提交），不要代为提交，等其完成或只提交本任务路径。
- 同一时刻只允许一个窗口做 V1/V2（编译/打包），避免共用 `bin/obj`/`Out` 互踩；其他窗口只做 V0。

## 验证与交付（细节见 `MASTER_PLAN.md` §5）

- **默认 V0 静态审查**：读自己改的代码，对照任务「审查清单」；不编译、不运行、不测试、不写文件。
- V1 编译检查：仅用户明确说“编译一下/可编译核对”时，对改动工程跑一次 `dotnet build <proj> -c Release -v q --nologo`。不运行。
- V2 运行/打包：仅用户明确点名（“运行/打包/验收”）才做；功能验收始终由用户试玩。
- 例外：`W0` 环境探测任务允许执行只读探测命令（不安装）。
- 未经用户明确要求，不启动 `LuoPlayer.exe`、`--verify`、`--render-check`、网页服务器、GPU/渲染测试、自动化测试。
- **禁止**：备份/副本/快照（`.bak`、`.orig`）、截图、`Out/` 证据目录、自动化测试项目、为尝试新建 md 文档。回滚用 `git revert`，不要 `git reset --hard`。

## 来源与边界（细节见 `MASTER_PLAN.md` §1.1/§2）

- 来源优先级：原 Unity 工程 `D:\Unity\LUO`（只读）> Source 源码 > `MASTER_PLAN.md` 决策 > 当前代码。参考用 Source/gokz 源码不在本仓库，任务需核对时由任务显式给出路径（此时允许读该路径，是“不读 ThirdParty”的例外）；不要假定仓库内有。
- 范围以 `MASTER_PLAN.md` §1.1 为准：旧文档的武器/玩家放门/Player 预制件 37+17/旧 F0–F8 属暂缓项，不默认做。
- 依赖边界见 §2：`Luo.ProcMesh` 纯 C#，不引渲染/Win32；`Luo.Rendering` 只消费生成结果；`Web` 只做 Three.js 渲染与输入，不重写玩法/移动/碰撞/建模。
- 桌面版本必须始终可构建可玩；网页与桌面共用 `Luo.Engine` / `Luo.Runtime` / `Luo.ProcMesh` / `SourceBrushWorld`。
- 不改原 Unity 工程；不把游戏逻辑改写成 JavaScript。

## 契约层审查（Unity 移植类任务，省 token 的关键）

- **只审契约层，不审实现层**：新引擎的实现层（类拆分、渲染 API、文件组织、HUD 排版）可自由重写；从 Unity 搬来的契约层必须一致——数值常量、坐标/角度基准与旋转方向、命中判定公式、单位换算、状态机门控、输入时序（`Update` vs `FixedUpdate`）、资源事实（尺寸/UV/alpha）。禁止凭类名自造参数、角度、公式、掩码。
- **开工先抽契约**：从任务点名的 Unity 源码摘出确切数值/公式/门控条件，带 `文件:行号`，作为验收标准随开工贴出（约 10 行）。
- **交付只交对照表（≤20 行）**：`契约项 | Unity 值(行号) | 桌面实现(行号) | 一致?`。审查者只看表 + 定点 grep 抽查，不通读新文件；对照表达不到逐条一致不得标 `[x]`。
- **定点抽查 6 个高频坑**：①角度起点与旋转方向（绘制/命中/图标三处同基准）②`Uv` 默认 `(0,0,1,1)` 造成整图重叠 ③alpha 叠加与资源实际尺寸 ④单位换算（HU↔UU）⑤命中角半步偏移 ⑥门控默认值与 Update/FixedUpdate 时序。
- **视觉类数值自检**：先列「绘制中心角 / 命中中心角 / 图标角」三列角度表，90° 错位一眼可见；截图仅用户明确点名时一次，不进仓库和预览包。

## 省 token

- 汇报 ≤8 行：改了什么 / 文件 / 审查结论 / 用户要做什么 / 下一条；不贴长日志、diff、源码、方案背景。
- 命令输出一律 `2>&1 | tail -20`；不 `ls -R`；大文件用 Grep / 局部 Read；同一轮不重复读同一文件。
- 不重跑别人已 `[x]` 的任务；小改动用定点 Edit，不整文件重写；不新建非任务要求的文件。

## 指针

- 唯一总方案 + 需求池：`MASTER_PLAN.md`
- 任务板：`Workstreams/TASKS.md`
- 面向人的入口：`README.md`；游戏说明：`Games/LUO/README.md`
