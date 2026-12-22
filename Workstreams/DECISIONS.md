# 已确认决策（D17–D33）

> 本文件只记**决策结论**，不记过程流水。新增决策一行；过时决策替换而非追加。
> 目标上限 80 行。详细原文见 `../FINAL_ENGINE_PLAN.md` 与 `COORDINATION.md` 归档段。

| 编号 | 决策 | 对首版的影响 |
| --- | --- | --- |
| D17 | 第一关固定为原项目 `Assets/_Recovery/0.unity`，保留原图九个网格、碰撞、方向光、Player 出生点约 (-4.23, 0, 0.486)、mode 2。Test_A/B/C 只作对照，PortalLab 只作门演示。 | 必须用第一关，不能用测试场景替代 |
| D18 | Player.prefab 是玩家总装（37 个 MonoBehaviour + 17 个嵌套 PrefabInstance），不是单胶囊。全部组件/脚本设置需用引擎自己的方式实现。 | 需生成并冻结 PlayerPrefabInventory，37+17 全量闭环 |
| D19 | 组件/实体容器延后到第一版之后，第一版不引入。 | 不能因没容器少实现任何 Player 功能 |
| D20 | 最终对象模型：Source 血统 + 组件分层 + 数据驱动；强状态系统专用不动。 | 不是复制任何现有引擎 |
| D21 | AI 优先：文本数据可读写 > GUI 拖拽。后续组件/I/O 文本可写、可 diff、可 grep。 | GUI 只作可选前端，编辑器界面不做 |
| D22 | 一致性诚实保证：按"行为语义 / 数值手感 / 逐像素"三层验收，不口头保证。 | 数值项必须一致，画面写明差异 |
| D23 | 主菜单属于第一版硬门槛，不能作为共用夹具省略。 | 主菜单必选 |
| D24 | 传送门验收入口：固定门对只作辅助夹具（后被 D25 修正）。 | 已被 D25 修正 |
| D25 | 玩家自己放门是硬门槛：左/右键自行放置两个门并穿越，不能只靠固定门对。 | 放门链路必须实现 |
| D26 | 武器与换武器系统必须有：RingMenu 8 段扇形、鼠标角度选中、子环、点击触发；PickupAction 全套；PortalGun/MagnetGun/LaserWeapon 可切换、手持、开火。 | 武器不豁免 |
| D27 | 自述对话不计入首版硬门槛，保留在完整范围后续重做。 | D18/D22 对四个对话相关项豁免 |
| D28 | 最安全执行与日志：来源优先级、最小改动、源码冻结、逐批日志、签收条件、失败两次停止。 | 详见 `FIRST_VERSION_SCOPE.md` §0.1；证据分级见 AGENTS.md |
| D29 | 阴影方案（Stable CSM 等）作为后续阶段，首版不做。 | 不得把阴影升级塞进首版 |
| D30 | 参考引擎矩阵：Unity/Unreal/Source 为主要参考；有源码优先。 | 不改变首版范围 |
| D31 | 引擎级大方向矩阵（P1/P2/P3）首版不扩展。 | 后续逐项实现签收 |
| D32 | 当前执行优先级：P1/P2/P3 全部冻结，本轮只收口首版 D17–D28 与 F0–F4。 | 不得借 D29–D31 扩展 |
| D33 | 碰撞终局架构第一版即实现：玩家 Source 原生 hull；静态世界 Source BSP/brush + plane/hull trace；Jolt 只管动态物体/碎块。`SourceBrushWorld.cs` 已覆盖静态/动态/运动学与 Box/Mesh/Sphere/Capsule 不规则形状，Trace 与 Overlap 均走 Source brush（CM_ClipBoxToBrush / CM_TestBoxInBrush 语义），动态 brush 每步刷新自 Jolt 上一 tick 位姿；门户 hull 查询通过 `IHullQuery` 走同一 brush；动态 Mesh 由 Jolt 刚体求解（`LuoPhysicsAddMeshEx`）。`Tests/SourceBrushTrace` 全通过，第一关与 PortalLab E2E 全通过；逐 tick 差分证据见 `Out/D33-Collision-Differential-20261223-01/`（静态/动态/运动学/不规则 + Overlap，sweep/overlap 失败 0、Jolt 碰撞查询 0）。 | 静态/动态/不规则玩家碰撞不得用 Jolt ShapeCast/Overlap 顶替；F2 碰撞项逐 tick 证据已交付 |

## 当前状态指针

- 首版签收状态：`FIRST_VERSION_STATUS.md`
- 最新交接与当前状态：`COORDINATION.md` 顶部段
- 历史交接归档：`COORDINATION-ARCHIVE-*.md`（按需检索）

## 维护规则

- 新决策：在表中加一行，同时在 `COORDINATION.md` 顶部决策段同步一条指针。
- 决策变更：直接改表内该行，标注新日期，不新增重复行。
- 禁止：把批次流水、时间戳、测试结果写进本文件。
