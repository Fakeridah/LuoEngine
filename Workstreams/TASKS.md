# 任务板（TASKS）

> 规则见 `AGENTS.md` 与 `MASTER_PLAN.md` §0/§3/§9。每 lane 同一时刻最多一条 `[~]`；只改自己 lane 的行和顶部令牌。
> 状态：`[ ]` 待做；`[~] 名字@HH:MM` 进行中；`[x] <commit> [待用户试玩]` 完成；`[!] 原因` 阻塞。
> 任务细节、写文件、审查清单见 `MASTER_PLAN.md` §6/§7 同名 ID；每轮只读本 lane 段落 + 任务 `读:` 列出的文件。用户新需求写在 `MASTER_PLAN.md` §9「需求池」，开工先扫。

令牌: procmesh -> Contracts.cs @19:11（占用格式：`<lane> -> <文件> @<HH:MM>`；可锁文件清单以 `MASTER_PLAN.md` §3 第 3 条为准）

---

## procmesh（默认 Codex 窗口 A；开场 lane=procmesh）

- [~] composer@19:11 T-M0 建模核骨架与契约 · 写：`Engine/Managed/Luo.Engine/ProcMeshTypes.cs`、`Engine/Managed/Luo.Engine/Contracts.cs`（仅 `SceneObject.Proc` + JSON 选项核对）、`Engine/Managed/Luo.ProcMesh/Luo.ProcMesh.csproj`、`ProcMesh.cs`、`ProcMeshRequest.cs`、`ProcMeshResult.cs`、`ProcMeshCache.cs`、`ProcMeshBudget.cs` · 读：`Contracts.cs`、`Luo.Engine.csproj`、项目 JSON 加载代码 · 清单见 MASTER_PLAN §6 M0
- [ ] T-M1 P0 基本体生成器 box/plane/cylinder/sphere · 写：`Luo.ProcMesh/Generators/{Box,Plane,Cylinder,Sphere}Generator.cs` · 读：`Luo.Rendering/{MeshGeometry,UnityPrimitiveGeometry,UnityPlaneGeometry}.cs`、`Contracts.cs` · 清单见 §6 M1
- [ ] T-M2 旧名兼容 + Renderer 接入【用户门】 · 写：`Luo.ProcMesh/Compat/LegacyPrimitiveMap.cs`、`Luo.Rendering/Renderer.cs` 相关调用点 · 读：`Renderer.cs`、`MeshGeometry.cs` 调用处、`Games/LUO/Levels/FirstLevel.json` · 清单见 §6 M2；完成后等用户试玩第一关
- [ ] T-M3 CollisionBuilder + SourceBrushWorld 接入【用户门】 · 写：`Luo.ProcMesh/Collision/CollisionBuilder.cs`、`Games/LUO/Movement/SourceBrushWorld.cs`（令牌）、`ProcMeshTypes.cs`/`Contracts.cs` 必要扩展（令牌） · 读：`SourceBrushWorld.cs`、`SourcePlayer.cs`、`Contracts.cs` · 清单见 §6 M3
- [ ] T-M4 P1 KZ 积木 + ProcLab【用户门】 · 写：`Generators/{RoundedBox,Ramp,Wedge,Stairs,Frame,Pillar}Generator.cs`、`Games/LUO/Levels/ProcLab.json`、`Games/LUO/LUO.luoproject` 关卡登记（如需要） · 清单见 §6 M4
- [ ] T-M5 预算/缓存上限 + `--dump-proc` · 写：`ProcMeshBudget.cs`、`ProcMeshCache.cs`、必要时 `Apps/Player/Program.cs` · 清单见 §6 M5
- [ ] T-M6 P2 构造：extrude/lathe/array · 写：对应 Generator 与参数 DTO · 清单见 §6 M6
- [ ] T-M7 P3 SDF 节点 + Surface Nets · 写：`Generators/Sdf/*` · 清单见 §6 M7
- [ ] T-M8 程序化材质预设 lit.checker/noise/brick · 写：材质预设 + HLSL/Renderer 接入点 · 清单见 §6 M8
- [ ] T-M9（可选，用户点名）旧关转换工具 · 写：`Tools/ConvertLegacyMeshes*` · 清单见 §6 M9

## webcore（默认 Codex 窗口 B 或 Grok 窗口 B；开场 lane=webcore）

- [x] e84bc90 T-W0 环境核对 + 安装清单（V0 例外：本任务允许只读探测命令，不安装） · 写：`Workstreams/WEB_ENV.md` · 只读命令探测 dotnet/workload/node/emcc/python；不自动装 SDK · 清单见 §7 W0
- [ ] T-W1 桌面依赖拆接口 · 写：`Luo.Engine/Contracts.cs`（令牌）、`Luo.Runtime/*` · 读：`GameSession.cs`、`LuoGameModule.cs`、`GameScreenshotCapture.cs` · 清单见 §7 W1
- [ ] T-W2 `Luo.WebHost` 工程 + 导出 · 写：`Engine/Managed/Luo.WebHost/**` · 读：`GameSession.cs`、`ProjectFile`、`InputState`、`SceneRenderPlan`、`CameraState`、`Web/README.md` · 清单见 §7 W2
- [ ] T-W3 物理 WASM（Jolt 子集）+ WebPhysicsWorld · 写：`Engine/Native/wasm/**`、`Luo.Physics` Web 实现 · 读：`luo_api.h`、`physics.cpp` 导出、`IPhysicsWorld`、`NativePhysicsWorld.cs` · 清单见 §7 W3
- [ ] T-W4 SceneRenderPlan DTO/导出契约 + `Web/fixtures/render-plan.sample.json` · 写：`Luo.Engine` DTO（令牌）、`Luo.WebHost` 导出、fixture · 清单见 §7 W4

## webfront（默认 Grok Build 窗口 A；开场 lane=webfront）

- [ ] T-F0 `Web/` 骨架（原生 ESM + vendor three） · 写：`Web/package.json`、`Web/index.html`、`Web/src/**`、`Web/README.md` · 清单见 §7 F0
- [ ] T-F1 Three.js 执行 SceneRenderPlan（相机/光照/材质/网格） · 写：`Web/src/render/*` · 读：W4 DTO/fixture、`Contracts.cs` 相机/材质字段 · 清单见 §7 F1
- [ ] T-F2 输入 → InputState + Pointer Lock · 写：`Web/src/input.js`、`host.js` · 清单见 §7 F2
- [ ] T-F3 128Hz 固定步循环 + HUD · 写：`Web/src/main.js`、`HudOverlay.js` · 清单见 §7 F3
- [ ] T-F4 主菜单/暂停/选关/存档 · 写：菜单相关 JS、`storage/WebSaveStore.js` · 清单见 §7 F4
- [ ] T-F5 传送门最小可见 · 写：`ThreeRenderer.js` 视图/裁剪 · 清单见 §7 F5
- [ ] T-F6 `Tools/PublishWeb.ps1` + 打包 · 写：`Tools/PublishWeb.ps1`、`Web/README.md` 发布节 · 清单见 §7 F6
- [ ] T-F7 网页人工验收清单（9 条，独立打开/不启动桌面/128Hz/落地对照/输入焦点/菜单/缺文件报错/proc:box 对齐/刷新重开）写入 `Web/README.md` · 清单见 §7 F7

## steward（可选，用户或空闲窗口；开场 lane=steward）

- [ ] 每次：读 `MASTER_PLAN.md` §9「需求池」未并入行 → 按 §9 归入对应 lane 的 TASKS（给下一个 ID）并标 `→ 已并入 T-xxx`；删除过期 `[x]` 行；必要时对 `[x]` 任务静态抽查（不改功能代码）。
