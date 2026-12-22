# LuoEngine · 常驻工作规则

本文件是所有 Codex 工作流的**常驻指令**。保持精简。

## 硬性规则（不可追加历史）

- **禁止往本文件追加交接记录、批次结果、时间戳流水。** 本文件只放规则，不放事件。任何"我们做了什么"的记录一律写入 `Workstreams/COORDINATION.md`。
- 本文件目标上限 **100 行**。新增规则必须先删掉一条过时规则，保持总量不增长。若规则需要详细展开，另建专题文件并在此只留一行链接。
- 规则冲突时以 `Workstreams/DECISIONS.md` 的最新决策为准；决策文件同样只记结论，不记过程。

## 责任边界

- 集成：物理后端、公共接口、宿主生命周期、构建与发布。共享 ABI/宿主文件只由集成合并。
- 渲染：原生图形、HLSL、材质、GPU 画面证据。
- 游戏：LUO 场景、UI、输入、设置、玩法的数据与行为。

## 来源优先级

原 Unity 项目 > Source 源码 > 已冻结决策文档 > 当前 LuoEngine 代码。冲突时回到来源核对，不猜默认值，不用聊天上下文覆盖文档。

## 每轮读什么（省 token）

- 只读：本文件、`Workstreams/DECISIONS.md`、`Workstreams/COORDINATION.md` 顶部的"当前状态"段与末尾 20 条。
- `COORDINATION.md` 历史段与各 `*-Batches.md` **按需检索，不通读全文**。
- 开工前读 `Workstreams/FIRST_VERSION_SCOPE.md` 的 F0–F4 门槛，不自行定义完成标准。

## 证据分级（防垃圾文件）

默认 **L1**。不要"以防万一"给每个尝试都上全套证据。

| 级别 | 场景 | 允许产出 |
| --- | --- | --- |
| L0 探索 | 探针、只读核对、失败的尝试 | 一行结论 + 命令退出码。**不建批次目录、不复制源码、不截图**。 |
| L1 增量 | 局部改动、单一功能、回归测试 | 任务号 + 改动文件 + 构建/测试退出码 + 已知差异。不建源码快照。 |
| L2 签收 | 发布、全量构建、GPU 回读、首版门 | 完整 D28 九字段 + 源码冻结 + SHA-256 + 截图/回读 + 下一责任方。 |

约束：
- 新证据优先写入**已有的** `Evidence/` 目录，不要为每次尝试新建 `Out/批次名-时间戳/`。
- 截图只保留能证明验收项的最终帧；中间帧不落盘。
- 写文件前先问："这条信息在 COORDINATION 里记一行够不够？"——够就不要单独建文件。

## 防重复工作（硬规则）

- **动手前先查 `git status --short`**，确认没有他人未提交改动，避免覆盖与回滚。
- **禁止重复构建**：同一源码哈希下已跑过的测试，引用 `COORDINATION.md` 的结论即可，不重跑。
- **禁止复制源码快照**：中间批次只记 `git rev-parse HEAD` 短哈希 + 改动文件；只有发布包保留物理源码快照。
- **局部改动只跑局部测试**：改渲染只测渲染、改游戏只测游戏；全量 `Build.ps1 -RunGpuTests -RequireGame -RequireRenderer` 只允许发布/签收时跑，只由集成执行。
- **三方不同时写共享文件**：写 `luo_api.h` / `RendererBridge.cs` 等共享文件前，先看 `COORDINATION.md` 顶部的令牌持有者；不是自己就等。
- 详细优化清单见 `Workstreams/CODEX-EFFICIENCY-MORE.md`。

## 交接与停止

- 交接写入 `COORDINATION.md` 末尾，追加前先读末尾 20 条，不修改其他工作流的记录。
- `COORDINATION.md` 设硬上限 **30 KB**：超过时把最旧章节移入 `COORDINATION-ARCHIVE-YYYYMM.md`，顶部只留最近 20 条 + 归档链接。归档动作由各工作流在追加时顺手执行。
- 失败两次或跨模块结论不一致：停下登记；不静默重试、不扩大范围、不把受限项改写成已通过。
- 首版门未满足时不做 D29–D31 扩展。完成后停下来交给用户，不继续扩展非首版功能。

## 详细规则指针

- 决策：`Workstreams/DECISIONS.md`
- 首版门槛：`Workstreams/FIRST_VERSION_SCOPE.md`
- 效率方案：`Workstreams/CODEX-EFFICIENCY-OPTIMIZATION.md`
- 完整原始决策：`FINAL_ENGINE_PLAN.md` D17–D32
