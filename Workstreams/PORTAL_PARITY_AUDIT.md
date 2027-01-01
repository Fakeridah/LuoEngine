# Unity / LuoEngine 传送门差异审计

审计对象是 Unity 当前 `FirstRoom` 场景及其 Recursive Portal Gun 路径，与 LuoEngine 桌面实现中放门、递归捕捉/合成、门特效、玩家/物体穿越和静态开孔相关的全部现有代码。Unity 工程只读。本文件记录静态源码、资源和当前场景序列化状态的对照，不代表两边已做运行画面对照。

## 证据与判定口径

- Unity 工程：本机 `D:\Unity\LUO`（公司环境映射为 `E:\Ridah\Unity\Projects\LUO`）；权威专题入口为 `Docs/WEAPONS.md`、`Docs/MOVEMENT.md`、`Docs/RENDERING_AND_AUDIO.md`、`Docs/GAMEPLAY_AND_EVENTS.md` 和 `CUSTOM_ENGINE_PORT_CHECKLIST.md`。移植蓝图在本机 Docs 下存在，后续差异核对以本机只读工程为准。
- Unity MCP：已读当前加载且 active、未 dirty 的 `Assets/Scenes/FirstRoom/FirstRoom.unity`，组件层级和序列化字段。报告写“场景值”时指 Editor 当前加载场景的序列化值；没有由此推断 Play Mode 中对象一定启用。
- **确定不一致**：源码、序列化配置或功能覆盖范围已不同。
- **实现不同，输出待验证**：两端使用不同算法/后端；仅凭源码无法证明可见结果或物理结果不同到什么程度。
- **对齐**：目前能从源码和资源确认的契约一致。
- Unity 源码引用使用 Unity 工程内相对路径及行号；LuoEngine 引用使用仓库内相对路径及行号。

## 1. 场景配置与资源

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| 当前递归深度 | FirstRoom 中 `/Player/PlayerManager/RecursivePortalPair` 的 `recursionDepth=8`；脚本默认值是 2、上限 10（`RecursivePortalCamera.cs:17-18,56-60`） | `LevelData.PortalRecursionDepth` 默认 2；`luo.first-level` 序列化 8，创建 `PortalViews` 时传入（`Contracts.cs`、`FirstLevel.json`、`LuoGameModule.cs`、`PortalViews.cs`） | **FirstRoom 配置已对齐**；无场景 override 时沿用 Unity 组件默认 2。 |
| 门捕捉射线 mask | FirstRoom 序列化 `PortalPlacement.raycastMask=4523`；Player Prefab override 是 401（`PortalPlacement.cs:150-161`；`Assets/Ridah/RidahPlayer/Prefabs/Player.prefab:12893-12895`） | `LevelData.PortalRaycastMask` 默认 401；`luo.first-level` 序列化 4523，查询时再 OR `PlacementMask=256`（`Contracts.cs:31`、`FirstLevel.json:5`、`PortalPlacementWeapon.cs:55-56`） | **FirstRoom 配置已对齐**；离席 capture 两门 placed 均为 true。无场景 override 时采用 Unity Player Prefab 的 401。 |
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
| 放置失败反馈 | Unity 对 pair/gun/gate/cooldown、miss、layer 与平行面失败写具体 `Debug.Log`（`PortalPlacement.cs:97-181`） | `PortalPlacementWeapon` 现把相同门控类别、miss、layer 和验证失败写到 `GameContext.Log`；成功点击仍无 toast（`Games/LUO/Weapons/PortalPlacementWeapon.cs`、`WeaponLoadout.cs`） | **日志路径已实现，failure 分支运行验证未做**；需一条确定 miss / rejected capture 确认用户能看到日志。 |

## 3. 递归视图与渲染合成

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| 递归调度 | 两个 portal slot 共用一台 portalCamera；计算 view chain 后 deepest-first 提交，隐藏 exit surface；每层 texture 及 terminal fallback（`RecursivePortalCamera.cs:944-1006`） | 每个 pair/slot/depth 建 `SceneRenderView`，按 depth 反序创建，克隆入口面采 child RT，隐藏出口面；无 child 时设 fallback snapshot（`UnityGunPortalRenderer.cs:84-152,166-230`） | **结构不同，目的接近**。终止层/不在视野时 fallback 捕获帧是否完全等价，需相同运行序列对照。 |
| pair 数与预算 | 枪用递归相机固定两个 portal；相关 prefab/脚本 `PortalCount=2`（`RecursivePortalCamera.cs:16,47-64`） | 枪 pair 加上任意 reciprocal level pairs，view budget 由 `2*depth` 计算，默认上限 56（`PortalViews.cs:45-66`） | **能力不同**；普通静态 level pair 的系统边界更宽。 |
| camera 映射 | `exit.rotation * 180°Y * inverse(entry.rotation)`；OBLIQUE near plane；near=max(main,.01905)、exit plane offset .0381、clearance .01905（`RecursivePortalCamera.cs:1055-1113`） | `PortalLink` 用相同 half-turn 映射；CameraState near=max(main,.01905)；`Renderer.ApplyObliqueNearPlane` 生成 D3D `[0,1]` 近平面投影，同时保留 ClipPlane/HLSL `SV_ClipDistance` 与 depth 修复（`SpatialPortal.cs:28-45`、`UnityGunPortalRenderer.cs:199-212`、`Renderer.cs:644-663`、`Engine/Shaders/Lit.hlsl:112`） | **映射常量与 oblique 路径已实现**；裁剪/深度 pass 与 Unity URP 不同，近出口边缘仍要同位姿实拍验收。 |
| 物理 Camera 参数 | Unity portal camera 复制 main camera 的 physical sensor/focal/lensShift/gateFit（若 `usePhysicalProperties` 开启），并禁用 occlusion culling（`RecursivePortalCamera.cs:1094-1120`） | `CameraState` 复制 FOV/aspect/near/far/ortho；递归 portal view 设 `DisableOcclusionCulling`，没有 physical camera lens model（`UnityGunPortalRenderer.cs:128-137`、`RendererBridge.cs:207-224`） | **遮挡设置已对齐**；physical-camera 参数仍是条件性能力差异，当前 FirstRoom 是否实际使用 physical properties 未确认。 |
| 递归门画面采样坐标 | active surface 使用 `RecursivePortalMask.mat`；shader 用 `ComputeScreenPos` 并按 `_MainTex_TexelSize.y` 处理 Y flip（`RecursivePortalMask.shader:31-54`） | `ScreenTexture` 在 `Lit.hlsl:220-225` 以 `SV_Position.xy / TargetSize` 从 ClampSampler 采样 | **当前 d0 RT 已对照**：Luo `--portal-overlap-render-target` 用 Sprite 贴出实际 slot0/1 d0 target；其 PNG 与 Unity `ReadPixels` PNG 的 Y 原点相反。将 Luo 图 flipY、缩放到 Unity RT 尺寸后每 4px 抽样，slot0/1 的 mean(max|ΔRGB|) 为 1.95/1.94，max|ΔRGB|>30 比例为 0.50%/0.67%。证据为 `Out/captures/unity-overlap-black-front-partial-slot{0,1}-d0-rt.png` 与 `Out/captures/luo-overlap-current-direct-rt-slot{0,1}-d0-20270101-1920.png`。主画面端点样本另为 SAD 2–5；UV 半 texel 和边缘差异仍待精确归因。 |
| [x] 递归相机门面背面过滤 | Unity 每个 `beginCameraRendering` 都算 `dot(-transform.forward, camera.position-transform.position)`，背面时 `forceRenderingOff=true`，在 `endCameraRendering` 恢复（`Portal.cs:547-579`；法线为 `:5642-5647`） | 每个递归 view 的 entry surface clone 用 `dot(frame.Normal, cameraPosition-frame.Position)>0` 控制可见性；`PortalFrame.Normal` 是 outward +Z（`UnityGunPortalRenderer.cs:211-217`；`SpatialPortal.cs:5-20`） | **规则符号与 Unity 一致**：Unity outward normal 为 `-transform.forward`，Luo outward normal 为 frame +Z；同门位近上/近下 capture 的递归 d0 clone 均按各自 camera 隐藏，见 `Out/tmp/luo-live-near-{top,bottom}-aot-final-20270101.stdout.log`；主画面对应 `Out/captures/unity-live-near-{top,bottom}-main-feature-1920.png` 与 `Out/captures/luo-live-near-{top,bottom}-aot-final-20270101-1920.png`。 |
| [x] main camera stencil composite | URP feature 仅对主 Camera 执行；标记门面与 near-cap、开 aperture depth、按 stencil 合成 RT、处理 overlap、恢复门平面/near-cap 深度（`PortalApertureRendererFeature.cs:142-205,239-345`） | D3D11 `PortalPass` 使用 portal bits 4/8，执行 near cap、depth clear、fullscreen composite、overlap fallback 和 depth restore（`renderer.cpp:1068-1126,2018-2090,2091-2393`） | **三组同位姿 1920×1080 fixture 的 pass/遮罩语义一致**：partial far→near 合成，完整重合只合 front slot，交叠色 pass 只跑 partial；D3D 端点 stencil 为 0x04(slot0)/0x08(slot1)，中央交叠为 0x0C。中心诊断白像素仅在后续 SpritePass 出现，不属于 portal composite。证据：Unity `Out/tmp/UnityPortalOverlapMatrix-20270101.txt`；Luo `Out/tmp/luo-overlap-*-current-native-20270101.stderr.log`、对应主画面 captures。边缘采样/near-cap/RT 格式差异仍由相邻行审计。 |
| near-plane cap | Unity regular 分支把 aperture bounds 角点裁到 `near+.005715` 平面与四个 frustum side planes；close-eye 分支用 viewport `±.005` 外扩并只裁 portal plane；cap mesh 放在 `near+.0001905`（`RecursivePortalCamera.cs:19-32,1168-1346`） | D3D fullscreen shader 对像素采样点判断 portal plane/rect。`NearCapSamplePoint` 现沿 camera forward 偏移 `.005715`，不再沿各像素 perspective ray 偏移；close/regular 判定和 depth-fix gate/offset 已按 Unity 常量实现（`PortalAperture.hlsl:57-126`、`renderer.cpp:1919-1987`） | **局部数学已修**：near sample plane 和 Unity camera-depth 偏移一致；mesh 裁剪改为 shader 覆盖，边界 raster/frustum epsilon 仍不是相同实现。新的 close-eye 确定 capture 相机在 aperture 面上并成功显示递归场景；regular 分支尚无同位姿像素对照。 |
| [x] overlap 判断/先后 | Unity 按 camera depth 排 far/near；完全重合时比较 aperture renderer bounds 并用最近放置次序、portal 1 tie-break；交叠色由最新门的 `GetOverlapMaterialColor` 材质链提供（`RecursivePortalCamera.cs:429-496,603-627,796-833`；`Portal.cs:400-425`） | 按 `PortalFrame` 计算 overlap/coincident/front slot；`latestPlaced` 独立于 `cameraFront`，经 `PortalNetwork.GetOverlapMaterialColor` / `PortalColorSources` 写入每门 composite surface（`PortalViews.cs:677-755`、`UnityGunPortalRenderer.cs:273-289`、`PortalOverlapColor.cs:32-52`） | **同门位、同相机、1920×1080 的三组运行证据一致**：黑门在相机侧前时 `cameraFront=1/latest=1/front=1/far0→near1`；白门在相机侧前时 `cameraFront=0/latest=1/front=0/far1→near0`；完全重合时 `cameraFront=0/latest=1/front=1`，只合成前门。两个 partial fixture 的最新门都是黑门，Unity 与 Luo `_OverlapColor=(0,0,0,1)`；颜色优先级源码链也逐项相同。Unity：`Out/tmp/UnityPortalOverlapMatrix-20270101.txt`；Luo：`Out/tmp/luo-overlap-{black-front-partial,white-front-partial,fully-coincident-black-last}-current-native-20270101.stdout.log` 和对应 `Out/captures/*current-native-20270101-1920.png`。VFX 排序仍由下一行单独审计。 |
| overlap VFX / world transparents 排序 | PortalWrite/PortalBlack 是 Unity transparent Renderer，portal script 对重合门改 sortingOrder；它们参与 URP transparent renderer sorting（`Portal.cs:468-494`） | fringe 与世界透明物进入同一透明队列；旧门 sortOrder=-1、后放门=0，再按引擎透明深度键排序（`PortalViews.cs:741-760`、`Renderer.cs:596-620`、`renderer.cpp:2978-3038`） | **排序阶段已对齐，排序键部分对齐**：运行态四种 capture 验证了部分交叠的 `-1 → 0` 与完全重合只绘制最近门；引擎的深度键仍是 clip `z/w`，与 Unity URP CommonTransparent 的距离排序未做同场景含透明物像素对照。 |
| aperture/texture RT 格式 | `RenderTexture(width,height,24,ARGB32)`；bilinear、clamp、no mip、AA1（`RecursivePortalCamera.cs:181-201`） | target 是 D3D11 R8G8B8A8_UNORM_SRGB + D24S8，单 mip/sample（`renderer.cpp:472-500,1397-1400`） | **底层格式表达不同**；Unity 项目 active color space 为 Linear。具体 alpha/color transfer 与拷贝结果尚未做 GPU 读回对照。 |
| scene visibility | Unity portal camera `useOcclusionCulling=false`，但仍有 portal 可见性/递归链判定（`RecursivePortalCamera.cs:1101-1104,932-961`） | portal RT 对 camera-frustum 内的 opaque/transparent draw 全部可见；CPU 粒子保留 frustum/clip 检查，GPU 粒子不做 Hi-Z 测试；main camera 仍使用 Hi-Z（`renderer.cpp:1756-1784,3073-3074`） | **portal camera 的 Hi-Z 遮挡剔除已关**；离席 capture 运行态确认 8/8 递归 view 设置关闭。GPU 读回/透明遮挡边缘的 D3D11 输出仍需以实机场景比较。 |

## 4. 门边缘、特效与材质

| 项目 | Unity | LuoEngine | 判定 |
| --- | --- | --- | --- |
| 白色门光强 | active `portalWhite` renderer 用 `PortalWrite.mat`，`_Intensity=6.31`（`Assets/Ridah/RidahRendering/Shaders/Pattern/VFX/PortalWrite.mat:111`） | `PortalWhiteIntensity=6.31`（`PortalViews.cs:24,338`、`UnityGunPortalRenderer.cs:14`） | **数值对齐**。先前写成 `36.2` 是审计错误；当前 Unity material 与实际桌面常量均为 `6.31`。 |
| fringe shader | Unity PortalWhite/PortalBlack ShaderGraph + `CircleGlow4_float`；white premultiplied、black alpha Power 1.6、AlphaClip .01；material/ShaderGraph render state 组合（`Assets/Ridah/RidahRendering/Shaders/Pattern/VFX/PortalWrite.mat`、`PortalBlack.mat`、PortalWhite/PortalBlack shadergraphs） | `PortalFringe.hlsl` 手写 CircleGlow/FBM、white Power 2 与 clamp、black Power 1.6；按 white/black 选择 blend/depth（`Engine/Shaders/PortalFringe.hlsl:74-116`、`renderer.cpp:1980-2014`） | **实现重新编码**。阈值、颜色/alpha、材质状态由不同代码路径表达；Generated ShaderGraph 最终状态和像素对照尚未检查。 |
| Noise4 采样/导入 | `Noise4.psd` 是线性贴图，Repeat/Bilinear/mipmap；材质引用 PSD | PNG 复制资源、D3D material sampler 为 wrap + linear min/mag/mip；引擎通过 HLSL 自定义 UV scale `p*.05`（`PortalFringe.hlsl`） | **资源/采样表达不同**；贴图像素、压缩、mip 和 FBM 行为需要同帧图像验证。 |
| 特效 mesh/朝向 | Unity `portal 2.fbx`，portalWhite/Black child 有相同 +90°Y 朝向和 child scale .01→1.25（`Player.prefab` VFX children） | `portal-fringe.obj` + 固定 Y90° mesh fix，尺寸/深度在 SceneObject scale 中烘入（`PortalViews.cs:271-293,319-349`） | **资产拓扑/变换链不同**，名义形状与最大 scale 对齐。 |
| fringe 动画时钟 | `Ridah.hlsl` 定义 `iTime = _Time.y`；`CircleGlow4_float` 用 `iTime * .1` 推动噪声坐标（`Shaders/Pattern/Ridah.hlsl:102`、`Shaders/Pattern/VFX/VFX.cginc:219-239`） | Native 从 `GameSession.Update` 的缩放时间经 `SceneRenderPlan.TimeSeconds`、`FrameData.timeSeconds` 传入 fringe 常量（`GameSession.cs:168-175`、`RenderContracts.cs:100`、`Renderer.cs:667-702`、`renderer.cpp:1446`） | **时间源契约已对齐**；同一固定 partial capture 两次输出逐像素一致（1280×720，变化 0 像素）。 |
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
| crosshair 分辨率策略 | `CanvasScaler` 为 ConstantPixelSize、factor=1；`CrossHair.prefab` 的中心及状态图 `RectTransform` 都是 100×100（`Canvas.prefab:89-92`、`CrossHair.prefab:39,115,191,269`） | 按 `ScreenPresentation` 实际窗口像素创建 100×100 的 `ScreenSprite` rect（`PortalWeaponCrosshair.cs`） | **尺寸策略已对齐**；1280×720 预览抓图确认准星保持中心位置和 100px 的 RectTransform 尺寸。 |
| crosshair 显示边界 | Unity 作为 PlayerCanvas 子对象，显隐由脚本和 Canvas 状态决定 | LuoEngine 当前 Draw 在 Play 与 Pause 都显示（`LuoGameModule.cs:529-532`） | **暂停状态对照待确认**：源码中 Unity scene 的 Canvas 是否随暂停隐藏尚未确证。 |
| 激光穿过传送门 | Unity `LaserWeapon.drCast` 从 `laserstartpoint` 发射；`weaponLaser` 从主 camera 中心射线取目标，再从枪口指向目标（`LaserWeapon.cs:79-114,154-173`）。玩家 prefab 将 Arma 根放在 CameraHolder 的 `(0.22,-0.12,0.67)`、scale `.1`，内层 LaserGun 根位置 `(1.3292146,-0.5948449,-0.13202727)` 且保存局部旋转（`RidahFPS.prefab:4933-4987`、`Arma magnetica Variant.prefab:11-66`）；递归上限 88、mask 4491（`Player.prefab:12493-12499`） | `LaserWeapon` 现从 prefab 折算后的枪口位置发射；目标由 `player.EyePosition` 的 camera forward ray 取得，再从枪口对准，近距离退化时用 prefab 枪口 forward。`LaserBeamTrace` 解析 portal aperture 矩形并只穿越枪门 ID，world query 用 SourceBrushWorld+Jolt、mask=4491，最多 87 条线（`Games/LUO/Weapons/LaserWeapon.cs`、`LaserBeamTrace.cs:12-22,124`） | **枪口位置、朝向及 camera-to-muzzle aim 已按 prefab 契约补齐；`--shoot-laser` capture 已产出。** Unity 任意 `SimplePortal` collider 与 LuoEngine aperture 求交仍是有意不同的实现，laser 实际命中/反射结果还需同位姿对照。 |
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

## 9. 当前审计结论、运行验证与剩余差异

剩余优先渲染差异是：**near-cap 的构造算法不同；透明队列的深度排序键和 fringe ShaderGraph 像素结果尚未同位姿对照。** oblique near projection 已在 D3D `[0,1]` 路径实现；Portal Lab 映射相机实拍确认远端场景上下方向与 Unity 参考一致，但同位姿 UV 边缘/像素对照未完成。portal RT 已按 Unity 关闭 Hi-Z；两边实际切面与透明物遮挡仍需同帧对照。

已经闭合的配置差异：FirstRoom 递归深度 8 和 raycast mask 4523 已按 level data 传入；Crosshair 保持 100px 并已在 1280×720 抓图；PortalWrite `_Intensity` 实际值为 6.31，与 LuoEngine 常量一致。

2026-12-28 22:52 运行验证：GitHub `master` 最新 SHA 与本地基线同为 `bb7eb8bd5bb455b8cd9fcea644c8c9e04d0b80f6`。`dotnet build Games/LUO/LUO.Game.csproj -c Release -v q --nologo` 0 警告/0 错误；NativeAOT publish 成功（保留现有 trim/AOT analyzer warnings）。预览目录最终 `LuoPlayer.exe` build time `22:50:58`，当前 `LuoNative.dll` 和 `PortalAperture.hlsl` 已同步。两关从仓库根目录运行 `--render-check` 均通过。四条确定性 overlap capture 的运行态日志确认 partial fringe 顺序随最新门翻转，coincident 只画最新门；LuoEngine 与 Unity 用户图的 fringe 归属规则一致，但机位/尺寸不同，不构成像素级同位姿对照。prefab-derived muzzle capture 为 `luo_portal_parity_laser_muzzle.png`。新 close-eye near-cap capture `luo_portal_near_cap_black_last_v2.png` 的运行日志报告 camera 与最新 portal surface 重合，cap pass 成功运行，图中递归门画面可见；普通 walk capture 没接近 aperture，未作为 near-cap 证据。四种重叠图为 `luo_portal_parity_partial_black_last.png`、`luo_portal_parity_partial_white_last.png`、`luo_portal_parity_coincident_black_last.png`、`luo_portal_parity_coincident_white_last.png`。预览目录为 `D:\Unity\LuoEngine\LuoEngine-LUO-Preview-20261224-win-x64`。

仍待逐项关闭的差异包括：near-cap regular 分支边缘的同位姿像素对照；fringe ShaderGraph / 噪声资源像素结果和透明队列排序键对照；放置失败日志的 runtime capture；PortalableObject 支持范围/回调与多 collider；source-trigger-base-velocity；洞形碰撞/视觉结果；激光实际命中/反射结果对照；viewmodel 资产和物理 camera 参数；递归视图边缘/深度输出与 Unity 实机对照；准星暂停显隐对照。M14 保持进行中；本表不把源码路径相似或 render-check 通过写成其余项目已对齐。
