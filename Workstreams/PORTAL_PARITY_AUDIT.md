# Unity / LuoEngine 传送门差异审计

审计对象是 Unity 当前 `FirstRoom` 场景及其 Recursive Portal Gun 路径，与 LuoEngine 桌面实现中放门、递归捕捉/合成、门特效、玩家/物体穿越和静态开孔相关的全部现有代码。Unity 工程只读。本文件记录静态源码、资源和当前场景序列化状态的对照，不代表两边已做运行画面对照。

## 证据与判定口径

- Unity 工程：`E:\Ridah\Unity\Projects\LUO`（本机公司路径）；权威专题入口为 `Docs/WEAPONS.md`、`Docs/MOVEMENT.md`、`Docs/RENDERING_AND_AUDIO.md`、`Docs/GAMEPLAY_AND_EVENTS.md`。仓库 `MASTER_PLAN.md` §6 的 M14 还列了 `CUSTOM_ENGINE_PORT_CHECKLIST.md`，但当前 Unity `Docs/` 下没有这个文件；没有把它当成已读证据。
- Unity MCP：已读当前加载且 active、未 dirty 的 `Assets/Scenes/FirstRoom/FirstRoom.unity`，组件层级和序列化字段。报告写“场景值”时指 Editor 当前加载场景的序列化值；没有由此推断 Play Mode 中对象一定启用。
- **确定不一致**：源码、序列化配置或功能覆盖范围已不同。
- **实现不同，输出待验证**：两端使用不同算法/后端；仅凭源码无法证明可见结果或物理结果不同到什么程度。
- **对齐**：目前能从源码和资源确认的契约一致。
- Unity 源码引用使用 Unity 工程内相对路径及行号；LuoEngine 引用使用仓库内相对路径及行号。

## 1. 场景配置与资源

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| 当前递归深度 | FirstRoom 中 `/Player/PlayerManager/RecursivePortalPair` 的 `recursionDepth=8`；脚本默认值是 2、上限 10（`RecursivePortalCamera.cs:17-18,56-60`） | `PortalViews` 默认 7、上限 10（`Games/LUO/Gameplay/PortalViews.cs:45-55`） | **配置不一致**。当前场景是 8；LuoEngine 的 7 符合用户先前要求的 7。 |
| 门捕捉射线 mask | FirstRoom 序列化 `PortalPlacement.raycastMask=4523`；Player Prefab override 是 401（`PortalPlacement.cs:150-161`；`Assets/Ridah/RidahPlayer/Prefabs/Player.prefab:12893-12895`） | `PlayerPortalPlacement.RaycastMask=401`，再 OR `PlacementMask=256`（`Games/LUO/Weapons/PlayerPortalPlacement.cs:13-17`） | **当前场景配置不一致**。门自身 placement mask 两边都是 256；当前 FirstRoom 的 4523 与 LuoEngine 401 的 query 集合不同。 |
| 门画面 RT 比例与递归层尺寸 | `portalTextureScale=.75`，先把 camera pixel width/height 乘 .75、round、min 1，再为每一层分配相同尺寸（`RecursivePortalCamera.cs:141-177`） | `TargetResolution` 也对基础宽高乘 .75、round、min 1，depth 参数没有参与计算（`PortalViews.cs:366-389`；`UnityGunPortalRenderer.cs:107-112,458-468`） | **对齐 Unity**。0.75 不是每深入一层再乘一次；LuoEngine `PortalViews.cs:31` 的注释却写成“每层递归再缩小”，与代码及 Unity 都不符。用户先前提出的逐层缩小若仍是独立要求，和当前 Unity 契约不同。 |
| Portal aperture 外形 | Unity `portal.fbx` 是椭圆网格；RecursivePortalMask 对表面像素采样远端画面 | 当前工作区的 `portal-aperture.obj` 是 64 段椭圆扇面；`PortalViews` 以椭圆对应尺寸使用它（`PortalViews.cs:252-268,295-316`） | **形状已对齐**；网格拓扑、UV/顶点布局不是同一资产，像素边缘尚未比较。 |
| 枪门可见尺寸与碰撞开口 | Unity 可见 portal.fbx 根缩放 `.54864`，半尺寸 `.54864 × 1.09728`；`ApplySourcePortalSize` 另把 trigger 改成 `64×112×4 HU`（`Portal.cs:1511-1526`） | 可见网格使用 `.54864 × 1.09728`；门框/碰撞使用 `32×56 HU` 半尺寸（`PortalViews.cs:252-268`、`PortalDimensions.cs:8-15`） | **静态尺寸对齐**。可见椭圆和矩形物理开口是两个概念；Unity 的 near-cap 也单独处理。 |
| 门纹理资源 | `Noise4.psd`：Linear、Repeat、Bilinear、mipmap 开启；Crosshair 三张 PNG 的导入为 Sprite、Clamp、Bilinear、无 mipmap | `PortalNoise4.png` 运行时上传并生成 mip；crosshair 三张图与 Unity PNG SHA-256 相同 | **资源/导入实现不同，输出待验证**。准星 PNG 像素源相同；噪声 PSD 与 PNG 的压缩和采样链不等价证明未完成。 |
| active Camera | 当前 Camera 序列化 FOV 65、near .01、far 1000、occlusion culling 开；还保存 physical-camera lens 字段（Unity MCP） | 引擎相机模型传 FOV/aspect/near/far/ortho；没有 Unity Camera 的 sensor/focal/gateFit 完整字段 | **能力不同**；是否影响本场景取决于 Unity `usePhysicalProperties` 是否打开，当前只读字段未确认这一布尔运行状态。 |

## 2. 放置、输入与门状态

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| 点击来源 | FirstRoom InputAction `PortalPrimary/PortalSecondary`，同时接 Mouse Left/Right 和 Gamepad South/East；主键优先（`PortalPlacement.cs:41-63`） | `InputState.PrimaryFirePressed/SecondaryFirePressed`；Win32 host 也映射 Mouse 与 Gamepad edges（`PortalPlacementWeapon.cs:24-31`、`Apps/Player/PlayerWindow.cs:395-397,568-582`） | **输入意图对齐**；Input System 与 Win32/XInput 实现不同。 |
| 射线起点与时序 | `Update` 帧里从主 Camera position/forward 射 250 UU（`PortalPlacement.cs:143-161`） | render-frame weapon update 从 `player.EyePosition/CameraRotation` 射 250 UU（`PortalPlacementWeapon.cs:24-58`） | **实现不同**；在眼位偏移、输入边沿所在帧及窗口焦点边界上要按运行画面验证。 |
| 射线查询 | Physics.Raycast + `raycastMask | placementMask`、忽略 trigger；`BeginPlacementProbe` 临时对原始墙体探测（`PortalPlacement.cs:150-165`） | Source uncarved brush ray 与 Jolt ray 同查，再取 fraction 更近者（`PortalPlacementProbe.cs:10-21`） | **物理后端/命中选择不同**；复合碰撞、等距命中、层过滤和 hierarchy 归属未证明逐项同结果。 |
| 可放置 Layer 检查 | Unity 另对 hit collider 的 GameObject layer 与 `Portal.PlacementMask` 检查（`PortalPlacement.cs:175-182`） | 对 hit 的 `SceneObject`/Collider layer 做位掩码判断（`PortalPlacementWeapon.cs:56-68`） | **层级模型不同**：Unity 是 collider/GameObject/parent hierarchy；LuoEngine 是平面化 SceneObject/entity。 |
| 拟合/滑移/墙后空间检查 | `Portal.cs` 用 PhysX OverlapBox/Raycast、host Collider 和 collider hierarchy；含四角/中心支撑、FixIntersects、floor snap、back clearance、cardinal slide | `PortalPlacementValidation` 使用 `IHullQuery`、SourceBrushWorld/Jolt 与一个 host EntityId（`PortalPlacementValidation.cs:24-57,60-104,107-137,168-239`） | **算法目标接近，实体层级与碰撞后端不同**；倾斜/薄面、多 collider host、边沿及等距情况存在差异可能。 |
| 放置门状态门控 | Unity 通过 portal trigger enter/stay/exit 更新 `placeEabled`，要求 pair 和 gun active（`Portal.cs` trigger 生命周期；`PortalPlacement.cs:101-135`） | 每次 update 根据 player hull 与 `PortalSpace.OverlapsPlacementTrigger` 重算两门 gate（`PlayerPortalPlacement.cs:105-124`） | **实现不同**：事件边沿与轮询时机不同。两端 gate box 目标尺寸是 64×112×4 HU。 |
| 点门前的 VFX 起始/长大 | 点击时先置 .01；Update 用 `Lerp(...,1.25,deltaTime*10)`；开口门控阈值 1.2（`PortalPlacement.cs:132-135`、`Portal.cs:375-381`） | 点击先置 .01；`TickVfx` 用 `dt*10` 到 1.25；门渲染 readiness 用 >1.2（`PlayerPortalPlacement.cs:46-75`） | **常量/流程对齐**；deltaTime 来源和暂停时序依宿主更新循环。 |
| 移动 host 上门的跟随 | Unity 保留 collider/Transform 本地 attachment 并每帧更新（`Portal.cs` attachment lifecycle） | 保存 host entity 上的局部 pose 并同步（`PlayerPortalPlacement.cs:96-103`） | **数据/层级模型不同**；多层 Transform 和 Entity 重建场景需运行核对。 |
| 放置失败反馈 | Unity 对被拦截、miss、mask 不符写具体 `Debug.Log`（`PortalPlacement.cs:97-181`） | placement weapon 丢弃失败文本，不提供等价的每种原因日志/Console 反馈（`PortalPlacementWeapon.cs:15-18,43-68`） | **确定功能差异**。 |

## 3. 递归视图与渲染合成

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| 递归调度 | 两个 portal slot 共用一台 portalCamera；计算 view chain 后 deepest-first 提交，隐藏 exit surface；每层 texture 及 terminal fallback（`RecursivePortalCamera.cs:944-1006`） | 每个 pair/slot/depth 建 `SceneRenderView`，按 depth 反序创建，克隆入口面采 child RT，隐藏出口面；无 child 时设 fallback snapshot（`UnityGunPortalRenderer.cs:84-152,166-230`） | **结构不同，目的接近**。终止层/不在视野时 fallback 捕获帧是否完全等价，需相同运行序列对照。 |
| pair 数与预算 | 枪用递归相机固定两个 portal；相关 prefab/脚本 `PortalCount=2`（`RecursivePortalCamera.cs:16,47-64`） | 枪 pair 加上任意 reciprocal level pairs，view budget 由 `2*depth` 计算，默认上限 56（`PortalViews.cs:45-66`） | **能力不同**；普通静态 level pair 的系统边界更宽。 |
| camera 映射 | `exit.rotation * 180°Y * inverse(entry.rotation)`；OBLIQUE near plane；near=max(main,.01905)、exit plane offset .0381、clearance .01905（`RecursivePortalCamera.cs:1055-1113`） | `PortalLink` 用相同 half-turn 映射；CameraState near=max(main,.01905)；用 ClipPlane/HLSL `SV_ClipDistance` + 自定义 depth 修复（`SpatialPortal.cs:28-45`、`UnityGunPortalRenderer.cs:199-212`、`Engine/Shaders/Lit.hlsl:112`） | **映射常量对齐，投影/裁剪实现不同**。OBLIQUE 投影与普通投影加 clip distance 的近平面深度分布不完全相同。 |
| 物理 Camera 参数 | Unity portal camera 复制 main camera 的 physical sensor/focal/lensShift/gateFit（若 `usePhysicalProperties` 开启），并禁用 occlusion culling（`RecursivePortalCamera.cs:1094-1120`） | `CameraState` 复制 FOV/aspect/near/far/ortho；没有 physical camera lens model；各 target 仍经过 LuoEngine Hi-Z occlusion（`renderer.cpp:1672-1810`） | **确定的能力/行为差异**：portal capture 的遮挡剔除 Unity 关闭、LuoEngine 打开；物理镜头差异为条件项。 |
| 递归门画面采样坐标 | active surface 使用 `RecursivePortalMask.mat`；shader 用 `ComputeScreenPos` 并按 `_MainTex_TexelSize.y` 处理 Y flip（`RecursivePortalMask.shader:31-54`） | `ScreenTexture` 在 `Lit.hlsl:220-225` 以 `SV_Position.xy / TargetSize` 从 ClampSampler 采样 | **采样实现不同**：Unity 有显式 platform/RT Y-flip 分支，LuoEngine 没有对应条件分支；屏幕原点、UV 半 texel、RT orientation 是否等价尚未运行验证。这是远端内容落在门内位置/朝向需优先核对的一项。 |
| main camera stencil composite | URP feature 仅对主 Camera 执行；标记门面与 near-cap、开 aperture depth、按 stencil 合成 RT、处理 overlap、恢复门平面/near-cap 深度（`PortalApertureRendererFeature.cs:142-205,239-345`） | D3D11 `PortalPass` 使用 portal bits 4/8，执行 near cap、depth clear、fullscreen composite、overlap fallback 和 depth restore（`renderer.cpp:1068-1126,2018-2090,2091-2393`） | **主流程意图/bit 值对齐，图形后端与 pass 实现不同**；边缘 raster、深度写回和驱动精度不同。 |
| near-plane cap | Unity 根据 aperture Renderer localBounds 角点，逐面裁剪到 near/frustum 并构造 cap mesh；close-eye 分支用 viewport margin（`RecursivePortalCamera.cs:1193-1335`） | LuoEngine 用 fullscreen pixel shader 从 near plane 采样并测试 portal frame 的轴向矩形（`PortalAperture.hlsl:52-119`） | **实现不同**。两边 cap 都按 aperture 的矩形 bounds 处理，不应把它误记成可见门洞网格是矩形；切面边缘输出需实测。 |
| overlap 判断/先后 | Unity 按 camera depth 排 far/near；完全重合时比较 aperture renderer bounds 并用最近放置次序，portal 1 稳定 tie-break；独立调 VFX Renderer.sortingOrder（`RecursivePortalCamera.cs:429-496,603-627,796-833`；`Portal.cs:468-545`） | 按 `PortalFrame` 计算 overlap/coincident/front slot，使用最近放置次序和 portal-1 tie-break；批次 flags 交给 D3D11；fringe 用 stable sort（`PortalViews.cs:677-755,834-845`、`renderer.cpp:1997-2014`） | **大体规则对齐**；Unity 取实际 Renderer.localBounds，LuoEngine 用 analytic frame；partial/coincident 相交像素与 VFX/透明物相互遮挡未做像素验证。 |
| overlap VFX / world transparents 排序 | PortalWrite/PortalBlack 是 Unity transparent Renderer，portal script 对重合门改 sortingOrder；它们参与 URP transparent renderer sorting（`Portal.cs:468-494`） | fringe 独立从透明队列取出，在 PortalPass 后用一轮稳定排序画完，之后才画通用 transparents（`renderer.cpp:1980-2016,2091-2107,3007-3022`） | **确定的排序路径差异**。门与其他 transparent world object 混合交错时，两端顺序规则不是同一套；双门自身先后已有对应逻辑。 |
| aperture/texture RT 格式 | `RenderTexture(width,height,24,ARGB32)`；bilinear、clamp、no mip、AA1（`RecursivePortalCamera.cs:181-201`） | target 是 D3D11 R8G8B8A8_UNORM_SRGB + D24S8，单 mip/sample（`renderer.cpp:472-500,1397-1400`） | **底层格式表达不同**；Unity 项目 active color space 为 Linear。具体 alpha/color transfer 与拷贝结果尚未做 GPU 读回对照。 |
| scene visibility | Unity portal camera `useOcclusionCulling=false`，但仍有 portal 可见性/递归链判定（`RecursivePortalCamera.cs:1101-1104,932-961`） | Native renderer 对所有 targets 建 Hi-Z/history 并执行 opaque/transparent visibility tests；ScreenTexture portal surfaces 特殊强制可见（`renderer.cpp:1672-1810,1762-1768`） | **确定不同**；远端几何可能在 LuoEngine portal RT 中被 Hi-Z 隐掉，而 Unity 会绘制。 |

## 4. 门边缘、特效与材质

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| 白色门光强 | active `portalWhite` renderer 用 `PortalWrite.mat`，`_Intensity=36.2`（`Assets/Ridah/RidahRendering/Shaders/Pattern/VFX/PortalWrite.mat:111`） | `PortalWhiteIntensity=6.31`（`PortalViews.cs:24,338`、`UnityGunPortalRenderer.cs:14`） | **确定数值不一致**；影响 fringe 亮度/饱和，不等于解释门内远端画面错误。 |
| fringe shader | Unity PortalWhite/PortalBlack ShaderGraph + `CircleGlow4_float`；white premultiplied、black alpha Power 1.6、AlphaClip .01；material/ShaderGraph render state 组合（`Assets/Ridah/RidahRendering/Shaders/Pattern/VFX/PortalWrite.mat`、`PortalBlack.mat`、PortalWhite/PortalBlack shadergraphs） | `PortalFringe.hlsl` 手写 CircleGlow/FBM、white Power 2 与 clamp、black Power 1.6；按 white/black 选择 blend/depth（`Engine/Shaders/PortalFringe.hlsl:74-116`、`renderer.cpp:1980-2014`） | **实现重新编码**。阈值、颜色/alpha、材质状态由不同代码路径表达；Generated ShaderGraph 最终状态和像素对照尚未检查。 |
| Noise4 采样/导入 | `Noise4.psd` 是线性贴图，Repeat/Bilinear/mipmap；材质引用 PSD | PNG 复制资源、D3D material sampler 为 wrap + linear min/mag/mip；引擎通过 HLSL 自定义 UV scale `p*.05`（`PortalFringe.hlsl`） | **资源/采样表达不同**；贴图像素、压缩、mip 和 FBM 行为需要同帧图像验证。 |
| 特效 mesh/朝向 | Unity `portal 2.fbx`，portalWhite/Black child 有相同 +90°Y 朝向和 child scale .01→1.25（`Player.prefab` VFX children） | `portal-fringe.obj` + 固定 Y90° mesh fix，尺寸/深度在 SceneObject scale 中烘入（`PortalViews.cs:271-293,319-349`） | **资产拓扑/变换链不同**，名义形状与最大 scale 对齐。 |
| fringe 动画时钟 | ShaderGraph 使用 Unity `_Time.y` | Native phase 用进程内 `steady_clock` 绝对 elapsed（`renderer.cpp:1974-1979`） | **确定的时钟来源不同**；暂停或时间缩放时动画节奏不保证一致。 |
| fringe depth | Unity 材质是 Transparent、AlphaClip .01、ZTest LEqual；PortalWrite / PortalBlack material 的 ZWrite 设置不同（白色为 auto/透明状态，黑色显式 ZWrite 1） | Native white 走 depth read、black 走 depth write，当前主/递归调用传 `depthTest=true`（`renderer.cpp:1980-2014,2106,3020`） | **大致 render-state 映射一致**；Unity 生成 shader 的最终状态和 D3D stencil/depth 的实际交互未做 runtime state capture。当前源码不能支持“门内 fringe 无深度测试”的旧结论。 |
| shadows/opaque 分流 | Unity VFX Renderer 使用 URP material/pass 与 shadow flags | Native portal fringe 有自定义 Pass，独立排除 shadow caster，且从通用 transparent queue 跳过（`renderer.cpp:1856-1894,2990-3022`） | **实现不同**；shadows、alpha clip 和透明排序结果未作完全对照。 |

## 5. 玩家穿越、视角与碰撞

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| 穿越接入点 | `GokzKzTimerMovement` 在 movement command 后调用 `Portal.TryHandlePlayerMovement`；`PortablePlayer` 协调 view/eye offset（`GokzKzTimerMovement.cs:1854-1891`、`Portal.cs:4441-4686`、`PortablePlayer.cs:18-77,102-118`） | `SourcePlayer.TraversePortals` 在 movement command 后用 previous/current hull center 调 PortalNetwork，再映射 pose（`SourcePlayer.cs:1462-1560`、`PortalNetwork.cs:737-790`） | **调用结构和物理 backend 不同**；大多数 Source crossing constants 由 Unity 源码移植，但不能据此推断每帧 PhysX/Jolt/brush 接触完全相同。 |
| 变换数学 | 入口/出口刚体旋转映射位置、朝向和方向；不缩放玩家 | `PortalLink` 以 `exit * half-turn * inverse(entry)` 映射 point/direction/rotation，不缩放（`SpatialPortal.cs:28-45`） | **对齐**。 |
| 成功/失败速度处理 | Unity 成功路径映射 `_baseVelocity` 和 `_sourceTriggerBaseVelocity`；阻塞出口从两者移除向内分量（`GokzKzTimerMovement.cs:1854-1856,1935-1943,1961-1964`） | LuoEngine 映射 `Velocity` 和 `groundVelocity`，阻塞时同样裁 `Velocity/groundVelocity`；没有 Unity source-trigger-base-velocity 对应状态（`SourcePlayer.cs:1489-1504,1545-1551`） | **确定缺少一项速度状态**；带 Source trigger push velocity 时结果不同。 |
| crossing 之后剩余 tick | Unity 移动完成后映射最终 pose；LuoEngine 注释与实现也映射已完成 pose，不在出口模拟剩余 command fraction（`SourcePlayer.cs:1475-1477`） | 同左 | **当前主流程契约对齐**。 |
| exit recovery/碰撞 | Unity 走 Unity Physics、BoxCollider、Physics overlap/sweep 以及 Portal.cs 自身 recovery（`GokzKzTimerMovement.cs:1893-1954`、`Portal.cs:4441-4686`） | LuoEngine 用 Source hull、SourceBrushWorld 与 Jolt `IHullQuery`，另有 clamp/recovery/rollback（`SourcePlayer.cs:1485-1504,1563-1625`） | **碰撞算法/backend 不同**；这是允许的实现差异，但坡面、窄口、边缘和贴墙出口结果没有逐项运行验收。 |
| camera eye offset | Unity `PortablePlayer`/PlayerAiming 保存和衰减 eye offset，并在 mapped view pose 与玩家本体跨越时协调 | Engine 保存 `portalEyeOffsetWorld`，用指数半衰期衰减并映射（`SourcePlayer.cs:39-60,1472-1474,1547-1552`） | **状态组织/衰减执行点不同**；时序与相机滚转需要运行对照。 |

## 6. 普通 PortalableObject 与静态开孔

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| portalable 对象发现范围 | `EnsureForItemLayer` 能沿 collider ancestors 找 Item 层；组件可用于显式挂载对象；可处理 Rigidbody dynamic/kinematic、CharacterController、无 Rigidbody 的 Transform 驱动对象，并提供 `Warp()`（`PortalableObject.cs:6-10,81-109,147-176`） | `PortalObjectTransport.Step` 只处理带 ColliderSpec 的 Dynamic/Kinematic 且 layer 被认作 `Item`、并映射到 native body 的 SceneObject（`PortalObjectTransport.cs:49-112,515-533`） | **确定覆盖面更窄**：没有 collider-free/transform-only、CharacterController、非 Item 手动组件对象的等价入口。 |
| bounds 和 collider 集合 | Unity 缓存所有启用 child colliders，`GetObjectBounds()` 合并 bounds（`PortalableObject.cs:63,1183-1204`） | 单个 `SceneObject.Collider` + AABB extents（`PortalObjectTransport.cs:60-72,544-556`） | **确定数据模型不同**；多 collider、非盒体组合、child transform 会影响跨门检测/ghost 占位。 |
| portal ghost visual | Unity 克隆 Transform 层级、多个 MeshRenderer/SkinnedMeshRenderer、material 和 bone mappings（`PortalableObject.cs:38-58,1328-1360`） | 每个物体生成一个 SceneObject clone，复用一个 Mesh/Proc/Material（`PortalObjectTransport.cs:120-155`） | **确定视觉覆盖差异**：多 mesh/skin/hierarchy 不能完整复刻。 |
| 控制/回调 | Unity 有公开 `Warp()`、`RefreshPortalState()`、`Teleported` event、virtual `OnPortalTeleported`、`maxSpeed`（`PortalableObject.cs:23-26,72-76,174-187,516-521`） | 找到的 LuoEngine transport 没有等价公共 Warp/event/maxSpeed 控制；按固定步扫描 | **确定功能差异**；若项目对象依赖这些接口，移植未完成。 |
| 线/角速度、gravity | Unity transform pose 与 Rigidbody velocity 穿越；PortalableObject dynamic gravity 使用 Unity Physics.gravity（项目 9.81） | LuoEngine 对 Dynamic/Kinematic 映射 pose/linear/angular velocity，dynamic gravity split 采用 9.81（`PortalObjectTransport.cs:18-23,299-355`） | **受支持类型上的主要数学对齐**；Unity PhysX 与 Jolt 的接触/solver 不同。 |
| 碰撞 mask | Unity 从 `Physics.DefaultRaycastLayers` 起，受 Layer collision matrix 等控制 | Engine 用 `UnityDefaultRaycastLayers` 结合 `LayerTagSettings.CollisionMasks`（`PortalObjectTransport.cs:30-32,515-522`） | **规则映射不同**；每层矩阵值是否和 Unity 当前 ProjectSettings 全等未逐值审计。 |
| 静态 wall carve | Unity 保存/恢复原 Collider，依据 host Box/Mesh 等重建 carve 结果，并协调多门/物体占用（`Portal.cs` carve lifecycle） | LuoEngine 分 `PortalHostBoxCarve`、`MeshCarve`、`WorldCarve`、`BrushCarve`，在 SourceBrushWorld/Jolt 的代理几何上开洞 | **实现及几何后端不同**；多洞 union、斜面、变换 host、边缘 sidewall 在源码有对照实现，但输出不是同一 mesh/solver。 |
| host ownership | Unity host 是 Collider/GameObject 及祖先层级 | Engine host 是 EntityId/SceneObject，多个 Unity child colliders 不保留相同层次 | **确定数据模型差异**。 |
| 独立 `PlayerAction.PortalTransport` | Unity `PlayerAction.Action.PortalTransport` 走 `ResetPortalPos()` 计算 reset target；这是场景动作，不是 Portal.cs 直接穿越（`PlayerAction.cs:30,186-187,216-223`） | 在 LuoEngine portal subsystem 中未找到相同 Callable/scene action | **条件性功能缺口**：如果要把 Unity 这一类场景动作也算“全部传送门”，需单独纳入；它与枪门递归/玩家实体过门分开。 |

## 7. 门关联武器、准星与第一人称 ViewModel

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| crosshair 贴图与角度 | Crosshair、InPortal、OutPortal 三图；中心 100×100、中心锚点；图片旋转 45°；Crosshair.cs 根据门放置状态开关图 | 三 PNG 与 Unity 字节一致；绘制 45°（`PortalWeaponCrosshair.cs:9-29`） | **资源、角度与基准尺寸对齐**。 |
| crosshair 分辨率策略 | CanvasScaler 是 ConstantPixelSize，factor=1；图保持 100×100 屏幕像素（Unity MCP，PlayerCanvas/CrossHair） | 1920×1080 design rect，经 ScreenSprite/FitRect 跟 viewport 缩放（`PortalWeaponCrosshair.cs:12-20`） | **确定尺寸策略不一致**：适配分辨率的 LuoEngine 准星在非 1920×1080 下会相对 Unity 变大/变小。 |
| crosshair 显示边界 | Unity 作为 PlayerCanvas 子对象，显隐由脚本和 Canvas 状态决定 | LuoEngine 当前 Draw 在 Play 与 Pause 都显示（`LuoGameModule.cs:529-532`） | **暂停状态对照待确认**：源码中 Unity scene 的 Canvas 是否随暂停隐藏尚未确证。 |
| 激光穿过传送门 | Unity `LaserWeapon.drCast` 从 `laserstartpoint` 发射，Physics.Raycast 命中带 `Portal` tag 且有 `SimplePortal` 的 collider 后加 0.3 UU，再 half-turn 映射；只在另一端已放置时递归。Player prefab 把 `maxLaserLines` 覆盖为 88、`layerMask` 覆盖为 4491（`LaserWeapon.cs:154-173,375-404`、`Player.prefab:12493-12499`；底层 `LaserGun.prefab:49-52` 默认 max=100） | `LaserWeapon` 从 `player.EyePosition` 开始；`LaserBeamTrace` 将世界 ray 与 portal aperture 矩形解析求交，只穿越枪门 ID，world query 用 SourceBrushWorld+Jolt 和固定 `RayMask`；段数上限为 99（`Games/LUO/Weapons/LaserWeapon.cs:11,44-50,69-82`、`LaserBeamTrace.cs:122-145,202-250`） | **确定实现边界/配置不同**：激光起点是枪口 vs 眼位；当前 Unity Player prefab 最多 87 段 vs LuoEngine 99 段；mask=4491 vs 固定全层排除 layer 2；Unity 接受任意 `SimplePortal`，LuoEngine 只识别玩家枪门；Unity 用 collider 命中、LuoEngine 用解析平面/矩形命中。两端命中与反射位置仍需同场景验证。 |
| viewmodel pass | Unity `ViewModelRendererFeature` 主 camera 单独 pass，near=.001、清 depth，portal RT 不收 viewmodel layer | Engine Main.Overlays 使用 near=.001，RT 不收 overlays（`WeaponLoadout.cs:113-145`） | **合成目的/near 对齐，pass 后端不同**。 |
| PortalGun/手部资源 | Unity 使用实际 PortalGun、手和 child mesh/prefab | LuoEngine viewmodel 是 `taichi.obj` 加 sphere/简化几何代理（`WeaponLoadout.cs:179-195`） | **确定模型资产/视觉不一致**。 |

## 8. 可确认已对齐的契约

- 远端相机的入口/出口映射公式和半圈旋转一致；玩家与物体传输均没有门尺寸缩放（`PortalTransformMath.cs` vs `Engine/Managed/Luo.Engine/SpatialPortal.cs:28-45`）。
- 门 placement mask 为 256；第一/第二门颜色槽和最新放置 tie-break 在枪 pair 中有显式映射。
- 250 UU 放置射线、VFX `.01 → 1.25`、`dt*10` 插值、`1.2` 开口阈值一致。
- `portalTextureScale=.75` 的 rounding/min1 规则一致，但所有递归 depth RT 同尺寸。
- 64×112×4 HU 物理 opening 与可见椭圆尺寸分别处理；可见主网格目前是椭圆。
- Unity stencil slot 4/8 与 Native D3D11 slot 4/8 一致；主流程都对门洞单独清/恢复深度。
- crosshair 的三份 PNG 完全相同，中心尺寸和 45° 旋转基准相同。
- 普通支持对象上的 portal link 位姿映射、角速度方向映射和 dynamic gravity 数值意图一致。

## 9. 静态审计结论与本次 Git 范围

本次确认的不一致中，最直接值得先做同场景运行对照的渲染项是：**Unity portal camera 关闭 occlusion culling、LuoEngine 递归 target 仍跑 Hi-Z；门内屏幕纹理 UV 的 Y-flip 处理路径不同；OBLIQUE projection 与 ClipDistance 近平面深度路径不同；fringe 与世界透明物的排序阶段不同。** 这些是源码差异，不据此宣称其中某一项已单独解释用户截图。

另有可以从静态值直接确认的：FirstRoom mask 4523 vs Engine 401、FirstRoom recursion 8 vs Engine 7、PortalWrite intensity 36.2 vs Engine 6.31、crosshair 恒像素 vs design-space 缩放、以及 PortalableObject 的对象/回调覆盖面差异。

当前工作区已有的 7 个修改文件均属于用户要求提交的整个项目范围或环境路径记录：`AGENTS.md`、`Engine/Native/src/renderer.cpp`、`Games/LUO/Content/Meshes/portal-aperture.obj`、`Games/LUO/Gameplay/PortalViews.cs`、`Games/LUO/Gameplay/UnityGunPortalRenderer.cs`、`Games/LUO/LuoGameModule.cs`、`Games/LUO/Weapons/PortalWeaponCrosshair.cs`。本轮没有新增/改动实现代码；此审计文档仅记录差异。M14 的运行画面对照/可见结果仍未完成，因此不将任务状态标为已完成。
