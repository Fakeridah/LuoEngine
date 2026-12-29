# LuoEngine 总方案（最高优先级主计划）

版本 v2.0 · 2026-12-23 · 适用仓库 `D:\Unity\LuoEngine`
**唯一总方案**：本文件描述 LuoEngine 当前生效的范围、里程碑与任务分工。旧文档（`PROC_MESH_PLAN.md`、`THREEJS_WEB_PLAN.md`、`FINAL_ENGINE_PLAN.md`、`COORDINATION.md` 等）已从仓库删除；只有被本文件重述的内容继续有效，未重述的旧需求（武器/玩家自行放门/Player 预制件 37+17/旧“首版 F0–F8”等）按 §1.1 处理。
**用户加需求**：直接写到本文件 §9「需求池」（一句话一行即可），worker 开工自动认领，不需要再通知任何对话。
优先级：**用户当轮明确指令 > 本文件 > `AGENTS.md`**。

---

## 0. 每轮先读这里（≤35 行，读完直接干活）

**我是谁**：多窗口并行实现 LuoEngine 的一个 worker。一个窗口同一时刻只属于一个 lane（§3），只做 `Workstreams/TASKS.md` 中自己 lane 的第一条 `[ ]` 任务。

**每轮只读**：
1. 本 §0（别读全文；需要细节再按章节号定位）
2. 本文件 §9「需求池」末尾未处理的 `[ ]` 行（有本 lane 或未标 lane 的先并入 TASKS 再开工）
3. `Workstreams/TASKS.md` 里自己 lane 的段落（只读自己 lane）
4. 本任务 `读:` 列出的 3–5 个文件（用 Grep/Read 局部，不整目录扫描）

**永不读**：`Out/**`、`ThirdParty/**`、git 历史（除非任务明确给出路径并已缩小范围）、别的 lane 任务细节。

**永不产出**：
- 任何备份/副本/快照（`.bak`、`.orig`、`copy`、`Out/*-stage`、源码快照）
- 任何截图、渲染回读、GPU 证据、`Out/批次-时间戳/` 目录
- 新文档（除任务指定的文件）；大段总结/复述；整文件重写（只做定点 Edit）

**永不做**：
- 启动 `LuoPlayer.exe`、运行游戏、`--verify`/`--render-check`、`dotnet test`、GPU/渲染测试
- 重复别人已完成任务的验证；同一结论反复构建
- 两个窗口做同一条任务；修改别的 lane 正在 `[~]` 的文件

**默认验证 = V0 静态审查**（§5）：读自己的代码，对照任务里的「审查清单」逐条确认；默认不编译、不运行。只有用户明确说「编译一下/打包/验收/运行」才升级。

**每轮交付流程**：
1. `git status --short`（确认工作区干净；有无关改动就不碰它们）
2. 做任务 → 静态自审清单
3. 更新 `TASKS.md`（本条 `[ ]` → `[x]`，写 commit 短哈希）与本任务标注的用户试玩点
4. `git add <本次明确文件>` → `git commit -m "T-<id>: <一句话>"`
5. 用 **≤8 行**汇报：改了什么 / 文件 / 审查结论 / 需要用户做什么 / 下一条；**本对话到此结束**
6. **一条任务 = 一个对话**：下一条任务必须由用户**开新对话**再做；同一对话不接第二条（长对话每轮重发全部历史最费 token，新对话只读 AGENTS + 本 §0 + 本 lane ≈ 100 行）
   - 开场白模板（lane 建议写明；不写时窗口按 TASKS 从上到下第一条 `[ ]` 所在 lane 判定，当前是 `procmesh`）：`读 D:\Unity\LuoEngine\AGENTS.md 和 MASTER_PLAN.md §0。我是 <procmesh|webcore|webfront|steward> 窗口，按 TASKS 本 lane 第一条 [ ] 做一条后停下。`

---

## 1. 终点与范围

一句话：**桌面引擎全面换成自己的程序化建模和碰撞代理，并再做一个能独立在浏览器里玩的网页版；同一份 `.luoproject`、同一套 C# 玩法/物理逻辑，不重写成 JS。**

| 期 | 内容 | 完成标准（用户人工试玩判断） |
| --- | --- | --- |
| 第一里程碑：桌面全程序化 | `Luo.ProcMesh` 生成视觉+碰撞代理，替换 Unity 基本体网格；旧关卡不改 JSON 仍可玩；KZ 积木（坡/台阶/门洞等）参数驱动 | 第一关手感、站立、撞墙不变；改 JSON 参数视觉与碰撞一起变 |
| 第二里程碑：网页可玩 | C#→WASM、C++/Jolt→WASM、`Web/` Three.js 只做渲染和输入；主菜单、暂停、切关、基础 HUD；传送门最小可见 | 静态服务器打开网页，不启动桌面 exe 能进第一关、移动跳跃碰撞 |
| 第三里程碑：视觉增强 | SDF 造型、程序化材质（checker/noise/brick）、进阶渲染高级项 | 按需 |

**明确不做**：
- 不拷 Houdini 源码/资产；不做笔刷建模器 UI；不做可视化编辑器优先。
- 不在游戏主循环 128 Hz 里做 SDF/网格生成（加载期完成）。
- 不让 SDF 高模直接进玩家 Source hull 碰撞；视觉网格从不自动变成碰撞网格。
- 不在 JS 里重写移动/碰撞/跳蹲/建模/玩法；网页权威状态只在 WASM。
- 不做网页投屏/像素流；不追网页与桌面 D3D11 逐像素一致；不把 `LuoNative.dll`/WinForms/HWND/D3D11 带进浏览器。
- 不修改只读原 Unity 工程 `D:\Unity\LUO`；不强制把旧关卡 JSON 转成新名（兼容层承担）。
- **运行/打包验收不再由 agent 自动做**：由用户手动试玩；agent 最多做代码审查（§5）。这是对本仓库旧 `AGENTS.md` 证据分级（L0/L1/L2）和自动测试惯例的**覆盖**。

### 1.1 当前范围声明（2026-12-23 核对）

| 类别 | 内容 | 状态 |
| --- | --- | --- |
| 已实现（桌面现状） | `Apps/Player` 启动器、`Games/LUO`（主菜单、第一关 `FirstLevel.json`、传送门实验场、回归测试关 Test_A/B/C）、D33 碰撞（静态/动态/运动学/不规则 Source brush，Jolt 只解算动态刚体）、固定传送门、跑图/存档/设置/HUD/涂鸦/跳跃统计等现有代码；桌面渲染器已有部分可见性剔除（见 §9 剔除规划草案） | 可作为基线直接试玩，不是待做任务 |
| 当前里程碑（本文件要求） | §6 轨道 M（`procmesh`：`Luo.ProcMesh` 程序化建模与碰撞代理）、§7 轨道 W（`webcore` + `webfront`：Three.js 网页版）、§9 需求池新增项 | **唯一在排期范围** |
| 未纳入当前里程碑（暂缓） | 武器链 **深度对齐**（Unity `Portal.cs` 全量开孔/递归视图、Magnet/Laser 玩法、RingMenu UI）、原 `Player` 预制件 37+17 项逐项复刻、旧“首版 F0–F8”功能表、旧网页 W1–W10 验收表 | 基础 PortalPlacement + 武器切换已入 §9；其余未写需求池即不做 |
| 若要恢复 | 用户在 §9 需求池写一行（如 `P0 恢复武器与玩家放门：…`，可带 `lane:procmesh`），窗口按 §9 并入 TASKS 后再做 | 未写即不做 |

口径：当前范围只看本文件；`Games/LUO/README.md` 只写关卡、操作、工具与已知差异，不再出现“必须做 D25/D26”之类范围要求。

---

## 2. 架构与模块依赖（硬边界）

```text
Games/LUO (.luoproject + Levels/*.json + 参数)
        |
        v
Luo.Engine (net8.0, 契约: SceneObject/ProcMeshSpec/ColliderSpec/SceneRenderPlan/HUD/InputState)
        |
        +-- Luo.ProcMesh (新, 纯 C#, net8.0)     视觉 Visual + 碰撞 Collision + 缓存/预算/材质预设
        |        |
        |        +--> Luo.Rendering (桌面 D3D11, 只上传/绘制, 不写建模规则)
        |        +--> Web Three.js (网页, 只建 BufferGeometry)
        |
        +-- Luo.Runtime (GameSession / IGameModule / 固定步 128Hz)
        |        |
        |        +--> Luo.Physics (IPhysicsWorld; 桌面 NativePhysicsWorld; 网页 WebPhysicsWorld->WASM)
        |        +--> Luo.Audio   (桌面原生音频; 网页 WebAudio/静音)
        |        +--> SourceBrushWorld / SourcePlayer (纯 C#, 两端同一份)
        |
        +-- 桌面宿主: Apps/Player (WinForms, Luo.Rendering, LuoNative.dll)
        +-- 网页宿主: Luo.WebHost (net8.0 browser-wasm, 无 WinForms/Rendering) + Web/ (Three.js)
```

| 模块 | 允许引用 | 禁止 |
| --- | --- | --- |
| `Luo.Engine` | 无平台 | WinForms/D3D11/DllImport（P/Invoke 只能在 Luo.Physics/Audio/Rendering 内） |
| `Luo.ProcMesh`（新 `Engine/Managed/Luo.ProcMesh/`） | `Luo.Engine` | D3D11/HWND/WinForms/Three.js/原生库；不设 `PlatformTarget=x64`，`net8.0`，nullable |
| `Luo.Rendering` | `Luo.ProcMesh`、`Luo.Engine` | 任何建模/碰撞生成规则 |
| `Luo.Runtime` | `Luo.Engine`、`Luo.Physics`、`Luo.Audio` | WinForms、直接 DllImport 新平台调用（平台差异走接口 + 宿主注入） |
| `Luo.WebHost`（新 `Engine/Managed/Luo.WebHost/`） | `Luo.Runtime`、`Luo.Engine`、`Luo.ProcMesh`、`LUO.Game` | `Luo.Rendering`、WinForms、`LuoNative.dll`、`Apps/Player` |
| `Engine/Native/wasm/`（新） | Jolt + 纯物理子集 | 渲染器、音频、Win32/D3D/XAudio2 头 |
| `Web/`（新） | WASM 导出 + Three.js | 重写 SourcePlayer/碰撞/建模/存档逻辑；`BoxGeometry` 等自造关卡几何 |
| `Games/LUO` | 上述公共模块 | 复制一份生成器/碰撞规则；修改原 Unity 工程 |

数据流硬约定（两端共用）：
- 程序化物体：`SceneObject.Mesh = "proc:<generator>"` + `SceneObject.Proc (ProcMeshSpec)`；旧名 `cube/plane/cylinder/sphere` 继续有效，经 `Compat/LegacyPrimitiveMap` 映射后生成同一结果。
- 其他 `mesh` 字符串 = 资源路径（过渡期 OBJ 保持）。
- `ProcMeshSpec` 最少字段：`Generator`、`Version`、`Seed`、`Params`（键值可 JSON 序列化）、`Collision`（`auto`/`brush`/`compound`/`convex`/`mesh`/`none`）、`Budget`（可选）、`MaterialId`（可选）。
- `ProcMeshResult`：`Visual`（Positions/Normals/UVs/Indices/LocalBounds）+ `Collision`（Kind + Boxes/Planes/ConvexHull/LowMesh）+ `CacheKey` + `TriangleCount` + `Warnings`。
- `cacheKey = generator + version + seed + canonical(params) + budget`；**`Scale` 不进缓存**，实例只做变换。
- 预算默认：单个视觉网格 8000 三角，单个碰撞 mesh 256 三角，SDF 默认 32–64（>96 必须在参数显式写且可能被预算拒），单关视觉 250 000 三角。超限：先降段数/分辨率，仍超则**报错并包含物体名**，禁止静默换形状。
- 坐标：引擎 `+Y` 上、单位面向 `+Z`（`CameraState` 约定）；Three.js 相机默认看 `-Z`，转换只在网页渲染器做一次并写进注释/fixture；`SourcePlayer` 不改坐标。
- 碰撞：玩家只认 Source hull + `SourceBrushWorld`；`CollisionBuilder` 统一实现 `auto` 映射：可站可贴墙的面优先生成平面/Box/凸 brush（`brush`/`compound`）；圆角倒角只改视觉；门洞洞口在视觉和碰撞两侧同时开；动态刚体走 Jolt 凸包/网格，不进玩家 brush 世界。
- 网页：`InputState` 字段不变（Move/Look/Jump/Crouch/Pressed/Held）；WASM 内按 128 Hz 固定步推进，JS 只按累加器调用 `fixedTick`；`SceneRenderPlan` 只传数据（无对象句柄），JS 翻译成 Three.js 对象。

---

## 3. 多窗口分工（Lanes）

| Lane | 职责 / 默认写范围 | 默认工具 | 队列 |
| --- | --- | --- | --- |
| `procmesh` | `Engine/Managed/Luo.ProcMesh/**`、`Engine/Managed/Luo.Engine/ProcMeshTypes.cs`、`Luo.Rendering/Renderer.cs` 及几何适配、`Games/LUO/Movement/SourceBrushWorld.cs`（仅碰撞接入任务）、`Tools/ConvertLegacyMeshes*` | Codex 窗口 A | TASKS §procmesh |
| `webcore` | `Engine/Managed/Luo.WebHost/**`、`Engine/Managed/Luo.Runtime/**`（接口拆分）、`Engine/Managed/Luo.Physics/**`（Web 实现）、`Engine/Managed/Luo.Engine/Contracts.cs`（共享令牌）、`Engine/Native/wasm/**`、`Workstreams/WEB_ENV.md` | Codex 窗口 B（或 Grok 窗口 B） | TASKS §webcore |
| `webfront` | `Web/**`、`Tools/PublishWeb.ps1`、`Web/README.md` | Grok Build 窗口 A | TASKS §webfront |
| `particles` | `Engine/Shaders/ParticleSim.hlsl`、`Engine/Native/include/luo_particles.h`、`Engine/Native/src/renderer_particles.h`、`Engine/Native/src/renderer.cpp`（仅粒子段）、`Engine/Managed/Luo.Rendering/Particles.cs`、`Engine/Managed/Luo.Engine/SceneParticles.cs`、`Games/LUO/Weapons/WeaponParticleSystems.cs`、`Games/LUO/Content/Vfx/**`、`Games/LUO/Gameplay/ParticleSystemManager.cs`、`Workstreams/PARTICLE_SYSTEM_PLAN.md` | Codex 窗口（独立新对话） | TASKS §particles、§13 |
| `steward`（可选） | `Workstreams/TASKS.md` 整理、`MASTER_PLAN.md` §9 需求池并入、跨 lane 静态审查；不写功能代码 | 用户或空闲窗口 | TASKS §steward |

**窗口铁律**
1. **一个窗口 = 一个 lane**；同一 lane 永不同时开两个窗口。开工前看 TASKS：本 lane 队首已是 `[~]`（别人在做）→ 什么也不改，直接报告"被占用"。
2. 窗口开场白（用户复制粘贴即可；也可只说"按 MASTER_PLAN 做一条"）：

   ```text
   先读 D:\Unity\LuoEngine\AGENTS.md 与 MASTER_PLAN.md §0/§9。我是 <procmesh|webcore|webfront> 窗口
   （不写 lane 时按 TASKS 从上到下第一条 [ ] 所在 lane 判定，当前是 procmesh）：
   按 Workstreams/TASKS.md 本 lane 第一条 [ ] 做一条后停下。
   ```

3. **共享文件令牌（唯一权威清单，`AGENTS.md` 只引用这里）**：`Engine/Managed/Luo.Engine/Contracts.cs`、`Games/LUO/Model.cs`、`Engine/Managed/Luo.Runtime/GameSession.cs`、`Games/LUO/LuoGameModule.cs`、`CMakeLists.txt`、各 `*.csproj`、`AGENTS.md`、`MASTER_PLAN.md` 同一时刻只允许一个 lane 改；只有任务 `写:` 列出的才可改，开始前在 TASKS 顶部 `令牌:` 行登记（`<lane> -> <文件> @<时间>`），提交后清除；被别人占着就挑本 lane 下一条不冲突任务。
4. **用户加需求**：用户直接编辑 `MASTER_PLAN.md` §9「需求池」（或对任意窗口说"加功能：…"由窗口代写）。窗口开工先扫需求池未并入的行，按 §9 规则并入 `TASKS.md` 再做；用户不需要再通知其他对话。
5. **用户人工验收点**：标了「门」的任务完成后，agent 在 TASKS 状态写 `[x] 待用户试玩`，并用 2 行说明用户该试什么、预期看到什么；用户说"通过"后下一依赖任务才解锁。**agent 不自己去跑游戏补证据。**

---

## 4. 省 token / 省时间的硬规则

1. **读**：只读 §0、本 lane 队列、任务 `读:` 列表（通常 ≤5 个文件）；大文件用 `Grep -n`/`Read offset`，不整读；同一轮不重复读同一文件；不 `ls -R`、不读二进制/图片/日志/`Out`。
2. **写**：只改任务 `写:` 列出的源文件；用定点 `Edit`，禁止为小改动整文件 `Write`；新文件只建任务要求的。
3. **输出**：汇报 ≤8 行；不贴完整 diff/源码/日志；不解释方案背景；不输出"我接下来打算…"的长篇计划。命令输出一律 `... 2>&1 | tail -20`。
4. **一条任务 = 一个对话**：完成后停下、本对话结束；下一条由用户开新对话（不自动连做，避免上下文滚雪球和抢跑验收）。
5. **不重复**：别人的 `[x]` 结论直接信（有疑问用静态读代码核对，不重跑）；同一源码不第二次编译；TASKS 已标 `[x]` 的不重查。
6. **不新建文档/目录**：不建 `Out/`、不建批次目录、不建总结 md、不建备份；除任务指定。旧文档已全部删除，不恢复。
7. **gemini/codex/grok 通用**：不依赖某个模型专属工具；只用读写文件、grep、git、以及 §5 允许的命令。

---

## 5. 验证与交付（覆盖旧规则）

用户负责**实际功能审查**（自己开游戏/网页玩）。Agent 默认只做代码级核对，减少 token 和机器噪音。

| 级别 | 触发 | 允许做的事 |
| --- | --- | --- |
| **V0 静态审查（默认）** | 所有任务 | 读自己的改动 + 对照任务「审查清单」逐条核对；不执行任何编译/运行/测试/脚本；无任何输出文件 |
| V1 编译检查（可选） | 用户说"编译一下"或任务明确写"可编译核对" | 仅对改动工程跑一次 `dotnet build <proj> -c Release -v q --nologo 2>&1 \| tail -20`；**不运行** exe/测试/游戏 |
| V2 运行/打包（仅用户点名） | 用户说"运行/打包/验收" | 才允许 `dotnet publish`/`dotnet run`、`--verify`、`--render-check`、网页本地服务器；不建证据目录 |

- 任务「审查清单」由静态检查项组成（几何数值、绕序、边界、无 NaN、接口引用方向、文件写入范围、是否破坏旧路径等）；逐条确认即可。
- 旧文档里的自动化测试表（已删除）**不强制生成测试代码、不默认运行**；转为任务的静态审查清单 + 用户按需人工验收；只有用户明确要求才写/跑自动化测试。
- 任务完成定义：代码已改 + 审查清单逐条过 + 无未说明的 `TODO`/`!` 阻塞 + TASKS 更新 + 单独 commit。**不建证据目录、不写 D28 九字段。**
- **V0 例外**：`W0` 环境探测任务允许执行只读命令（`dotnet --list-sdks`、`dotnet workload list`、`node -v`、`emcc -v` 等），不安装、不写代码。
- 已知约束（不要试图跑）：本机没有 Unity 编辑器；旧 `Build.ps1`/`Publish.ps1`/`Tests/` 已删除。
- **桌面预览打包（仅用户点名 V2 时做；精简包约 23 MB / 108 文件）**，按顺序执行（**最小包白名单与验收以 §14.4 / `Tools/VerifyGates.ps1` 为准，本节步骤与之冲突时以 §14.4 为准**）：
  1. **托管播放器**：`dotnet publish Apps\Player\LuoPlayer.csproj -c Release -r win-x64 --self-contained false -p:DebugType=none -o <新目录>`（framework-dependent，需本机 .NET 8 Desktop Runtime x64）。
  2. **游戏程序集**：`dotnet build Games\LUO\LUO.Game.csproj -c Release`，复制 `Games\LUO\bin\Release\net8.0\LUO.Game.dll` 与 `LUO.Game.deps.json` 到输出目录。
  3. **原生库 `LuoNative.dll`**（源码在 `Engine/Native`、`Engine/ThirdParty/SMAA`、`ThirdParty/JoltPhysics-5.7.0`；仅在原生有改动时需要重建）：`"D:\WeGameApps\VisualStudio\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe" -S . -B Out/native -G "Visual Studio 17 2022" -A x64`，再 `cmake --build Out/native --config Release --target LuoNative`，取 `Out/native/Release/LuoNative.dll`（`Out/native` 是未入库缓存，可删）。
  4. **静态资源**：复制 `Engine/Shaders` → `Shaders`、仓库根目录 `ThirdPartyNotices/`、`Games/LUO/{LUO.luoproject,PortalLab.luoproject,Levels,Audio,Content}`；不要带 `Diagnostics` 和 `Test1.luoproject`。
  5. **字体裁剪（只改包内副本）**：用 fonttools 把 `Games/LUO/Content/UI/NotoSansCJKsc-{Regular,Bold}.otf` 子集化为 GB2312 全集 + 游戏实际用字（约 3.4/3.5 MB，字形与渲染一致）；仓库内保留完整原件。
  6. **收尾**：写 `README.txt`、生成 `package-manifest.json`（排除清单自身）。当前成品 `Out/D33-Preview-20261223-01`；发布件见 GitHub Release `d33-preview-20261223`（`https://github.com/Fakeridah/LuoEngine/releases/tag/d33-preview-20261223`）。

---

## 6. 轨道 M：程序化建模（`procmesh`）

文件总落点（以本表为准）：

```text
Engine/Managed/Luo.ProcMesh/
  Luo.ProcMesh.csproj   ProcMesh.cs   ProcMeshRequest.cs   ProcMeshResult.cs
  ProcMeshCache.cs      ProcMeshBudget.cs   Generators/{Box,Plane,Cylinder,Sphere,...}Generator.cs
  Generators/Sdf/{SdfNodes.cs,SurfaceNets.cs}
  Collision/CollisionBuilder.cs     Compat/LegacyPrimitiveMap.cs
Engine/Managed/Luo.Engine/ProcMeshTypes.cs
```

| ID | 任务 | 写 / 读 | 审查清单（静态） | 依赖 |
| --- | --- | --- | --- | --- |
| **M0** | 建模核骨架与契约 | 写：`Luo.Engine/ProcMeshTypes.cs`、`Luo.Engine/Contracts.cs`（只加 `SceneObject.Proc`，并检查 JSON 序列化选项是否需注册）、`Luo.ProcMesh.csproj`、`ProcMesh.cs`、`Request/Result/Cache/Budget`；读：`Contracts.cs`、`Luo.Engine.csproj`、JSON 项目加载代码 | net8.0 + nullable、无 `PlatformTarget`、只引 `Luo.Engine`；`ProcMeshSpec` 字段齐全可 JSON 往返；`cacheKey` 含 generator/version/seed/canonical(params)/budget 且不含 Scale；`Generate` 入口可无窗口调用；旧字段体积不变 | - |
| **M1** | P0 基本体生成器：`box`/`plane`/`cylinder`/`sphere` | 写：`Generators/*.cs`、`Compat` 不需要；读：`Luo.Rendering/MeshGeometry.cs`、`UnityPrimitiveGeometry.cs`、`UnityPlaneGeometry.cs`、`Contracts.cs` | 单位 `box` 包围盒严格 `[-0.5,0.5]^3`；`plane`/`cylinder`/`sphere` 顶点/法线/UV/绕序与现内置几何一致（照抄数值与顺序，不重新发明）；法线单位、无零面积三角、无 NaN；`LocalBounds` 与顶点一致；Collision 默认：box→Box、plane→薄 Box/双面平面、sphere→Sphere、cylinder→凸包近似 | M0 |
| **M2** | 旧名兼容 + 渲染接入（**用户门**） | 写：`Compat/LegacyPrimitiveMap.cs`、`Luo.Rendering/Renderer.cs`（及其内置网格调用点）；读：`Renderer.cs`、`MeshGeometry.cs` 调用处、`Levels/FirstLevel.json` | `cube/plane/cylinder/sphere` 与 `proc:*` 都走 `ProcMesh.Generate`；OBJ 路径保留；GPU 缓存键用 `CacheKey`（旧键清理/不混用）；`Scale` 仍只在绘制矩阵；无 WinForms/渲染反向引用建模核。不改 `FirstLevel.json` | M1 |
| **M3** | `CollisionBuilder` + `SourceBrushWorld` 代理接入（**用户门**） | 写：`Collision/CollisionBuilder.cs`、`SourceBrushWorld.cs`、必要的最新 `ColliderSpec`/`ProcMeshTypes.cs` 扩展（令牌）；读：`SourceBrushWorld.cs`、`SourcePlayer.cs` 构造/查询、`Contracts.cs` | `auto` 映射集中在 `CollisionBuilder`；`brush`→Box/斜面 brush，`compound`→多 Box（门洞/台阶），`convex`→凸包，`mesh`→低模 ≤256 三角进现有 Mesh brush，`none`→无；静态 proc 物体同时给 Jolt 一个等价静态代理（动态刚体求解用）；旧 `ColliderSpec` 路径零行为变化；平面法线朝外、可站面 `n·Up ≥ WalkableNormal`；不用渲染平滑法线做碰撞 | M2 |
| **M4** | P1 KZ 积木：`roundedBox`/`ramp`/`wedge`/`stairs`/`frame`/`pillar` + `Levels/ProcLab.json`（**用户门**） | 写：`Generators/{RoundedBox,Ramp,Wedge,Stairs,Frame,Pillar}Generator.cs`、`Games/LUO/Levels/ProcLab.json`（必要时登记到 `LUO.luoproject` 关卡表）；读：对应 `CollisionBuilder`/`Levels/*.json` 结构 | 门洞参数同时驱动视觉开洞与碰撞多 Box 开洞（洞口尺寸一致）；圆角只改视觉、碰撞仍 Box；`ramp`/`wedge` 碰撞为斜面凸 brush；`stairs` 每级一个 Box；参数全部来自 JSON，无隐藏常量 | M3 |
| **M5** | 预算、缓存上限与 `--dump-proc` | 写：`ProcMeshBudget.cs`、`ProcMeshCache.cs` 强化、必要时 `Apps/Player/Program.cs` 加 `--dump-proc <level>`；读：对应文件 | 上限：视觉 8000 三角/碰撞 mesh 256/SDF 64/单关 250k；超限错误文本含物体名；相同参数（含 7 个 Cube）进程内只生成 1 份；缓存键/seed 规则正确（无噪声生成器忽略 seed）；`--dump-proc` 输出生成器/三角数/碰撞类型/缓存键，参数解析不破坏现有 CLI | M4（缓存基础在 M0 已有，可提早） |
| **M6** | P2 构造生成器：`extrude`/`lathe`/`array` | 写：`Generators/{Extrude,Lathe,Array}Generator.cs` 与参数 DTO；读：`ProcMeshTypes.cs` | 2D 轮廓挤出带端盖、法线正确；lathe 绕 Y 轴、起止角/段数参数校验；`array` 输出多实例变换、共享一份视觉网格（不合并成大 mesh）；非法轮廓/段数报错含物体名 | M5 |
| **M7** | P3 SDF 节点 + Surface Nets | 写：`Generators/Sdf/*`；读：`ProcMeshTypes.cs`、现有预算 | 节点集：`sdBox/sdRoundBox/sdSphere/sdCylinder/sdPlane`，运算 `union/subtract/intersect/smoothUnion/smoothSubtract`，变换平移/旋转/缩放；Surface Nets 输出闭合索引、法线由场梯度或面法线统一（单位长）；默认 32–64，>96 需显式且受预算；**只做视觉；碰撞必须另给代理**；计算在加载期，不在 tick | M5 |
| **M8** | 程序化材质预设：`lit.checker`/`lit.noise`/`lit.brick` | 写：材质预设定义（`ProcMesh` 或 `Luo.Rendering` 材质接入点）+ HLSL/参数桥接；读：`LitMaterial` 定义、`Renderer` 材质创建、`UnityPrimitiveGeometry` UV 约定 | 默认纯色路径完全不变；预设只依赖 UV/颜色/尺度参数，参数可被网页 `MaterialMap.js` 复用（同一份参数语义）；无贴图文件依赖；不破坏既有材质/贴图路径 | M2 |
| **M9**（可选） | 旧关转换工具 `Tools/ConvertLegacyMeshes` | 写：`Tools/ConvertLegacyMeshes*` | 只改 `mesh` 旧名→`proc:*`（按需是否写 `proc`），不动 position/rotation/scale/collider；可重复运行幂等；错误不覆盖原文件 | M2，用户点名才做 |
| **M13** | P0 Unity portal parity tranche 1: recursive RT size and ordinary portalable object angular velocity | Write: Games/LUO/Gameplay/PortalViews.cs, PortalObjectTransport.cs, Luo.Engine/Contracts.cs, Luo.Physics/*, Engine/Native/include/luo_api.h, Engine/Native/src/physics.cpp; read: Unity RecursivePortalCamera.cs, PortalableObject.cs, PortalTransformMath.cs | RT scale 0.75, rounded with minimum 1; dynamic and kinematic object linear and angular velocities use the same portal rotation; dynamic gravity split is preserved; native and managed APIs match; Release build, publish, and both requested render-checks | User requested
| **M14** | P0 Unity portal subsystem full parity; remains active until the 10-item checklist is aligned | Write: Games/LUO/Gameplay/PortalNetwork.cs, PortalSpace.cs, PortalViews.cs, UnityGunPortalRenderer.cs, PortalObjectTransport.cs, PortalHost*.cs, PortalCarvePolygonClip.cs, Games/LUO/Movement/SourcePlayer.cs, Games/LUO/Weapons/PortalPlacementWeapon.cs, PortalPlacementProbe.cs, PortalPlacementValidation.cs, PortalWeaponCrosshair.cs; read: D:\Unity\LUO\Docs/WEAPONS.md, MOVEMENT.md, RENDERING_AND_AUDIO.md, GAMEPLAY_AND_EVENTS.md, CUSTOM_ENGINE_PORT_CHECKLIST.md and the named Unity portal sources | Reconcile all 10 user checklist items against Unity file and line; preserve the explicitly allowed brush/Jolt/D3D11/particle implementation differences only where output matches; record each mismatch and blocker; run requested Release build, publish, and both render-checks; keep task active until all actionable items are aligned | M13

---

## 7. 轨道 W：Three.js 网页版（`webcore` + `webfront`）

目录落点（以本表为准）：

```text
Engine/Managed/Luo.WebHost/        Luo.WebHost.csproj  WebGameHost.cs  WebExports.cs
Engine/Native/wasm/                CMakeLists.txt  physics_wasm.cpp
Engine/Managed/Luo.Physics/        WebPhysicsWorld.cs（或 web 专用实现）
Web/                               package.json index.html src/{main,host,input}.js src/render/* src/audio/* src/storage/* vendor/three.module.js
Tools/PublishWeb.ps1
```

| ID | Lane | 任务 | 写 / 读 | 审查清单（静态） | 依赖 |
| --- | --- | --- | --- | --- | --- |
| **W0** | webcore | 环境核对与安装清单 | 写：`Workstreams/WEB_ENV.md`；读：无 | **V0 例外：本任务允许运行只读探测命令**（`dotnet --list-sdks`、`dotnet workload list`、`node -v`、`emcc -v`/`emsdk`、`python --version`，不安装）；把缺失项的**精确安装命令**（如 `.NET 8 SDK`、`dotnet workload install wasm-tools`、emsdk 安装步骤，含 net8 vs SDK9 版本注意）写成一页清单给用户执行；**不自动下载安装大 SDK**，除非用户说装 | - |
| **W1** | webcore | 桌面依赖拆接口（桌面行为不变） | 写：`Luo.Engine/Contracts.cs`（接口，令牌）、`Luo.Runtime/*`；读：`Contracts.cs`、`GameSession.cs`、`LuoGameModule.cs` 中平台调用、`GameScreenshotCapture.cs` | `Luo.Engine`、`Luo.Runtime` 目标 `net8.0` 且不引用 WinForms/System.Drawing/直接 Win32 P/Invoke；游戏/会话对 显示、输入、音频、存档、字体测量、渲染计划 均经接口，桌面默认实现仍在 `Apps/Player` 注入或已有默认；`SourcePlayer`/`SourceBrushWorld` 保持纯 C#；现有桌面调用路径不删不改语义 | M0（令牌）+ W0 读结论 |
| **W2** | webcore | `Luo.WebHost` 工程（net8.0，可编 browser-wasm） | 写：`Engine/Managed/Luo.WebHost/**`；读：`GameSession.cs`、`IGameModule`、`LuoGameModule` 构造、`ProjectFile` 加载、`InputState`、`SceneRenderPlan`、`CameraState`、`Web/README` 里 host API 约定 | 不引 `Luo.Rendering`/`Apps/Player`/WinForms；`WebGameHost` 包 `GameSession`：加载项目（从虚拟/获取的 JSON 文本）、按 128 Hz 固定步 tick、注入 `InputState`、取相机/HUD/渲染计划、重置；音频用静音/WebAudio 实现接口；存档用内存/JS localStorage 接口；无平台 P/Invoke 直接调用 | W1；browser-wasm 工具链就绪（否则先完成 net8.0 可编版本并在 WEB_ENV 记录阻塞） |
| **W3** | webcore | 物理 WASM（Jolt 子集）+ `WebPhysicsWorld` | 写：`Engine/Native/wasm/CMakeLists.txt`、`physics_wasm.cpp`、`Luo.Physics` 中 Web 实现；读：`luo_api.h` 物理函数与 `physics.cpp` 的导出/ABI、`IPhysicsWorld`、`NativePhysicsWorld.cs`、`Native.cs` | 只编 Jolt + `LuoPhysics*` 物理函数子集（AddBody/Remove/SetPose/GetPose/SetVelocity/GetVelocity/Step/Raycast/SweepBoxAll/OverlapBox/SetLayerCollisionMatrix 等），**不含渲染/音频/Win32**；复用 `luo_api.h` 结构体 ABI 避免漂移；`WebPhysicsWorld` 接口与原生实现一一对应；静态 brush 仍走 C# `SourceBrushWorld` | W0；W2 可并行（不同文件） |
| **W4** | webcore | `SceneRenderPlan` 跨端 DTO/导出契约 | 写：`Luo.Engine/Contracts.cs` 或新 `RenderPlanDto.cs`、`WebGameHost` 导出；读：`SceneRenderPlan`/`CameraState` 定义、`Renderer.cs` 消费处 | 渲染计划是纯数据（图元、meshKey/引用、矩阵/变换、颜色、裁剪、视图目标、HUD 文本），无 class 句柄/委托；导出 JSON 字段稳定并有 `Web/fixtures/render-plan.sample.json` 样例与注释；桌面渲染器仍消费原结构（加 DTO 不破坏现有路径） | W2（可与 W1 后并行） |
| **F0** | webfront | `Web/` 骨架（无打包器，原生 ESM） | 写：`Web/package.json`（锁 Three 版本）、`Web/index.html`、`Web/src/main.js`、`host.js`（薄封装/可 mock）、`input.js`、`render/ThreeRenderer.js`、`render/MaterialMap.js`、`render/HudOverlay.js`、`storage/`、`audio/`、`Web/README.md`、fixture 引用 | 无打包器依赖、`vendor/three.module.js` 本地化（npm 拷贝步骤写进 README）；JS 仅做加载/输入/翻译渲染计划/存档，**零移动/碰撞/建模逻辑**；host API 调用面与 W2 约定一致（先用 fixture/mock 给 W2 后接入） | W4 的样例（可先用文档字段占位，W4 完成后对齐） |
| **F1** | webfront | Three.js 执行 `SceneRenderPlan`：关卡网格/相机/光照/材质 | 写：`src/render/*.js`；读：`RenderPlanDto`/fixture、`Contracts.cs` 的相机/材质字段、`Renderer.cs` 矩阵约定 | 相机坐标转换只在这里：C# `+Z` 前→Three 相机本地 `-Z`，`+Y` 不变；`LitMaterial`→`MeshStandardMaterial`：baseColor→color，metallic→metalness，smoothness→roughness=1-smoothness；无贴图不加载；网格只从 ProcMesh 导出的顶点/索引建 `BufferGeometry`（不自己用 BoxGeometry 造关卡）；方向光+环境光；`Scale` 变换正确 | F0；W4（字段对齐） |
| **F2** | webfront | 输入 → `InputState` + Pointer Lock | 写：`src/input.js`、`host.js` 输入调用；读：`InputState` 字段、桌面 `Form` 键位（WASD/Space/Ctrl/Esc/鼠标灵敏度 `mouseRadiansPerPixel`） | WASD/方向→Move；鼠标位移仅在 Pointer Lock 时转 Look（弧度，用项目灵敏度）；Space→JumpPressed/JumpHeld；Ctrl→Crouch；Pressed/Held 每 tick 正确置位与清空；失焦清空按住；菜单打开时点击不转视角；Esc→暂停命令；不自己算位置 | F0 |
| **F3** | webfront | 128 Hz 固定步循环与 HUD | 写：`src/main.js`、`HudOverlay.js`；读：`WebGameHost` tick 接口、`GameSession` 固定步语义、HUD 字段 | rAF 累加器按 1/128 调 `fixedTick`（丢帧上限与追帧策略写明，不改变节奏——同 W3 要求）；输入在 tick 边界注入；刷新/重启可重新加载项目；HUD 文本/准星/菜单元素按计划绘制，不参与游戏状态 | F1、F2；W2 接口（mock 可先行） |
| **F4** | webfront | 主菜单、暂停、选关、存档 | 写：菜单相关 JS + `storage/WebSaveStore.js`；读：游戏模块 HUD/菜单数据结构、`ISaveStore`、现有菜单流程 | 菜单/暂停/切关/重开由 WASM 状态驱动，JS 只渲染和回传点击/按键；存档走 localStorage/IndexedDB 适配 `ISaveStore`；刷新后可重新开始；焦点丢失/恢复行为正确 | F3 |
| **F5** | webfront | 传送门最小可见（如第一关已有） | 写：`ThreeRenderer.js` 中视图/渲染目标/裁剪；读：`SceneRenderPlan.Views/Targets/ClipPlane` 字段、桌面 Portal 渲染最小语义 | 递归层数先 1；离屏 `WebGLRenderTarget` 贴到门面；`ClipPlane` 做近平面裁剪（或 `clippingPlanes`）；穿越后相机/视图正确；桌面已有渲染不受影响 | F4 |
| **F6** | webfront | `Tools/PublishWeb.ps1` 与资源打包 | 写：`Tools/PublishWeb.ps1`、`Web/README.md` 发布节；读：`.luoproject`/关卡 JSON、素材引用路径 | 产物 `Out/web/LuoEngine`：index.html、JS、vendor、wasm 产物、`Games/LUO`（luoproject/Levels 及实际引用纹理/音频/字体）、`package.json` 不必须；仅带引用到的资源；缺文件时页面显示缺失路径而非黑屏；给出 `npx serve` 本地命令；`file://` 不要求；构建步骤清晰可重复（默认不自动跑，用户要求时执行） | W2/W3、F1–F5 |
| **F7** | webfront | 网页人工验收清单（9 条，写进 `Web/README.md`；不引用已删旧方案编号） | 写：`Web/README.md`；不改代码 | 每条列出：用户操作步骤、预期现象、失败时看哪条日志/控制台信息；覆盖独立打开、离线播放器不启动、128Hz 固定步、桌面/网页落地位置对照方法、输入焦点、菜单点击、缺文件报错、`proc:box` 与碰撞对齐（脚轮/物品位置）、刷新重开 | F1–F6 |

---

## 8. 执行顺序与并行建议

1. **两个窗口开工**：
   - Codex 窗口 A → `procmesh`：`M0` → `M1` → `M2`（到 M2 停下等用户试玩第一关）。
   - Grok Build 窗口 A → `webfront`：`F0`（先做 DOM/输入/材质映射/骨架与 fixture，不依赖 WASM 编译），同时把 `W0` 环境核对作为只读工作让用户或有空窗口跑；F1 等 W4 字段对齐后再定稿。
2. **第三个窗口 / Codex 第二窗口**（可选，随时可开）：`webcore`：`W0`（若还没做）→ `W1` → `W2` → `W3` → `W4`。`W1` 依赖 `M0` 写入 `Proc` 字段（已做完时不用等）。
3. **关键路径**：
   - 桌面程序化：M0→M1→M2 →（用户试玩第一关）→ M3→M4 →（用户试玩 ProcLab）→ M5→（M6/M7/M8 按需求）。
   - 网页：W0/W1→W2/W3/W4 → F0→F1→F2→F3→F4→F5→F6 →（用户手动打开网页验收）→ F7 完成清单。
4. **用户验收门**：M2、M4、F3/F4、F5 完成后停；agent 不跑，等用户说"通过/有问题：…"。有问题按新需求写进本文件 §9「需求池」，不在原任务上偷偷改大范围。

---

## 9. 任务板（`TASKS.md`）与需求池（用户在此追加需求）

- `Workstreams/TASKS.md`：按 lane 分节，每行 `- [ ] T-<ID> ...`。状态：`[ ]` 待做、`[~] <lane>@<time>` 进行中（同一时刻每 lane 最多一条）、`[x] <commit> [待用户试玩]` 完成、`[!] <原因>` 阻塞。**只改本 lane 行和顶部令牌**。`[x]` 保留 2 周后删除（文件 ≤12 KB）。
- **需求池（用户唯一入口，见本节末尾）**：用户所有要加的功能写在那里，一句话一行即可，可带 `P0/P1/P2`、`lane:<名>`、`验收：…`；也可以直接对窗口说"加功能：…"由窗口代写。
- **自动认领**：任何窗口每轮开工先扫需求池未标 `→ 已并入 T-<ID>` 的行。属于本 lane 的（或未标 lane 且按关键词归本 lane：Web/Three.js→`webfront`，WASM/WebHost/接口拆分→`webcore`，建模/碰撞/桌面→`procmesh`，整理/审查→`steward`）立即并入本 lane（`P0` 放队首，其余队尾），给新 ID（同类顺延：`M10…`/`W5…`/`F8…`），并在这行末标 `→ 已并入 T-<ID>`；不属于本 lane 的不动，留给对应 lane 的窗口。
- 任务细节只写 ID、写/读路径、审查清单（§6/§7 同名 ID）；完成记录只写 TASKS 行 + git commit，不另建进度/交接文件。

### 需求池（用户追加；一句话一行）

- P0 第一版含武器链：对照只读 `D:\Unity\LUO\Assets\Ridah\RidahWeapons`（`WeaponController`、`PortalPlacement`、`MagnetGun`、`LaserWeapon`、`RingMenu` 等），桌面 `Games/LUO` 实现可玩放门与切换；`lane:procmesh` → 已并入 T-M10/T-M11/T-M12
- P1 可见性剔除：不止粒子，场景里会提交绘制的东西都要能被裁掉；规划未定，先按下面「剔除规划草案」补全，确认后再拆任务。`lane:procmesh`
- P0 通用 GPU 粒子系统：建立完整引擎级粒子系统（非针对几个效果写死），再逐项复刻 Unity 13 个 `.vfx`；方案 `Workstreams/PARTICLE_SYSTEM_PLAN.md`，实现步骤见 §13。`lane:particles` → 已并入 T-P0/T-P1/T-P2/T-P3/T-P4

- P0 LuoEngine portal subsystem parity against Unity: align placement, visuals, recursion, player and ordinary object transit, carving, feedback, and input boundaries; brush/Jolt/D3D11/particle implementations may differ while results stay aligned. M13 tranche is complete. Full checklist is assigned to M14 and remains active until aligned. lane:procmesh → 已并入 T-M14

### 剔除规划草案（2026-12-23；待用户确认后再拆任务）

目标：镜头外、被挡住、或对当前视图无贡献的提交，都不要再走完整绘制。桌面权威在 `Engine/Native/src/renderer.cpp`；网页继续用 Three.js 视锥，不把 D3D11 Hi-Z 搬进浏览器。

**桌面现状（已写进渲染器，待试玩确认）**

| 对象 | 视锥 | 遮挡 Hi-Z | 说明 |
| --- | --- | --- | --- |
| 不透明 / AlphaClip 网格 | 有 | 有，两阶段 | 主视图、离屏视图、传送门视图各自一套 |
| 透明网格 | 有 | 有，当前帧 Hi-Z | 不写入深度，不当遮挡体 |
| 粒子 | 有 | 有，当前帧 Hi-Z | 入队时先做视锥和传送门裁剪面 |
| 贴花 | 有 | 无 | 只按贴花盒视锥跳过全屏 pass |
| 阴影投射 | 无 | 无 | 仍画全部可投影物体 |
| Overlay / 屏幕 UI | 不做 3D 剔除 | 不做 | 走自己的相机或屏幕空间 |

**还该纳入规划、目前仍整批提交的**

1. 阴影：按光源视锥裁投影物；远处小物体可再做距离裁。
2. 托管侧：`Renderer.RenderView` 仍把全部可见物体、粒子、贴花送进原生层；CPU 组批和跨视图复制还在。
3. 传送门：每个递归视图都重提全世界物体；应按该视图相机再裁一次（原生层已按视图做，托管侧仍全量提交）。
4. 粒子模拟：发射器在镜头外时，是否停模拟、降频，还是只停绘制。
5. 激光/磁轨特效：光束粒子和沿线贴花数量随射程涨，需要上限或按段合并。
6. 局部灯、角色部件、碰撞调试线框、天空以外的全屏 pass。
7. 网页：Three.js 默认视锥；粒子、贴花、传送门离屏视图要单独核对。
8. 以后物体量上来：GPU-driven / meshlet 簇剔除，不作为当前第一步。

**建议拆分顺序（未确认，不自动开工）**

1. 先把「该裁的提交清单」定死：网格、粒子、贴花、阴影、传送门视图、调试线。
2. 再补阴影视锥和托管侧提交裁剪，避免原生已裁、CPU 仍全量打包。
3. 然后处理特效数量上限、镜头外粒子模拟策略。
4. 网页只做对等的视锥/批次裁剪，不追桌面 Hi-Z。
5. 物体和粒子到万级以后，再评估 GPU-driven。

验收口径（待你改）：背对或隔墙时，帧时间应明显下降；正面可见物不能被误裁；传送门另一侧该看见的仍要看见。

---

## 10. Git 与回滚

- 开工先 `git status --short`；若出现非本任务的未提交改动：不要 `git add -A`，只 `git add` 本任务明确列出的路径，并在汇报里提示有他人未提交改动。
- 一个任务一个 commit：`git commit -m "T-M1: P0 基本体生成器"`（ID 前缀与 TASKS 一致）。提交前确认 `git status --short --ignored=no` 中没有 `Out/`、`bin/`、`obj/`、临时文件被 staged。
- 禁止 `git reset --hard`、`git checkout -- .`、改写历史；回退用 `git revert <commit>` 或新任务修正。
- 大改动前不要求备份（git 即备份）；不要创建 `.bak`。

---

## 11. 已知事实与风险（照此避坑）

- 桌面现状（截至 2026-12-23，`master`）：D33 碰撞已完成（静态/动态/不规则 Source brush，sensor 走 brush）；最新可玩预览包 `Out/D33-Preview-20261223-01` 为精简包（约 23 MB，108 文件 = 清单列 107 + `package-manifest.json` 自身；framework-dependent 需 .NET 8 Desktop Runtime，字体按 GB2312+游戏用字子集化，不含 `Diagnostics`/`Test1.luoproject`）；GitHub Release `d33-preview-20261223` 附 zip 下载。`Out/native` 已删除（原 75 MB CMake 缓存，不入库；原生源码在 `Engine/Native` + `Engine/ThirdParty/SMAA` + `ThirdParty/JoltPhysics-5.7.0`，按 §5 步骤 3 可重建）。`Games/LUO/Diagnostics/Test1/{scene,level}.json` 被 `.gitignore` 例外跟踪（`LUO.Game.csproj` 内嵌 `scene.json`，缺了会用不了）。
- GitHub 仓库只放源码与素材：`Games/LUO`（游戏代码/关卡/素材/完整字体原件，可直接编辑）、`Engine/`（托管+原生源码+着色器+SMAA）、`ThirdParty/JoltPhysics-5.7.0`（Jolt 源码及 `Build/` 目录，编译原生引擎用）、`Apps/Player`、`ThirdPartyNotices/`、`CMakeLists.txt`、`README.md`、`MASTER_PLAN.md`/`AGENTS.md`/`Workstreams/`、`Games/LUO/Diagnostics/Test1/{scene,level}.json`。`Out/`、`bin/`、`obj/`、`ThirdParty/*.tar.gz`、`Games/LUO/Diagnostics` 其余媒体均被忽略，不入库。
- 原 Unity 工程 `D:\Unity\LUO` 只读参考；本机没有 Unity 编辑器。参考用 Source/gokz 源码（如 `cstrike15_src-master`、`gokz-master`）不在本仓库也不在 `ThirdParty/`，任务需要核对时由任务显式给出路径（这是 `AGENTS.md` “不读 ThirdParty”的例外）。
- 根目录 `Tools/` 已删除（`Build.ps1`/`Publish.ps1`/`Tests/` 同样已删）；`Games/LUO/Tools/`（Unity 导出/审计 Python 脚本）仍在仓库；F6 的 `Tools/PublishWeb.ps1` 是待新建文件。桌面打包按 §5。
- 本机工具链：`dotnet` 9.0.305 SDK（工程目标 net8.0），Node v22.23.4 已有；`emcc` 未安装（PATH 找不到），`wasm-tools` 工作负载未知（W0 查）。**browser-wasm 注意**：SDK 9 的 wasm workload 对 `net8.0` 目标可能不匹配；若不行，安装 .NET 8 SDK 或仅将 `Luo.WebHost` 目标设为 `net9.0`（核心库保持 net8.0），把决定写进 `Workstreams/WEB_ENV.md`。
- 首次 Web 构建、需要下载 SDK/emsdk/工作负载时：先写清单，等用户明确说"装"再做。
- `LuoNative.dll` 一个库同时含物理/渲染/音频；wasm 必须拆分，只编物理子集（+未来音频可选）。
- 渲染侧旧几何代码在 `Engine/Managed/Luo.Rendering/UnityPrimitiveGeometry.cs`、`UnityPlaneGeometry.cs`、`MeshGeometry.cs`：M1 照抄数值与绕序，别重写规则。
- 旧文档（COORDINATION/FINAL_ENGINE_PLAN 等）已删除，需要查历史用 git（`git log`/`git show`）；不再新建大文档。

---

## 12. 立刻开始（用户操作）

1. 开 Codex 窗口（对话一）→ 粘贴 §3 开场白，lane 填 `procmesh`。
2. 开 Grok Build 窗口（对话二）→ 粘贴开场白，lane 填 `webfront`。
3. （可选）开第三个窗口（对话三）→ lane 填 `webcore`，先把 `W0`/`W1` 做了，网页能更快跑起来。
4. 以后要新功能：直接写进本文件 §9「需求池」（或对任意窗口说"加功能：…"让它代写），窗口开工自动认领，不用再对各对话重复说明；`P0` 可插队。
5. 通用 GPU 粒子系统：开 Codex 新对话，粘贴 §13 末尾的 `particles` 开场白，逐条做 T-P0→T-P4（一条任务=一个对话）；逐条实现步骤在 §13，设计细节在 `Workstreams/PARTICLE_SYSTEM_PLAN.md`。
5. 每个任务做完就开新对话做下一条（一条任务 = 一个对话，最省 token）。涉及你能玩到的变化时，自己双击 `Out\D33-Preview-20261223-01\LuoPlayer.exe` 或浏览器试一下，通过/不通过直接反馈。

---

## 13. 轨道 P：通用 GPU 粒子系统（`particles`）

> 目标：观感一致 + 最优性能 + 最小内存 + 程序化 + 可复用 + 完全兼容引擎的**通用 GPU 粒子系统**；Unity 13 个 `.vfx` 是第一批观感验收目标，不为几个效果写死。完整方案 `Workstreams/PARTICLE_SYSTEM_PLAN.md`（开工必读，含 §1 六条设计铁律 R1–R6 = 验收红线），Unity 权威 `D:\Unity\LUO`（只读）。一条任务=一个对话，按 TASKS §particles 从上到下做第一条 `[ ]`；每条任务自审清单须逐条核对 R1–R6；默认 V0 静态审查，不编译不运行（除非用户点名）。

文件落点总表（以本表为准）：

```text
Engine/Shaders/ParticleSim.hlsl              GPU 模拟 + GPU billboard 渲染
Engine/Native/include/luo_particles.h        GPU 粒子原生 ABI
Engine/Native/src/renderer_particles.h       GPU 粒子常量/StructuredBuffer 结构
Engine/Native/src/renderer.cpp               仅粒子段：池/Dispatch/绘制接线
Engine/Managed/Luo.Rendering/Particles.cs    托管 GPU 粒子 API
Engine/Managed/Luo.Engine/SceneParticles.cs  曲线/渐变契约（复用并放开 HDR）
Games/LUO/Gameplay/ParticleSystemManager.cs  运行时管理
Games/LUO/Weapons/WeaponParticleSystems.cs   硬编码效果，P2 迁为资产后删除
Games/LUO/Content/Vfx/**                     特效资产 JSON + 贴图
Games/LUO/Tools/ExtractVfxContracts.py       P4 .vfx 契约提取器
```

| ID | 任务 | 写 / 读 | 实现步骤（新对话照此执行） | 审查清单（静态） | 依赖 |
| --- | --- | --- | --- | --- | --- |
| **P0** | S1 GPU 粒子底座 | 写：`ParticleSim.hlsl`、`luo_particles.h`、`renderer_particles.h`、`renderer.cpp`（粒子段；共享文件先登记令牌）、`Luo.Rendering/Particles.cs`；读：`Particles.hlsl`、`Occlusion.hlsl`、`renderer.cpp:381-410/546-575/2290-2350/2518/2550`、`luo_particles.h`、`Particles.cs` | ① 定义 `GpuParticle` 结构（pos/vel/age/life/size/color/rot/angSpeed/seed/emitterId/flags）与 `ParticleSim.hlsl` 三个 compute：`CS_Emit`（从 emit 请求+free-list 分配并初始化）、`CS_Update`（积分重力/阻力、按寿命采样曲线渐变、超龄归还 free-list）、`CS_BuildDrawArgs`（写 `DrawInstancedIndirect` 参数）；② 加 GPU billboard `VSGpuParticle`/`PSGpuParticle`，复用 `ParticleGpu` 常量与 clip plane；③ `renderer.cpp` 构造加载 shader、建粒子池 StructuredBuffer（上限 262144）+ free-list（Append/Consume）+ counter + indirect args + emit buffer，`LuoRendererGpuParticleStep` 导出；④ `Execute()` 透明排序段接入 GPU 粒子批次；⑤ `Particles.cs` 托管封装 emit/step/draw 与上限 | 固定上限 262144、满池策略明确；free-list 用原子操作无竞争；`DrawInstancedIndirect` 与 feature level 11_0 相容；**模拟每帧 step 一次、不挂在 `LuoRendererBegin`**（Begin 会被主视图与各传送门视图多次调用）；多视图共享同一粒子池、仅换 VP/right/up/clipPlane；64B ABI 校验不变；现有 CPU `LuoRendererDrawParticles` 路径零行为变化 | - |
| **P1** | S2 通用模拟模块 | 写：`ParticleSim.hlsl`、`SceneParticles.cs`（放开 HDR 色值限制）、`Particles.cs`；读：`PARTICLE_SYSTEM_PLAN.md` §4.1/§4.2、Unity `Sparks.vfx` 参数 | ① 形状采样 Point/Box/Sphere/Cone/Circle（+Mesh 预留）；② 曲线/渐变按归一化寿命采样，颜色放开 RGB>1（HDR），对齐 Unity gradient colorKeys+alphaKeys；③ Update 补阻力 drag、turbulence 噪声（确定性 hash）、力场、velocityOverLife、角速度旋转；④ 子发射器触发（死亡/碰撞/时间事件写入新 emit 请求）；⑤ 全部参数由 emit 请求结构体驱动，无任何针对具体特效的分支 | 参数全部数据驱动、无硬编码常量分支；随机数确定性可复现；HDR RGB>1 不被钳制、alpha∈[0,1]；子发射器不产生未回收槽位；形状采样不产生 NaN/零向量 | P0 |
| **P2** | S3 资产格式 + EffectManager | 写：`ParticleEffectAsset.cs`、`ParticleSystem.cs`、`ParticleSystemManager.cs`、`Games/LUO/Content/Vfx/*.json`、`WeaponParticleSystems.cs`（迁完删除硬编码）、`WeaponLoadout.cs`/`LuoGameModule.cs`（共享令牌）；读：`PARTICLE_SYSTEM_PLAN.md` §4.1/§4.4、`WeaponParticleSystems.cs`、`WeaponLoadout.cs`、`LuoGameModule.cs` | ① 定义 `ParticleEffectAsset` JSON（多 EmitterDef + 子发射器引用 + 渲染配置，字段对齐 §4.1）；② `ParticleSystem`：Play/Stop/Pause/Restart/SendEvent + 参数覆盖；③ `ParticleSystemManager`：资产注册、实例对象池、全局上限、固定步推进、World/Local 空间、暂停冻结、`PlayEffect(asset, pose)`；④ 把激光束/火花/磁力波三个硬编码效果配成 JSON 资产并接线，确认一致后删 `WeaponParticleSystems.cs` 硬编码 | 新特效纯靠加 JSON 完成、不改引擎；切枪/松手无残留粒子；对象池无泄漏；`ParticleBatches` 每帧清理规则保持；共享令牌改前登记 | P1 |
| **P3** | S4 渲染增强 | 写：`ParticleSim.hlsl`、`Particles.hlsl`、`renderer.cpp`（粒子段，令牌）；读：`PARTICLE_SYSTEM_PLAN.md` §4.3、`Particles.hlsl`、`renderer.cpp` 深度/透明管线 | ① 软粒子：采样场景深度做深度淡出；② Trail/Ribbon：历史位置环形缓冲 + 条带网格；③ Mesh 粒子输出（供 `PointerDance` 类）；④ Billboard 朝向模式：Camera 面向 / 沿速度 / 固定朝向 | 软粒子不破坏现有深度与透明排序；拖尾顶点数有上限；Mesh 粒子复用现有网格绘制路径；朝向模式参数可 JSON 配制 | P2 |
| **P4** | S5 Unity .vfx 契约提取与复刻 | 写：`Games/LUO/Tools/ExtractVfxContracts.py`、`Games/LUO/Content/Vfx/*.json`、贴图转 PNG、**逐效果对照表**（写入 `Games/LUO/README.md` 或方案文档附录）；读：`PARTICLE_SYSTEM_PLAN.md` §8、Unity `D:\Unity\LUO\Assets\**\*.vfx` 与 `.meta` | ① 写 `.vfx` YAML 提取器解析 `m_SerializableObject` JSON（float/Vector2/3/Gradient/Texture guid）导出结构化 JSON；② 贴图按 guid 反查 `.meta` 转 PNG 放 `Content/Vfx/` 并同步预览目录；③ 13 个效果逐个配成资产，核心玩法 7 个优先（Sparks/Trails/WhiteGlow/BlackGlow/MagnetWave/Portal/PointerDance），菜单氛围 6 个其次；④ 每效果出对照表 `契约项 \| Unity \| 桌面 \| 一致?(是/部分/否)`，部分/否注明简化或阻塞；HDR 渐变（如 Sparks `r=1087.6`）按原值复刻 | 提取器解析覆盖全部常量槽；节点连线计算的动态属性已标注并在 P1 对应模块实现；每个效果有对照表、无近似值冒充一致；HDR 火花由浮点 RT+Bloom 呈现 | P2（P3 供 Mesh/菜单特效） |

**新对话开场白（可直接复制给 Codex，lane 填 `particles`）：**

```text
读 D:\Unity\LuoEngine\AGENTS.md、MASTER_PLAN.md §0/§9、Workstreams\PARTICLE_SYSTEM_PLAN.md
和 MASTER_PLAN.md §13。我是 particles 窗口，按 Workstreams\TASKS.md §particles 第一条 [ ] 做一条后停下。
```

---

## 14. 验收闸门与产物硬约束（2026-12-28 用户要求落地）

> 起因：反复出现「自报完成但一问仍有一堆未对齐」、预览包未按最小集、C 盘产生 389 个抓图、`.bak` 与 stash 长期挂账。以下为**机器可判定的完成条件**，覆盖 §5 的旧口径；违反即判本轮未完成，不靠模型自觉。

### 14.1 唯一完成定义（清单驱动）

- 对齐/移植类任务的唯一进度表是 `Workstreams/PORTAL_PARITY_AUDIT.md` §1–§7 表格；每行首格为 `[ ] 项目名`（关闭后改 `[x]`）。
- 关闭一条 = 首格 `[x]` **且**同一行写明证据：`commit:行号` + 可复现命令 + 运行/抓图路径 + 像素或数值对照。只有静态核对、只有 `--render-check` 通过、或判定仍含「待验证 / 不同 / 差异 / 缺口」的一律不得打 `[x]`。
- 旧表里仅写「对齐」但无 `[x]` 与证据的行按**未关闭**处理；改不动的条目写「阻塞 + 原因 + 需要什么」，保持 `[ ]`，不许静默跳过或用「大体对齐」冒充完成。
- 表格仍有 `[ ]` 时，任何汇报/目标状态**禁止**出现「完成 / 已对齐 / 全部通过」；目标只有在全表 `[x]` 或用户明确书面缩减范围后才可标 `complete`。
- 验收者分离：执行者只交「关闭行名 + 证据 + 命令退出码」，由独立只读核查判定；不代执行者宣布完成。

### 14.2 投递粒度

- 禁止「继续对齐 / 把差异补齐」这类开放指令。每次只指定表中 2–3 条（写行名），关闭并过闸门后再发下一批。
- 可一键粘贴的封闭批次模板：

```text
本轮只关闭 Workstreams/PORTAL_PARITY_AUDIT.md §1-§7 中「<行名1>」「<行名2>」两条：
改代码 → 编译 → 运行证据 → 在这两行首格标 [x] 并补证据（commit:行号 + 命令 + 抓图路径 + 像素/数值对照）。
其余行一律不动；跑 powershell -File Tools/VerifyGates.ps1 -All，汇报退出码与未关闭行数。
未过闸门不许写「完成 / 已对齐」。TEMP/TMP 设 D:\Unity\LuoEngine\Out\tmp，抓图落
D:\Unity\LuoEngine\Out\captures，禁止 C 盘产物、.bak、stash 挂账与临时文档。
```

### 14.3 C 盘禁写与抓图落点

- 启动 Codex / LuoPlayer 的父进程先设：`TEMP=D:\Unity\LuoEngine\Out\tmp`、`TMP=D:\Unity\LuoEngine\Out\tmp`（子进程继承）。
- 所有 capture、诊断图、临时脚本、发布 staging 一律落 `D:\Unity\LuoEngine\Out\captures\` / `Out\tmp\`；`Apps/Player/RenderCheck.cs` 的默认抓图根须指向 D 盘，不得写 `%TEMP%`（C 盘）。
- 边界：Codex 自身 `C:\Users\Administrator\.codex\*` 状态库属程序固有行为，本规则约束的是**项目产物**。
- 存量 C 盘产物只生成清单报告，未经用户逐项确认不移动、不删除。

### 14.4 最小安装包白名单（对齐 §5 精简包）

预览根（如 `D:\Unity\LuoEngine\LuoEngine-LUO-Preview-20261224-win-x64\`）只允许：

- 根文件：`LuoPlayer.exe`、`LuoNative.dll`、`LUO.Game.dll`、`LUO.Game.deps.json`、`README.txt`、`package-manifest.json`；
- 目录：`Shaders\*.hlsl`、`Games\LUO\**`（仅 `Content/`、`Levels/`、`Audio/`、`*.luoproject`；禁 `bin/`、`obj/`、`Diagnostics/`、`Test1.luoproject`）、`ThirdPartyNotices\*.txt`。

禁止出现：`Logs/`、根目录重复 `.hlsl`、`.bak`/`.tmp`/`.pdb`/`.log`/`.cache`、publish 的 .NET 运行时 dll、任何临时脚本。同步后跑 `powershell -File Tools/VerifyGates.ps1 -All`，**退出码 0 才算同步成功**（§5 目标约 23 MB / 108 文件，显著超出即判失败）。

### 14.5 闸门脚本

`Tools/VerifyGates.ps1` 三项检查，任一失败整体退出 1：

1. `-Audit`：统计 §1–§7 表中 `[x]` / `[ ]` 数量，未关闭 > 0 即失败（禁止自报完成）。
2. `-Package <预览根>`：按 14.4 白名单逐文件校验并列出违规项。
3. `-Temp`：检查 `TEMP`/`TMP` 是否指向 D 盘，并只读统计 C 盘历史 `%TEMP%` 中 `luo_*` 文件数（只报告，不删除）。
