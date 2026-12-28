# 引擎编辑器界面方案（EDITOR_PLAN）

> 状态：**方案，未实现**。本文件是给 Codex 独立开工的自包含设计契约，任务拆分为 E0–E4。
> 来源权威：`D:\Unity\LUO`（只读）> `MASTER_PLAN.md` > 当前代码。冲突优先级见 `AGENTS.md`。
> 当前仓库两条 lane 正在运行（`procmesh` T-M14、`particles` T-P1），本方案**不改共享文件**；正式开工时由 `editor` lane 登记令牌后更新 `MASTER_PLAN.md` §1/§3/§14 与 `Workstreams/TASKS.md`。

## 0. 给 Codex 的开工指引

```text
读 D:\Unity\LuoEngine\AGENTS.md、MASTER_PLAN.md §0/§3/§9、Workstreams\EDITOR_PLAN.md。
我是 editor 窗口，按 Workstreams\TASKS.md §editor 第一条 [ ] 做一条后停下。
开工前先登记共享文件令牌；MASTER_PLAN.md §1「不做可视化编辑器优先」由本 lane 改为「轻量编辑器按 EDITOR_PLAN 实施」。
```

- 一条任务 = 一个对话；逐条实现步骤 / 写读路径 / 审查清单见 §8 同名 ID（E0..E4）。
- 默认 V0 静态审查，不编译、不运行（除非用户点名）；共享文件改动前在 `TASKS.md` 顶部 `令牌:` 行登记。
- 编辑器是**独立可执行程序**，不进入游戏预览包，不改变 `LuoPlayer.exe` 的大小与行为。

## 1. 五条设计铁律（不可妥协，逐条可静态审查）

| # | 铁律 | 可量化、可审查的落地规则 |
|---|---|---|
| **E1 零新增依赖** | 不引入 WinForms / ImGui / Avalonia / WebView2 等第三方 UI 框架 | 编辑器 `Apps/Editor` 使用 Win32 原生控件（`CreateWindowExW` + `WM_COMMAND`/`WM_NOTIFY`）与现有 `Luo.Rendering`；不新增 NuGet 包；`PublishAot=true` + `JsonSerializerIsReflectionEnabledByDefault=false` + source-generated `JsonSerializerContext`，与 `Apps/Player` 一致 |
| **E2 数据不裂开** | 编辑器直接读写引擎现有 JSON 契约，不发明私有格式 | 关卡 = `LevelData` / `SceneObject` / `LitMaterial` / `ColliderSpec`（`Engine/Managed/Luo.Engine/Contracts.cs`）；工程 = `ProjectData`；程序化参数 = `ProcMeshSpec.Params`；粒子 = `ParticleEffectAsset`（`Engine/Managed/Luo.Engine/ParticleEffectAsset.cs`）。保存产物必须能被 `LuoPlayer.exe` 直接加载，且不做语义转换 |
| **E3 视口同源** | 编辑视口与游戏使用同一渲染器和同一 `SceneRenderPlan` | 复用 `Apps/Player/RendererBridge.cs` 与 `Luo.Rendering.Renderer`；不做第二套渲染路径；固定机位预览与 `--render-check` 共用 `SceneRenderFeatures`/`SceneRenderPlan` 结论 |
| **E4 安全编辑** | 保存失败不破坏原关卡资源 | 先序列化到内存并校验（schema / 数值有限性 / 引用存在），再写同目录临时文件，成功后 `File.Move(..., overwrite: true)` 原子替换；**禁止生成 `.bak` 快照**（`AGENTS.md` 禁止），撤销靠“编辑前状态入内存 undo 栈”与 git |
| **E5 输入语义对齐** | 编辑器宿主遵守与游戏宿主相同的 Win32 输入规则 | 遵守 `AGENTS.md`「自研宿主层输入对齐」：`CS_*` 命名常量核值、禁 `CS_DBLCLKS`、兜底 `*BUTTONDBLCLK`、系统键放行、失焦清输入；视口漫游键名与 `InputState` 对应，不复用游戏滚轮切枪语义 |

## 2. 现状盘点（为什么必须这么做）

| 项 | 事实 |
|---|---|
| `Apps/` | 只有 `Player`；无任何编辑器程序。`Apps/Player/LauncherForm.cs` 是纯 Win32 `GetOpenFileNameW` 文件选择器，**注释明确「No WinForms dependency」** |
| 发布形态 | `Apps/Player/LuoPlayer.csproj`：`PublishAot=true`、`IsAotCompatible=true`、`OptimizationPreference=Size`、`JsonSerializerIsReflectionEnabledByDefault=false`；JSON DTO 全部在 `Apps/Player/LuoJsonContext.cs` 静态注册。编辑器必须沿用同一套 AOT 约束 |
| 渲染桥 | `Apps/Player/RendererBridge.cs`：封装 `Luo.Rendering.Renderer`（HWND + `Lit.hlsl`）、`SceneRenderPlan` 消费、`GpuParticleSteps` 消费、`RenderView`；`Win32Host.cs` 提供窗口类/消息/raw input 宿主 |
| 关卡数据 | `Games/LUO/Levels/*.json` + `LUO.luoproject`（`levels` 映射、128Hz、`layerTags`）；`SceneObject` 含 `Id/Name/Layer/Tag/Position/Rotation/Scale/Mesh/Proc/Material/Collider/Visible/Role/Properties` |
| 程序化建模 | `ProcMeshSpec`（`Generator`/`Version`/`Seed`/`Params: Dictionary<string, JsonElement>`/`Collision`/`Budget`/`MaterialId`），参数驱动视觉网格 + 碰撞代理 |
| 粒子资产 | `ParticleEffectAsset`（`Emitters/Parameters/Events`）、`ParticleEmitterAsset`（速率/Burst/寿命/速度/尺寸/颜色曲线/渐变/重力/力场/形状/子发射器/贴图/混合/线输入等）——由 `particles` lane 正在落地，E3 与其对接 |
| 范围声明 | `MASTER_PLAN.md` §1 明确「不做笔刷建模器 UI；不做可视化编辑器优先」——**开工前须由 editor lane 修改该行**，并新增 §14 任务表与 §3 lane 行；本方案不改这些共享文件 |

## 3. 架构（四层，单进程）

```text
┌──────────────────────────────────────────────────────────────────────┐
│ Apps/Editor（WinExe, NativeAOT, 无第三方 UI）                        │
│  ┌────────────────┬─────────────────────────┬──────────────────────┐ │
│  │ 文档树 / 对象列表│  视口子 HWND（RendererBridge）│ 属性面板 / 曲线编辑器 │ │
│  │ TreeView/ListView│ 漫游相机、选中高亮、F3 碰撞线 │ Edit/Combo/自绘曲线   │ │
│  └────────────────┴─────────────────────────┴──────────────────────┘ │
│  文档模型层：ProjectDoc / LevelDoc / ParticleEffectDoc + Undo 栈      │
│  数据源：*.luoproject / Levels/*.json / Content/Vfx/*.json（直接读写） │
└──────────────────────────────────────────────────────────────────────┘
        复用（不改行为）：Apps/Player/{Win32Host,RendererBridge}.cs
                          Engine/Managed/Luo.{Engine,Rendering,ProcMesh}
```

**共享宿主代码复用方式（E0）**：优先把 `Win32Host.cs`、`RendererBridge.cs` 抽到 `Apps/Shared/` 后由 Player 与 Editor 共同引用；若不想动 `Apps/Player`，可用 `.csproj` 的 `<Compile Include="../Player/Win32Host.cs" Link="Shared/Win32Host.cs" />` 链接同一源文件。**禁止复制粘贴出第二份宿主**（避免重演 `CS_DBLCLKS` 类分叉）。抽离后 `LuoPlayer.exe` 的行为与体积必须不变。

## 4. 分模块详细设计

### 4.1 E0 宿主与视口骨架

- Win32 主窗口：菜单条（文件/视图/工具）、左侧对象树、中间视口子 HWND、右侧属性面板、底部状态栏；布局用 `WM_SIZE` 定位子窗口，无布局库。
- 视口：`RendererBridge(IntPtr viewportHwnd, width, height)`；按 `SceneRenderPlan` 提交当前 `LevelData` 的可视对象（复用 `Games/LUO` 的场景构建入口，若无法直接引用则由 editor 自建等价 `SceneRenderPlan`，但**不重写渲染器**）。
- 相机：WASD + 右键拖动视角（或鼠标锁定）；`F` 聚焦选中对象；`F3` 切换 `DebugLines` 碰撞轮廓；数值输入相机位姿用于固定机位对照。
- 选中：屏幕射线拾取或对象树点击；视口给选中对象画 `DebugLines` AABB（复用 `SceneRenderFeatures.DebugLines`，不改引擎 ABI）。

### 4.2 E1 关卡 / 对象属性编辑器

- 打开 `.luoproject` → 读取 `levels` 映射到 `LevelData`；可新增/删除关卡条目、改 `entryLevel`、`tickRate`、`layerTags`。
- 对象树：按 `Id`/`Name`/`Role` 列表；支持新增内置网格（`cube`/`cylinder`/`sphere`/`plane`）、复制、删除、显隐、改名。
- 属性面板直接映射到 `SceneObject` 字段：
  - 变换：`Position`/`Rotation`(四元数 + 欧拉角双向换算)/`Scale`
  - 外观：`Mesh`、`Visible`、`Layer`、`Tag`、`Role`、`LitMaterial`（`BaseColor`/`Metallic`/`Smoothness`/`Emission`/贴图路径）
  - 碰撞：`ColliderSpec` 形状与尺寸；程序化对象额外显示 `Collision` 模式
  - 环境：`LevelData` 的 `SpawnPosition`/`SpawnRotation`/`Ambient`/`LightDirection`/`LightColor`/`LightIntensity`/`ClearColor`
- 所有浮点输入检查 `float.IsFinite`；旋转四元数归一化；`Id` 唯一性校验。
- 保存遵循 E4 原子替换；保存后 `--render-check` 可直接加载该文件验证。

### 4.3 E2 程序化建模参数面板

- 当 `SceneObject.Mesh` 为 `proc:<generator>` 或 `Proc != null` 时，右侧显示 `ProcMeshSpec` 编辑器：`Generator` 下拉、`Version`、`Seed`、`Collision`、`Budget`、`MaterialId`，以及 `Params` 的按生成器 schema 驱动的键入控件（数值/向量/布尔/枚举）。
- 参数变更 → 调用 `Luo.ProcMesh` 生成视觉 + 碰撞代理，在视口实时预览（`F3` 同时看碰撞代理）；支持「仅重建当前对象」与预算上限校验（`ProcMeshBudgetLimits`）。
- 明确不做：笔刷建模器 UI / 通用节点式几何编辑器（沿用 `MASTER_PLAN.md` §1 边界）。

### 4.4 E3 粒子效果编辑器（与 `particles` lane 对接）

- 直接读写 `ParticleEffectAsset` JSON（`Emitters`/`Parameters`/`Events`），编辑器自己的 `JsonSerializerContext` 静态注册这些 DTO（AOT 安全）。
- 发射器列表 + 子发射器引用图（按 `SubEmitter` 字段校验无环，复用 `ParticleEffectAsset.Validate()`）。
- 参数控件逐项对应 `ParticleEmitterAsset`：速率/Burst、寿命/速度/尺寸/旋转范围、形状与 `ShapeExtents`、重力/力场/阻力/湍流、`SizeOverLife` 曲线与 `ColorOverLife`/`AlphaOverLife` 渐变（HDR RGB>1 不钳制）、`Texture`/`Blend`/`Alignment`/`SoftParticleFadeDistance`、线输入参数。
- 预览：视口内建一个最小测试场景（地面 + 网格 + 单位标尺），`ParticleSystemManager.PlayEffect` 播放，支持 Play/Stop/Pause/Restart/`SendEvent`/`SetParameter` 与慢放；预览与游戏共用同一 GPU 粒子池和 `GpuParticleSteps`。
- 曲线/渐变用 Win32 自绘控件（折线控制点 + 颜色色标），不引入任何图表库；数值用字符串表格编辑兜底，保证 AOT 与可审查性。

### 4.5 E4 校验与对照工具

- 保存前统一校验：`ParticleEffectAsset.Validate()`、关卡 `Id` 唯一、资源路径存在、`float.IsFinite`、HDR 颜色不误钳制。
- 固定机位截图：输入相机位姿 → 生成 `SceneRenderPlan` 与 `SceneRenderFeatures` → 输出 PNG，与 `--render-check` 口径一致；可选与 Unity 参考图并排对照（只读 `D:\Unity\LUO` 导出图，不改 Unity 工程）。
- 「一键试玩」：从编辑器启动 `LuoPlayer.exe --project <当前工程> --level <当前关卡>`（仅启动进程，不内联游戏循环，避免两份输入宿主）。

## 5. 与现有引擎的接线点

| 接线 | 文件 / 符号 | 约束 |
|---|---|---|
| 窗口与输入宿主 | `Apps/Player/Win32Host.cs` | 抽到 `Apps/Shared` 或源码链接；禁止复制第二份；遵守 `AGENTS.md` 输入规则 |
| 渲染桥 | `Apps/Player/RendererBridge.cs` | 视口子 HWND 复用；不改 `LuoRenderer*` ABI |
| 数据契约 | `Engine/Managed/Luo.Engine/Contracts.cs`、`ProcMeshTypes.cs`、`ParticleEffectAsset.cs` | 只读或增补字段时须同步玩家侧 `LuoJsonContext.cs`（共享令牌） |
| 渲染计划 | `Engine/Managed/Luo.Engine/RenderContracts.cs` `SceneRenderPlan` | 编辑器仅填充，不改结构 |
| 程序化生成 | `Engine/Managed/Luo.ProcMesh/ProcMesh.cs` | 只调用已有生成入口 |
| 粒子管理 | `Games/LUO/Gameplay/ParticleSystemManager.cs`（`particles` lane 落地） | E3 依赖 T-P2 完成；此之前 E3 只做 JSON 编辑与静态校验 |

## 6. 明确不做（边界）

- 不做 Unity 式 Prefab / AssetDatabase / Scene 层级运行时；不做可视化 ShaderGraph 或 VFX Graph 节点编辑器（见 `Workstreams/PARTICLE_SYSTEM_PLAN.md` §1 R4/§9）。
- 不做笔刷建模器 UI、不做 JS 版编辑器、不做网页投屏。
- 不修改只读 Unity 工程 `D:\Unity\LUO`；不把编辑器塞进游戏预览包或增大 `LuoPlayer.exe`。
- 不引入第三方 UI / 图表 / 序列化库；不引入反射式 JSON。

## 7. 任务拆分（一条任务 = 一个对话）

| ID | 任务 | 写 / 读 | 实现步骤 | 静态审查清单 | 依赖 |
|---|---|---|---|---|---|
| **E0** | 编辑器宿主与渲染视口骨架 | 写：`Apps/Editor/**`、`Apps/Shared/**`（或链接方案）；读：`Apps/Player/Win32Host.cs`、`RendererBridge.cs`、`LuoPlayer.csproj`、`LuoJsonContext.cs` | ① 建 `Apps/Editor/LuoEditor.csproj`（NativeAOT、无第三方 UI）；② 抽/链接共享宿主与渲染桥；③ 主窗口 + 三栏布局 + 视口漫游 + `F3` 碰撞线 + 选中 AABB；④ 空工程打开/退出 | 无第三方依赖；`CS_DBLCLKS` 不存在；系统键与失焦清理齐备；`LuoPlayer.exe` 行为/体积不变；0 警告 | - |
| **E1** | 关卡与对象属性编辑器 | 写：`Apps/Editor/Documents/**`、`Apps/Editor/Panels/**`；读：`Engine/Managed/Luo.Engine/Contracts.cs`、`Games/LUO/LUO.luoproject`、`Levels/*.json` | ① `ProjectDoc`/`LevelDoc` 加载与 source-generated JSON；② 对象树增删改/显隐/复制；③ `SceneObject`/`LitMaterial`/`ColliderSpec`/环境属性双向绑定；④ E4 原子保存与校验；⑤ 保存后 `LuoPlayer.exe` 可直接打开 | 保存产物字段与 `LevelData` 一致；无 `.bak`；浮点有限性与 `Id` 唯一性校验；AOT JSON 全注册 | E0 |
| **E2** | 程序化建模参数面板 | 写：`Apps/Editor/Panels/ProcPanel*.cs`；读：`Engine/Managed/Luo.Engine/ProcMeshTypes.cs`、`Engine/Managed/Luo.ProcMesh/**` | ① `ProcMeshSpec` 参数 schema 驱动表单；② 变更触发单对象重建与视口预览；③ `F3` 同屏看碰撞代理与预算上限提示 | 不重写生成器；参数键不丢不改名；预算校验与加载期一致；无每帧生成进主循环 | E1 |
| **E3** | 粒子效果编辑器 | 写：`Apps/Editor/Panels/Particle*.cs`、`Apps/Editor/EditorJsonContext.cs`；读：`Engine/Managed/Luo.Engine/ParticleEffectAsset.cs`、`ParticleSystem.cs`、`Games/LUO/Gameplay/ParticleSystemManager.cs` | ① `ParticleEffectAsset` JSON 读写与 `Validate()`；② 发射器/子发射器/事件/参数表；③ 曲线与 HDR 渐变自绘控件；④ 视口内 Play/Stop/Pause/Restart/`SendEvent`/`SetParameter` 预览 | HDR RGB>1 不钳制；无环子发射器；AOT 源生成 JSON；预览与游戏同一粒子池；效果纯靠 JSON 增量 | E0、T-P2 |
| **E4** | 校验、固定机位对照与一键试玩 | 写：`Apps/Editor/Tools/**`；读：`Apps/Player/RenderCheck.cs`、`Games/LUO/LuoGameModule.cs` | ① 全局保存前校验汇总；② 固定机位 PNG 导出（与 `--render-check` 同源）；③ Unity 参考图并排对照；④ 启动 `LuoPlayer.exe` 试玩当前关卡 | 截图与 `--render-check` 口径一致；只读 Unity 工程；不写证据目录入库 | E1、E3 |

## 8. 验收总口径

- 五条铁律 E1–E5 逐条静态审查通过，并记录在对应任务的自审清单。
- 编辑器保存的 `.luoproject` / `Levels/*.json` / `Content/Vfx/*.json` 能被 `LuoPlayer.exe` 直接加载，`--render-check` 通过，无需任何格式转换。
- 编辑器独立发布，不进入游戏预览包；`LuoPlayer.exe` 体积与行为不变。
- `dotnet build Apps/Editor/LuoEditor.csproj -c Release` 0 警告 0 错误；NativeAOT 发布成功。
- 明确区分静态审查与用户人工试玩：agent 不代替用户声明「界面易用 / 观感验收通过」。

## 9. 风险与规避

| 风险 | 规避 |
|---|---|
| 抽共享宿主影响正在运行的游戏 | E0 优先用源码链接而非移动文件；Player 侧零行为改动，改动前后对比 `--render-check` 截图 |
| `particles` lane 仍在改 `ParticleEffectAsset` 字段 | E3 放在 T-P2 之后开工；开工时以当时 `ParticleEffectAsset.cs` 为准同步 `EditorJsonContext.cs` |
| `JsonElement` 参数（ProcMeshSpec.Params）在 AOT 下难以表单化 | 由生成器 schema 显式定义参数类型，编辑器按 schema 构造强类型输入；不反射运行时类型 |
| 与 `procmesh` / `particles` 争抢共享文件 | 严格按 `MASTER_PLAN.md` §3 令牌规则；`Contracts.cs`、`LuoGameModule.cs`、`MASTER_PLAN.md`、`TASKS.md` 同一时刻只允许一个 lane 改 |
| 编辑误保存破坏关卡 | E4 原子替换 + 内存 undo 栈；不生成 `.bak`；靠 git 兜底 |
