# LUO 自研引擎最终制定方案

> 版本：v1.13 · 2026-12-22 14:45（Asia/Shanghai）  
> 状态：**目标架构与关键决策已定；当前 LuoEngine 实现仍在推进，项目未签收。**  
> 目标架构以本文件为最终汇总；当前实现状态、验收门与三方文件归属以 [`PROJECT_PLAN.md`](PROJECT_PLAN.md) 和 [`Workstreams/COORDINATION.md`](Workstreams/COORDINATION.md) 为准；详细技术蓝图见 [`D:\Unity\LUO\Docs\CUSTOM_ENGINE_PORT_CHECKLIST.md`](../LUO/Docs/CUSTOM_ENGINE_PORT_CHECKLIST.md)。

---

## 0. 一句话总纲

在 Windows x64 上做一个**运行时完全不依赖 Unity** 的独立引擎，完整移植 LUO 当前可达功能（**武器必须有**）；以 **C# 为主体、C++ 仅在 profile 指出的热点补位**；**目标渲染路径只有两条：Deferred + GBuffer 主路径、Forward+ 可选路径；当前代码里的旧 Forward 不属于目标路径，最终移除**；玩家用 **Source 手写碰撞**保原版手感，**静态世界碰撞同样是 Source 原生（BSP/brush + hull trace），Jolt 只负责动态物体/碎块**（D33，第一版即硬门槛，静态 trace 不得用 Jolt 顶替）；材质走**程序化材质 + 模板/实例**，光照采用 **`UnityLitParity` 验收 + `LuoLitTuned` 默认**；优化按**实测最优、分层推进**原则，材质实例等有实际收益的机制保留，行业先进技术按收益/成本评估后纳入；全局光照采用**烘焙 GI 基线 + DDGI 动态目标**；阴影第一版沿用单张方向光 shadow map + PCF，目标为稳定 CSM + 接触阴影 + 高配 RT 可选；设置独立的**第一版演示门**，不等同最终项目签收；抗锯齿以 **SMAA 为当前基线、TSR 类时域超分为目标、FXAA 为低端回退**，普通 TAA 不再作为最终目标；从现有临时实现按证据演进，不推倒重来。

---

## 1. 文档体系与冲突规则

| 文档 | 作用 | 优先级 |
|---|---|---|
| `FINAL_ENGINE_PLAN.md`（本文件） | 最终目标方案、已定决策、对话决策来源 | 目标架构以此为准 |
| `PROJECT_PLAN.md` | 实际项目当前状态、阶段 A–F、完成门、三方文件归属 | 当前实现与验收以此为准 |
| `Workstreams/COORDINATION.md` | 三方共享进度、交接、决策记录 | 最新状态以此为准 |
| `D:\Unity\LUO\Docs\CUSTOM_ENGINE_PORT_CHECKLIST.md` | 详细技术蓝图 | 技术细节参考 |
| `Workstreams/FEATURE-INVENTORY.md` | LUO 功能与内容逐项事实清单 | 范围事实参考 |

规则：用户新决策先写入 `COORDINATION.md`，再更新本文件；本文件写的是目标，不代表当前代码已实现；文档决策不授权直接改生产源码、ABI、构建或验收状态。

### 1.1 参考引擎矩阵（D30）

用户 21:11 明确当前主要参考 Unity、Unreal、Source；Source 2 没有源码但仍可参考。补充原则：**有源码的引擎优先做架构/实现参考；没有源码的引擎只做公开资料、视频和论文层面的思路参考，不把猜测当实现依据。** 所有外部参考仍服从 D28 来源优先级：原 Unity 项目 > Source 源码 > 已冻结文档 > 当前 LuoEngine 代码。

| 参考对象 | 源码 / 许可 | 主要参考价值 | 本项目用法 | 限制 |
|---|---|---|---|---|
| 原 Unity LUO 项目 | 本项目源码可见 | 行为、资源、数值、Prefab、场景、输入、UI 的事实来源 | 首版 parity 与后续功能范围的最终行为基准 | 不作为运行时依赖 |
| Unreal Engine | GitHub 源码，Epic EULA | 高质量渲染、VSM、阴影、材质、GI、TSR、编辑器 | 高端渲染思路参考，特别是光照/阴影/材质框架 | 不照搬 Nanite/VSM 全体系 |
| Source SDK 2013 / GOKZ / CS:GO 相关源码 | 用户已有源码；公开 SDK 可用 | 玩家运动、碰撞、传送门、128Hz、hull、ClipVelocity/TryPlayerMove | 玩家运动和碰撞的语义权威来源 | 版本/分支必须核对，不猜 |
| Source 2 / CS2 | 无公开源码 | 现代 Source 的画面、UI、网络与工具链思路 | 仅作公开资料/视频/论文级参考 | 不把未公开实现写成既定方案 |
| Godot | MIT，全源码 | 完整引擎、场景/序列化、编辑器、Forward+/clustered 渲染 | 学习数据驱动场景、编辑器工具链、节点/资源模型 | 不复制其场景运行时模型 |
| O3DE | 仓库描述为 Apache 2.0，实际以 LICENSE*.TXT 为准，全源码 | Atom 渲染器、render graph、组件/Gem、材质与模块化 | 参考 render graph、数据驱动模块边界 | 体量大，不适合直接搬架构 |
| Stride（原 Xenko） | MIT，全源码，C# 引擎 | C# 主体、延迟渲染、编辑器、序列化、.NET 工具链 | 与“C# 为主体”路线最贴近，重点参考 C# 引擎组织和渲染管线 | 目标项目仍需 Source 运动语义 |
| Wicked Engine | MIT，全源码，C++/D3D12/Vulkan/Metal | 现代渲染、deferred path、PBR、ray tracing、Jolt 集成 | 参考现代 D3D12/Vulkan 渲染结构与后处理 | C++ 重，按 profile 借思路 |
| Filament | Apache 2.0，全源码 | PBR 材质、IBL、clustered forward、阴影、跨 API 后端 | 参考 PBR/材质/光照正确性，不照搬其 forward 路径 | 是渲染引擎，不是完整游戏引擎 |
| Diligent Engine | Apache 2.0，全源码，C/C++/C# | D3D11/12、Vulkan、Metal、WebGPU 抽象，bindless/mesh shader/RT | 未来 D3D12/Vulkan 后端与稳定图形抽象参考 | 是图形框架，不负责玩法 |
| CryEngine | GitHub 有源码，CryEngine 许可/版税 | 高级渲染、场景、编辑器 | 只做授权允许范围内的思路参考 | 许可比 MIT/Apache 严格，不直接取代码 |
| id Tech 经典源码（Doom 3 / Quake 等） | GPL，老版本公开 | FPS 引擎结构、固定循环、渲染/地图数据 | 学习 FPS 架构历史与简单可验证实现 | 技术较老；Doom Eternal/id Tech 7 未列为公开源码参考 |

**重要澄清（用户 21:15）**：上述开源引擎在整体成熟度、内容生态、工具链和商业游戏验证上普遍不如 Unity / Unreal，不能用它们替代 Unity / Unreal 的工程完整度。它们的价值在于**许可清晰、源码可读、模块边界小**，适合定向参考某个模块；Unity / Unreal 仍是“完整商业引擎”的参照标准。参考时按模块而非整体排名：行为事实看原 Unity 项目，运动碰撞看 Source/GOKZ，完整引擎标准看 Unity/Unreal，C# 结构看 Stride，数据/编辑器看 Godot/O3DE，现代渲染看 Wicked/Filament/Diligent，无源码引擎只看公开资料。

子系统源码参考：Jolt（物理，已在使用）、EnTT/flecs（后续 ECS 候选）、Recast/Detour（导航）、bgfx / Diligent（图形 API 抽象）。原则是只借结构和算法，不把第三方代码直接塞进生产树，除非许可证和依赖边界清晰。

### 1.3 大方向完整矩阵（D31）

用户 21:17 明确：“每个功能去一个一个实现，按照最先进和最合适的来”，并询问还有哪些大方向没提到。决定：不扩展首版；建立引擎级大方向矩阵，后续逐项按 D28 日志与证据推进。

优先级：

```text
P0 = 首版硬门槛，已冻结，不新增
P1 = 首版后第一批基础设施
P2 = 功能/质量扩展
P3 = 条件性/长期，只在原项目确实需要时做
```

| 大方向 | 当前覆盖 | 优先级 | 说明 |
|---|---|---|---|
| 渲染管线 / 图形后端 | 已定 | P0 基线 → P2 | Deferred + Forward+ 为目标，D3D11 当前，D3D12/Vulkan 后续 |
| 着色器与渲染编译 | 部分 | P1 | 已有离线 shader 编译思路；缺 shader variant 缓存、热重载、完整 cook 管线 |
| C# / C++ 与 ABI | 已定 | P0 | C# 主体 + C++ 热点补位，稳定 C ABI |
| 资源 / 内容管线 | 弱 | P1 | 缺统一 GUID、依赖图、导入器、cook、流式加载、压缩、版本迁移 |
| 序列化 / 数据版本 | 分散 | P1 | 当前 level JSON 起步；缺 schema 校验、迁移、内容哈希、可复现导出 |
| 场景 / 世界空间 | 部分 | P1 | 有场景对象；缺空间索引、PVS/portal cells、流式加载、卸载一致性 |
| 对象模型 / 组件容器 | 已定延后 | P2 | 首版不做容器；后续 Source 血统 + 组件分层 + 数据驱动 |
| 运行时核心 / 主循环 | 部分 | P1 | 固定 tick 已有；缺统一时间、帧调度、渲染线程、生命周期状态机 |
| 线程 / 任务系统 | 未系统提 | P1 | job system、依赖、线程安全资源、确定性边界 |
| 内存 / 句柄 / 对象池 | 未系统提 | P1 | allocator、handle、pool、GC 压力控制、NativeAOT 边界 |
| 物理 / 碰撞 | 已定 | P0/P1 | 玩家 Source，静态 trace，Jolt 动态；复杂破坏后续 |
| 动画 | 未系统提 | P1/P2 | 骨骼、蒙皮、状态机、混合、IK、root motion、动画事件 |
| 音频架构 | 部分 | P1 | 当前播放/暂停/音量分组；缺 3D、遮挡、混响、流媒体、真实设备验收 |
| 输入架构 | 部分 | P1 | 基础键鼠；缺 action mapping、焦点、持续输入、重绑定、手柄 |
| UI / 菜单 / HUD | 已定/部分 | P0/P1 | 主菜单视觉已定；真实输入、设置持久化、多分辨率待签 |
| VFX / 粒子 / 贴花 | 部分 | P2 | 有基础粒子；缺真实场景发射、GPU 批量、贴花、体积效果 |
| 游戏逻辑 / I/O / 脚本 | 部分 | P2 | 有 Callable/事件；缺 Source 式 I/O、脚本命令、调试触发和可文本化逻辑 |
| AI / 导航 | 未提 | P2 | 仅当原项目确实需要 bot/NPC 时做；参考 navmesh/行为树 |
| 网络 | 未确认 | P3 | Source 有网络血统，但 LUO 当前是否多人未确认；做前必须先定范围 |
| 可观测性 / 调试 / 性能 | 部分 | P1 | 日志、崩溃转储、profiler、GPU timing、replay/debug command |
| 工具 / 编辑器 | 部分 | P2 | AI 优先文本数据；GUI 编辑器只做可选前端 |
| 本地化 / 字体 / 无障碍 | 未提 | P2 | 双语、字体、字幕、键位重绑定、UI 缩放 |
| 许可 / 第三方合规 | 未提 | P1 | 字体、素材、内置精灵、第三方源码许可证必须可追踪 |
| CI / 发布 / 可复现构建 | 部分 | P1/P2 | 已有发布审计；缺完整依赖锁定、可复现构建和自动回归矩阵 |
| 平台 / OS 层 | 部分 | P1 | 窗口、文件、剪贴板、DPI、多显示器、错误恢复、崩溃上报 |

首版后第一批建议顺序：

```text
1. 资源/内容管线 + 版本化序列化
2. 运行时核心 + job system + profiler/log/crash
3. 资源句柄/内存/流式加载
4. 场景空间结构/PVS/portal cells
5. 音频与输入架构闭环
6. 动画系统
7. 再进入渲染质量、VFX、I/O、AI、编辑器等 P2 项
```

所有后续项都按“一个功能一个功能实现”推进：先来源核对，再最小改动，再构建/测试/证据，最后签收；不允许把多个大方向混成一次大改。

---

## 2. 已定决策总表

| 编号 | 决策 | 结论 |
|---|---|---|
| D1 | 总体目标 | 独立引擎，运行时不依赖 Unity；完整保留当前可达功能，含武器 |
| D2 | 主体语言 | **C# .NET 8/9 为主体**；C++ 只补 profile 热点，P/Invoke/稳定 ABI 衔接 |
| D3 | 渲染路径 | **只有 Deferred + GBuffer 主路径 + Forward+ 可选路径**；当前代码里的旧 Forward 不是目标路径，最终移除 |
| D4 | 图形后端 | D3D11/HLSL 当前；D3D12/Vulkan（Silk.NET）目标 |
| D5 | 材质与光照 | Unity Lit 对照临时；目标 MaterialId + Params 程序化材质 + 模板/实例；光照双模式：`UnityLitParity` 验收、`LuoLitTuned` 默认 |
| D6 | 抗锯齿 | 全部保留：Off / MSAA / SMAA / FXAA / TSR 类时域超分；**SMAA 为当前默认**，Deferred 目标默认 TSR；普通 TAA 仅作过渡/对照 |
| D7 | 传送门 | **以原项目现行 RT（RenderTexture）递归门视图为准，基本不重写**：deepest-first 每层渲染到 RT、门面采样下一层纹理、近平面裁剪/near-cap 按原项目处理；碰撞/穿越移植 CSGO 源码。stencil/斜裁剪只是 RT 路径内部实现细节，不是独立目标路径 |
| D8 | 玩家运动 | GOKZ/Source 128Hz 确定性运动 |
| D9 | 碰撞物理（由 D33 收紧） | 玩家 Source 手写；静态世界 trace；动态物体/破坏碎块 Jolt；锁步同步。"静态世界 trace"的确切含义由 D33 规定为 Source 原生，不是 Jolt 查询 |
| D10 | Unity 物理 | 运行时零关系；Unity 3D 物理是 NVIDIA PhysX |
| D11 | 演进方式 | 不推倒重来；基线 → profile → A/B → 回滚 → 增量迁移 |
| D12 | 正确性 | 三方归属、阶段 A–F、冻结验收和开放门全部保持 |
| D13 | 优化策略 | **实测最优、分层推进**：保留材质实例、稳定 cbuffer、排序/实例化/LOD、TSR/动态分辨率、传送门逐视图剔除；GPU-driven、bindless、mesh shader、硬件 RT 按后端与 profile 分级纳入，不堆名词 |
| D14 | 全局光照 | **烘焙 GI 为验收基线（lightmap + SH probe + reflection probe/IBL），DDGI 为动态目标**；不照搬 HDRP/Lumen，不把 raymarching 当完整主 GI；Lumen/Nanite 级全量系统不进第一版；GI 不占材质槽，按房间/传送门扇区组织 |
| D15 | 第一版范围 | **第一版是可看/可演示的独立引擎雏形，但不是“只跑起来就行”**：Player 预制件里的组件与脚本设置必须按引擎自己的方式全部实现（见 D18），碰撞用原来源码、传送门沿用现行 RT、相机运行时近平面/FOV 与脚本设置按原项目对齐；A–F 全量门和三方签收仍保持不变，Player 之外的 Test1/完整粒子/完整材质矩阵等仍不阻塞首版 |
| D16 | 阴影 | 第一版沿用单张方向光 shadow map + 3×3 PCF + texel snapping + 1024/2048/4096，尊重原项目 `m_Shadows.m_Type=0` / NonShadowCasters；目标为稳定 CSM + 接触阴影 + 阴影图集，硬件 RT 阴影仅高配可选 |
| D17 | 第一关 | **第一关固定为原 Unity 场景 `Assets/_Recovery/0.unity`**，保留原图模型/静态碰撞/Directional Light 与 `Assets/Ridah/RidahPlayer/Prefabs/Player.prefab` 实例（出生点约 `(-4.23061, 0, 0.48611)`，`mode=2`）；Test_A/B/C 只作 parity 证据，PortalLab 只作独立传送门演示，不替代第一关 |
| D18 | Player 预制件迁移 | Player.prefab 是**玩家总装预制件**（37 个 MonoBehaviour、17 个嵌套 PrefabInstance），不是单一胶囊。运行时**不照搬 Unity Prefab/MonoBehaviour 模型**（必须脱离 Unity）；改为离线导出层级/碰撞/参数/配置为引擎数据，运行时用引擎自己的组件与实体重建等价行为。**用户 19:33 明确：第一版判定 = Player 预制件里的组件与脚本设置全部按引擎方式实现**，不是只迁核心子集。碰撞用原来源码（Source/GOKZ hull+ClipVelocity+TryPlayerMove+StepMove）；传送门沿用原项目现行 RT 递归视图，基本不重写；相机运行时近平面（默认 0.01 / 门激活 0.01905）、CSGO 垂直 FOV 73.73979、far 1000、敏感度和 aimpunch 等脚本设置按原项目值实现。`PlayerPrefabInventory` 必须逐项标“已实现/待实现”，首版需全部“已实现” |
| D19 | 组件容器 | **组件/实体容器延后到第一版之后，第一版不引入**。第一版 Player 预制件的全部功能用现有专用 C# 系统 + 数据字段 + 原生 ABI 实现（见 §14.4），不因为“没有通用组件容器”而少实现任何功能。组件容器作为下一阶段明确架构决策点，先设计再实现，不塞进首版 |
| D20 | 最终对象模型 | **Source 血统 + 组件分层 + 数据驱动**（§14.6）：对象层用 Source 式 Entity（ID + 类型 + keyvalue + 层级，数据驱动），行为层后续加 Source 式 I/O（输出→目标→输入，对齐原项目 GameplayIngredients）+ Unreal 式组件分层（逻辑/场景/图元 + 生命周期）；强状态系统（Source 128Hz 玩家、RT 门、相机近平面、确定性 tick）保持专用不动。不是复制任何现有引擎，是本项目最优混合 |
| D21 | 编辑器与 AI 优先 | **用户主要用 AI，优先级是“文本数据可读写 + 可验证”高于“GUI 拖拽”**（§14.7）。Source VMF 是纯文本 KeyValues“地图源代码”，I/O 写在 `connections{}`，数据/逻辑分离，`ent_fire` 运行时调试，确定性可复现。当前 level JSON 方向正确；后续组件容器与 I/O 必须文本可写、可 diff、可 grep；GUI 编辑器只作可选前端，不作唯一入口；第一版不受影响 |
| D22 | 功能一致性保证 | **不口头保证，用“逐项清单 + 分层验收”**（§14.8）。分三层：行为/功能语义一致=逐项验收目标；数值/手感一致=128Hz/速度/近平面/FOV/hull 按原值，有现成测试基础；逐像素画面一致=首版不承诺、记录差异。必须先补 `PlayerPrefabInventory`（37 MonoBehaviour + 17 嵌套 PrefabInstance，逐项标实现位置/一致性等级/证据），首版所有行为项为已实现+有证据、数值关键项为数值一致。`Workstreams/PlayerPrefabInventory.md` 已生成阶段版，但仍未覆盖全部 37+17，F2 未通过，因此仍不能说“已保证” |
| D23 | 主菜单必选 | **主菜单属于第一版必选项，不是可省夹具**。用户 2026-12-20 20:16 明确“我项目有的都该有”，并确认独立版菜单 UI 目前与原项目一致。生产窗口 `Out/WindowCaptureRun-20261220-r01/captures/menu/main.png` 与原版 `Tests/Gameplay/Evidence/OriginalMenuParity-2026-12-20-r01/home.png` 均为 1280×720，布局/素材一致，RGB MAE 2.00061/1.52045/1.17565，差异集中左侧文字抗锯齿，属于视觉一致而非逐字节相同。章节/设置/暂停页已有窗口截图；F4 的真实输入、设置持久化与返回路径仍需签收 |
| D24 | 传送门验收入口（已被 D25 修正） | 原本记录为“固定门对即可、武器放置不进首版”；用户 2026-12-20 20:24 明确纠正：**必须自己放置传送门**。固定门对 `luo.portal-lab` 只保留为辅助夹具，不再作为首版唯一验收路径 |
| D25 | 玩家自己放门 | **传送门放置武器链属于第一版硬门槛**。用户明确“武器要放置，我要自己放置传送门才行，这是我的完整功能，这个一定要实现”。首版必须让玩家用鼠标左/右键自行放置两个门并穿越，不能只靠固定门对。最小链路按原 `PortalPlacement.cs` / `Portal.cs` / `PortalPair.cs`：250 UU 视线射线、PlacementMask、准星状态、朝向/贴墙、overhang/intersect/overlap/back-clearance、旧门重放、成对后才开洞、RT 门面与穿越。固定门对实验场只作回归夹具 |
| D26 | 武器与换武器系统 | **武器本体和用户的换武器系统都属于第一版硬门槛**。用户 20:31 明确“要武器啊，必须要武器，我的换武器系统”。D25 中“完整武器矩阵/抓取仍非首版门槛”的表述被本条修正：不得再把武器写成“不进第一版”。首版必须实现原 Player 预制件已挂的武器链与径向换武器系统：`RingMenu` 8 段扇形、鼠标角度选中、子环、点击触发 `RingElement.events`；`PickupAction` 的 `PutIntoMenu / CleanAll / AddElement / SetActive / DropItem / SetTrigger`；已挂武器至少包含 PortalGun / PortalPlacement、MagnetGun / Magnetor、LaserWeapon / Glow / LaserSpark，并可实际切换、手持和开火/放门。未挂/未导出的额外武器继续按完整范围补齐，但“武器 + 换武器系统”不再豁免 |
| D27 | 对话功能范围 | **当前自述对话不是第一版功能，用户 20:42 明确“暂时不需要，后面对话功能需要做新的，这个太简陋了”**。来源说明：原 Player.prefab 里嵌套了 `Dialogue UI.prefab` / `SpeakSelfUI.prefab` 与 `DialogueTrigger.cs` / `DialogSpeakSelf.cs` / `SpeakSelfUI.cs`，Codex 依据这些做了 F 键逐字显示的简化原型和示例文本；它不是 `0.unity` 场景里的实际剧情内容。决策：现有 `SelfDialogue` 原型不计入首版硬门槛、不作为验收项、不再继续打磨；对话功能保留在完整范围，后续按新方案重做。D18/D22 中“Player 预制件全部实现”的条款对 `Dialogue UI / SpeakSelfUI / DialogueTrigger / DialogSpeakSelf` 单独豁免，和其他已挂内容不同 |
| D28 | 最安全执行与日志 | **用户 20:57 明确“按照最安全的方式去规划，有日志会更好”**。首版和后续全部采用最小改动、单一责任、源码冻结、证据闭环：①先读 `PROJECT_PLAN.md` / `COORDINATION.md` / 本工作流最新记录，禁止只凭聊天上下文判断；②每项改动先写任务编号、接口/文件清单、回滚点，再改代码；③来源优先级为原 Unity 项目（行为/资源/数值事实） > Source 源码（碰撞/运动语义） > 已冻结文档 > 当前代码，冲突时回来源核对，不猜默认值；④每批必须产出日志（时间、任务编号、来源 SHA-256、改动文件、构建命令/退出码、测试命令/退出码、截图/回读路径、已知差异、下一责任方）；⑤全量审计前冻结源码，审计期间不得写生产源码，发现变化立即按快照结束；⑥功能项只有“已实现 + 有证据 + 数值项数值一致”才可签收；⑦失败两次或跨模块不一致时停下登记，不静默重试、不扩大范围。日志规范见 `FIRST_VERSION_SCOPE.md` §0.1 |
| D29 | 后续阴影统一方案 | **用户 21:00 明确第一版固定后，阴影作为后续阶段讨论，不进首版硬门槛**。统一方案不是把 UE VSM / 硬件 RT 照搬进来，而是“同一套阴影契约 + 按材质分类策略”：Stable CSM（3–4 cascades）+ texel snapping + cascade fade + normal offset/slope depth bias + shadow atlas + 接触阴影/GTAO；Opaque / Masked / Translucent / Water / Foliage 分开投影政策；水面与半透膜用低分辨率 stochastic/dithered shadow mask 和代理投影，不按普通不透明物体处理；PCSS/SMRT 式软化、VSM-lite 分页、硬件 RT 阴影按 profile 分级。明确区分锯齿、漏光、接触空隙、错位四类成因，逐项修，不靠统一加大 bias 掩盖。详见 §7.5.3–§7.5.7 |
| D30 | 参考引擎矩阵 | 用户 21:11 明确当前主要参考 Unity、Unreal、Source，Source 2 无源码但仍可参考。补充有源码优先的参考矩阵（§1.1）：原 Unity 项目是行为事实；Source/GOKZ 是玩家运动和碰撞语义权威；Unreal 做高端渲染参考；Godot / O3DE / Stride / Wicked Engine / Filament / Diligent / CryEngine / id Tech 经典源码按用途参考。无源码引擎只做公开资料级参考，不猜实现；所有外部参考服从 D28 来源优先级 |
| D31 | 大方向矩阵 | 用户 21:17 明确“每个功能去一个一个实现，按照最先进和最合适的来”，并询问还有哪些引擎级大方向没提到。新增 §1.3 大方向完整矩阵：渲染、编译、资源、序列化、场景空间、运行时核心、线程、内存、物理、动画、音频、输入、UI、VFX、游戏逻辑/I/O、AI、网络、可观测性、工具、本地化、许可、CI、平台层。首版不扩展；后续按 P1/P2/P3 逐项实现，每项按 D28 日志与证据闭环 |
| D32 | 当前执行优先级 | **用户 21:23 明确“大方向先这样吧，第一版实现了先”**。P1/P2/P3 大方向全部冻结，不在本轮启动。Codex 本轮只收口首版 D17–D28 与 `FIRST_VERSION_SCOPE.md` F0–F4：武器本体与换武器系统、玩家自己放门穿越、Player 预制件 37+17 全量清单、真实窗口输入、音频/发布/演示说明页，全部有证据后才交给用户看。不得借 D29–D31 的阴影、参考引擎、大方向矩阵扩展当前工作 |
| D33 | 碰撞终局架构第一版即实现 | **用户 2026-12-22 明确“我要的是最好的，第一版只是过渡，但终局架构第一版就要实现”**。碰撞分层按各层最强方案，且**不是留到后续，是第一版硬门槛**：①玩家 = Source 原生 hull 运动（`gamemovement.cpp` 语义，128Hz、ClipVelocity/TryPlayerMove/StepMove）；②静态世界 = **Source 原生 BSP/brush + plane/hull trace**，不是 Jolt MeshShape / ShapeCast 顶替；③动态物体/碎块 = Jolt 刚体。Jolt 只做动态物理，不承担玩家与静态世界的碰撞判定。此条收紧 D9/D15/D18/F2 里“静态世界 trace”的含义，统一为 Source 原生。来源优先级按 D28：原 Unity 项目 > Source 源码 > 冻结文档 > 当前代码；玩家/静态碰撞语义以 Source 源码为准。**【2026-12-22 终局实现状态】`SourceBrushWorld.cs` 覆盖静态/动态/运动学与 Box/Mesh/Sphere/Capsule 不规则形状；`SourcePlayer` 的有 `entityBodies` 路径全部 Trace/Overlap 及门户 hull 查询（`IHullQuery`）走 Source brush，动态/运动学 brush 每步从 Jolt 上一 tick 位姿刷新；动态 Mesh 由 Jolt 刚体求解（`LuoPhysicsAddMeshEx`）。`Tests/SourceBrushTrace` 全通过，第一关与 PortalLab E2E 全通过；静态 trace 逐 tick 差分见 `Out/D33-StaticTrace-Differential-20261222-01/`。** |

---

## 3. 目标与范围

- `D:\Unity\LuoEngine` 内完成可独立运行 LUO 的 Windows x64 引擎。
- 启动界面打开 LuoEngine 内 LUO 项目并运行；运行时不依赖 Unity Editor/Player/运行库，也不回退到 `D:\Unity\LUO` 资源路径。
- 原 Unity 项目只读，用于核对来源、行为、资源和画面。
- 范围由当前实际可运行场景、Prefab、组件、调用、输入、配置、资源共同确定；武器、抓取、传送门等可达功能不能整类排除。
- 废弃代码/无引用资源要标记来源和状态；运行时动态加载功能不能因测试入口少而漏掉。

---

## 4. 语言与代码组织：C# 主体，C++ 补位

### 4.1 结构

- **主体 C#**：游戏逻辑、菜单、设置、存档、GOKZ/Source 运动、传送门逻辑、场景/组件/事件/输入/UI、程序化材质参数、工具链。
- **补位 C++**：已有 Jolt、D3D11、原生 ABI 继续可用；热点候选是渲染批提交、GBuffer/MRT 关键路径、物理 broadphase、粒子批量更新、SIMD 数学、序列化热点。
- **衔接**：稳定 C ABI / P/Invoke。批量传连续 struct 数组，整个循环下沉，避免逐对象跨语言调用。

### 4.2 为什么 C# 更适合本项目

“C# 更好”是相对本项目目标的判断，不是通用语言排名：

- 约 315 个 C# 脚本可复用，C++ 路线需重写大量逻辑。
- AI 辅助下编辑—编译—调试循环更短，重构更安全。
- 内存安全和可调试性更好，减少 ABI marshal、悬空指针、跨模块内存所有权错误。
- 128Hz Source 运动主要是向量运算、trace、碰撞平面裁剪，C# + `System.Numerics`、struct/对象池、Span/Unsafe、NativeAOT 足够。
- Jolt、D3D11/D3D12、Vulkan、SIMD 仍可由 C++ 原生层提供。
- NativeAOT 可出无额外运行时的原生 exe。

### 4.3 Codex 默认 C++ 怎么理解

Source 用 C++ 不意味着我们必须用 C++ 才能得到相同手感；Source 运动逻辑是算术和查询，能逐行移植到 C#。Codex 默认 C++ 核心在仓库中没有“C++ 更优”的技术比较，更可能是 Jolt、D3D11、原生模块和 C ABI 形成的路径依赖。**不能把“它先写了 C++”误读成“它证明 C++ 更优”。**

---

## 5. 渲染：Deferred 主路径 + Forward+ 可选路径

### 5.1 原项目事实

- `GraphicsSettings.asset` 默认管线 → `High Universal Render Pipeline Asset.asset`
- 其 `m_DefaultRendererIndex: 0` → `High Universal Render Deferred.asset`
- 该 Renderer `m_RenderingMode: 1`，即 Deferred
- 另一个 Forward Renderer 存在但非默认，未发现相机覆盖到它

结论：**LUO 默认实际跑 Deferred。**

### 5.2 目标

- **Deferred + GBuffer 是主路径**：用于原 LUO 画面对照、多光源、stencil 传送门、程序化材质和 TSR 时域重建。
- **Forward+ 是正式可选路径**：tiled/clustered 光源剔除 + forward shading，用于 MSAA、竞技清晰度、透明物、VR/低带宽场景。
- **目标路径只有这两条**：两条路径共用场景数据、材质参数和光照契约，但 GBuffer/light-list 实现分开；不为旧 Forward 维护第二套美术内容。
- 当前代码里的旧 Forward 是实现遗留，不属于目标路径；Deferred/Forward+ 稳定后移除，不作为第三套正式路径保留。
- 两条路径都需要透明、粒子、ViewModel、UI 的前向叠加/合成 pass。

### 5.3 帧结构

```text
1. GBuffer Pass：Albedo+Metallic / Normal+Roughness / Emissive+MaterialID / Depth+Stencil
2. Stencil 洞口标记（传送门）
3. Lighting Pass（全屏读 GBuffer）
4. 阴影 Pass
5. 透明/粒子/ViewModel 前向叠加
6. 后处理（Bloom / SSAO / AA / 色调映射）
7. UI 合成
```

### 5.4 必备能力

MRT、DepthStencil、stencil 读写、全屏三角形、阴影贴图、斜裁剪面、逐视图 GBuffer/深度/skybox、后处理历史与抖动。

### 5.5 后端与代价

D3D11 先验证 Deferred，再迁移 D3D12/Vulkan。Deferred 代价：GBuffer 带宽、透明额外 pass、MSAA 不直接可用、递归传送门每视图都要 GBuffer。这些是接受项，不是改回 Forward 的理由。

---

## 6. 抗锯齿方案：现状与目标

### 6.1 当前 LuoEngine 已有

| 方式 | 当前状态 | 证据/位置 |
|---|---|---|
| **Off** | 可用 | `SceneAntialiasingMode.Off = 0` |
| **FXAA** | 可用，旧版/低端路径 | `SceneAntialiasingMode.Fxaa = 1`；`renderer_fxaa.h`、`PSFxaa`；旧 `FastApproximateAntialiasing` 字段兼容 |
| **SMAA 1x** | 可用，当前高质量基线 | `SceneAntialiasingMode.Smaa = 2`；官方 MIT SMAA 实现位于 `Engine/ThirdParty/SMAA`；`SmaaPass.hlsl` 四阶段；GPU/桥接证据已通过 |
| **MSAA** | 独立设置，当前只暴露 Off / 2× | `MsaaPolicy` 归一化；原生 `LuoRendererSetSamples` 支持 1/2/4/8，但设置菜单只给 Off/2×；关卡可强制 |
| **TAA** | 未启用，UI 标签是占位 | 设置菜单有 “TAA” 标签，但枚举只有 0–2，原生 `SetAntialiasingMode` 拒绝 >2 |
| **FSR1 / Render Scale** | 已接入，但不是抗锯齿 | `SceneUpscalingMode.Linear/Fsr1`，只影响重建与边缘观感 |

原项目 URP 管线 High/Middle 为 `m_MSAA: 1`（关闭），Low 为 `m_MSAA: 2`；`QualitySettings.antiAliasing` 全为 0。也就是说原项目主档位并不依赖 MSAA。

### 6.2 目标决策

- **全部保留**：Off / MSAA / SMAA / FXAA / TSR 类时域超分都要有；普通 TAA 只作过渡或对照，不作为最终目标。
- **当前默认：SMAA 1x**。用户在 16:00 明确纠正：刚才说的“MSAA 默认”是口误，实际应为 **SMAA 默认**。SMAA 无历史拖影、运动清晰，符合 Source/GOKZ 运动判断，也适配 Deferred + Forward+ 双路径目标。
- **Deferred 目标默认：TSR 类时域超分**。Epic 官方把 TSR 定义为 *temporal upscaler*，且说明 “TSR's primary goal is upscaling”，但它包含内置空间抗锯齿和时域稳定机制，画质明显优于 UE4 时代普通 TAA。
- **边界**：渲染目标只有 Deferred 与 Forward+ 两条路径，旧 Forward 不是目标。MSAA 保留为可选模式，**不是全局默认**；它在 Forward+ 下可用，在 Deferred 下不作为主方案。当前默认 SMAA；Deferred 高画质默认 TSR；竞技/原版预设可选 Off/SMAA，Forward+ 路径可选 MSAA。
- TSR 类实现必须包含：投影抖动、逐视图历史、motion vectors、depth/velocity、视差/遮挡启发式、shading rejection、flickering analysis、history resurrection、尺寸/场景切换清历史、透明/粒子/ViewModel 单独验证、传送门递归视图的独立历史与 portal transform 后重投影。
- **普通 TAA 仅作过渡或对照**，不再作为最终方案；如果实现顺序上先做简单 TAA，也必须明确标记为中间验证，不能当最终 AA 签收。
- **低端回退：FXAA**；**空间方案：SMAA 1x**，只解决几何边缘、无历史拖影，适合原画面对照和竞技模式。
- FSR1/渲染比例是补充手段，不能当抗锯齿替代品；FSR2/3 类时域超分与 TSR 同属重建路线，但当前项目未接。
- Dithering 只解决色带，不解决几何锯齿。

### 6.3 TSR 可行性评估

**结论：有能力实现，但不是给 SMAA 加一个 pass，而是要建一套时域渲染子系统。**

现有基础：

- D3D11/HLSL + SM5 compute/UAV 足以承载时域重建；未来 D3D12/Vulkan 更合适。
- 已有 depth texture、多 RenderTarget、多视图、clip plane、SMAA 四阶段、FXAA、FSR1(EASU/RCAS)、后处理链。
- Jolt 已暴露刚体 pose/velocity；游戏侧有 SourcePlayer 运动状态，可以为动态物体提供运动向量。
- 架构是 C# 主体 + C++ 原生渲染热点，符合 TSR 这种计算密集模块的实现位置。

必须补齐：

1. 投影抖动（subpixel jitter）与稳定的上一帧矩阵。
2. velocity buffer：静态几何、动态刚体、粒子、透明物、ViewModel 各自策略。
3. history ping-pong buffer、逐视图历史（主视图 + 每个传送门递归视图）。
4. disocclusion/视差检测、depth/velocity 重投影、history validation。
5. shading rejection、flicker analysis，避免 SSAO/阴影/粒子/光照的高频闪烁被错误累积。
6. 渲染比例/动态分辨率联动；TSR 在后处理链中的位置必须固定（通常深度/不透明/DOF 后，bloom/motion blur 等之前按证据调整）。
7. 场景切换、传送门穿越、分辨率变化、暂停/恢复时清历史或重建历史。
8. UI 不参与时域累积；透明/粒子/蒙皮需要单独验证与 rejection mask。
9. 完整 GPU trace、固定机位与动态画面回归证据，防止 ghosting、拖影、细节丢失。

因此：**TSR 值得做，也做得起，但必须作为独立渲染工作流里程碑，不能和“修一个 antialias 开关”混为一谈。** 在完成前，MSAA/SMAA 继续承担默认和对照职责。

---

## 7. 材质与传送门

### 7.1 材质与着色器统一方案

**目标：一套材质契约 + 两个渲染路径入口 + 受控 shader 变体。** 不做 UE5 那种图表、虚拟纹理、自动变体爆炸；也不只做几个硬编码 shader。

#### 7.1.1 Material 数据契约

```text
Material {
  uint   Id;              // 稳定 MaterialId，决定程序化分支/统计
  uint   FeatureMask;     // 受控 bit：BASE_MAP/NORMAL_MAP/ORM/EMISSIVE/ALPHA_CLIP/TRANSPARENT/TWO_SIDED/UNLIT/PROCEDURAL...
  float4 Params[8];       // BaseColor、Emission、UV Transform、程序化参数、AlphaCutoff...
  Handle Textures[4];     // BaseColor / Normal / ORM(Metal+Rough+AO) / Emission
  BlendState, DepthState, CullMode, RenderQueue
}
```

- 只保留 4 个材质贴图槽；shadow、lightmap、IBL、SSAO 等是**引擎纹理**，不占材质槽。
- `Params` 是统一 float4 数组，C# 侧用强类型包装，避免每个材质一组 HLSL cbuffer。
- `FeatureMask` 位数受限（建议 8–12 bit），不允许任意布尔组合生成无限变体。

#### 7.1.2 能力分层

| 层 | 内容 |
|---|---|
| Tier 0 Unlit | 颜色/贴图、透明、UI/调试 |
| Tier 1 Standard Lit | BaseColor、Normal、Metallic、Roughness/Smoothness、AO、Emission、AlphaClip/Blend、UV 变换 |
| Tier 2 Procedural | 用 `MaterialId + Params` 生成 albedo/normal/roughness，替代大量贴图 |
| Tier 3 Special | Decal、Particle、Portal surface、SurfaceEffect、Skybox；共用 uniform 布局，但独立 entry |

基础项必须覆盖当前 LUO 实际使用的 Unity Lit 子集；subsurface、hair、cloth、虚拟纹理、复杂分层材质暂不做。

#### 7.1.3 Shader 文件组织

```text
Common.hlsl          数学/色彩空间/BRDF/采样
MaterialCommon.hlsl  MaterialData 解码 + EvaluateMaterial() → SurfaceData
GBuffer.hlsl         Deferred 主路径：写 GBuffer
Lighting.hlsl        Deferred 全屏光照
ForwardPlus.hlsl     Forward+ 路径：clustered light list + 同一 EvaluateMaterial()
Post.hlsl / SmaaPass.hlsl / Upscale.hlsl / Sky.hlsl / Decal.hlsl / Particles.hlsl / Sprite.hlsl
```

关键规则：**Deferred 和 Forward+ 共用同一 `Material.cb` 和 `EvaluateMaterial()`**，只是入口和光照取光方式不同。这样程序化材质只写一次，不会出现两套材质语义。

#### 7.1.4 编译与变体

- 离线编译（D3D11 用 fxc，D3D12/Vulkan 用 DXC），运行时只加载编译后的 shader 二进制。
- Variant key = `RenderPath × Pass × FeatureTier × QualityFlag`，目标总量控制在几十个，不按单个 bool 爆炸。
- C# 材质编译器负责 schema 校验、生成 HLSL include/constant layout、缓存 shader bytes。
- 禁止运行时拼接 HLSL 字符串。

#### 7.1.5 与 TSR / 传送门 / 原画面对照的关系

- TSR 需要 motion vector pass：静态几何、动态刚体、粒子、透明物、ViewModel 各自策略；材质动画（UV 滚动等）要标记或参与 rejection，否则历史帧会闪。
- GBuffer 需要为 TSR 保留稳定的 depth/velocity/object id 信息，便于遮挡判断与历史验证。
- 传送门不是材质类型，是视图级 stencil/clip plane；递归视图共用材质契约，但历史必须逐视图独立。
- 第一阶段用 Unity Lit 子集复刻做固定机位对照；第二阶段再把高频贴图材质替换为程序化 MaterialId 分支。

**结论：这不是 UE5 简化版，而是“够用、统一、可验证”的材质系统。** 基础 PBR 都有，扩展靠 MaterialId 和受控 feature bits，不靠图编辑器和无限 shader 变体。

#### 7.1.6 当前实现状态与 Unity 对接

用户明确仍需与 Unity 对接：Unity 项目作为**来源、导出器、固定机位对照与验收基准**；运行时仍不依赖 Unity。当前 `Engine/Shaders/Lit.hlsl` 实现的是 **Unity URP Lit 子集复刻（parity mode）**，不是最终美术目标：

- Forward 路径逐物体着色
- BaseColor / Normal / MetalSmooth / Occlusion / Emission 贴图语义
- 4% dielectric F0 的 metallic workflow
- 直接光使用 compact GGX 近似；`roughness = (1 - smoothness)^2`
- 直接光按 Unity light units 计算，所以会保留 Unity 那种“高 smoothness 高光又大又亮”的观感
- 另有 ambient probe、local lights、shadow、lightmap、IBL、SSAO、emission、surface effect、skinning

因此用户看到的“Unity 直接光丑、smoothness 容易爆高光”，**当前是刻意对齐原画面的结果**，不是材质系统做错了。

最终采用双 Lighting Mode：

| Mode | 用途 |
|---|---|
| `UnityLitParity` | 对齐 Unity 原画面，作为验收基准，不追求好看 |
| `LuoLitTuned` | 最终默认；保留基础 PBR 但修正观感：更完整的 GGX + Smith visibility + Schlick Fresnel、roughness 重映射与最小粗糙度、direct/specular scale、灯光强度分离、tone mapping/exposure 调整 |

注意：曝光和“光照刺眼”不全在材质里，tonemapping、exposure、light intensity、IBL 强度都要作为独立可控参数；不能靠乱改 smoothness 掩盖。

#### 7.1.7 光照算法来源与材质实例

**光照结论：保留 Lit 的“形式”，替换 Lit 的“算法”；UE / CS2 只能借鉴算法和工程做法，不能承诺源码级画面一致。**

1. **UE 光照可以吸收什么**
   - 可以直接吸收的是公开的物理渲染算法：完整 GGX NDF、Smith 高度相关 visibility、Schlick Fresnel、能量守恒、direct/IBL 分离、roughness 下限与重映射、specular occlusion、灯光单位与曝光/tonemapping 分离。
   - 矩形光如果要做，可用 LTC（面积光）路线；第一版先不做 Lumen、Nanite、虚拟阴影贴图、虚拟纹理、虚拟几何体、完整 GI。
   - UE 的好看不是单一 BRDF 带来的，而是 BRDF + 曝光/tonemapping + IBL + 阴影/接触阴影 + GI/SSAO + TSR 时域稳定共同作用。我们只搬可验证、可负担的部分。

2. **CS2 光照怎么参考**
   - 没有源码，只能做**行为级参考**：高光短促清晰、材质可读性优先、环境光与直接光分离、不过度 GI、避免历史拖影。
   - 不能声称“复刻 CS2 光照算法”，只能说“以 CS2 的公开画面特征作为调参和 A/B 对照目标”。
   - CS2 支持 MSAA 且没有 TAA，说明它的观感依赖空间清晰度和阴影/高光控制，而不是时域重建；我们的 Deferred 目标用 TSR 解决逐帧稳定性，但不应把画面调成重度拖影。

3. **其他值得参考的模型**
   - **Disney/Burley BRDF**：理论参考，参数多，不直接整套搬。
   - **Google Filament**：开源实用 PBR，工程默认值与 cbuffer 组织很适合参考。
   - **UE4/UE5 默认 Lit**：参数语义和调参思路参考；Lumen 级 GI 不作为第一版目标。
   - 最终路线：**UE 式改进 PBR 核心 + Filament 式实用默认值 + Unity Lit 数据形态**。仍叫 Lit，但底层不是当前 Unity 的 compact GGX 观感。

4. **Lit 结构保留，算法双模式**
   - 输入保持 BaseColor / Normal / Metallic / Smoothness / AO / Emission，材质契约不裂开。
   - `UnityLitParity`：继续对齐 Unity 原画面，是验收基准，不追求好看。
   - `LuoLitTuned`：最终默认；替换 BRDF、roughness 重映射、direct/specular scale、灯光强度、exposure 与 tonemapping，但所有改动必须有固定机位 A/B 与回滚证据。
   - **不能靠乱改 smoothness 掩盖曝光和灯光单位问题**；曝光、light intensity、IBL 强度、tonemapping 都要独立可控。

5. **Unity 有没有 Unreal 式材质实例**
   - Unity 没有 Unreal 那种 `Material` + `MaterialInstance` 父子资产体系。Unity 的 `Material` 本身就是“Shader + 一组属性”；同一 Shader 可以建很多 Material 资产。
   - `MaterialPropertyBlock` 可以给单个 Renderer 做属性覆盖，不必新建 Material 资产；但 Unity 官方文档明确警告它与 SRP Batcher 不兼容，在 URP/HDRP/自定义 SRP 中很可能降低性能。
   - SRP Batcher 的核心是**同一 shader variant 下减少渲染状态切换**，材质数据常驻 GPU 内存；它鼓励“少 shader variant、多材质”，而不是“每个对象一个特殊材质块”。

6. **自研引擎的材质实例方案**
   - 采用 `MaterialTemplate` + `MaterialInstance`：模板拥有 shader variant、FeatureMask 布局、默认参数/纹理/渲染状态；实例只保存模板引用、override 和稳定 GPU slot。
   - 实例 flatten 到固定布局 cbuffer；**批处理键 = shader variant + template + pipeline state + texture set**，不能把每个 instance 都当独立 draw state。
   - 禁止 MaterialPropertyBlock 式的“逐 Renderer 偷偷改材质并打断批处理”；需要逐对象差异时走独立的 ObjectData cbuffer。
   - 材质实例的价值是降低重复配置、让批量覆盖/热更新/调试可控；**它不会自动减少 draw call**。真正收益来自稳定布局、排序、常驻 GPU 材质数据、纹理数组/bindless（后续）和受控变体。
   - 模板热重载时重建依赖实例；实例 override 必须过 schema 校验，不允许运行时拼 HLSL 或生成无限变体。

### 7.2 传送门

- 渲染：洞口写 stencil mask；stencil 内用传送相机矩阵再走 GBuffer+Lighting；深度清除/恢复；斜裁剪；递归 1–2 层；逐视图 skybox。
- 碰撞/穿越：直接移植 CSGO 源码。`PortalTransformMath` 共享一份；玩家穿越做位姿/速度变换；物体穿越用克隆体；放置用射线命中 + 墙体 carve。
- 源码：`ThirdParty/cstrike15_src-master/game/client/portal/`、`game/shared/`；GOKZ 源码 `ThirdParty/gokz-master/`。

### 7.3 优化策略：按“实测最优”分层推进，不做炫技堆料

用户新决策（16:28）：方案按**最优方案**来；行业先进优化都要评估，材质实例这类有实际收益的机制必须保留。这里“最优”定义为：在 LUO 完整功能、Deferred/Forward+、传送门递归、D3D11→D3D12/Vulkan、C# 主体 + C++ 热点的真实约束下，**单位成本收益最高且可验证**的方案；不是把所有技术名词一次性塞进引擎。

#### 7.3.1 已定保留项

- `MaterialTemplate` + `MaterialInstance`：保留，已有明确收益；稳定 cbuffer、常驻 GPU 材质数据、受控变体。
- 按 `shader variant + template + pipeline state + texture set` 排序，减少 render state 切换；同 shader variant 下允许多材质。
- Instancing / static batching / LOD / mesh 简化：静态世界和重复物件的基础批处理手段。
- Z-prepass 与 HZB 遮挡剔除：先挡住不可见几何，再进 GBuffer/Forward+。
- Tiled/Clustered 光源剔除：Deferred 用 tiled lighting，Forward+ 用 clustered light list。
- TSR + 动态分辨率：时域稳定与像素成本优化；竞技/原版预设可退回 SMAA/Off。
- 传送门逐视图剔除、递归预算、逐视图 HZB 与历史：递归视图不能整场景重画。
- 所有优化均走 profile → A/B → 回滚 → 增量推进；不因“听起来先进”直接改生产代码。

#### 7.3.2 分层技术清单

| Tier | 技术 | 采用条件与边界 |
|---|---|---|
| Tier 0 必做基线 | 数据导向 C#（struct/Span/ArrayPool/对象池、零每帧分配）、稳定 C ABI、C++ 仅 profile 热点 | 先保证正确性和低分配；C++ 只在热点占明显帧时间且 C# 优化到极限后下沉 |
| Tier 0 必做基线 | 材质模板/实例、persistent CB、排序、instancing、static batching、LOD、Z-prepass、HZB | D3D11 也能做；是 CPU/GPU 双向基础收益 |
| Tier 0 必做基线 | 稳定 CSM、静态阴影缓存、按对象阴影开关、接触阴影/SSAO | 阴影是质量/成本大头，先缓存与裁剪，不上全场景 RT 阴影 |
| Tier 1 默认目标 | Compute visibility + indirect draw（D3D12 `ExecuteIndirect` / Vulkan MDI），D3D11 用 instanced batching 回退 | 后端具备后启用；先从静态世界和重复网格开始 |
| Tier 1 默认目标 | Bindless/descriptor indexing 或 texture array/atlas | 减少纹理绑定与状态切换；D3D12/Vulkan 为 bindless，D3D11 用 texture array 近似 |
| Tier 1 默认目标 | GPU 粒子剔除/更新、逐视图 portal visibility graph、异步计算预算 | 粒子和传送门递归是 LUO 特有热点，优先于通用炫技 |
| Tier 2 可选高画质 | Mesh Shaders / cluster geometry / Nanite-like virtual geometry | 仅 D3D12/Vulkan；适合密集静态世界，不在第一版，不上“完整 Nanite” |
| Tier 2 可选高画质 | 硬件 RT 阴影 / RTGI / 硬件加速 DDGI ray update | 仅高配与高端后端；必须可关闭，不能成为最低配置门槛 |
| Tier 2 可选高画质 | Visibility Buffer、Virtual Texture/Sparse Resource、Work Graphs | 只做技术评估和小规模试验；未通过 A/B 不进主线 |

**明确不进第一版**：Lumen 全量、Nanite 全量、强制硬件光追、不可回滚的 ML 超分绑定、无限 shader 变体、图编辑器式材质系统。它们可以先建接口，但不能阻塞当前 correctness 与 parity 阶段。

### 7.4 全局光照：烘焙基线 + DDGI 动态目标

#### 7.4.1 事实澄清

URP 不是“完全没有 GI”：它支持烘焙 lightmap、light probe、reflection probe、ambient SH 等预计算/近似 GI；缺的是 Lumen 那种动态 GI / 高质量 SSGI。用户说的“URP 没有全局光照”应理解为：**没有我们想要的动态、可读、可控的 GI**。自研引擎运行时不依赖 Unity，但可以把 Unity 当离线导出器使用。

#### 7.4.2 GI 数据契约

```text
LightmapAtlas + DirectionalMap
SH / IrradianceProbeVolume
ReflectionProbe / PrefilteredIBL
Emissive GI contribution（可选）
GI Intensity / AO Strength / Reflection Scale（材质实例 override）
```

- 这些是**引擎纹理/引擎数据**，不占 `Textures[4]` 材质槽。
- `UnityLitParity` 使用 Unity 烘焙结果做严格对照。
- `LuoLitTuned` 使用同一数据但可调 GI 强度、AO 强度、反射强度、天空环境光和曝光。
- 动态物体采样 SH/irradiance probe；静态物体采样 lightmap + directional map。
- 动态光源不能靠 baked lightmap 响应；需要 DDGI 或局部近似。

#### 7.4.3 分层 GI 路线

| Tier | 内容 | 用途 |
|---|---|---|
| Tier 0 Parity | 复用 Unity 导出的 lightmap、directional map、SH probe、reflection probe/IBL | 固定机位验收；最低风险；运行时仍不依赖 Unity |
| Tier 1 默认 | Tier 0 + GTAO/SSAO + 接触阴影 + 可选 SSR + 天空环境光 + TSR 稳定 | 当前推荐的默认画质；成本低、可控、适合 Source/GOKZ 运动清晰度 |
| Tier 2 动态 | DDGI probe volume：irradiance + distance octahedral maps，compute 更新，时间滤波，脏区域更新 | 动态光源/动态物体间接光；软件 BVH 先做，硬件 RT 加速后置 |
| Tier 3 高画质 | 硬件 RT GI / Lumen-like screen traces + global distance field / 多体积 DDGI | 不作为第一版门槛；只在高端后端与高配预设开放 |

#### 7.4.4 DDGI 实施要点

- 按房间/传送门扇区布置 probe volume，而不是一张覆盖全图的均匀网格。
- 每个 probe 存 octahedral irradiance 与 distance；采样时做 trilinear + normal offset + 有效性/距离遮挡判断。
- 每帧只更新相机附近、灯光变化或几何变化标记的脏 probe；静态场景可冻结。
- 与 TSR 联动：GI 更新本身有时域噪声，必须进入 shading rejection / history validation，不能直接让 TSR 累积错误。
- 传送门必须特殊处理：不能让 probe 光线穿墙采样；门两侧用独立 volume 或按 portal visibility 变换/裁剪 rays；穿越时做 volume blend，避免亮度跳变。
- 先做 diffuse indirect；specular indirect 继续用 reflection probe/SSR，不追求一步到位。

#### 7.4.5 验收

- 固定机位对齐 Unity 烘焙结果（`UnityLitParity`）。
- 动态物体走过 lightmap/probe 边界不跳变。
- 移动光源、开关灯、传送门穿越、递归视图分别验证。
- 提供 GI 开关与质量档；记录 GPU trace 和 MAE/视觉证据，不靠“看起来更高级”签收。

#### 7.4.6 方案选型：HDRP / Lumen / Raymarching / DDGI 怎么选

用户确认第一阶段不需要动态 GI，但要求判断“哪个方案最好”。结论：**没有跨项目绝对最好，只有最适合本项目的组合**。本项目选择：第一阶段 GI Off / 烘焙 parity；第二阶段烘焙 + GTAO/SSR；动态阶段 DDGI；不照搬 HDRP，不复制 Lumen，不把 raymarching 当完整主 GI。

| 方案 | 本质 | 优点 | 代价/坑 | 本项目定位 |
|---|---|---|---|---|
| 烘焙 GI | 离线预计算 lightmap / probe | 运行时最便宜、稳定、可严格 parity | 不能响应动态灯光/物体；烘焙慢 | **基线与验收** |
| HDRP SSGI | 屏幕空间深度/颜色反弹 | 便宜、动态、易接 Deferred | 只看屏幕内，漏屏外/被遮挡反弹；噪声与拖影 | Tier 1 辅助，不做主 GI |
| HDRP RTGI | 硬件 RT GI | 质量高 | DXR/高端 GPU、成本高，绑定 Unity HDRP | 只参考思想，不采用整套 |
| UE5 Lumen | surface cache + screen probes + radiance cache + software/hardware tracing | 动态质量上限高，工业级系统 | 极复杂；依赖 mesh distance fields / TSR / DX12 SM6；官方说明与 forward shading 不兼容；漏光/滞后/boiling；无源码 | **不复制整套**，只借鉴缓存/探针/时域复用 |
| Raymarching GI | SDF / voxel / distance field 中步进光线 | 无 RT 硬件也能做，可控 | 漏光、细节丢失、体积/方块感；成本不稳定；传送门需可见性处理 | 做 AO/接触阴影/局部间接，不做全场景唯一 GI |
| DDGI | probe grid + irradiance/distance octahedral maps | 动态 diffuse，规模可控，软件/硬件 RT 可混用 | 要管 probe 布点、时间滤波、漏光；主要解决漫反射 | **动态 GI 主目标** |
| 路径追踪 | 完整渲染方程 | 质量天花板 | 实时成本不可行 | 离线 bake 参考，不进实时 |

选择理由：

1. **不照搬 HDRP**：HDRP 的 SSGI/RTGI 与 Unity 管线绑定；我们运行时不依赖 Unity。可借鉴 SSGI 作为辅助、RTGI 作为高画质思想。
2. **不复制 Lumen**：Lumen 是系统级工程，不是单个 shader；它依赖 surface cache、screen probes、radiance cache、mesh distance fields、TSR 和大量内容约束，还与 forward shading 不兼容。我们的 Forward+ 可选路径和传送门递归视图会让 Lumen 式全局缓存更难保证正确。
3. **不把 raymarching 当完整 GI**：raymarching 是一类方法，不是“最好方案”。SDF/voxel 表示会丢细节、漏光，对传送门拓扑不友好；更适合 GTAO/接触阴影/局部间接。
4. **DDGI 是折中最优**：可控、动态、可渐进实施；先从软件 BVH + 房间/传送门扇区 probe 开始，后续再用硬件 RT 加速 ray update。它同时保留与 TSR、portal visibility 对接的接口。
5. **第一阶段确实不需要动态 GI**：先把烘焙 parity、材质、Deferred/Forward+、SMAA/TSR 和传送门做对；动态 GI 作为独立里程碑，不阻塞 correctness。

### 7.5 阴影方案：第一版稳定优先，目标 CSM + 接触阴影

#### 7.5.1 当前实现事实

- D3D11 单张方向光 shadow map，默认 `2048`，原生支持 `1024 / 2048 / 4096`。
- `ShadowMatrix()` 把当前所有投影物体包围盒拟合到一张正交阴影图，并做 texel snapping，避免相机移动时阴影游动。
- `ShadowPass()` 渲染投影物体；支持 skinned shadow 与 alpha-clip 的 `PSShadow`。
- `LUO_RENDER_NO_SHADOW`、`ScreenTexture`、透明且非 alpha-clip 物体不投影；原项目 Test_A/B/C 方向光 `m_Shadows.m_Type = 0`，独立版默认仍投影，固定机位 parity 用 `NonShadowCasters` 关掉投射来对齐。
- `Lit.hlsl` 使用固定 3×3 PCF、comparison sampler、斜率相关 bias：
  ```hlsl
  bias = max(.00035, .0015 * (1 - saturate(dot(normal, toLight))))
  ```
- 没有 CSM、点光/聚光阴影图集、静态阴影缓存、PCSS、接触阴影、硬件 RT 阴影，也没有专门的逐传送门视图阴影策略。

#### 7.5.2 第一版阴影决策

第一版不做阴影系统升级。理由：

- 原项目 Test_A/B/C 方向光本身不投影；
- 当前场景规模小，单张正交图 + texel snapping + 3×3 PCF 足够做 parity；
- 先把 Deferred、材质、菜单、传送门、发布包和演示闭环做稳，阴影升级不是第一版阻塞项。

第一版必须做到：

- 尊重原项目 `m_Shadows.m_Type` / `NonShadowCasters`；
- 1024/2048/4096 设置能保存恢复；
- 阴影不闪烁、不 acne、不 peter-panning；
- 传送门主视图和递归视图都传同一套投影集合；
- 固定机位证据记录阴影开/关差异，不把“独立版默认投影”误判成 parity 失败。

#### 7.5.3 最终目标阴影（后续阶段，不进首版）

用户 21:00 明确首版范围到此固定，阴影作为后续阶段。这里定义的是**后续统一方案**，不是首版任务。

“统一”不是说所有物体共用一张 shadow map，而是：

```text
同一套阴影契约 + 同一套 cascade/atlas 调度 + 按材质分类的投影策略
```

| Tier | 内容 | 用途 |
|---|---|---|
| Tier 0 基线（首版） | 单方向光 shadow map + texel snapping + 3×3 PCF | 第一版与原项目 parity，不再扩展 |
| Tier 1 默认（后续） | 稳定 CSM（3–4 cascades）+ 5×5 PCF + cascade fade + 静态阴影缓存 + 接触阴影/GTAO | 大场景、远景阴影、动态物体 |
| Tier 1 默认（后续） | 阴影图集：点光 cube shadow、聚光 2D shadow，按 light id 引用 slice | 局部光源 |
| Tier 2 可选（后续） | Masked / Translucent / Water 专用投影策略 + PCSS / SMRT 式接触硬化 | 半透膜、水面、植被、面积光软化 |
| Tier 2 可选（后续） | VSM-lite 分页 shadow atlas | 大范围动态物体，先验证收益再上 |
| Tier 3 高配（后续） | 硬件 RT 阴影 / ray-traced contact shadows | D3D12/Vulkan 高配，可关闭 |

不照搬 UE VSM：UE 官方文档把 VSM 定位为 Nanite/Lumen/大世界路径，16k 虚拟图、clipmap、128×128 页和缓存/失效体系成本很高；官方也明确 translucent 高质量阴影有高开销、projective aliasing 没有简单解法。我们项目没有 Nanite，场景规模小，先用稳定 CSM + 分类策略解决问题，再按 profile 决定是否上 VSM-lite。

#### 7.5.4 典型阴影问题的统一归因

| 现象 | 主要根因 | 统一修正 |
|---|---|---|
| 边缘锯齿 / 游动 | cascade 纹素密度不足、cascade 中心未 texel snap、PCF 采样随相机抖动 | 世界空间 texel snapping；固定 cascade split；cascade fade；5×5 PCF + blue-noise 旋转核；TSR 历史验证 |
| 阴影 acne / 条纹 | depth bias 太小、slope 关系没处理、shading normal 与几何 normal 不一致 | slope-scale depth bias + normal offset bias 分离；front-face culling 仅用于合适类别；低模用更高 shadow LOD，不全局加大 bias |
| 接触空隙 / peter-panning | bias 或 normal offset 过大、bounds 过紧、接触区域纹素不足 | bias 分离并逐类调；保留精确 bounds；屏幕空间接触阴影补近场；不要用“大 bias”掩盖 acne |
| 漏光 / 阴影断开 | 单深度层只记录最近遮挡、透明物体不写深度、WPO/PDO 导致失效或包围盒错误 | 透明/水面不进普通不透明 shadow pass；bounds 必须按位移扩展；WPO 远距离禁用；必要时 stochastic/dithered mask |
| 与物体不对齐 | shadow matrix 不统一、cascade 视锥/reversed-Z/viewport 不一致、传送门视图误用主视图 slice | 每个视图各自构建 LightShadowSlice；主视图和门视图共享同一 light 参数但独立裁剪；提供 cascade tint / atlas rect debug 视图 |
| 水面 / 半透膜异常 | 半透明没有稳定深度；水材质常带 WPO；UE VSM 对 translucent 也是全局高成本策略 | 水面主要作为 Receiver，在 water shader 里接收阴影；投影用简化 proxy plane / dithered opacity mask；半透膜按材质指定 `TranslucentShadowMode` |
| 低模 terminator | 平滑法线与几何面不一致，高分辨率阴影反而放大问题 | 提高 shadow LOD 面数；normal bias 只对该类材质放大；不牺牲全局细节 |

#### 7.5.5 水面与半透明统一策略

- `Opaque`：进普通 shadow map，alpha-clip 走 `PSShadow` / alpha-to-coverage，保留正确深度。
- `Masked`：阴影裁剪阈值与材质 alpha cutoff 同源；MSAA 时用 alpha-to-coverage，TSR 时用 blue-noise/dither 稳定边缘。
- `Foliage`：高分辨率 CSM 代价高，优先接触阴影 + 远距离关闭投射；避免每帧大范围失效。
- `Translucent`：默认不投普通硬阴影。按材质配置 `TranslucentShadowMode = None / Dithered / Stochastic / Proxy`。
- `Water`：主要接收阴影；投影用低分辨率 proxy plane 或水面 shader 内的简化遮挡，不把整片水面塞进不透明 shadow pass。
- `ViewModel / PortalSurface`：单独分类，默认不污染世界阴影图集，避免近相机几何撑爆 cascade 精度。

#### 7.5.6 关键规则与调试视图

- **稳定优先**：cascade split 与 texel snapping 固定到世界空间；相机移动时阴影不能游动。
- **bias 分离**：depth bias、slope bias、normal offset 独立可调；禁止靠统一加大 bias 掩盖 acne。
- **逐视图**：主视图和每个传送门递归视图使用各自的相机裁剪与 cascade 选择；投影集合含 `NonShadowCasters` 过滤。
- **TSR 联动**：阴影抖动会变成时域噪声，必须进入 shading rejection / history validation。
- **静态/动态分离**：静态世界阴影可缓存；Jolt 动态物体和玩家相关投影每帧更新。
- **必须提供调试视图**：cascade tint、atlas rect、bias 热图、caster bounds、invalidated page、translucent mask、portal-view cascade。

阴影数据契约：

```text
ShadowAtlas
LightShadowSlice {
  lightId, type, cascadeIndex, atlasRect,
  viewProj, splitNear, splitFar,
  depthBias, slopeBias, normalOffsetScale
}
PerObject {
  CastShadow, ReceiveShadow, CascadeMask,
  ShadowClass: Opaque | Masked | Translucent | Water | Foliage | ViewModel | PortalSurface,
  TranslucentShadowMode: None | Dithered | Stochastic | Proxy
}
```

#### 7.5.7 参考来源与先进方案池

**Source 参考（已核对公开资料）**：

- Source 1 的 `env_projectedtexture` 是实时动态光，可带 shadow mapping；Portal 2 分支提升了默认分辨率、边缘过滤和静态物体阴影缓存，并提供 `shadowquality` 低/高两档。
- Valve 官方资料说明 stock Source 游戏通常一个 PVS 内只允许一张 shadow map（包括玩家手电）；这说明 Source 的设计重点是**少量阴影图 + 可见性预算 + 静态缓存**，不是无限精度。
- CS:GO 有 `env_cascade_light`，但公开文档只说明它和 projected texture 之间没有平滑过渡，并未完整公开 cascade 数量、切分和过滤细节。
- 因此 D29 参考的是 Source 的**工程思想**，不照搬 Source 1 的 PVS 单图限制或老 projected texture 路径。后续真正实现阴影时，按 D28 先读本地 Source 源码中与阴影相关的实际实现，再决定具体参数；不把未公开细节猜成既定方案。

**其他先进方案池**：

| 方案 | 优势 | 代价 / 风险 | 本项目定位 |
|---|---|---|---|
| Stable CSM | 解决透视阴影锯齿，工程成熟，成本可控 | cascade split 和 bias 需要仔细调 | 后续 Tier 1 主路径 |
| Shadow Atlas + Clipmap | 统一管理局部光和大范围方向光 | 分页/矩形分配复杂 | 后续 Tier 1–2 |
| VSM / Virtual Shadow Maps | 极高有效分辨率，UE5 与 Nanite 配合强 | 16k 虚拟图、页缓存/失效、Nanite 耦合、成本高 | 后续 Tier 2 VSM-lite，先 profile |
| PCSS / SMRT 式软化 | 接触硬化、半影更自然 | 采样成本、噪声、需要时域稳定 | 后续 Tier 2 |
| Contact Shadows / SSCS | 补近场接触空隙，成本相对低 | 屏幕空间外信息缺失 | 后续 Tier 1 辅助 |
| Distance Field Shadows | 大型静态几何软阴影稳定 | 近似、细节丢失、动态物体弱 | 只在特定场景验证 |
| Deep Shadow Maps / Deep Opacity Maps | 适合头发、植被、半透明体的层次遮挡 | 存储和采样复杂，偏重 | 不作为主路径 |
| EVSM / MSM | 基于矩的软阴影，单次采样可做柔和效果 | light bleeding、数值范围问题 | 备选，不默认 |
| Ray-traced Shadows | 质量最高，接触和遮挡最准确 | 硬件/后端要求高，成本大 | 后续 Tier 3 高配可选 |
| Baked Shadowmask / Lightmap | 静态场景最稳，运行时几乎免费 | 动态物体不覆盖 | 保持为 GI/静态基线 |
| Temporal Shadow Accumulation | 与 TSR 联动，抑制阴影闪烁 | 历史验证复杂，易拖影 | 后续 TSR 阶段必须处理 |

**结论**：先进方案很多，但本项目不按“名词堆叠”选。后续顺序是先把 Stable CSM + atlas + contact + 分类策略做对，再按 profile 决定 PCSS/SMRT、VSM-lite、distance field 或 RT shadows。Deep shadow maps / EVSM / MSM 记录下来，只有出现头发/植被/半透明等特定需求时再评估。

---

## 8. 运动、碰撞与物理

### 8.1 三层架构：玩家 / 静态世界 / 动态物体（D33 收紧，第一版即硬门槛）

| 对象 | 终局方案（第一版必须实现） | 当前实现状态（2026-12-22） |
|---|---|---|
| 玩家 | Source 原生 hull 运动，照搬 `gamemovement.cpp`（128Hz、ClipVelocity/TryPlayerMove/StepMove） | `SourcePlayer.cs` 逻辑已是 Source 语义，保留 |
| 静态世界 | **Source 原生 BSP/brush + plane/hull trace** | **已实现**：`SourceBrushWorld.cs`，`SourcePlayer.Trace()` 已切过去 |
| 动态物体 | Jolt 刚体 | 已是 Jolt |
| 破坏碎块 | Jolt 动态物体特例 | 已是 Jolt |

**铁律 1：玩家永不被通用物理引擎求解。** 玩家只读物体位置当障碍，并向 Jolt 施加冲量；自己算位置和速度。

**铁律 2（D33）：静态世界的碰撞判定必须用 Source 原生 BSP/brush trace，不得用 Jolt MeshShape / ShapeCast 顶替。** Jolt 的职责范围严格限定在动态物体/碎块。理由：CSGO 的静态碰撞是 BSP 树 + brush/plane 的确定性查询，和通用物理引擎的 mesh 查询在 hit normal、fraction、角落/薄墙/斜面上行为不同；要复刻原版手感，静态 trace 必须走 Source 语义，不能用 Jolt 近似。

#### D33 实现落地（2026-12-22）

- **算法来源**：`Games/LUO/Movement/SourceBrushWorld.cs` 移植 `CM_ClipBoxToBrush`（`cstrike15_src-master/engine/cmodel.cpp:1511`）的 slab clipping：每个 brush side 按 `plane.dist + DotProductAbs(normal, extents)` 外扩，裁剪 [enter, leave] 区间，最大进入面的法线即接触法线。`DIST_EPSILON` 用 Source 的 `0.03125 HU` 换算到世界单位。
- **brush 构建**：静态 Box → 6 个有向 plane（应用 scale + rotation）；静态 Triangle Mesh → 每三角形一个封闭薄凸体（前面/后面/三条边 plane，边法线朝外，保证实体在 plane 负侧，符合 Source 约定）。动态体和 sensor 不建 brush。
- **接线**：`SourcePlayer` 新增可选 `entityBodies` 参数（entity→body，来自 `GameContext.Bodies`），`LuoGameModule` 两处构造点均传入。`Trace()` 把 Jolt 命中里的静态 brush body 过滤掉，改由 `SourceBrushWorld.SweepBoxAll` 提供静态命中，合并后沿用原有 portal / standable / 法线过滤。Source brush hit 跳过 Jolt convex-sweep 法线补偿（brush 法线已是精确 plane normal）。
- **边界**：Source brush 同时承担 Trace 与 Overlap：Overlap 移植 `CM_TestBoxInBrush` 的平面夹紧语义，hull 以 `Skin` 收缩，贴地 hull 的 signed 距离为正，不再把 spawn/贴地误判为嵌入；实际第一关与 PortalLab E2E 已通过。Jolt 只保留动态刚体求解（含动态/运动学 Mesh）与旧测试无 `entityBodies` 时的兼容路径；静态/动态 solid 的 Trace/Overlap、水体/触发器 sensor 查询、交互与喷漆射线均由 Source brush 回答。
- **验证**：`Tests/SourceBrushTrace` 单元测试 12 项（地面/墙/角落/擦肩/ignore/raycast/Mesh 三角形）全通过；第一关 E2E（通过 `GameSession` 真实加载 + `entityBodies`）验证了站立稳定在 y=0.5 不穿地、水平移动、撞墙精确停在 `face+radius`（`-27.6446` vs 期望 `-27.6452`）；Gameplay 216 passed/10 failed 与改动前基线完全一致（无回归）。
- **已补**：D33 逐 tick 差分证据见 `Out/D33-Collision-Differential-20261223-01/`（`differential.json` + README）：CS:GO `CM_ClipBoxToBrush`（sweep）与 `CM_TestBoxInBrush`（overlap）双 oracle vs `SourceBrushWorld`，9 场景（static×4、irregular Mesh/Sphere/Capsule、moving Dynamic Box/Kinematic 平台），真实 `SourcePlayer` 逐 tick 记录位置/速度/grounded/法线/ground body；sweep 失败 0、overlap 失败 0、Jolt 碰撞查询 0（GetPose 只用于动态/运动学物体）。补上了原“待补”的逐 tick 数值一致证据；Unity `SourceMovementCore` 运行时对照仍受编辑器未安装限制，以权威算法 oracle 替代（运动数学由 `compare_*.py` 覆盖）。

**为什么静态也要 Source 而不是继续用 Jolt**（用户 2026-12-22 反复确认）：用户明确“要最好的，第一版只是过渡，终局架构第一版就实现”。当前 Jolt 静态 trace 在功能上能挡住人，但不是 Source 语义，属于妥协。既然终局必须是 Source 原生，就不在第一版留妥协版本。Jolt 是被保留用于动态物理的成熟后端，不是玩家/静态碰撞的答案——这两层从一开始就该由 Source 负责。

**实现来源**：静态 BSP/brush 的结构与 trace 算法按 D30 参考矩阵从本地 Source 源码核对（用户已有源码），来源优先级按 D28：原 Unity 项目 > Source 源码 > 冻结文档 > 当前代码。不照搬未公开实现，不猜参数。

### 8.2 为什么不用通用物理接管玩家

通用求解器有迭代误差、逐 tick 不确定，bhop/贴墙跳/预加速会走样。LUO 原项目本身就停用 `CharacterController`、手写 `GokzKzTimerMovement`。Unity 用 PhysX 是为通用游戏需求；我们要复刻这一款游戏的原版手感。

### 8.3 锁步顺序

```text
1. 玩家 tick 开始（128Hz）
2. 玩家 trace 静态 + 动态（用上一 tick 快照）
3. 玩家接触 → 向 Jolt 施加限幅冲量
4. Jolt 更新刚体/碎块（固定 1/128）
5. 下一 tick 玩家读新位置
```

必防：时间步不同步、反馈震荡、移动平台（ground entity）。

### 8.4 GOKZ 参数与 Unity 关系

- 128Hz；HU→引擎单位比例 `52.4934383202`；`Process → Move → Finish`；`ClipVelocity`/`TryPlayerMove`；hull 72/54 HU；maxSpeed 250、预加速 276、perf 380 HU/s。
- 当前 LuoEngine 已有 `Games/LUO/Movement/SourcePlayer.cs`。
- 运行时与 Unity/PhysX 零关系；代码可借鉴，数据一次性迁移。Unity 3D 物理是 NVIDIA PhysX；Jolt 是独立 MIT C++ 物理库，不依赖 NVIDIA。

---

## 9. 其余系统

| 系统 | 目标 |
|---|---|
| 输入 | 动作映射 + 重绑定 JSON + 焦点仲裁 |
| 音频 | 播放/暂停/音量分组/Cue；当前 XAudio2 + Media Foundation 临时实现 |
| UI | 自绘 HUD + Imgui 调试；不引 uGUI/TMP 全套 |
| 场景 | glTF 或 JSON：实体/组件/Transform/引用 |
| 数据 | JSON 存档 + 键值设置 |
| 事件 | 轻量 Action 总线 + 序列化 Callable |
| Tag/Layer | 0–31 层、名称/Tag/位掩码、32×32 对称碰撞矩阵 |
| 工具链 | 从 Unity 导出 TagManager/DynamicsManager/Prefab 覆盖/对象 Layer-Tag |

---

## 10. 当前实现 → 目标演进

| 维度 | 当前（暂时） | 目标 |
|---|---|---|
| 核心 | C++ 原生模块 + C# .NET 8，C ABI | C# 主体，C++ profile 热点 |
| 图形 | D3D11 + HLSL | D3D12 / Vulkan |
| 渲染 | 当前代码旧 Forward（非目标） | **仅 Deferred + GBuffer 主路径 + Forward+ 可选路径** |
| 材质/光照 | Unity Lit 对照 | 程序化材质 + 模板/实例 + 双光照模式 |
| 优化 | 基础排序/批处理、少量 instancing | 分层实测最优：材质实例 + persistent CB + HZB/indirect draw/bindless/TSR/逐视图剔除 |
| 全局光照 | Unity 烘焙数据、基础 IBL/SSAO，动态 GI 缺失 | 烘焙 GI 基线 + GTAO/SSR 默认 + DDGI 动态目标 |
| 阴影 | 单张方向光 shadow map + 3×3 PCF + 1024/2048/4096 | 第一版保持；目标稳定 CSM + 接触阴影 + 阴影图集，RT 高配可选 |
| 抗锯齿 | SMAA/FXAA/Off + MSAA；TAA/Temporal 已实现但定位为过渡 | SMAA 基线 → TSR 类时域超分目标 → FXAA 回退 |
| 物理 | 玩家 Source hull + SourceBrushWorld 承担全部 static/dynamic/kinematic/不规则 solid Trace 与 Overlap + 门户 hull 查询 + 水体/触发器 sensor 查询；动态 Mesh 由 Jolt 求解 | 玩家 Source hull + Source 原生 BSP/brush 全量碰撞 + 动态物体 Jolt 锁步（D33，已落地；F2 逐 tick 差分证据见 `Out/D33-Collision-Differential-20261223-01/`） |
| 范围 | 完整范围，武器必须有 | 完整范围 |

原则：不推翻现有实现；目标是演进不是即刻重写；C# 优先不是教条；当前状态以 `PROJECT_PLAN.md` / `COORDINATION.md` 为准。

---

## 11. 工作流与正确性

- 游戏：`Games/LUO/**`、`Tests/Gameplay/**`、`Workstreams/02-Gameplay.md`、`Gameplay-Requests.md`、`FEATURE-INVENTORY.md`
- 渲染：`Engine/Native/src/renderer.cpp`、渲染私有头、`Engine/Shaders/**`、`Engine/Managed/Luo.Rendering/**`、`Tests/Rendering/**`、`Workstreams/01-Rendering.md`
- 集成：`Apps/Player/**`、`Engine/Managed/Luo.Engine/**`、`Luo.Runtime`、`Luo.Physics`、`Luo.Audio`、ABI、根构建、发布、`PROJECT_PLAN.md`
- 共享文件临时编辑必须先在 `COORDINATION.md` 写清文件、目的、编辑方、验证和交还条件。
- 阶段 A–F 完成门不变：范围清楚、功能闭环、引擎基础完整、画面符合、媒体验收、独立交付、操作可用、整体验收、三方签收。
- 文档决策不关闭任何开放门；任何迁移都先同一快照基线、profile、A/B、回滚，再增量推进。

---

## 12. 对话决策记录（决策来源）

| 时间 | 用户诉求/问题 | 固化结论 |
|---|---|---|
| 13:2x | 用 Codex 做自定义引擎，移植 LUO 全部功能 | 建立完整移植蓝图，范围含武器 |
| 13:5x | 要 Deferred、有 CSGO/GOKZ 源码、程序化材质、简易可扩展、C# 还是 C++ | 目标重置为 Deferred + 程序化材质 + C# 倾向 |
| 14:0x | 底层编译影响性能吗？Source/C++/AI 便利性，有没有最好语言 | C# 主体 + C++ 热点补位，profile 驱动 |
| 14:4x | Unity 碰撞 vs Source，能否结合，刚体/破坏，和 Unity 物理关系 | 两套并存：玩家 Source + 物体 Jolt，锁步；Unity 运行时零关系 |
| 15:1x | LuoEngine 就在同文件夹；当前选择是临时；Codex 默认 C++ 是否更优 | 当前实现 ≠ 目标；C++ 是路径依赖，不是更优证明 |
| 15:33 | 写详细理由，保证项目正确 | 三处文档写入 C# 优先详细论证，不改生产代码 |
| 15:34 | 应该是 Deferred，不需要 Forward，项目好像也用 Deferred | 核实默认 Deferred；目标只保留 Deferred 主路径 |
| 15:44 | 把对话记录成最终方案 | 建立本文件 |
| 15:47 | 抗锯齿现在有什么 | 固化 SMAA 当前基线、TAA 目标、FXAA 回退、MSAA 非 Deferred 目标 |
| 15:55 | 三角洲/TSR；TAA 太差；MSAA 是否太简单；CS2 现在是什么 | 目标从普通 TAA 改为 TSR 类时域超分；三角洲含 UE5 TSR/FSR2/DLSS/XeSS/TAA；CS2 支持 MSAA 2/4/8×；MSAA 简单但只解决几何边缘，不适配 Deferred 目标 |
| 16:00 | 口误纠正：应是 SMAA 默认；Deferred 已定 | 默认从 MSAA 改为 SMAA；MSAA 仅保留为可选模式；Deferred-only 不变；TSR 仍是 Deferred 高画质目标 |
| 16:01 | CS2 不是延迟渲染吗？ | 澄清术语：Source 2/CS2 不是纯 Deferred Shading + GBuffer 路径；若使用 deferred lighting/light prepass，最终着色仍可 Forward，因此能支持 MSAA。MSAA 与“纯 Deferred”不能画等号 |
| 16:07 | 要 Deferred 和 Forward+，Unity/ CS2 好像有 | 目标改为 **Deferred 主路径 + Forward+ 可选路径**；旧 Forward 不是目标。Unity 6 URP 有 Forward+/Deferred 可选；本原项目 URP 14.0.9 只有 Forward/Deferred，没有官方 Forward+。CS2 很可能属 Forward+/clustered-forward 类路线 |
| 16:09 | 我不是说只要 Deferred 和 Forward+ 吗 | 明确目标渲染路径**只有两条**：Deferred + Forward+；当前代码旧 Forward 仅为实现遗留，最终移除，不列为第三路径 |
| 16:1x | 虚幻/CS2 光照能否借鉴；Unity 有无材质实例 | 光照只吸收算法与工程做法，不做源码级复制；UE 式 GGX/Smith/Schlick 等进入 `LuoLitTuned`，CS2 仅作行为参考；Unity 无 UE 式 MaterialInstance，自研采用 Template + Instance 并维持 SRP Batcher 式稳定布局 |
| 16:28 | 方案要按最优方案；材质实例有优化应保留；行业先进优化和 URP 无 GI 怎么办 | 优化定为“实测最优、分层推进”：保留材质实例/persistent CB/排序实例化/LOD/HZB/TSR/逐视图剔除，GPU-driven、bindless、mesh shader、硬件 RT 按 profile 与后端分级纳入；GI 定为烘焙 lightmap+SH probe+reflection probe/IBL 基线，GTAO/SSR 默认，DDGI 动态目标，Lumen/Nanite 全量不进第一版 |
| 16:34 | 一开始不需要 GI；HDRP/Lumen/raymarching 哪个最好，怎么选 | 明确“没有跨项目绝对最好”：第一阶段 GI Off/烘焙 parity；第二阶段烘焙+GTAO/SSR；动态阶段 DDGI。不照搬 HDRP（管线绑定），不复制 Lumen（系统级复杂度、依赖 TSR/MDF/DX12 SM6、与 forward shading 不兼容），不把 raymarching 当完整主 GI（漏光/细节丢失/传送门拓扑不友好）；只吸收各自思想 |
| 18:47 | 第一版完成后要看；其他功能不必一次完成；材质光照暂时定了，问阴影方案 | 新增独立的**第一版演示门**，不等同 A–F 全量门和三方签收；不阻塞首版的功能包括武器/抓取/Test1/完整粒子/完整材质矩阵。材质光照暂按 v1.3 定稿。阴影第一版保持单张方向光 shadow map + 3×3 PCF + texel snapping + 1024/2048/4096，尊重原项目 `m_Shadows.m_Type=0`/NonShadowCasters；目标为稳定 CSM + 接触阴影 + 阴影图集，RT 阴影高配可选 |
| 18:57 | 第一版要列出来让 Codex 完成；必须能运行并有角色移动碰撞传送门 | 建立 `Workstreams/FIRST_VERSION_SCOPE.md` 作为 Codex 执行清单：P0 = 独立启动/可玩路径/可见窗口角色移动碰撞/可见窗口传送门/菜单 HUD 设置/Deferred 固定机位/真实窗口输入/音频发布/演示说明页；完成后停下等用户查看。非首版项保持开放；首版通过不等于最终签收 |
| 19:23 | 这个地图有模型和 Player 预制件，第一版应实现这个地图的功能；把这个地图换成我第一关 | 第一关固定为 `Assets/_Recovery/0.unity`，保留原场景 Plane/Cube/Directional Light/Player 预制件实例与出生点约 `(-4.23061, 0, 0.48611)`、`mode=2`；Test_A/B/C 降为 parity 证据，PortalLab 只作独立传送门演示，不替代第一关。已同步 FIRST_VERSION_SCOPE.md v1.1 与本文件 D17/§14.1 |
| 19:26 | Player 预制件里有很多内容，功能也要实现；不清楚新引擎是否应该用原来的方式 | 拆解 Player.prefab：37 个 MonoBehaviour、17 个嵌套 PrefabInstance。核心运动 GokzRuntime/SurfCharacter/GokzPlayerFeatures/GokzProfile/GokzHud（约 3250 行）；嵌套含 RidahFPS 相机、PortalPair/Placement/SimplePortal/Crosshair/Rotater/RecursivePortalPair、MagnetGun+Magnetor、LaserWeapon+Glow/LaserSpark、RingMenu/RingElement、Dialogue UI/SpeakSelfUI、PickupAction、ScreenshotCompanion、UGUI Text/Image、GameplayIngredients 事件动作。决策：功能保留在全量清单，但运行时不照搬 Unity 组件模型；离线导出数据 + 引擎自有组件重建等价行为。首版只迁移核心子集，并产出 PlayerPrefabInventory。已同步 D18 与 FIRST_VERSION_SCOPE.md F2 |
| 19:33 | 要按之前讨论的做：碰撞用原来源码，传送门已改 RT 基本不用改，摄像机运行时近平面和脚本里的东西，反正要全都实现才算第一版；Player 里很多组件和脚本设置也要用引擎方式实现 | **收紧首版判定**：Player 预制件里的组件与脚本设置全部按引擎方式实现才算第一版，撤回 19:26 的“首版只迁核心子集”。碰撞继续用 Source/GOKZ 原来源码（SourcePlayer.cs 已有 ClipVelocity/TryPlayerMove/StepMove/hull trace）；D7 改为以原项目现行 RT 递归门视图为准、基本不重写；相机运行时近平面（0.01 / 门激活 0.01905）、CSGO 垂直 FOV 73.73979、far 1000、灵敏度/aimpunch 等脚本设置按原项目值实现（LuoGameModule.cs:1270 已有切换）。PlayerPrefabInventory 需全部标“已实现”。已同步 D7/D15/D18/§14.1 与 FIRST_VERSION_SCOPE.md |
| 2026-12-22 14:4x | Jolt 有没有不规则碰撞、其他引擎用不用、比不比得了 Source、性能是不是更好、有源码和 PhysX 为何还选 Jolt；最后明确“我要最好的，第一版只是过渡，终局架构第一版就要实现” | **新增 D33**：碰撞终局架构第一版即硬门槛——玩家 Source 原生 hull + 静态世界 Source BSP/brush trace + Jolt 只管动态物体/碎块。Jolt 不是玩家/静态碰撞的答案，只是动态物理后端；选型理由是 MIT/轻量/C++ 原生/嵌入省事，不是“比 Source 更好”。已同步 D9、§0、§8、FIRST_VERSION_SCOPE.md F2、DECISIONS.md、COORDINATION.md |
| 2026-12-22 15:4x | Codex 无额度，用户要求本助手直接实现物理并写进文档 | **D33 静态 brush trace 已实现**：新增 `SourceBrushWorld.cs`（移植 `CM_ClipBoxToBrush`），`SourcePlayer.Trace()` 已切到 Source 静态 trace，`LuoGameModule` 传 `entityBodies`。静态 Overlap 保留 Jolt（brush overlap 无接触容差，会破坏 spawn，见 §8.1）。`Tests/SourceBrushTrace` 单元 12 项 + 第一关 E2E 全通过，Gameplay 216/10 无回归。待补与原 Unity 的逐 tick 差分。CMake 全量构建因环境 CXX 编译器识别失败未跑（本轮未改 C++），C# 全部 0 error |

---

## 13. 开放门（仍未完成，不属于已定决策）

- Layer/Tag 从 Unity 导出到项目与 LevelData，可达脚本审计。
- SMAA 完整 GPU 根构建、SMAA 之外动态画面一致性。
- 普通 TAA / Temporal 已在生产中出现，但定位为过渡/对照；TSR 类时域超分仍未实现（历史、motion vectors、深度拒绝、flickering/shading rejection、透明/蒙皮、逐视图传送门历史）。
- 真实场景粒子、Unity Lit 实际材质矩阵、动态物体/多视图/Test1。
- 设备音频与声画、可见窗口键鼠、严格视觉、独立发布包、三方签收。
- `LuoLitTuned` 的 BRDF、roughness/light intensity/exposure/tonemapping 调整，以及材质模板/实例系统尚未实现；需要固定机位 A/B、性能证据和回滚方案。
- Tier 1/2 优化（indirect draw、bindless、mesh shader、硬件 RT、visibility buffer）尚未实现或未验证，不得因“行业先进”直接进主线；每项都要有 GPU/CPU trace 与 A/B。
- 动态 GI 尚未实现：当前只有烘焙数据和基础 IBL/SSAO；DDGI 的 probe volume、ray update、distance/irradiance octahedral maps、portal 扇区可见性和 TSR 联动均待实现与验收。
- 阴影目标尚未实现：当前只有单张方向光 shadow map + 3×3 PCF；CSM、接触阴影、阴影图集、静态阴影缓存、逐传送门视图阴影和 RT 阴影均待实现与验收。
- 当前生产源码未完成冻结全量验收，整体未签收。

---

## 14. 第一版演示门（不等于最终签收）

用户明确：现在应该先有一个**第一版完成后要看**，其他功能没必要一次性完成。此门只服务“可看/可演示的独立引擎雏形”，不降低 A–F 全量门，也不代表三方签收。

**Codex 执行清单：** [`Workstreams/FIRST_VERSION_SCOPE.md`](Workstreams/FIRST_VERSION_SCOPE.md)。该文件是本门的逐项执行与证据清单；完成后必须停下来等用户查看，不继续扩展非首版功能。

### 14.1 第一版必须看到

- 独立启动器能打开 LuoEngine 内的 LUO 项目。
- 主菜单、设置页、章节目录能进入并退出，不回退到 `D:\Unity\LUO`。
- 至少一条可玩路径：`Launcher → LUO → 主菜单 → 章节/关卡 → 场景 → 角色可操作 → 暂停/重试/返回`。
- **第一关固定为 `Assets/_Recovery/0.unity`**：必须加载这张图的 Plane/Cube/Directional Light 与 Player 预制件实例，出生点约 `(-4.23061, 0, 0.48611)`，保留原图静态碰撞；Test_A/B/C 只作固定机位 parity 证据，PortalLab 只作独立传送门演示，不能替代第一关。
- **Player 预制件按总装处理，且首版要求全部实现**：预制件里的组件与脚本设置必须全部用引擎自己的方式实现，`PlayerPrefabInventory` 逐项为“已实现”才算过；不能用“只迁核心子集”降格。碰撞走原来源码，传送门沿用现行 RT（基本不重写），相机运行时近平面/FOV/aimpunch 等脚本设置按原项目值实现。
- **角色移动与碰撞必须在可见窗口可用**：128Hz Source/GOKZ 地面/空中/跳跃/摩擦/预加速/蹲站，静态世界碰撞，基本 Jolt 动态物体阻挡，不穿墙不掉地。
- **传送门必须在可见窗口可演示**：至少一条固定门对或已稳定的放置路径；门洞画面、玩家穿越位姿/速度变换、远端碰撞、至少 1 层递归视图可用。
- 当前已接线的场景能加载，Deferred 主路径能出画面。
- 固定机位 Test_A/B/C 能出对照证据，材质/阴影按原项目配置或明确记录的差异呈现。
- 基础键鼠能完成菜单选择、移动、视角旋转、跳跃和退出；窗口缩放不崩溃。
- 独立发布包能从 `Out/release/LuoEngine` 启动，不依赖 Unity。
- 一页简短说明：已看到什么、明确没看到什么、下一版补什么、怎么启动、按什么键操作、已知问题、证据路径。

### 14.2 第一版不作为阻塞项

- 武器完整组件审计、放置矩阵和抓取。
- 完整传送门玩法矩阵、任意倾斜门、跨门动态物体和远端平台携带。
- Test1、全部真实粒子、完整材质矩阵、动态原版画面逐像素一致。
- 完整 Layer/Tag 运行时对象覆盖、C++/C# 生命周期与错误恢复。
- TSR、DDGI、材质实例、GPU-driven、CSM、硬件 RT 阴影等目标系统。
- 三方最终签收。

### 14.3 与全量门的关系

第一版演示通过 = 一个可查看里程碑；全量项目完成仍按 §11 的阶段 A–F、整体完成定义和三方签收执行。后续功能按清单逐步补，不因为第一版演示通过而把开放项改为已完成。

### 14.4 “引擎自己的方式”的准确定义（防止误解）

**不是**在引擎里复刻 Unity 的 `GameObject / Transform / MonoBehaviour / PrefabInstance / Camera / RenderTexture` 对象模型；运行时完全不读 `Player.prefab`，也不依赖 Unity。实际分层是：

```text
Native C++（D3D11 渲染 / Jolt 物理 / 音频 / C ABI）
   ↑ 稳定 C ABI：Engine/Native/include/luo_api.h
Managed 引擎层（Luo.Engine / Luo.Rendering / Luo.Physics / Luo.Audio / Luo.Runtime）
   ↑ 数据契约：Contracts.cs（LevelData / SceneObject / GameContext / CameraState）
   ↑ 渲染契约：RenderContracts.cs（SceneRenderPlan / SceneRenderView / SceneScreenText 等）
游戏层（Games/LUO，C# IGameModule）
   ↑ 项目清单：LUO.luoproject → Levels/*.json
   ↑ 玩家/传送门/相机/HUD/输入：SourcePlayer.cs / PortalViews.cs / LuoGameModule.cs / PlayerControlBindings.cs
```

所以“Player 预制件里每个组件和脚本设置用引擎自己的方式实现”= **每一项要么落到引擎数据字段（`SceneObject.Properties` / `GameSettings` / profile import / level JSON），要么落到游戏层的专用 C# 系统（`SourcePlayer` / `PortalNetwork` / `PortalViews` / `PlayerHud` / `PlayerControlBindings` / `LuoGameModule`），要么落到原生 ABI**。不是做一个 Unity 组件系统的复制品。

已核对的现状映射：

| Unity Player 预制件里的东西 | 引擎自己的对应物 | 首版要求 |
|---|---|---|
| GokzRuntime / SurfCharacter / GokzPlayerFeatures / GokzProfile | `SourcePlayer.cs`（ClipVelocity / TryPlayerMove / StepMove / hull trace，原来源码语义） | 全部已实现才算过 |
| BodyCollider / GokzSourceHull / CharacterController | `IPhysicsWorld` hull query + `ColliderSpec` | 同上 |
| PlayerAiming（FOV 73.73979、近平面 0.01/0.01905、灵敏度、aimpunch） | `GameContext.Camera` + `LuoGameModule.cs:1265-1272` + `GameSettings` | 同上 |
| GokzHud / Canvas / Text / Image | `PlayerHud` + `SceneRenderFeatures.ScreenTexts/ScreenSprites` | 同上 |
| RecursivePortalCamera（RT 递归门） | `PortalNetwork` + `PortalViews` → `SceneRenderView` + `SceneRenderTarget` | 沿用，基本不重写 |
| PortalPair / PortalPlacement / SimplePortal / Crosshair | `PortalNetwork` / 准星屏幕元素 | 同上 |
| MagnetGun / LaserWeapon / RingMenu / Dialogue / Pickup / ScreenshotCompanion / GameplayIngredients 事件 | 游戏层对应 C# 系统或数据字段 | 逐项在 `PlayerPrefabInventory` 标“已实现” |

**风险与缺口（必须写清，不能假装已有）**：

1. `Levels/FirstLevel.json` 目前只有 9 个静态物体（Cube / Cube(1)~(6) / Plane / Plane(1)）与出生点，没有 Player 预制件的组件/脚本设置；这些值现在散落在 C# 常量与设置里，不是数据驱动的。首版必须把它们逐项落位并登记。
2. 引擎目前**没有通用组件容器**。若要求“每个 Unity 组件都变成可勾选的数据”，需要先决定是否扩展 `SceneObject` / `LevelData` 组件字段；否则就按上表落到专用 C# 系统。两种都算“引擎自己的方式”，但不能混着说。
3. `FirstLevel.json` 里材质仍是 `sourceMaterialGuid` + `materialStatus: "unresolved-neutral"`，属于未解析占位，不应当当作已完成材质对应。

### 14.5 组件/实体方案对比（D19 背景，官方定义核对）

用户认可 Unity GameObject/Component 方便，问其他引擎是否有更好方案（如 Unreal Actor）。核对官方文档后的准确对比：

| 方案 | 官方定义要点 | 强项 | 代价 |
|---|---|---|---|
| **Unity GameObject + Component** | GameObject 是组件容器，自身几乎不做事；Transform 强制随附；功能靠挂组件；父子层级由 Transform 提供 | 最直观，拖拽式编辑器友好，任意组合，学习成本低 | 每对象开销大、GC/缓存不友好；大量对象时性能差；这也是 Unity 自己做 DOTS/ECS 的原因 |
| **Unreal Actor + Component** | Actor 是可放进关卡的对象，支持 3D 变换、spawn/destroy、网络复制；Actor 本身**不存 Transform**，用 RootComponent 的变换；Component 分 UActorComponent（逻辑，如 AI/输入，无世界位置）、USceneComponent（有变换、可层级挂载）、UPrimitiveComponent（有图形/碰撞）；Actor 有 Tick 与生命周期 | 比 Unity 多了**网络复制、明确生命周期、组件分层（逻辑/场景/图元）**；适合大型联网项目 | 更重、概念更多；UHT/反射/GC 体系绑定；对本项目属于过度设计 |
| **ECS / 面向数据**（Unity DOTS、Unreal MassEntity、Bevy/Flecs） | Entity 只是 ID；Component 是纯数据；System 批量处理；MassEntity 官方定位是“gameplay-focused framework for data-oriented calculations” | 缓存友好、并行、海量实体性能最好 | 开发/调试体验差，学习曲线陡；不适合弯曲/传送门/确定性玩家运动这种强状态对象；Unity/UE 自己也没用 ECS 取代主力对象模型 |

**对本项目的判断**：Unity 与 Unreal 的对象模型都是“方便优先”，Unreal Actor 在方便之外多了网络复制和生命周期，但两者都不是“更快的方案”。ECS 是“性能优先”，但玩家运动（Source 128Hz 强状态）、传送门位姿映射、RT 递归视图都是有状态、逐对象、强顺序的逻辑，不适合硬塞进 ECS。

**结论（D19）**：第一版不引入组件容器，用专用系统把功能全部做出来；后续若加组件层，优先借鉴 **Unreal 的 Actor/Component 分层思路**（逻辑组件 / 场景组件 / 图元组件 + 明确生命周期）做轻量数据版组件容器，而不是照搬 Unity MonoBehaviour 或全面 ECS。这样既补上“方便组合”的短板，又不破坏 Source 碰撞、RT 门、确定性 tick 的现有架构。

### 14.6 Source 实体模型 + 最终推荐方案（D20）

用户追问 Source 引擎，并要求总结出一个“符合本项目和引擎的最好的版本”。核对 Valve Developer Community 官方 wiki：

| 引擎 | 世界对象模型 | 行为配置方式 | 特点 |
|---|---|---|---|
| **Source 1** | **Entity（实体）**：世界本身是 `worldspawn` 实体；分 brush entity / point entity / model entity / logical entity；有 entity limit | **Keyvalue + I/O（Inputs & Outputs）**：输出（如 `OnTrigger`/`OnTimer`）通过 connection 连到目标实体的输入（如 `PlaySound`/`Open`），可带参数、延迟、只触发一次；Hammer 里可视化连线，`ent_fire` 可运行时调试 | **关卡逻辑与对象强绑定、数据在关卡里、逻辑在 C++ 类里**；不需要给每个对象挂脚本组件；很适合关卡设计 |
| **Source 2** | 仍是 Entity；brush entity 改为 mesh entity，BSP 改 octree | 公开 wiki 未细述组件实现，只确认实体概念仍在 | 不据此臆测 Source 2 是 ECS |
| **Unity** | GameObject = 组件容器 | 挂 MonoBehaviour 脚本 | 最直观，编辑器友好，但每对象开销大 |
| **Unreal** | Actor = 组件容器 + 网络复制 + 生命周期 | Actor/Component 分层 + 蓝图 | 强但重 |
| **ECS** | Entity 只是 ID | 纯数据 Component + 批量 System | 性能优先，不适合强状态逐对象逻辑 |

**关键发现**：LUO 的 Player 预制件里挂的 `OnAwakeEvent` / `OnEnableDisableEvent` / `OnMessageEvent` / `ToggleGameObjectAction`（GameplayIngredients）**本质就是 Source I/O 的翻版**——事件 → 目标 → 动作。这说明原项目本来就走在 Source 路线上，而不是 Unity 脚本组件路线。

**最终推荐方案（D20）——最适合本项目和现有引擎的版本**：

```text
对象层：Source 式 Entity（不是 Unity GameObject）
  - 实体 = ID + 类型 + keyvalue 数据 + 父子/层级
  - 世界/关卡/传送门/触发器/逻辑实体统一为实体
  - 数据驱动：配置在 level JSON 的 Properties / keyvalue，行为不在每个对象上挂脚本

行为层：Source 式 I/O + Unreal 式组件分层（后续加，第一版不做容器）
  - I/O 连接：输出事件 → 目标实体 → 输入动作（参数/延迟/一次性），对齐原项目 GameplayIngredients 事件
  - 组件分层：逻辑组件（AI/输入，无位置）/ 场景组件（有变换、可层级）/ 图元组件（图形+碰撞）
  - 生命周期：spawn → 初始化 → tick → destroy，明确阶段

强状态系统保持专用（不塞进组件/ECS）：
  - Source 128Hz 玩家运动：SourcePlayer.cs（原来源码）
  - RT 递归传送门：PortalViews.cs
  - 相机运行时近平面/FOV：LuoGameModule.cs
  - 确定性 tick 与原生 ABI 边界不动
```

**为什么这是“最好的版本”**：

1. **贴合项目血统**：LUO 是 Source 系玩法（GOKZ 运动、传送门、I/O 事件），Source 实体模型天然对齐，不用把 Source 玩法硬翻译成 Unity 组件。
2. **保留 Unity/Unreal 的优点**：组件分层和 I/O 连接补上“方便组合/关卡可视化配置”的短板，但不引入 MonoBehaviour 的每对象开销或 Unreal 的整套重量级体系。
3. **不牺牲已有正确实现**：Source 碰撞、RT 门、确定性 tick 是本项目最难且已做对的部分，保持专用系统，不被组件容器或 ECS 打乱。
4. **分阶段可落地**：第一版按 D19 用专用系统把功能全部实现；组件容器与 I/O 作为后续架构增量，先设计再实现。

**明确取舍**：这是“Source 血统 + 组件分层 + 数据驱动”的混合方案，不是任何现有引擎的复制；目标是在方便性、性能、项目契合度之间取本项目的最优，而不是追求通用引擎的“最强”。

### 14.7 编辑器便捷性 vs AI 实现便捷性（D21）

用户问：Unity 编辑器很方便，但自己主要用 AI；到底是编辑器方便更重要，还是 AI 实现更方便？Source 是否有其他优势？核对 Valve 官方 wiki 后的结论：

**关键区分**：“编辑方便”有两种，服务对象不同：

| 维度 | 服务谁 | 代表 | 特点 |
|---|---|---|---|
| **GUI 拖拽编辑** | 人 | Unity Inspector、Unreal Details、Hammer 拖线 | 直觉、所见即所得；但 AI 用不上，难自动 diff/生成 |
| **文本数据编辑** | AI / 脚本 | Source VMF、JSON、keyvalue | 纯文本、可 grep/diff/生成、可版本控制；AI 直接读写 |

**Source 的核心优势（对 AI 路线尤其重要）**：

1. **关卡是纯文本、AI 可读**：VMF 官方定义是“plain-text file format”，是“the source code of a map”；用 KeyValues 嵌套块表示实体/笔刷/材质，连 I/O 都写在 `connections{}` 块里。AI 可以直接读、改、生成，不依赖 GUI。
2. **数据与逻辑分离**：关卡里只放 keyvalue 和连接（数据），行为在 C++ 类里（逻辑）。AI 改关卡不用动引擎代码，改逻辑不用碰场景数据。
3. **运行时可调试**：`ent_fire <target> <input>` 可运行时手动触发任意输入，`developer 2` 打印所有 I/O 事件，`ent_pause`/`ent_step` 单步。AI 可以用命令验证连接是否生效，而不是靠肉眼看画面。
4. **确定性可复现**：文本关卡 + 固定 I/O 语义 + 编译工具链（VBSP/VRAD），结果可复现、可 diff、可回滚。

**对本项目的判断**：用户主要用 AI，所以**优先级应是“文本数据可读写 + 可验证”高于“GUI 拖拽”**。当前引擎的 `LevelData` / `SceneObject` / level JSON（纯文本、结构固定、已有 `Properties` 字典）天然走在这条线上，方向正确。后续组件容器与 I/O 也必须是**文本可写、可 diff、可 grep**的格式，不能只在图形编辑器里点出来。

**结论（D21）**：

- **编辑器可以后面加，但数据层必须先对 AI 友好**：任何对象、组件、I/O 连接都要有对应文本表示，AI 能直接写。
- **不追求 Unity 式 GUI 便利作为核心**：Unity 编辑器对人方便，但 AI 路线收益低；GUI 只作为可选前端，不作为唯一入口。
- **Source 优势 = 文本关卡 + 数据/逻辑分离 + 运行时命令调试 + 确定性**，这四点正好是 AI 实现最需要的，比 Unity 的 GUI 便利更契合本项目。
- **第一版不受影响**：仍按 D19/D20，用专用系统实现功能；D21 只约束后续组件/I/O 的数据格式必须是文本可写。

### 14.8 功能一致性的诚实保证机制（D22）

用户问：“功能还是能保证一样么，比如我 Player 预制件的所有功能。”必须诚实回答，不能空口保证。

**先说实话——三种“一样”要分开，不能混为一谈**：

| 层级 | 能否保证 | 说明 |
|---|---|---|
| **行为/功能语义一致**（能移动、能跳、能蹲、能传送、准星变色、HUD 显示速度等） | **目标：能做到，逐项验收** | 原项目逻辑是 C# 源码，算法和参数可照搬；引擎侧用专用系统实现等价行为。这是首版要逐项证明的 |
| **数值/手感一致**（128Hz 速度、加速度、摩擦、预加速、近平面等） | **能，且有现成基础** | `SourcePlayer.cs` 已是原来源码语义，单测与 128Hz 对照存在；相机 FOV/近平面按原项目值 |
| **逐帧/逐像素画面一致** | **不能保证，首版不承诺** | 光照/材质/后处理是 Unity Lit parity 的临时基线，且有已知差异；首版明确记录差异，不假装一致 |

**“保证”不能靠承诺，靠清单 + 证据**。当前缺口：仓库里已有 `MovementGeometry/SlidePlane/Wheel`、`PlayerControl`、`PlayerHud`、`Portal`、`UnityGokzProfileImport` 等测试套件，以及 `FirstLevelFromMenu`、`PortalDemoFromMenu` 等端到端证据；`Workstreams/PlayerPrefabInventory.md` 已生成阶段版，但仍只覆盖部分直接脚本与已核对界面，尚缺 37 个 MonoBehaviour + 17 个嵌套 PrefabInstance 的全量逐项闭环证据。这就是保证链上仍缺的一环。

**D22 决定：用“逐项清单 + 分层验收”保证功能一致，而不是口头保证**：

1. **先生成 `PlayerPrefabInventory`**：把 Player.prefab 的 37 个 MonoBehaviour、17 个嵌套 PrefabInstance、每个组件的脚本名与关键设置列成表。
2. **每项标注三态**：`引擎实现位置 / 一致性等级（语义一致·数值一致·仅近似·未实现）/ 证据路径`。
3. **验收规则**：第一版必须做到——所有“行为/功能语义”项为“已实现 + 有证据”；所有“数值/手感”关键项（128Hz、速度、近平面、FOV、碰撞 hull）为“数值一致”；“逐像素一致”不作为首版门槛，但必须写明差异。
4. **输入端一致**：灵敏度、aimpunch、按键绑定、视角旋转按原项目值/语义，用 `PlayerControlSuite` / profile import 测试覆盖。
5. **输出证据**：`PlayerPrefabInventory` 与对应测试/截图/录屏一起冻结进发布审计；任何一项标“未实现”都不能算首版完成。

**诚实结论**：功能语义和数值手感这两层，可以做到与原项目一致，而且有现成测试基础；但前提是把 `PlayerPrefabInventory` 补成全量并逐项验收——目前只有阶段版，37+17 尚未闭环，所以现在只能说“有能力保证”，不能说“已经保证”。逐像素画面一致不在首版承诺内。另按 D23，主菜单的布局/素材已视觉一致，但真实输入与设置持久化仍需 F4 签收。

---

> 维护规则：本文件只在用户确认新决策或项目阶段状态变化时更新。任何写入都必须保留决策来源，不得静默改变生产实现或验收结论。
