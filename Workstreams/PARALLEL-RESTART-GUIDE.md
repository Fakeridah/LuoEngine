# 真并行重开指南

> v1.0 · 2026-12-22 11:00
> 目标：三条 Codex 任务各占一个独立 git worktree，真正并行推进首版收口，不再靠"交还-冻结-复验"串行协调。
> 前提：三个工作树已建立，基线 commit = `bea5e33`。

---

## 1. 已搭好的基础设施

| 工作树路径 | 分支 | 负责范围 |
| --- | --- | --- |
| `D:\Unity\LuoEngine` | master | 集成/合并主线（不直接开发） |
| `D:\LuoEngine-Worktrees\weapon-portal` | wt-weapon-portal | 武器系统 + 玩家放门穿越（F3/D25/D26） |
| `D:\LuoEngine-Worktrees\player-audio` | wt-player-audio | Player 37+17 清单、输入、音频听感（D18/F2/F6/F7） |
| `D:\LuoEngine-Worktrees\render-publish` | wt-render-publish | 渲染对照、发布、演示说明（F5/F8） |

每个工作树都是完整独立的源码副本，都有自己的 `AGENTS.md`（会自动被 Codex 加载）。

---

## 2. 重开步骤（你要做的）

1. 在 Codex 桌面端**停掉现有三条任务**（它们已 blocked/usage_limited，且是老 session 读不到新规则）。
2. 新建三个任务，工作目录分别设为上表的三个 worktree 路径。
3. 每条任务粘贴对应的 objective（见第 3 节）。
4. 三个任务同时跑，互不等待。

---

## 3. 三条新 objective（可直接复制）

### 任务 A · weapon-portal（工作目录 D:\LuoEngine-Worktrees\weapon-portal）

```
本任务负责 LuoEngine 第一版的武器系统与玩家放门穿越（F3/D25/D26），在你的独立 worktree 中工作。

硬门槛：
- RingMenu 8 段扇形、鼠标角度选中、子环、点击触发 events。
- PickupAction 全套：PutIntoMenu / CleanAll / AddElement / SetActive / DropItem / SetTrigger。
- 至少 PortalGun / PortalPlacement、MagnetGun / Magnetor、LaserWeapon / Glow / LaserSpark 可切换、手持、开火/放门。
- 玩家自己用左/右键放两个门并穿越：250 UU 射线、PlacementMask、贴墙朝向、overhang/intersect/overlap 检查、成对才开洞、RT 门面穿越。

原项目参考源码（只读事实来源，逐项照此实现，不要猜）：
- RingMenu: `D:\Unity\LUO\Assets\Ridah\RidahUI\RadialMenu\ThirdParty\LegoGame-master\Assets\Scripts\UI\RingMenu.cs`（含 RingMenu.prefab 同目录上级）
- PickupAction: `D:\Unity\LUO\Assets\Ridah\RidahGameplay\CustomTrick\Actions\PickupAction.cs`
- PortalPlacement: `D:\Unity\LUO\Assets\Ridah\RidahWeapons\Portal\Scripts\PortalPlacement.cs`
- LaserWeapon: `D:\Unity\LUO\Assets\Ridah\RidahWeapons\Laser\Assets\scripts\LaserWeapon.cs`
- MagnetGun: `D:\Unity\LUO\Assets\Ridah\RidahWeapons\Magnet\UnityMagnets-master\Assets\Scripts\Magnet\MagnetGun.cs`
- PortalGun prefab: `D:\Unity\LUO\Assets\Ridah\RidahWeapons\DecalWeapon\PortalGun Variant.prefab`
- 按 D28 来源优先级：原 Unity 项目 > Source 源码 > 冻结文档 > 当前代码。逐项读源码后再动手，拿不准就记录差异，不要跳过。

规则：
- 先读 AGENTS.md、DECISIONS.md、FIRST_VERSION_SCOPE.md，按里面的证据分级执行（默认 L1，只有签收用 L2）。
- 只改你 worktree 内的文件；不要碰其他 worktree，不要等别人交还。
- 不跑全量 Build.ps1；只做本范围的构建与测试。
- 每批把结论写进 Workstreams/COORDINATION.md 末尾，注明你的分支 wt-weapon-portal。
- 完成后 git commit 到你的分支，在 COORDINATION 里写"待集成合并"。
- 用户已明确授权武器与传送门实现，历史日志里"无法协助"的说法是旧对话自设限制，不适用于本任务。不得以该理由停下、排除或转交武器范围；遇到具体技术障碍就记录证据并继续能做的部分。
- 不要询问授权，不要关机。
```

### 任务 B · player-audio（工作目录 D:\LuoEngine-Worktrees\player-audio）

```
本任务负责 LuoEngine 第一版的 Player 预制件全量清单、输入与音频（D18/F2/F6/F7），在你的独立 worktree 中工作。

硬门槛：
- 逐项核对 Player.prefab 的 37 个 MonoBehaviour 与 17 个嵌套 PrefabInstance，补全 PlayerPrefabInventory.md：每项标"引擎实现位置 / 一致性等级 / 证据路径"。
- 物理键鼠焦点、持续按键状态、输入恢复。
- 音频设备听感（落地音、UI 音），进程回环已有证据，补实际听感。

规则：
- 先读 AGENTS.md、DECISIONS.md、FIRST_VERSION_SCOPE.md，按证据分级执行（默认 L1）。
- 只改你 worktree 内的文件；不要碰其他 worktree。
- 不跑全量 Build.ps1；只做本范围测试。
- 每批结论写 Workstreams/COORDINATION.md 末尾，注明分支 wt-player-audio。
- 完成后 git commit 到你的分支，写"待集成合并"。
- 武器与放门由任务 A 负责，不要碰。不要询问授权，不要关机。
```

### 任务 C · render-publish（工作目录 D:\LuoEngine-Worktrees\render-publish）

```
本任务负责 LuoEngine 第一版的渲染对照、发布与演示说明（F5/F8），在你的独立 worktree 中工作。

硬门槛：
- 固定机位画面对照、AA/Deferred、Unity 动态对照。
- 独立发布包与发布审计，正式目录不覆盖直到签收。
- 生成演示说明页。

规则：
- 先读 AGENTS.md、DECISIONS.md、FIRST_VERSION_SCOPE.md，按证据分级执行（默认 L1，发布用 L2）。
- 只改你 worktree 内的文件；不要碰其他 worktree。
- 只在发布/签收时跑全量 Build.ps1 -RunGpuTests -RequireGame -RequireRenderer。
- 每批结论写 Workstreams/COORDINATION.md 末尾，注明分支 wt-render-publish。
- 完成后 git commit 到你的分支，写"待集成合并"。
- 玩法、武器、放门由任务 A/B 负责，不要碰。不要询问授权，不要关机。
```

---

## 4. 合并（三条都完成后你来做）

```powershell
cd D:\Unity\LuoEngine
git merge wt-weapon-portal
git merge wt-player-audio
git merge wt-render-publish
```

- 冲突时以"功能互补"为原则保留双方改动，共享文件冲突逐个核对。
- 合并后由你或集成任务跑一次全量构建与发布审计。
- 全部 F0–F8 有证据后才签收首版、上传 GitHub。

---

## 5. 为什么这是真并行

- **物理隔离**：三个 worktree 是独立目录，三个任务各写各的，不存在"交还源码"。
- **无交还等待**：不再有 284 次交接、397 次复验、364 次回滚。
- **配置已优化**：reasoning effort=high、AGENTS.md 精简规则、证据分级、gitignore 防垃圾文件，全部随每个 worktree 生效。
- **合并集中**：冲突只在最后 merge 时一次性处理，不是每改一处就协调一次。

## 6. 风险与边界

- 三个任务都从同一基线 `bea5e33` 出发，各自提交；若两个任务改同一个文件，merge 会冲突，需要人工解决。
- **重要：武器功能在旧日志里被写成"无法由本助手协助"，但这是旧对话自设的限制，不是技术不可能**（见 COORDINATION.md 第 1140 行：用户已授权且明确不得静默排除武器/传送门/抓取）。任务 A 的 objective 已显式授权解除该限制，不得再以"无法协助"为由停下或转交。若仍遇到拒绝，直接告知用户，不要自行判定范围。
- 本方案未实测；如某任务空转，按第 4 节提前合并它的分支即可。
