# 通用 GPU 粒子系统方案（PARTICLE_SYSTEM_PLAN）

> 状态：P1–P3 已落地；P4 的 13 份契约 SHA-256 均与 Unity 源文件一致，提取器重生成的 13 个 JSON 与仓库逐项一致，10 张提取贴图字节一致；GPU 粒子排序通过 MSVC C++ 语法检查和 `cs_5_0` 编译；`LUO.Game` net8 V1 构建通过（0 警告/错误）。Unity 导入 alpha 的精确像素与 13 项画面对照尚未核实。PointerDance 缺失贴图按用户决定采用 `DefaultDot`。
> 来源权威：`E:\Ridah\Unity\Projects\LUO`（只读）> Source > `MASTER_PLAN.md`。冲突优先级见 `AGENTS.md`。

## 0. 给 Codex 的开工指引

```text
读 D:\Unity\LuoEngine\AGENTS.md、MASTER_PLAN.md §0/§9/§13、Workstreams\PARTICLE_SYSTEM_PLAN.md。
我是 particles 窗口，按 Workstreams\TASKS.md §particles 第一条 [ ] 做一条后停下。
```

- 一条任务 = 一个对话；逐条实现步骤/写读路径/审查清单见 `MASTER_PLAN.md` §13 同名 ID（P0..P4）。
- 默认 V0 静态审查，不编译、不运行（除非用户点名）。共享文件改动前在 TASKS 顶部 `令牌:` 行登记。
- **本方案六条硬约束（§1）是验收红线，每条任务的自审清单都必须逐条核对。**

## 1. 六条设计铁律（不可妥协，逐条可静态审查）

| # | 铁律 | 可量化、可审查的落地规则 |
|---|---|---|
| **R1 观感一致** | 对齐 Unity `D:\Unity\LUO` 13 个 `.vfx` 的实际画面 | 参数/曲线/渐变/HDR/贴图/时序/混合/软粒子/拖尾/Mesh 从 `.vfx` 契约逐项提取按原值复刻；每效果出对照表 `契约项\|Unity\|桌面\|一致?`；HDR 超亮值（如 `Sparks` `r=1087.6`）原样保留；像素级一致需同时移植相关 ShaderGraph 材质与后处理参数（§9） |
| **R2 最优性能** | CPU 与 GPU 都不做无谓工作 | 模拟常驻 GPU compute，**CPU 每帧复杂度 O(发射器数) 而非 O(粒子数)**；`DrawInstancedIndirect` 绘制；**每帧只 step 一次**（不挂在 `LuoRendererBegin`）；主视图与所有传送门视图**共享同一粒子池**，不为每视图重复 emit/step/打包；入队即做视锥 + clip plane + Hi-Z 剔除；按 texture/blend 合批，最小状态切换；池上限封顶 |
| **R3 最小内存** | 固定预算、零运行时膨胀 | 单粒子紧凑结构 ≤64B（对齐现有 `LuoParticle` ABI）；固定容量池 `LUO_MAX_GPU_PARTICLES=262144`（≤16 MB），free-list 槽位回收复用，**零逐帧托管分配（0 GC alloc/frame）**，无 `List`/数组每帧重建；曲线/渐变烘焙为小 LUT（≤64 采样）进常量缓冲或 1D 纹理，不在 GPU 逐粒子跑分支；贴图优先复用/图集化，不重复驻留 |
| **R4 程序化实现** | 效果由代码与参数生成，不依赖第三方或大量预烘焙资产 | 形状采样、初速度分布、噪声/Turbulence、力场、曲线/渐变全部解析式或确定性 hash（PCG/Wang）程序化计算；不引入 Effekseer/bgfx 等第三方；贴图仅保留 Unity 原图最小集（`Sparkle`/`Shockwave` 等）或程序化生成；特效以参数化资产表达 |
| **R5 可复用可扩展** | 一套引擎能力，服务所有现在和将来的粒子 | 任何特效 = `ParticleEffectAsset` 资产 + 参数，新增特效不改引擎代码；模拟/渲染模块按参数自由组合，**无任何针对具体特效的分支或硬编码常量**；P2 完成即删除 `WeaponParticleSystems.cs` 硬编码 |
| **R6 完全兼容引擎** | 融入现有 D3D11 渲染管线，零破坏 | 延续现有 64B `LuoParticle` ABI、`ParticleGpu` 常量布局、`clipPlane`、`alphaBlend`/`additiveBlend`、`R16G16B16A16_FLOAT` HDR RT + URP 风格 Bloom、`Execute()` 透明排序、Hi-Z 遮挡剔除、固定步 dt、传送门多视图；**现有 CPU `LuoRendererDrawParticles` 路径零行为变化**；不破坏 `ParticleBatches` 每帧清理规则 |

## 2. 现状盘点

### 2.1 已有底座（`Engine/`）——直接复用

| 层 | 文件 | 已有能力 |
|---|---|---|
| 原生渲染 | `Engine/Native/src/renderer.cpp`（2886 行）、`Engine/Shaders/Particles.hlsl`、`Engine/Native/include/luo_particles.h`、`Engine/Native/src/renderer_particles.h` | 实例化 billboard（64B `LuoParticle` ABI）、Alpha/Additive、视锥 `ParticleInView`、传送门 clip plane、Hi-Z `CullOccludedParticles`、透明深度排序；`R16G16B16A16_FLOAT` HDR RT + URP Bloom + tonemap（含 `urpBloomDown/Up` 6 级，`bloomFilter==1`） |
| compute 基础设施 | `renderer.cpp:518-520` `ComputeShader()`、`Occlusion.hlsl`、`renderer.cpp:1275-1340` `TestOcclusion()` | `cs_5_0` + `D3DCompileFromFile` + StructuredBuffer SRV + UAV + `Dispatch` 全链路已跑通 |
| 托管渲染 | `Engine/Managed/Luo.Rendering/Particles.cs` | `ParticleBatch`/`BillboardParticle`、64B ABI 校验、相机 right/up 轴 |
| CPU 发射器 | `Engine/Managed/Luo.Engine/SceneParticles.cs`（305 行） | 寿命/速率/Burst/循环/延迟、Point·Box·Sphere·Cone 形状、Size 曲线、Color 渐变、重力、World/Local 空间、图集、移动发射器位姿插值；曲线/渐变数据结构可复用并放开 HDR |

### 2.2 游戏层现状（`Games/LUO`）——待替换

- 仅 `WeaponParticleSystems.cs` 硬编码 3 效果（激光束 8 段 quad、撞击火花、磁力波）+ 2 张贴图（`Content/Vfx/Sparkle.png`、`Shockwave.png`）。
- 参数为照 Unity 文档取的**近似值，与 `.vfx` 契约不符**（例：`Sparks.vfx` 真实 burst `10~320`、lifetime `0.5~2.0`、size `0.01~0.04`、gravity `(0,-9.81,0)`、drag `0.1`、turbulence `0.02`、velocity divergence `1.5`、sparkle width `0.2`、ColorOverLife HDR 到 `r=1087.6`；硬编码为 burst `10`、lifetime `0.2~0.5`、size `0.03`）。违反 R1/R5，P2 迁移为资产后删除。
- `LuoGameModule.Update` 每帧开头清空 `ParticleBatches`（历史泄漏修复，见 `FIXES.md`），须保持。

### 2.3 Unity 权威（`D:\Unity\LUO`，只读）

- 13 个 VFX Graph `.vfx`（约 1.2 MB YAML），参数以 `m_SerializableObject` 的 JSON 字符串结构化存储，可精确解析提取。
- 玩法相关约 7 个：`Sparks`、`Trails`、`WhiteGlow`、`BlackGlow`、`MagnetWave`（含 `MagnetWave 1`）、`Portal`、`PointerDance`；菜单氛围 6 个：`Cloud`/`BiggerCloud`/`MainCloud`/`Galaxy`/`CyberLine` 等。
- 图结构简单，绝大多数为 `VFXBasicSpawner → VFXBasicInitialize → VFXBasicUpdate → VFXQuadOutput`（+ `SetAttribute`/`Orient`/`ColorOverLife`）；`PointerDance` 使用 `VFXQuadStripOutput`，并由距离事件驱动 trail 子发射；实际启用软粒子 `useSoftParticle: 1`（5 处）、`softParticleFadeDistance`（4 处）；`Trails.vfx` 有 Trail head/body/gradient。
- 本批 13 个 VFX 实际引用 `AlwaysVisible.shadergraph`、`BlackGlow.shadergraph`、`PortalDistortion.shadergraph`；其逻辑已落入通用粒子材质路径，仍需后处理与 Unity 画面对照（§9）。
- 脚本侧仅 `Play()`/`Stop()`/`SendEvent("MagnetPlay")`，无逐粒子 C# 控制。

### 2.4 编译链

- VS2022 + 已生成 `build-native/LuoEngine.sln`、`build-native/Release/LuoNative.dll`。CMake 重配曾报 `CXX compiler identification is unknown`（环境问题）；增量编译沿用现有 `.vcxproj`/`.sln`，不动 CMake 逻辑。

## 3. 架构（四层）

```text
① 资产/数据层     ParticleEffectAsset(JSON) · 发射器参数 · [复用]曲线/渐变(HDR)
② 模拟层(GPU CS)  Spawner/Initialize · Update(重力/阻力/噪声/力场/子发射) · 紧凑池+free-list
③ 渲染层          [复用]Billboard/排序/裁剪/HDR/Bloom · 进阶输出(软粒子/拖尾/Mesh/朝向)
④ 运行时管理层    ParticleSystem + EffectManager(生命周期/播放控制/池化/上限/事件)
```

## 4. 分层详细设计（含内存与性能设计）

### 4.1 资产/数据层（R4/R5）

- `ParticleEffectAsset`：一个特效 = 多个 `EmitterDef` + 可选子发射器引用 + 渲染配置（混合、贴图、软粒子、朝向模式）。
- `EmitterDef` 字段：duration / startDelay / loop / ratePerSecond / bursts(time,count) / maxParticles / seed / lifetime(min,max) / speed(min,max) / shape(Point,Box,Sphere,Cone,Circle,Mesh)+extents+coneAngle / startSize / startColor(HDR) / sizeOverLife / colorOverLife(HDR) / rotation / angularSpeed / gravity / drag / turbulence(intensity,frequency) / forceFields / velocityOverLife / subEmitters / space(World,Local) / texture / blend / atlas(columns,rows) / softParticles / alignment(Camera,Velocity,Fixed)。
- 曲线/渐变复用 `SceneParticles.cs` 的 `ParticleCurve`/`ParticleGradient`，放开 HDR（RGB > 1）；**加载时烘焙为 ≤64 采样 LUT**（常量缓冲或 1D 纹理），避免设备端逐粒子分支（R3/R2）。

### 4.2 模拟层 GPU compute（R2/R3/R4）

- **内存布局（R3）**：固定池 `LUO_MAX_GPU_PARTICLES=262144`。采用紧凑 SoA/对齐结构，单粒子 ≤64B：
  - `float3 position, velocity`（24B）+ `float age, lifetime, size, rotation, angularSpeed`（20B）+ `float4 color`（16B，HDR）+ `uint seed, emitterId, flags, pad`（16B）= 76B → **分离静态/动态字段或量化到 ≤64B**（例：age/life 用半精度或归一化 age∈[0,1]，rotation 用 half，color 用 R16G16B16A16_FLOAT 半精度即可表达 HDR 且省一半带宽，总 ≤64B）。
  - 全池常驻显存，CPU 零逐帧分配；free-list（`AppendStructuredBuffer<uint>`/`ConsumeStructuredBuffer<uint>`）+ 活跃计数 + indirect draw args buffer；满池按可配置策略丢弃最老/新粒子。
- **Compute passes（每帧一次合并 Dispatch 序列，R2）**：
  1. `CS_Emit`：读本帧 emit 请求缓冲，按 rate/burst 从 free-list 取槽，解析形状采样初位置/方向并初始化（对应 `BasicSpawner`+`BasicInitialize`）。
  2. `CS_Update`：遍历活跃粒子，积分（重力/阻力/turbulence 噪声/力场/velocityOverLife），按归一化寿命采 LUT 得 size/color，累加旋转，超龄归还 free-list（对应 `BasicUpdate`+Age/Kill）。
  3. `CS_BuildDrawArgs`：写 `DrawInstancedIndirect` 参数（实例数、首实例）。
- **程序化随机（R4）**：确定性 hash（PCG/Wang），种子来自 emit 请求，同参数可复现，无预存随机表。

### 4.3 渲染层（R2/R3/R6）

- GPU billboard：`SV_InstanceID` 从粒子池 SRV 读粒子，常量沿用 `Particles.hlsl` 的 `ParticleGpu`（viewProjection/right/up/clipPlane/textured），复用 `raster`/`alphaBlend`/`additiveBlend` 与 HDR RT + Bloom；HDR 基色经过 Lit 分支时不做 `[0,1]` 饱和钳制，保留 VFX gradient 的 RGB>1 值。
- 与透明管线合流：`Execute()` 透明排序段接入 GPU 粒子批次，按 texture/blend 分组绘制以最小化状态切换；沿用 `ParticleInView`/`CullOccludedParticles` 的视锥、clip plane、Hi-Z 剔除语义。
- 进阶输出分期：软粒子（采样场景深度淡出）、Trail/Ribbon（历史位置环形缓冲 + 条带，顶点数设上限）、Mesh 粒子（`PointerDance`）、朝向模式（Camera/Velocity/Fixed）。

### 4.4 运行时管理层（R3/R5）

- `ParticleSystem`：持 `ParticleEffectAsset` 与状态，`Play/Stop/Pause/Restart/SendEvent` + 参数覆盖。
- `ParticleSystemManager`：资产注册、实例对象池（复用，零逐帧 new）、全局上限、固定步推进、World/Local 空间、暂停冻结、`PlayEffect(asset, pose)` 事件解耦。
- P2 迁移 `WeaponParticleSystems.cs` 三效果为资产并删除硬编码。

## 5. 与现有引擎的接线点（R6）

- `Engine/Native/src/renderer.cpp`：构造函数 `shaderPath`（约 `:546-575`）注册 `ParticleSim.hlsl`；成员区（约 `:381-410`）新增池/SRV/UAV/free-list/indirect args/emit buffer/constants；`LuoRendererBegin`（`:2518`）清空每帧队列但**step 不挂此处**；`Execute()` 透明排序段（约 `:2290-2350`）接入 GPU 粒子；ABI 放 `Engine/Native/include/luo_particles.h`。
- `Engine/Managed/Luo.Rendering/Particles.cs`：新增托管 GPU 粒子 API（emit 提交/step/draw/上限），保持现有 `ParticleBatch` 路径不变。
- `Gameplay/LuoGameModule.cs`（共享令牌）：`Update` 开头清 `ParticleBatches` 规则保持；接入 `ParticleSystemManager` 固定步推进与事件触发。

## 6. 多视图与传送门约束（R2/R6，关键）

- **模拟每帧只 step 一次**（主帧、渲染任何视图之前），按固定 dt 推进。
- 主视图与所有递归传送门视图**共享同一份 GPU 粒子池**；每视图只替换 VP、camera right/up、clipPlane 渲染，严禁按视图重复 emit/step/打包。
- 结果：传送门两侧粒子表现一致，且无 CPU 逐视图开销，内存不随视图数增长。

## 7. 分阶段建设路线（与 T-P0..T-P4 一一对应）

| 阶段 / 任务 | 交付 | 验收（含铁律核对） |
|---|---|---|
| **S1 / T-P0 通用底座** | `ParticleSim.hlsl` + 紧凑 GPU 粒子池 ≤64B/粒子 + free-list + indirect draw + 原生 ABI + 托管封装 | 单发射器跑任意参数；池上限与回收正确；主视图与传送门视图一致；`LuoRendererDrawParticles` 零行为变化（R2/R3/R6） |
| **S2 / T-P1 通用模块** | 形状、LUT 曲线/渐变(HDR)、重力/阻力/噪声/力场、旋转、子发射器 | 全部参数驱动无特效分支；随机确定性；HDR RGB>1 不钳制（R1/R4/R5） |
| **S3 / T-P2 资产与运行时** | `ParticleEffectAsset` JSON + `ParticleSystem`/`EffectManager` + 迁移删除硬编码 | 新特效纯加资产；对象池零逐帧分配；切枪无残留（R3/R5） |
| **S4 / T-P3 渲染增强** | 软粒子、Trail/Ribbon、Mesh 输出、朝向模式 | 不破坏深度/透明排序；拖尾有顶点上限；覆盖进阶效果（R1/R2/R6） |
| **S5 / T-P4 内容复刻** | `.vfx` 契约提取器 + 13 效果资产 + 逐效果对照表 | 核心 7 效果观感一致、对照表无近似冒充；HDR 按原值（R1） |

**顺序原则**：S1–S4 建「引擎能力」，S5 做「内容复刻」；S5 出错只改资产/贴图，不动系统。

## 8. Unity 契约对齐方法（S5）

1. `.vfx` YAML 提取器解析 `m_SerializableObject` 的 JSON（float/Vector2/3/Gradient colorKeys+alphaKeys/Texture guid），导出结构化 JSON。
2. 贴图按 guid 反查 `.meta` 转 PNG 放 `Games/LUO/Content/Vfx/`，同步预览目录（沿用 `Sparkle.png`/`Shockwave.png`）；能程序化生成的优先程序化（R4）。
3. 每效果对照表（≤20 行）：`契约项 | Unity 值 | 桌面值 | 一致?(是/部分/否)`；「部分/否」注明简化或阻塞，不得用近似值冒充。
4. 节点连线计算的动态属性（非纯常量槽）读图语义后在 S2 对应模块实现；HDR 渐变按原值保留，由 HDR RT + Bloom 呈现。

## 9. 复现边界与观感一致的充分条件（R1）

| 层次 | 结论 | 说明 |
|---|---|---|
| 效果观感一致 | **目标可达成** | 13 个效果的参数/曲线/渐变/HDR/贴图/时序/软粒子/拖尾/Mesh 逐项对齐即达成；这是本方案交付口径 |
| 像素级一致 | **尚未验收** | `AlwaysVisible.shadergraph`、`BlackGlow.shadergraph`、`PortalDistortion.shadergraph` 的计算已进入通用 GPU 材质路径；仍须对齐后处理 Bloom 阈值/强度/scatter/tonemap，并与 Unity 实际画面对照。 |
| 机制完全一致（节点编辑器/图编译器） | **不做** | 复刻 VFX Graph 编辑器等于重造 Unity，与可玩/最小内存目标无关 |
| 环境约束 | — | 本机无 Unity 编辑器（`MASTER_PLAN.md §11`），无法抓 Unity 画面做像素 diff；验收靠契约数值对照 + 用户实机试玩观感比对 |

## 10. 关键风险与规避

- **池上限**：262144 硬顶，满池丢弃策略可配，显存封顶 ≤16 MB。
- **spawn 不可重复**：emit/step 只在主帧一次，严禁按传送门视图重复（否则粒子数翻倍、位置错乱）。
- **D3D11 间接绘制**：核对 `DrawInstancedIndirect`、`Append/ConsumeStructuredBuffer` 与 feature level 11_0 相容；free-list 用 `InterlockedAdd`/`InterlockedExchange` 无竞争。
- **HDR 与半精度**：用 `R16G16B16A16_FLOAT` 半精度存颜色可表达 `r=1087.6` 级 HDR 且省带宽；核对半精度范围不溢出。
- **内存零膨胀**：禁止任何逐帧 `new`/`List.Add` 累积；托管实例与 emit 请求缓冲全部对象池复用。
- **CMake 环境故障**：沿用现有 `.sln` 增量编译，不触发重新 cmake 配置。
- **菜单氛围特效**：`Cloud/Galaxy/CyberLine` 自定义 ShaderGraph、`PointerDance` mesh 输出，排 S4/S5 末尾，不阻塞核心玩法特效。

## 11. 验收总口径（六条铁律逐条过）

- **观感一致**：13 个效果逐项对照表，核心 7 个观感一致或明确标注简化项；HDR 火花观感与原项目一致（R1）。
- **最优性能**：万级粒子下 CPU 每帧 O(发射器数)、无逐粒子循环/打包，draw call 按 texture/blend 合批，帧时间稳定（R2）。
- **最小内存**：单粒子 ≤64B、固定池 ≤16 MB、0 GC alloc/frame、曲线渐变 LUT 化、实例池复用（R3）。
- **程序化**：形状/噪声/分布/曲线解析或 hash 生成，无第三方运行时依赖（R4）。
- **可复用**：新特效纯加 JSON 资产、删硬编码，模块自由组合无特效分支（R5）。
- **完全兼容**：现有 CPU 粒子路径零行为变化，传送门多视图/HDR/Hi-Z/透明排序/固定步全部正常（R6）。

## 12. P4 Unity VFX 资产对照

提取器写出 `Games/LUO/Content/Vfx/Contracts/*.contract.json`（包含源文件 SHA-256、全部序列化节点/槽值、GUID 引用和根参数），并为每个源 `.vfx` 生成同名运行资产。表中“部分”表示运行资产已能加载并映射已列出的数据，但整效果还有明确差异；不代表观感验收通过。

| 效果 | Unity 契约 | LuoEngine 资产映射 | 一致? |
|---|---|---|---|
| Sparks | rate 10；burst 10–320；loop 0.2–1s；life 0.5–2s；size 0.01–0.04；gravity `(0,-9.81,0)`；drag 0.1；noise 0.02；HDR fire gradient 到 `r=1087.5884`；另有 Color Over Life gradient | `Sparks.json` 映射 burst、时长、寿命、size、双 HDR gradient（GPU 中相乘）、BySpeed scale、Curl noise 与 `Sparkle.png`；GUID 已解析到 VFX Graph PackageCache 原图；按 Unity `alphaUsage=2` 灰度规则导出的 RGBA 与原 TGA 逐像素一致（256/256） | 部分：静态贴图与 alpha 映射已核；材质/场景画面对照仍待 Unity 实机核对 |
| Trails | `Trail head` composed particle output；rate 15.92；life 1s；size curve 0.08673→0.48959；cyan `(0,0.684254,1,0)`；`useSoftParticle=0`；AlwaysVisible.shadergraph | `Trails.json` 映射 rate/life/size/cyan tint、DefaultDot 和 AlwaysVisible alpha-power，软粒子保持关闭 | 部分：GPU 已实现粒子内排序、sort mode/reversal 与 ownOutput 隔离；Unity 实机画面未核对 |
| WhiteGlow | rate 15.92；life 1s；size curve 0.08673→0.48959；白色参数 alpha 0 | `WhiteGlow.json` 映射 rate、life、size 曲线、根颜色和 soft particle 参数 | 部分：输出材质/纹理画面未与 Unity 核对 |
| BlackGlow | rate 15.92；life 1s；size curve 0.08673→0.48959；AlphaPower 6.46；Base Color block 未连接且默认黑；0.02 alpha-clip 槽被 ShaderGraph 与 VFX 输出同时关闭；`useSoftParticle=0` | `BlackGlow.json` 映射黑色 Base Color 与 AlphaPower，soft fade 为 0，不执行未启用的 alpha clip | 部分：静态 ShaderGraph 默认色、裁切和软粒子开关已对齐；GPU 已实现粒子内排序、sort mode/reversal 与 ownOutput 隔离；实机像素未核对 |
| MagnetWave | rate 20；life 0.5s；Size/Color 曲线；Pos/Dir；shockwave.tif | `MagnetWave.json` 映射 rate、additive 曲线、方向和 `shockwave.png` | 部分：输出材质的实机像素结果未核对 |
| MagnetWave 1 | rate 10；独立 Size/Color 曲线；Pos/Dir；shockwave.tif | `MagnetWave1.json` 映射独立 additive 曲线、方向和 `shockwave.png` | 部分：输出材质的实机像素结果未核对 |
| Portal | sphere Mesh；position y=8.292983；scale 2；AlphaScale 1；DisplacementAngle -10；Thickness 0.7；PortalDistortion.shadergraph + Perlin，`NoiseTime` 接 `VfxTotalTime`；ShaderGraph/VFX 输出均关闭 alpha clipping | `Portal.json` 映射 sphere Mesh、变换、Perlin 和 Pixel Depth `/3`；GPU 材质按 ShaderGraph 的 Raw Screen Position A（clip W）做深度衰减，以 `rotatedUVDelta / float2(ddx(centeredUV.x), ddy(centeredUV.y))` 偏移默认 screen UV 再采样 Scene Color，并令 Perlin 时间跟随效果总时间 | 部分：静态契约已映射；ShaderGraph 输出与 Unity 实机画面仍未核对 |
| PointerDance | head rate 10；GPUEventRate OverDistance 200、clampToOne；QuadStripOutput；Head/Trail HDR gradients（head `r=8054.1743`）；StartVelocity `(0,1,0)`；velocity Random Uniform | `PointerDance.json` 映射按距离触发的 bounded TrailSegment 子发射器、每粒子每帧至多一次、HDR gradient 和共享一个随机样本的三轴速度范围 | 部分：用户接受以 `DefaultDot` 作为第二输出纹理；GPU 已实现粒子内排序、sort mode/reversal 与 ownOutput 隔离；实机画面未核对 |
| BiggerCloud | burst 128（Unity data capacity 64）；arc torus major/minor radius 12/3；TransformPosition Euler `(-69.6°,158.8°,-34°)`；size 4–12；position Z uniform offset −1..1；lifetime 1s；texIndex 1–50；8×8 flipbook 1fps、normal map、Octagon/crop、normal bending、receive shadows | `BiggerCloud.json` 映射上述初始化、local transform、flipbook 与 URP lit 输出契约 | 部分：GPU 已实现粒子内排序、sort mode/reversal 与 ownOutput 隔离；Unity 实机画面对照未完成 |
| Cloud | burst 32/0.03s；capacity 128；Vortex 初始/更新位置曲线；size 0.5–1.27；texIndex 0–59.2；8×8 flipbook 3fps；normal map；Octagon/crop；normal bending、soft fade 0.1001；CameraFade 1–3 alpha/cull | `Cloud.json` 映射 burst、曲线形状/旋转/更新 orbit、CameraFade、flipbook 与 URP lit 输出契约 | 部分：GPU 已实现粒子内排序、sort mode/reversal 与 ownOutput 隔离；Unity 实机画面对照未完成 |
| CyberLine | 256 个点；grid 8×1×8；轴向 20；每点 size 40；三条 Line 输出分别用轴向单位 targetOffset 与 pivot 0.5；GridColor `(1,0,0.323681,0)` | `CyberLine.json` 映射顺序 8×1×8 grid、40 单位居中线段（长度由粒子 size 缩放）与三轴共享 GPU 仿真 | 部分：Unity 输出材质与实机画面未核对 |
| Galaxy | Count 749.2；ArcSphere 半径 0.86；Y 轴 −1..1 Uniform 随机偏移；HDR 色；Dots `SubpixelAA`；CornerAlphaAnimation 与 80 周期 | `Galaxy.json` 映射 sphere、HDR gradient、Uniform 随机位置偏移、每粒子随机颜色、距离曲线旋转、Dots 的至少一像素尺寸/面积 alpha 补偿与 Corners 尺寸比 | 部分：Unity 实机画面对照未完成 |
| MainCloud | `MainCloud.vfx` 展开 `Cloud.vfx` 子图；burst 32/0.03s；capacity 128；life 1s；size 0.5–1.27；shape position/rotation 曲线；8×8 flipbook 3fps、烟雾贴图和 normal map；soft fade 0.1001；CameraFade 1–3 alpha/cull | `MainCloud.json` 将 Cloud 子图展平为同一组通用发射器字段；曲线 LUT、贴图和输出参数与 `Cloud.json` 一致 | 部分：GPU 已实现粒子内排序、sort mode/reversal 与 ownOutput 隔离；Unity 菜单位置和画面未对照 |

`ExtractVfxContracts.py` 默认将运行资产写入 contract 目录的父目录；也可通过 `--runtime-output-dir` 指定。合同数字中的非有限曲线切线在 JSON 中以 `"Infinity"`/`"-Infinity"` 字符串保存，避免生成非标准 JSON。

### 12.1 静态完成项与待试玩项

- **武器运行时接线**：PortalGun 使用独立 aperture/fringe 渲染；MagnetGun 按主/副火启动 `MagnetWave`；LaserGun 按持续主火提交 `Laser` 线段/交叉点/命中输入；ParticleWeapon 左键主火与“左键未按时右键副火”各自设发射率 250/0；ParticleBullet 左键设发射率 10/0。发射率为 0 时保留已发粒子继续模拟。两种粒子武器由数字键 4/5 与武器环选择，复用本地 VFX 资产代替 Unity prefab 内置 ParticleSystem；空间位置和粒子外观待试玩对照。
- **静态核对通过**：13/13 源文件 hash；隔离重生成的 13/13 运行 JSON 结构一致；10/10 PNG 与仓库字节一致；14 个运行 JSON 的顶层、Emitter、Output 字段均匹配运行时类型；所有运行资产贴图引用可解析。GPU 排序代码通过 MSVC Release 联编，`CS_CullParticles`、`CS_SortVisibleParticles`、`CS_BuildViewDrawArgs` 通过 Windows SDK `fxc cs_5_0`。
- **构建与预览同步通过**：`LUO.Game` Release 构建 0 警告/错误；`LuoPlayer` Release 构建 0 错误、9 个现有分析/依赖警告；`LuoNative.dll` Release 联编成功。同步目录：`Out/D33-Preview-20261223-01-T-P4`，包含当前 Player 输出、`LuoNative.dll`、`Games/LUO/LUO.luoproject`、当前 `Content/` 与 `Shaders/ParticleSim.hlsl`。
- **Unity 菜单分支边界**：`LuoMainMenuRuntime` 在 `Resources/Menu/LuoMenuShell` 的 `HomeArtwork` 纹理存在时创建菜单相机，不加载 additive `MenuBackground.unity`；该 prefab 和纹理当前均存在。该分支下旧背景的 `Galaxy`、`MainCloud`、`CyberLine`、`BiggerCloud` VFX 不属于默认菜单播放路径（`BiggerCloud` 在旧背景中也处于 inactive）。这些资产仍保留为 13 项 VFX 的独立复刻目标。
- **试玩/画面对照待做**：13 个效果仍需在相同相机和时间点核对亮度、尺寸、混合、软粒子与材质结果；旧菜单 Volume Profile 的序列化 Bloom intensity `0.2`、threshold `1.7`、scatter `0.604`、Tonemapping mode `2` 不证明默认菜单相机实际套用了该 Volume。`Sparkle.tga` 与其 `.meta` 已从 Unity VFX Graph PackageCache 解析，按 `alphaUsage=2` 生成的运行 PNG RGBA 与 Unity 导入规则逐像素相同（256/256）；最终材质/场景画面对照仍待核。
