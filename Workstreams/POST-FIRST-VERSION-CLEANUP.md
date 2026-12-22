# 第一版签收后总体整理清单

> 状态：待触发  
> 前置条件：三条 worktree 已合并 + F0–F8 已签收 + 最终发布包已生成  
> 目的：把前面所有优化、清理、架构分析一次性收口，防止历史文档和垃圾继续堆积。  
> 本文件不是首版实现任务，不能在 F0–F8 未签收前执行。

---

## 0. 触发条件

只有下面全部满足，才开始本清单：

- [ ] `wt-weapon-portal`、`wt-player-audio`、`wt-render-publish` 三个分支都有提交。
- [ ] 主仓库 `master` 已完成三步 merge，且无未解决冲突。
- [ ] `.\Build.ps1 -RunGpuTests -RequireGame -RequireRenderer` 通过。
- [ ] `Tools\RunReleaseAudit.ps1` 通过。
- [ ] `FIRST_VERSION_STATUS.md` 已更新到最终版本，F0–F8 每项都有证据路径。
- [ ] 最终发布包已生成，正式发布目录未被中途覆盖。
- [ ] 已建立最终 tag，例如 `v1.0.0-first`。

---

## 1. 冻结基线与版本记录

- [ ] 记录最终 commit hash：`git rev-parse HEAD`。
- [ ] 建立不可变 tag：`git tag -a v1.0.0-first -m "LuoEngine first version signed"`。
- [ ] 确认 tag 已写入本地 git 历史。
- [ ] 停止所有 Codex 任务继续向 `COORDINATION.md` 追加内容。
- [ ] 后续所有整理改动都基于 tag 之后的新 commit，不改写首版历史。

---

## 2. 文档整理（收益最大）

当前 `Workstreams/*.md` 共 24 个文件、18,817 行、约 2.03 MB。  
其中 `COORDINATION.md` 一个文件 7,779 行 / 853 KB，约占 42% 字节量。

### 2.1 根目录保留的活跃文件

- [ ] `DECISIONS.md`
- [ ] `FIRST_VERSION_SCOPE.md`
- [ ] `FIRST_VERSION_STATUS.md`
- [ ] `PlayerPrefabInventory.md`
- [ ] `FEATURE-INVENTORY.md`
- [ ] `Original-Project-Reference.md`
- [ ] 仍需要时保留 `POST-FIRST-VERSION-CLEANUP.md`

### 2.2 移到 `Workstreams/archive/` 的历史文件

- [ ] `COORDINATION.md`
- [ ] `00-Integration.md`
- [ ] `01-Rendering.md`
- [ ] `02-Gameplay.md`
- [ ] `03-Rendering-Next.md`
- [ ] `Gameplay-Requests.md`
- [ ] `Rendering-Requests.md`
- [ ] `Gameplay-Batches.md`
- [ ] `Rendering-Batches.md`
- [ ] `Rendering-F5-Evidence.md`
- [ ] `Rendering-F5-R45.md`
- [ ] `Rendering-F5-R46.md`
- [ ] `Rendering-F5-R47.md`
- [ ] `Rendering-Merge-Checklist.md`
- [ ] `UserFeedback-20261222.md`
- [ ] `CODEX-EFFICIENCY-OPTIMIZATION.md`
- [ ] `CODEX-EFFICIENCY-MORE.md`
- [ ] `PARALLEL-RESTART-GUIDE.md`
- [ ] `START-HERE-MERGE.md`

### 2.3 归档目录说明

- [ ] 新建 `Workstreams/archive/README.md`，说明这些文件是历史证据，不是当前执行指令。
- [ ] 活跃文档只通过路径引用归档证据，不复制全文。
- [ ] 归档后不再向这些文件追加新记录。

### 2.4 必须修正的活跃文档

- [ ] `FIRST_VERSION_STATUS.md`：当前还把 r74 写成候选，但已有 r75 preview-published，必须更新为最终签收版本。
- [ ] 压缩 r70/r71/r73/r74 历史状态表，只保留最终结果 + 归档索引。
- [ ] `DECISIONS.md`：把合并阶段新增决策压成一行一条；新增决策不超过 80 行。
- [ ] `AGENTS.md`：移除“首版未签收/合并待做”临时规则，改成签收后维护规则，保持不超过 100 行。
- [ ] 活跃文档中不再出现“武器无法协助”旧措辞；该说法只允许存在于归档文件。

---

## 3. 目录卫生

- [ ] 列出 `Out/` 和 `.git/` 之外的所有 `bin/obj` 目录；当前观测为 48 个。
- [ ] 先用 dry-run 预览删除清单，再删除，不碰源码。
- [ ] 确认 `.gitignore` 仍忽略：
  - `Out/`
  - `**/bin/`
  - `**/obj/`
  - `**/build/`
  - `**/TestResults/`
  - `**/artifacts/`
  - `Tests/**/Evidence/`
  - `Tests/**/Captures/`
  - `Games/LUO/Diagnostics/`
- [ ] 保留最终发布包、r74/r75 关键证据、签收所需截图和日志。
- [ ] 删除不再需要的临时验证副本，但只在 tag 之后做。
- [ ] 新建 `THIRD_PARTY_NOTICES.md`，记录 ThirdParty 来源、版本、许可证、是否修改。

---

## 4. 架构收口

这一节只允许在首版签收后做，任何一步都不能改变功能行为。

- [ ] 审计 `Games/LUO/LUO.Game.csproj -> Luo.Engine.csproj`：若游戏层实际使用了 Runtime / Physics / Audio / Rendering 类型，补正确引用；若没有，保持现状。
- [ ] `Games/LUO/Gameplay` 当前 62 文件 / 5486 行，按职责拆分：武器、传送门、背包、输入、UI、跑图、存档、事件。
- [ ] `Games/LUO/Movement` 当前 5 文件 / 1687 行，保持独立，不并入 Gameplay。
- [ ] `Engine/Managed/Luo.Rendering` 当前 19 文件 / 2860 行，按场景、材质、后处理、传送门视图拆分。
- [ ] 审查 `Luo.Runtime`、`Luo.Physics`、`Luo.Audio` 是否只是转发层；若纯转发且无隔离价值，后续版本再合并，首版签收后第一波不强行合并。
- [ ] 每拆一次目录只做局部构建和局部测试，不反复跑全量 GPU 测试。
- [ ] 每个架构调整单独 commit，便于回滚。

---

## 5. Worktree 与分支收口

- [ ] 确认三条分支已完全合并进 `master`。
- [ ] 确认 tag `v1.0.0-first` 指向合并后的最终 commit。
- [ ] 删除三个 worktree：
  - `D:\LuoEngine-Worktrees\weapon-portal`
  - `D:\LuoEngine-Worktrees\player-audio`
  - `D:\LuoEngine-Worktrees\render-publish`
- [ ] 删除已合并分支：`wt-weapon-portal`、`wt-player-audio`、`wt-render-publish`。
- [ ] 保留 tag 和 commit 历史，不删除 git 记录。
- [ ] 决定是否把三个 `START-HERE.md` 提交进 `Workstreams/archive/`；不提交也可以，因为它们是启动卡片，不是引擎代码。

---

## 6. GitHub 同步

- [ ] 不直接使用 `git push`；当前 `github.com:443` 被网络阻断，已知可用方式是 GitHub REST API。
- [ ] 用 API 同步本地最终 commit / tag 到 `Fakeridah/LuoEngine`。
- [ ] 验证 GitHub head 与本地 `git rev-parse HEAD` 一致。
- [ ] 验证仓库内没有 token、密码、用户私有路径、旧证据垃圾。
- [ ] 如果准备公开仓库，补齐：
  - `LICENSE`
  - `THIRD_PARTY_NOTICES.md`
  - `README.md` 的最终运行说明
  - `CONTRIBUTING.md`（可选）
- [ ] 确认 `.gitignore` 生效，上传文件数不应回到数万级别。

---

## 7. Codex 工作流关闭与切换

- [ ] 停止旧的三条 Codex 任务和第四步合并任务。
- [ ] 归档 `PARALLEL-RESTART-GUIDE.md`、`CODEX-EFFICIENCY-*.md`、`START-HERE-MERGE.md`。
- [ ] `AGENTS.md` 改成签收后维护规则，不再写“首版未签收”。
- [ ] 若继续做后续阶段，新任务必须是单一明确目标，例如“拆分 Gameplay 模块”或“补齐 P1 资源管线”，不能是泛泛的“继续实现引擎”。
- [ ] D29–D31 的 P1/P2/P3 大方向在签收前已冻结；签收后也要逐项选择，不能一次性全开。

---

## 8. 完成判定

整理完成必须同时满足：

- [ ] `Workstreams/` 根目录活跃 md 不超过 8 个。
- [ ] `Out/` 和 `.git/` 之外没有 `bin/obj`。
- [ ] 活跃文档没有“武器无法协助”旧措辞。
- [ ] `FIRST_VERSION_STATUS.md` 写明最终签收版本，F0–F8 全有证据。
- [ ] 本地 tag、master head、GitHub head 三者一致。
- [ ] 三个 worktree 已移除，三个分支已删除。
- [ ] 整理后本地构建仍通过。
- [ ] GitHub 仓库文件数与本地 tracked 文件数一致。

---

## 9. 不要做的事

- [ ] F0–F8 未签收前，不执行本清单。
- [ ] 合并前不移动 `COORDINATION.md`，三条任务还要写它。
- [ ] 不在整理阶段顺手改功能。
- [ ] 不在整理阶段重开 D29–D31 大方向。
- [ ] 不用 `git push` 作为同步方式，除非网络问题已解决。
- [ ] 不删除 r74/r75 关键证据和最终发布包。

---

## 10. 给 Codex 的启动语

首版签收完成后，在 Codex 新任务中复制：

```text
本任务只做 LuoEngine 第一版签收后的总体整理，不改功能行为。

先读 Workstreams/POST-FIRST-VERSION-CLEANUP.md，按其中 0–8 节顺序执行。
前置条件必须全部满足；若 F0–F8 未签收或三分支未合并，停止并报告，不要自行补实现。

整理顺序：冻结 tag → 文档归档 → 目录卫生 → 架构收口 → worktree 收口 → GitHub API 同步 → 更新 AGENTS.md → 按第 8 节验收。

禁止：改功能、清掉 r74/r75 关键证据、用 git push、重开 P1/P2/P3 大方向。
```
