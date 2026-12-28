# 任务板（TASKS）

> 规则见 `AGENTS.md` 与 `MASTER_PLAN.md` §0/§3/§9。每 lane 同一时刻最多一条 `[~]`；只改自己 lane 的行和顶部令牌。
> 状态：`[ ]` 待做；`[~] 名字@HH:MM` 进行中；`[x] <commit> [待用户试玩]` 完成；`[!] 原因` 阻塞。
> 任务细节、写文件、审查清单见 `MASTER_PLAN.md` §6/§7 同名 ID；每轮只读本 lane 段落 + 任务 `读:` 列出的文件。用户新需求写在 `MASTER_PLAN.md` §9「需求池」，开工先扫。

令牌: procmesh -> portal subsystem full parity @22:45

---

## procmesh（默认 Codex 窗口 A；开场 lane=procmesh）

- [x] cc2c880 T-M0 建模核骨架与契约
- [x] 5991c91 T-M1 P0 基本体生成器 box/plane/cylinder/sphere
- [x] 7685a4d T-M2 旧名兼容 + Renderer 接入 [待用户试玩]
- [x] e6f97ec T-M3 CollisionBuilder + SourceBrushWorld 接入 [待用户试玩]
- [x] 295b96e T-M4 P1 KZ 积木 + ProcLab [待用户试玩]
- [x] 4ba5d71 T-M5 预算/缓存上限 + `--dump-proc`
- [x] T-M10 P0 武器骨架与开火输入
- [x] T-M11 PortalPlacement 玩家放门（动态 PortalNetwork 对）
- [x] T-M12 MagnetGun / LaserWeapon 最小切换（1/2/3、滚轮；磁/镭射 stub）
- [x] b2482a4 T-M13 Unity portal parity tranche 1: recursive RT size + dynamic and kinematic object angular velocity
- [~] procmesh@22:45 T-M14 Unity portal subsystem full parity; keep active until checklist items 1–10 align
- [ ] T-M6 P2 构造：extrude/lathe/array
- [ ] T-M7 P3 SDF 节点 + Surface Nets
- [ ] T-M8 程序化材质预设 lit.checker/noise/brick
- [ ] T-M9（可选，用户点名）旧关转换工具

## particles（通用 GPU 粒子系统；开场 lane=particles）

> 完整方案见 `Workstreams/PARTICLE_SYSTEM_PLAN.md`，逐条实现步骤/写读路径/审查清单见 `MASTER_PLAN.md` §13。一条任务=一个对话，按队列从上到下做第一条 `[ ]`。

- [x] 6d46847 T-P0 S1 GPU 粒子底座：ParticleSim.hlsl + 粒子池/free-list/indirect draw + 原生 ABI + 托管封装
- [x] 0639656 T-P1 S2 通用模拟模块：形状/曲线/渐变(HDR)/重力/阻力/噪声/力场/旋转/子发射器
- [x] 0639656 T-P2 S3 特效资产格式 + EffectManager：JSON 定义 + 生命周期/播放控制/池化/事件解耦，迁移并删除 WeaponParticleSystems 硬编码
- [x] 0639656 T-P3 S4 渲染增强：软粒子/Trail-Ribbon/Mesh 输出/Billboard 朝向模式
- [x] particles@2026-12-28 T-P4 S5 Unity .vfx 契约提取与 13 效果逐项复刻：13 份契约/运行 JSON/贴图静态复核通过；GPU 粒子排序、LUO.Game/Player Release 与 LuoNative 联编通过；预览同步到 `Out/D33-Preview-20261223-01-T-P4`。用户可选试玩：13 项 Unity 画面对照及缺失 Unity `.meta` 的 Sparkle 导入 alpha 确认，见 `PARTICLE_SYSTEM_PLAN.md` §12.1

## webcore（默认 Codex 窗口 B 或 Grok 窗口 B；开场 lane=webcore）

- [x] d444a3e T-W0 环境核对 + 安装清单
- [x] 64e4288 T-W1 桌面依赖拆接口
- [x] 0af4d47 T-W2 `Luo.WebHost` 工程 + 导出
- [x] 4a5b1c5 T-W3 物理 WASM（Jolt 子集）+ WebPhysicsWorld
- [x] 80fe8c5 T-W4 SceneRenderPlan DTO/导出契约 + fixture

## webfront（默认 Grok Build 窗口 A；开场 lane=webfront）

- [x] 652a31d T-F0 `Web/` 骨架（原生 ESM + vendor three）
- [x] b98aaa3 T-F1 Three.js 执行 SceneRenderPlan
- [x] b98aaa3 T-F2 输入 → InputState + Pointer Lock
- [x] b98aaa3 T-F3 128Hz 固定步循环 + HUD
- [x] b98aaa3 T-F4 主菜单/暂停/选关/存档（WASM 驱动 + WebSaveStore 钩子）
- [x] b98aaa3 T-F5 传送门最小可见（clip plane / 视图钩子）
- [x] b98aaa3 T-F6 `Tools/PublishWeb.ps1` + 打包
- [x] b98aaa3 T-F7 网页人工验收清单写入 `Web/README.md`

## steward（可选，用户或空闲窗口；开场 lane=steward）

- [ ] 每次：读 `MASTER_PLAN.md` §9「需求池」未并入行 → 按 §9 归入对应 lane 的 TASKS（给下一个 ID）并标 `→ 已并入 T-xxx`；删除过期 `[x]` 行；必要时对 `[x]` 任务静态抽查（不改功能代码）。
