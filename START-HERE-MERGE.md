# 第四步 · 集成合并任务（三条并行任务都完成后再开）

工作目录：`D:\Unity\LuoEngine`（主仓库 master）
在 Codex 中打开新任务，复制下面整段作为第一条消息。

```
本任务负责 LuoEngine 第一版的最终集成合并与签收，在主仓库 master 工作。

## 前置条件
只在三条并行任务都完成并 commit 后才开始：
- wt-weapon-portal（武器 + 放门）
- wt-player-audio（Player 清单 + 输入 + 音频）
- wt-render-publish（渲染 + 发布说明）

先检查：git branch -a 确认三个分支存在；git log 确认各自有提交。若某分支没有提交或任务未完成，停下来告知用户，不要自行代替那个任务干活。

## 你要做的
1. 先读 AGENTS.md、DECISIONS.md、FIRST_VERSION_SCOPE.md、PARALLEL-RESTART-GUIDE.md。
2. 依次合并：git merge wt-weapon-portal、git merge wt-player-audio、git merge wt-render-publish。
3. 遇到冲突：逐个文件判断，保留双方互补改动；来源优先级为原 Unity 项目 > Source 源码 > 冻结文档 > 当前代码。无法判断的冲突列成清单告知用户，不要猜测。
4. 合并后跑一次完整验收：.\Build.ps1 -RunGpuTests -RequireGame -RequireRenderer，以及发布审计 Tools\RunReleaseAudit.ps1。
5. 按 FIRST_VERSION_STATUS.md 更新签收状态：每项 F0–F8 标明已验证/未验证及证据路径。未满足的项如实写未签收，不得写成通过。
6. 首版门全部满足后，生成最终发布包与演示说明页；在此之前不覆盖正式发布目录 Out/release/LuoEngine。
7. 完成后 git commit，在 COORDINATION.md 顶部写最终状态。

## 规则
- 不询问授权；按 D28 记录证据，但只在签收环节用 L2 全套证据，中间步骤用 L1。
- 不要以"无法协助"为由停下；历史日志中该说法是旧对话自设限制，用户已明确授权完整范围。
- 首版未签收时不关机；签收后的关机按用户既有约定执行。
```
