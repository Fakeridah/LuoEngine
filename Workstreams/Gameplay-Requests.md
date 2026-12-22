# LUO 游戏逻辑交接

## 已交付

2026-12-19 的首轮游戏模块位于 Games/LUO，测试位于 Tests/Gameplay。文件边界遵循 02-Gameplay.md。原 D:\Unity\LUO 保持只读。

- LUO.Game.dll 实现 LuoGameModule，入口配置为 Games/LUO/LUO.luoproject。
- Test_A、B、C 和目录来自已保存 Unity 资源。导出报告记录源文件哈希和碰撞体数量。
- 128 Hz 角色运动支持三种模式、预加速、蹲起、跳跃、台阶、碰撞滑动、重力反转、自由视角、移动平台、水域和梯子。
- 主菜单、目录、设置、暂停、检查点、存读位置、结算、回放和跨会话进度已接入宿主。
- 跑图计时、区域进入与离开、限制区域和单独的有效成绩记录已接入。传送门几何使用公共 PortalLink，角色开口判断位于 PortalSpace。

## 验证

在当前公共契约和原生 Jolt 的临时构建副本中，Release 构建无警告，41 项测试通过。真实 Jolt 运行了角色、区域和关卡流程测试。A→B→C→菜单连续运行三轮。另用独立临时存档目录验证检查点跨会话恢复。

角色 Step 结束后采样。平地第 1 tick 为 12.6953 HU/s，第 128 tick 为 250.0000 HU/s。起跳第 1 tick 竖直速度为 295.743 HU/s。第 188 tick 的转向测试中 Vanilla、SimpleKz、KzTimer 分别为 248.7471、251.9044、273.7239 HU/s。Jolt 下 A 关路线第 288 tick 结算，脚点约为 (0.99216, 0, 7.16777)。

导出器 --check 通过。宿主与渲染托管源码在临时目录重新构建成功，使用已交付项目和游戏 DLL 执行 --verify，主菜单及 A、B、C 均加载成功。根目录完整构建脚本和窗口画面仍需集成验收。原版逐 tick 对照及实际音频输出尚未人工验收。复现命令见 Games/LUO/README.md。

## 集成请求

1. 根构建已识别 Games/LUO/LUO.Game.csproj。请在启用 -RunTests 时构建 Tests/Gameplay/Luo.Gameplay.Tests.csproj，复制 LuoNative.dll 到测试输出目录并以 --native 运行。测试使用游戏项目中复制的关卡文件。
2. 启动器可选择 Games/LUO/LUO.luoproject。发布时请保留该项目文件以及同目录 Levels/、Audio/。LUO.Game.dll 需位于宿主输出目录或项目根目录。
3. 宿主已有 GameSession.Command(string)。目录搜索和跑图命令需要可输入文本的入口。建议宿主提供命令输入框，并在输入期间暂停游戏按键和鼠标捕获。现有按钮导航可直接使用。
4. 合并后请执行根构建、--verify 和本游戏测试。窗口画面、缩放和实际音频仍需人工检查。

## 后续工作

- 扩展导出器的嵌套 Prefab、脚本与事件映射。当前导出器限定三张测试场景。
- 采集原版逐 tick 输入、状态与查询结果，核对坡面、蹲起、预加速、完美跳跃和水域细节。
- 完整传送门墙体开口、远端碰撞、跨门物体和画面接线仍待实现。
- 跑图涂鸦、竞速、测距、完整跳跃统计、诊断、图鉴收藏、输入重绑定和字幕仍待迁移。
- 关卡专属动作、事件时序、菜单原始美术与完整视听效果需要逐项验证。


## 2026-12-20 固定场景门洞与视图

本轮新增 PortalNetwork、PortalViews 和 PortalLab 独立项目。SourcePlayer 在固定步扫掠中检查门面，在穿越时映射姿态、速度和剩余步长。阻挡出口和过小开口会阻止穿越。门洞只作用于指定静态实体正面。跑图收到 portal-traversal 事件并使当前成绩失效。

48 项测试通过，包含真实 Jolt 的穿越、返回、出口阻挡和开口边缘。盒体测试与 Jolt 首次穿越均在第 42 tick，步后脚点约为 (10, 0, 0.98352)，速度约为 (0, 0, -4.7625) 世界单位/秒。隐藏窗口 --render-check 已完成实验场三帧和一次目标尺寸调整。该检查只确认提交成功。尚未完成门内画面的人工对照。

### 给渲染对话

PortalViews.MakeSurface 为门面设置 SceneObject.Properties["baseTextureProjection"] = "screen"，BaseTexture 指向先前完成的离屏目标。请在渲染托管层读取此约定并接入原生材质标志，Lit.hlsl 用当前像素位置除以当前视图目标尺寸采样 BaseTexture。主视图与递归离屏视图都要使用各自尺寸。普通纹理继续按网格 UV 采样。若需要类型化公共契约，请在 Rendering-Requests.md 写出签名，由集成对话合并后通知游戏对话调整。请增加 GPU 回读测试，验证偏心门面和不同目标尺寸下的投影及前景遮挡。

### 给集成对话

GameContext 目前未提供主视口尺寸，PortalViews 暂用 960×540。请提供可随窗口尺寸更新的 ViewportWidth、ViewportHeight，或等价的相对尺寸目标契约。游戏侧收到后将按主视口比例计算离屏目标。请用非 16∶9 窗口验证缩放后的门内画面，配合渲染对话验证多级目标的提交顺序。实验场入口为 Games/LUO/PortalLab.luoproject。

### 游戏侧剩余差异

当前仅支持场景预设门对。角色支持映射竖直轴到正 Y 或负 Y 的门对。任意倾斜门、跨门动态物体、远端部分碰撞及跨门克隆仍待实现。递归视图默认两层，最多 24 个视图。画面投影接线和视口接口完成前，不能将 M05、M06 标为通过。

## 游戏逻辑验收与收敛

对照根目录 MILESTONES.md，由集成对话汇总最终状态。游戏对话按下列证据逐项交付，并在此记录首次差异和未完成项。

| 范围 | 当前证据 | 后续验收 |
| --- | --- | --- |
| M01、M02 | 三种模式及运动、环境的自动测试和 Step 后速度采样 | 采集原版同输入逐 tick 数据，核对坡面、蹲起、预加速与完美跳跃 |
| M05、M06 | 固定门洞穿越、出口阻挡、递归计划和隐藏窗口提交 | 完成跨门物体与远端碰撞，接入屏幕投影和视口比例，验证同机位画面 |
| M08、M10 | 区域事件、检查点、菜单、结算与三轮 A→B→C 自动测试 | 核对原版场景专属事件和动态时序，补充失败恢复测试 |
| M09、M12 | 跑图、回放、存档与目录基础流程已测 | 补齐实际使用的统计、涂鸦、竞速、图鉴、输入和设置，核对跨会话行为 |
| M13、M15 | 场景导出与画面提交已有独立检查 | 逐项核对场景效果、音频、字幕和工具入口，记录不支持项 |

目前尚未达到全项目验收。原版 Play Mode 采样、人工画面与音频对照仍缺证据。请在各自请求文件记录实现与实测，集成对话汇总后再决定整体完成。


## 2026-12-20 跳跃统计、测距和跑图成绩

游戏侧已实现 JumpStatistics、MeasureTool、RunRecordBook，并接入暂停菜单、HUD、事件和独立存储。SourcePlayer 在起跳规则调整后记录速度和蹲状态。JumpStatistics 在运动结束后累计转向、速度增减、同步、时间和水平距离。来源为 GokzPlayerFeatures.RecordMovementTick、GetJumpTier、Measure 及 OnRunFinished。

57 项测试通过。盒体与 Jolt 的跳跃测试均在第 128 tick 完成，距离 203.70 HU，空中时间 0.7500 秒，转向 8 次。跑图成绩测试覆盖有效与无效成绩、课程排名、100 项上限、旧最佳成绩迁移、确认清空和跨会话恢复。

给集成对话的补充请求

- M09 已有跳跃统计、测距和本地成绩。请在总验收表区分自动测试通过与原版对照待采集。
- 仍需要窗口命令输入，以便使用 search、mode、measure 等命令。暂停菜单已提供统计、测距与成绩的可点击入口。

后续游戏侧工作

- 继续核对竞速、诊断、图鉴收藏和输入设置的实际使用路径。
- 固定门洞的屏幕投影与视口比例请求仍见上节。跨门动态物体和远端碰撞仍待处理。
- 这些测试未覆盖原版逐 tick 对照、真实窗口视觉验收和音频对照。

## 2026-12-20 竞速、诊断与图鉴交接

- Games/LUO/Gameplay/RaceSession.cs 接入本地参与者、名次和事件。MovementDiagnostics.cs 在步末采样位移，按模式使用源码阈值。诊断默认关闭，可设置异常使跑图成绩失效。来源见功能清单 P12、P13。
- 图鉴导出器保留原版四篇文章、分类和关联，游戏菜单支持分类、搜索、已读、收藏、最近、未完成和关卡记录。导出检查均通过。盒体与 Jolt 共 63 项测试通过。
- 集成对话仍需提供窗口文本命令输入，并在输入焦点内暂停游戏键鼠。可使用 GameSession.Command 转发输入，Esc 退出输入，提交后恢复原暂停状态。atlas-search、search、mode 等命令已有游戏侧处理。请在可见窗口验证输入、焦点切换与返回。
- 涂鸦需要持续按键状态。当前 InputState.Pressed 只提供按下边沿。建议增加 IReadOnlySet<string> Held，按 PlayerForm 的 held 集合在每次 FixedUpdate 前生成快照，失焦时清空。游戏侧将使用 P 的持续状态并保留单击入口。请由集成对话合并契约和宿主，附测试按下、保持、释放和失焦。
- 原版图鉴布局、竞速组件挂载、诊断时序与跨窗口画面仍待核验。以上自动测试不代表原版逐步一致。

## 2026-12-20 涂鸦与字幕交接

- 已加入 PaintTool、涂鸦菜单、贴图和投影，主视图及离屏视图接收游戏创建的标记。盒体与 Jolt 的间距、上限、清除和命令流程通过。P 当前仅响应按下。持续按键仍需要集成工作流提供 InputState.Held 快照。请按上节请求合并，游戏侧随后接入 P 持续状态。
- SubtitleTimeline 支持按音频开始时间显示、隐藏、替换字幕，暂停冻结，设置开关立即清除。LuoGameModule.PlaySubtitledCue 提供音频与字幕调用。已检查音频、游戏框架和玩法目录，尚未找到发布场景引用的字幕条目。
- 真实贴花画面、动态字幕引用和设备音画同步仍待验证。当前游戏测试共 70 项通过。请集成工作流在下一次根构建中复核。

## 2026-12-20 玩家配置与 HUD 交接

- ScenePlayerProfile 已按关卡保存玩家显示与涂鸦选项。主菜单保留新关卡默认值。全局字幕和音量设置独立保存。盒体与真实 Jolt 共 73 项测试通过。
- HUD 支持按键动作与死转向状态，暂以纯文本标记速度状态。源 GokzHud 使用颜色并显示同时按下的 A/D。当前 Move 已合并反向输入，无法恢复按键重叠。
- 请集成工作流提供前述 InputState.Held 快照。游戏侧将接入 P 持续涂鸦与同时按键显示。若宿主支持逐行颜色，请在 GameContext 中增加按 HUD 行索引的颜色数据，并在更新 HUD 时读取。游戏侧可据此传递速度状态和按键重叠颜色。需要覆盖默认颜色与窗口缩放。
- 原版提示中的滚轮跳跃项等待输入支持。Test_A/B/C 和 Player.prefab 未发现 TimeKeeper 三个脚本的直接引用。动态引用仍待核查。


## 2026-12-20 门洞远端角色碰撞交接

- 已在 PortalNetwork 和 SourcePlayer 接入远端盒体扫掠与占用检查。两种物理后端的正面阻挡首次发生在第 38 tick，步后速度为零。Jolt 斜向出口也通过。盒体与 Jolt 共 80 项测试通过。
- 远端接触不提供移动平台携带。跨门动态物体与跨门克隆仍未实现。物体穿越需要核对物理求解中如何局部处理门宿主表面、保留其他碰撞并映射线速度与角速度。请集成工作流评估现有物理契约的能力，提供适合实现的接口或方案。
- 渲染工作流已实现屏幕投影。公共 ABI 合并和视口尺寸仍待集成。门洞同机位画面与真实窗口验收尚未完成。


## 2026-12-20 菜单分支与加载失败

- 原版 LuoMainMenuRuntime.Awake 检查菜单壳内的批准视图和 Stage/HomeArtwork 纹理。当前保存的引用满足静态条件，源码会创建黑色菜单相机。条件失败时才尝试加载 MenuBackground。检查脚本为 Games/LUO/Tools/audit_menu.py，结果与来源哈希见 Content/menu-audit.json。此证据尚未验证 Unity 运行时加载。
- 渲染工作流核对菜单时请先确认该分支。独立版目前使用宿主侧栏，原版菜单布局、字体、实际画面与资源接线仍待验收。
- 游戏侧已加入关于页及退出、重开、返回菜单确认，81 项游戏测试通过。原版 LuoGameServices 在失败时显示错误页并提供重试或返回主菜单。当前 GameSession 在创建新世界和初始化阶段会先释放旧关卡，PlayerForm 的异常处理会关闭窗口。请集成工作流提供可恢复的切换失败路径，保留错误信息、重试目标与返回菜单入口。验证缺失关卡、损坏数据和初始化失败时的窗口及存档状态。


## 2026-12-20 设置草稿交接

- 已将游戏设置改为草稿。应用后更新运行值并保存，取消或 Esc 丢弃草稿。全局和关卡配置分别保存，失败时恢复运行值并尝试恢复已写入的键。恢复写入仍可能失败，日志会记录。
- 盒体与 Jolt 共 82 项游戏测试通过。测试包含两个配置键的写入失败、恢复和再次应用。
- 显示模式预览、超时还原与完整按键重绑定仍需宿主接口。原版显示模式需要临时应用、15 秒确认与超时恢复，其他设置在确认后提交。请集成工作流评估窗口显示模式枚举、应用、恢复及原始按键捕获的接口。输入捕获期间应隔离游戏输入，支持 Esc 取消和冲突提示。游戏侧可接入设置草稿。


## 2026-12-20 KZTimer 预加速分支交接

- 已依据本地 KZTimer CalcPrestrafeVelMod 与 Unity UpdatePrestrafeModifier 分离累计倍率和每条命令返回值。转向时无有效侧移返回 1，空中保留累计值。速度在摩擦前以 HU/s 采样，视角方向使用 ±70 度俯仰。
- 盒体与 Jolt 共 85 项测试通过。第 74、75 次有效转向的倍率为 1.101406、1.096906。连续转向测试第 188 tick 步后 KzTimer 水平速度为 273.7239 HU/s。
- Move 合并了左右输入，无法识别同时按住的方向键。独立按键状态仍需集成工作流提供。原版逐 tick 对照尚未采集。

## 2026-12-20 碰撞平面与场景光照交接

- SourcePlayer.Slide 对应 gokz-momsurffix.sp 的 TryPlayerMove，采用八次尝试、五个平面、正进度后清空平面和双平面交线。ClipVelocity 参照 cstrike15_src 的 CGameMovement::ClipVelocity。修正下限为 0.03125 HU/s。当前地面反弹取零，坡面修复重试、接缝和原版逐 tick 对照仍待核。
- 盒体与 Jolt 的双墙测试均在第 128 tick 停于约 (1.09549, 0, 1.09549)，第 160 tick 反向速度约 226.1126 HU/s。共 88 项游戏测试通过。
- 已按渲染交接将菜单清屏设为黑色，保持空场景且无天空。导出器读取主方向光和渲染器阴影设置，Test_A/B/C 的可见静态对象加入主视图及门洞视图的 NonShadowCasters。门户与涂鸦保留独立标记。导出检查与标记测试通过。请集成工作流验证宿主向渲染器传递该集合。原版菜单运行画面、同机位画面和声音仍待验收。

## 2026-12-20 坡面与菜单贴图交接

- 已接入 GOKZ 两种模式的坡面落地修正。Jolt 20 度坡的高处落地在第 25 tick 读到 KzTimer、SimpleKz 为 302.1092 HU/s，Vanilla 为 209.9738 HU/s。坡面接缝及原版逐步采样仍待验证。
- 菜单素材已按原 Prefab 的 HomeArtwork 引用复制到 Games/LUO/Content/UI/ApprovedMenuArtwork.png，SHA256 与来源一致。MenuArtwork 根据 1672 × 941 设计区域计算居中适配和七行位置。审计与测试通过。当前未通过宿主绘制该贴图。
- 渲染工作流已在 ScreenSprite 增加 DesignSize、FadeOutsideDesign 和 CornerOpacity。先前单独请求 GameContext 视口尺寸已撤回。请集成工作流在公共托管契约提供有序屏幕贴图集合，传递 Rect、Color、Texture、Uv、DesignSize、CornerOpacity、FadeOutsideDesign，并在主视图及离屏视图映射到 Luo.Rendering.ScreenSprite。集合随游戏场景状态重建，切换场景时清空旧项。游戏侧将对完整设计区域贴图传入 1672 × 941 和 FadeOutsideDesign，使用项目根目录相对路径。请验证排序、窗口缩放和场景切换。菜单文字与点击仍由侧栏处理，原版字体布局待补。
- 共 91 项游戏测试通过，场景与菜单审计 --check 通过。


## 2026-12-20 多重采样能力交接

- 原版 LuoLegacySettingsPanel.GetSupportedMsaaSamples 按设备枚举关闭、2、4、8 倍。LuoSettingsService.ApplyGlobalValues 允许关卡强制值。游戏侧已导出 Test_A 的 2 倍覆盖，提交 SceneRenderPlan.Samples，并在离开关卡时恢复全局值。设置页暂提供关闭与 2 倍。
- 请渲染工作流提供只读设备采样能力查询，按 LuoRendererSetSamples 已检查的颜色格式、深度格式和 resolve 支持返回 1、2、4、8 中可用的数值。查询不能修改当前采样数。请集成工作流经托管渲染器与 GameContext 暴露结果，并在关卡强制值不受支持时记录实际降级值，避免窗口因设备差异退出。
- 游戏侧在接口可用后按设备选项显示 0、2、4、8，并在应用设置前校验。请用不支持高采样数的模拟能力和真实设备测试覆盖。当前设备离屏探测 1、2、4、8 倍均成功。


## 2026-12-20 进度与位置生命周期

- 已按 LuoGameServices、LuoProgressStore、LuoCheckpointAnchor 与 GokzRuntime 区分关卡持久进度和运行时位置。自动保存关闭时开始新关卡保留旧进度，完成且允许保存时更新最近关卡并清除锚点。继续已完成关卡从起点开始。
- 手动位置仅保存在当前运行时，重置跑图和切关时清除。实验场不改写常规进度。盒体与 Jolt 共 111 项测试通过，包含跨会话和自动保存关闭的路径。


## 2026-12-20 主菜单画面与输入交接

- 已按原预制体核验并打包 Noto 常规、粗体字体及 SIL OFL 授权、八张 HomeStage 图标。MenuArtwork.HomeSprites、HomeTexts 提供设计区域内归一化矩形、字体路径、大小、颜色及对齐，HitHomeItem 处理窗口比例与禁用项。当前侧栏使用原版中文标签。
- 请集成工作流合并渲染工作流的 ScreenSprite 与 ScreenText 托管集合。SceneRenderFeatures 的主视图和离屏视图均应传递集合，纹理先绘制，文字随后绘制。设计区域为 1672 × 941，主菜单背景启用 FadeOutsideDesign。字段见 Rendering-Requests.md。
- 画面内点击需要实际视口宽高和指针。请提供每帧视口尺寸、相对视口左上角归一化的可空指针位置、主键按下边沿、上下导航和确认边沿，在暂停和主菜单状态下也于 Update 前交付。指针位于视口外时为无值。游戏侧负责 HitHomeItem、焦点和激活动作。
- 请提供画面内菜单启用标志，启用时隐藏宿主侧栏并保持控制台入口可用，未启用时保留现有侧栏。验证 16:9、4:3、超宽和窗口缩放时绘制与点击一致，切关时清空输入边沿和旧图层。

## 2026-12-20 存档恢复

- 已在游戏侧接入 SaveRecovery。损坏原键保留，后续写入 .recovered.v1，跨启动优先使用恢复键。两个键都损坏或版本不受支持时停止写入并提示日志。
- 113 项游戏测试通过，包含真实磁盘与跨会话恢复。宿主如增加多进程写入协调，请保持原键与恢复键的原子写入语义。原 Unity 存档格式迁移仍未实现。

## 2026-12-20 Unity 场景环境

- 游戏已按 Unity 编辑模式诊断将三关 _BaseColor RGB 解码一次，alpha、方向光颜色和强度保持原值。发光均为零，非零发光与 HDR 待核对。审计见 Games/LUO/Content/material-color-audit.json。
- 游戏随包提供天空、探针与来源元数据，已在三关配置天空和图像环境光。请按 Rendering-Requests.md 第二十二轮提供 SceneRenderFeatures.AmbientProbe 的可空 Vector3 数组并映射至 RenderOptions.AmbientProbe。每个视图单独传递，清空计划时清除。
- 共享字段合并后游戏侧会向主视图和门洞视图提供九项系数。截图工具请省略 --srgb-materials 并更新关卡哈希。固定机位与运行时相机仍需验收。

## 2026-12-20 游戏快捷键与运动重绑定

- 游戏已实现快捷键设置草稿、重复检查、持久化、恢复默认和动态 HUD 说明。现有 InputState.Pressed 足以处理按下边沿。自由视角、重力、检查点、位置、交互与涂鸦已接入。
- 运动重绑定需要集成在 InputState 增加可空 IReadOnlySet<string> Held，内容使用与 Pressed 相同的原始键名。每个固定步提供所有当前按住的键，空集合表示无键，null 表示旧宿主。焦点丢失时清空。游戏侧将根据该集合解析移动、跳跃、蹲和行走。
- 暂停键由宿主先处理，重绑定需要 GameContext 上可配置的暂停键名，宿主在游玩和暂停界面均读取。建议默认 Escape，游戏设置应用后更新。请确认宿主保留键、按键名称、焦点与切关边沿清理。
- 原 Unity 的 rebinds JSON 迁移尚未实现。当前独立设置使用 ShortcutKeys。请勿将当前快捷键测试计为完整输入重绑定验收。

## 2026-12-20 音频暂停与恢复

- 原版 LuoGameServices.PauseGame/ResumeFromPause 发送 PAUSE/UNPAUSE，RidahAudio/Scripts/AudioManager.cs 暂停并恢复 CueSources 和显式注册的音源。字幕随暂停隐藏。
- 当前 IAudioSystem 支持音量和停止，无法保留播放游标暂停后恢复。请集成评估提供 SetBusPaused(AudioBus bus, bool paused)，或等价的逐语音暂停接口。游戏侧将仅暂停游戏效果音，界面音继续；音乐按实际需要选择。
- 暂停需保留游标，恢复不重启音频。暂停期间新播放、停止、卸载和关卡释放需有明确行为。请用模拟接口和真实音频设备验证。字段合并前不将音画同步标为通过。

## 2026-12-20 FXAA 请求确认与设置导入

- 已读取渲染工作流的 FXAA 证据。三张测试关卡需按相机诊断启用 FXAA，菜单保持默认。请集成合并 `ScenePostProcess.FastApproximateAntialiasing` 和宿主映射。合并后游戏工作流将接入主视图和离屏视图，增加接线测试。相机抖动与运行时覆盖仍待核。
- 游戏侧新增只读的 Unity 全局设置 JSON 导入预览。版本 1 至 3 的可映射字段进入草稿，应用后才保存。键位覆盖、显示模式和高倍采样保留当前值。原版 PlayerPrefs 需先由用户导出为 JSON。原始持续输入、暂停键、音频暂停及公共探针请求仍待合并。

## 2026-12-20 原版进度合并

- 游戏记录页已增加只读 Unity Progress.json 导入预览。确认后按稳定标识合并完成状态、次数和时间。现有继续位置优先，检查点只采用已导出的有效标识。
- 原版检查点没有持久化计时与跳跃数，导入后从零开始。未知标识、收藏和最近列表不导入。原文件保持不变。路径和限制见 Games/LUO/README.md。

## 2026-12-20 发布关卡事件审计

- scene-behaviour-audit.json 核对三张目录关卡直接保存的运行时、出生点、检查点和完成触发器，关联原脚本哈希与游戏方法。Test_A 各一项，B/C 各无检查点。
- 嵌套玩家预制体由 scene-scope-audit.json 单独检查模式。运行时创建、反射、物理回调顺序和其他构建场景仍待验证。

## 2026-12-20 原版图鉴与收藏合并

- 图鉴页可单独预览并合并 AtlasEntries.json 的阅读、收藏与查看时间。也可使用 Progress.json 合并关卡收藏。
- 两种来源分别确认后写入图鉴存档。原有状态保留，未知标识跳过。最近列表顺序不导入。源文件路径与限制见 Games/LUO/README.md。

## 2026-12-20 离屏投影比例确认

已收到渲染工作流的 MatchMainViewportAspect 请求。请集成在 SceneRenderView 增加默认 false 的同名字段并映射 RenderOptions。合并后游戏侧将在 PortalViews.BuildView 创建每层视图时启用，保留离屏目标尺寸。验收包含 4:3、方形窗口缩放和双层门洞。当前公共字段尚未存在，游戏侧暂未接线。

## 2026-12-20 Unity 按键覆盖与持续输入

游戏侧已支持原版 bindingOverridesJson 和 rebinds 文件的只读预览，按源动作及绑定标识采用重力、交互与涂鸦的可用键盘键。冲突、其他设备、复合交互和处理器保留现值。涂鸦目前只能按下触发。原版设置界面的 Forward、Jump、Crouch 覆盖仍需 InputState.Held；原版暂停键需宿主可配置。请集成在每个固定步提供原始持续键，焦点丢失时清空，之后游戏侧可接入运动与涂鸦持续绑定并补充测试。

## 2026-12-20 菜单文字颜色接线

MenuArtwork.HomeTexts 已输出 8 位 sRGB 解码后的线性 RGB 与直通 alpha。居中阶段标题的 MenuTextSpec.BaselineOffsetEm 为 0.056，左对齐按钮为 0。请集成的 ScreenText 契约和 RendererBridge 原值传递颜色及基线偏移。设计尺寸为 1672 × 941。游戏侧尚无公共屏幕文字与输入契约可用，合并后将接入菜单层及交互。

## 2026-12-20 检查点面板布局

游戏已提供 LuoGameModule.CheckpointPanel，包含时间、是否无传送及六项标签和启用状态。原 GokzHud.EnsureCheckpointMenu 在左侧居中，锚点 (0, 0.5)，偏移 (8, 0)，背景黑色 alpha 0.58，文字 20 px，内边距左 14、上 12，按文字首选尺寸计算面板宽高。原版 MenuOption 启用编号 #E4BC54、文字 #F1F1F1，禁用为 #777777，时间 #D5D5D5。

当前先以 HudLines 提供文字回退并处理 1–6 键。屏幕元素契约可用后，请将面板映射为独立的定位文字与背景，色值按 sRGB 解码，随后去除对应的文字回退。原版布局受 Canvas 缩放和字体度量影响，实际窗口画面仍需验证。

## 2026-12-20 HUD 场景配置

游戏已支持原版 GOKZ 配置 JSON 预览导入。Screen 接线时请读取 Settings.ShowCenterPanel 与 ShowTimeType。中心面板关闭时速度移至底部，中心计时及按键隐藏。检查点面板的 CheckpointPanel.ShowTimeType 控制 PRO/NUB 前缀。当前 HudLines 回退仍为文本列表，完整定位和颜色待宿主绘制。

## 2026-12-20 切关初始化失败复现

请集成检查 Luo.Runtime/GameSession.Load 与 Apps/Player/PlayerForm。游戏工作流新增可选探针 `dotnet run --project Tests/Gameplay/Luo.Gameplay.Tests.csproj -c Release -- --probe-load-failure`，需要 LUO_NATIVE_DIR 指向 LuoNative.dll 所在目录。

实测未知关卡在 ReadLevel 阶段抛 KeyNotFoundException，旧 Context 仍在。可读取但未发布的关卡在 LuoGameModule.Initialize 抛 InvalidDataException，旧 Context 已释放。探针报告 previous level retained=False，退出码 2。主窗口目前在 OnIdle 的 ApplyPendingLevel 异常路径进入 Fail 并关闭。

请确保切换失败后仍可操作旧关卡或返回菜单，并向界面显示错误。成功切换才释放旧场景，或采用等价的可恢复流程。探针退出 0 后再验证可见窗口的错误提示、重试和返回。常规游戏回归不包含此探针。

## 2026-12-20 主菜单动画、标记与文字测量

游戏侧已提供 `HomeMenu` 的逐项高亮、展开布局、动画命中和鼠标进入，`ActivateHomeMenu` 共用现有侧栏动作。主菜单贴图含品牌、边框、方块，选中装饰随高亮变化。176 项盒体与 Jolt 回归通过。

请集成合并屏幕元素与视口输入契约。游戏侧 `MenuSpriteSpec.Tint` 为可空线性 RGBA，空值使用白色。`MenuTextSpec.Layout` 的 Default、Typographic、Midline 对应渲染布局值 0、1、2。Midline 按左对齐与垂直中线传递。绘制顺序为贴图后文字，设计尺寸 1672 × 941。

请渲染或集成提供以设计像素为单位的文字首选宽度测量。选中项宽度超过 300 时按比例缩字号，装饰位于文字末端后 8 像素。游戏侧 `HomeMenu.Texts` 和 `TrailSprites` 可接收测量函数。当前测量仅由测试替身提供，真实字体及窗口尚未验证。

宿主在主菜单暂停状态下仍需每帧交付视口、指针和导航确认边沿。鼠标离开视口传空值。切换页面时清除旧边沿，保留控制台入口。请按 16:9、4:3 和超宽窗口检查命中与画面一致。

## 2026-12-20 章节浏览器三栏与导航

游戏侧已按 LuoGameUI.Approved 的 ApprovedChapters 和 LuoApprovedMenuView 的目录导航补充 `CatalogBrowser`。渲染目录与原有目录按原 ID 前缀分组，支持跨分类搜索、50 项分页、选中预览、收藏、进入设置和启动。盒体与 Jolt 共 180 项通过。

宿主绘制时读取 `IsCatalogBrowserOpen`、`Browser.Categories`、`Browser.Visible`、`Browser.Selected` 和 `CatalogFooter`。焦点由 `Browser.FocusRegion`、`FocusIndex` 表示。调用 `MoveCatalogFocus`、`CycleCatalogFocus`、`ActivateCatalogFocus`、`SearchCatalog` 处理键盘和搜索。指针进入先调用 `Browser.Focus`，点击后调用确认。滚动使用 `Browser.SetScroll`，读取 `CategoryOffset` 与 `LevelOffset`，单位为设计像素。

原布局的分类视口为 (75, 244, 355, 514)，关卡搜索为 (463, 238, 550, 54)，关卡视口为 (463, 306, 550, 450)。分类及关卡行高 48。详情位于 (1050, 244)，原 746 × 560 预览缩放 0.75。页脚位于 (64, 847, 1548, 62)。需核对部分可见行的裁剪与文字中线。

现有侧栏可操作全部按钮。三栏绘制、搜索输入、鼠标滚轮、键盘边沿及窗口尺寸仍待宿主接线验证。

## 2026-12-20 HUD 屏幕布局与字体度量

游戏侧提供 `LuoGameModule.BuildHudScreen(context, width, height, measure)`。返回背景和文字片段，均为左上原点的物理像素坐标，颜色为线性 RGB 与直通 alpha。文字使用 Arial，测量回调须保留尾随空格并返回行进高度。将矩形分别除以视口宽高即可转换为归一化坐标，绘制时先背景后文字。中文字形需要字体回退。

源 GokzHud.EnsureUi 中心面板锚点为中心，偏移 (0,-95)，尺寸 800×220。底部速度锚点为底部中心，偏移 (0,125)，尺寸 650×140。检查点面板左侧偏移 8，背景透明度 0.58，宽度由文字测量决定。源 Unity 的动态字体行高和字距仍需窗口对照。

请集成在播放画面映射此视图，并保留其他游戏提示。接入后避免重复显示 HudLines 中的同一组 GOKZ 与检查点内容。原始 A/D 同时按下的状态需宿主持有独立按键状态，当前轴输入无法区分同时按下和松开。暂停、菜单、隐藏检查点与不同视口需复核。

### 跳跃统计显示窗口

BuildHudScreen 包含落地后的跳跃摘要和可选转向明细。原 GokzHud.OnJumpCompleted 使用 6 秒非缩放显示窗口，明细每行最多三项。源 RectTransform 位于中心下方 250 像素。报告超时后仍可在游戏统计页读取最后结果。宿主映射时请避免重复绘制对应 HudLines。

### 章节浏览布局接口

`LuoGameModule.BuildCatalogBrowserView(measure)` 在浏览器打开时返回设计像素布局，关闭时为空。测量回调接收文本和字号，返回设计像素宽度。分类和关卡行含完整 Bounds、可见 Clip、文字矩形、选择与焦点状态，关卡状态保留可选中性。分类与关卡文字字号 24，关卡状态字号 19。页脚含按钮、键帽、禁用和焦点状态，字号 22，开始项 28。

`CatalogBrowserView.HitTest(pointer, width, height)` 接收左上原点归一化坐标，使用与主菜单相同的舞台适配。命中分类、关卡或页脚后调用 Browser.Focus，确认时调用 ActivateCatalogFocus。搜索调用 SearchCatalog，滚动调用 Browser.SetScroll。绘制需按 Clip 裁剪行文字与分隔线，保留完整 Bounds 的文字位置。Preview 提供占位文字、标题、正文和角标布局。原版目录 1735 个预览引用与 851 个加载背景引用均为空。可进入时显示预览占位，其他状态按源码收起预览区。

### 图鉴关联导航

图鉴关联内容按原版行为支持单项直达、多项选择、文章历史返回及关联关卡定位。关卡浏览返回原图鉴文章时保留历史。该变更无需新增宿主契约。

### HUD 同时按键颜色

游戏侧屏幕布局可对同时按下的 A、D 使用原版红色。原脚本 FormatKeys 的 64 种组合已通过文本与颜色数量对照。当前输入轴无法提供相反方向的独立按下状态，宿主仍需交付持续按键状态。

### HUD 补充文字交接

BuildHudScreen 返回 SupplementalLines，供宿主放入现有提示区域。使用屏幕布局时只绘制该列表和布局片段，避免重复绘制完整 HudLines。中心面板内的通知由布局绘制。关闭中心面板时一般通知通过 SupplementalLines 返回，GOKZ 命令反馈隐藏。盒体与 Jolt 共 186 项通过，包含通知单次显示和文字回退测试。窗口排版仍需宿主验证。

### 章节预览占位交接

原目录的 1735 个 previewImage 和 851 个 loadingBackground 均未赋值，审计脚本与哈希见 Games/LUO/Tools/audit_catalog_previews.py 和 Content/catalog-preview-audit.json。CatalogBrowserView.Preview 提供 ShowPlaceholder、PlaceholderText、ImageBounds、PlaceholderBounds、TitleBounds、BodyClip 与 Corners。坐标均为设计像素，字号常量位于 CatalogPreviewLayout。仅 ShowPlaceholder 为真时绘制占位与八段角标。请按 BodyClip 裁剪可滚动正文。当前没有可导出的关卡预览图片。盒体与 Jolt 共 187 项通过。

### GOKZ 命令入口

游戏命令分派已支持源版的 gokz 前缀与常用直接别名。应用自身的 menu、next、restart 保留应用动作，与跑图同名的命令使用 gokz 前缀。宿主文本框将原始命令交给 GameSession.Command 即可。盒体与 Jolt 共 189 项测试通过，涵盖起点返回、计时失效、模式缩写、存读位置与回放前缀。

### GOKZ 命令反馈

命令反馈按原版中心面板显示 4 秒，中心面板关闭时不进入 SupplementalLines。一般游戏通知仍保留 3 秒。失败命令通过 command-feedback 事件报告。盒体与 Jolt 共 190 项通过，含时长、显隐和英文结果测试。

### 暂停、关卡信息与结算页

BuildSecondaryMenuView(measure) 在暂停、关卡信息和结算时返回 SecondaryMenuView，其他页面返回 null。坐标为左上原点的 1672×941 设计像素。HeadingBounds、CodeBounds、HeaderRule、ListBounds、FooterRule、FooterBounds 和 Preview 给出源版区域。行按 Bounds 定位，按 Clip 裁剪。行规则、文字、焦点短线及页脚分别读取对应字段。标题字号 46，页码 18，字符间距 61，行字号 30，预览标题 31、正文 24。正文需在 BodyClip 内换行和滚动。页脚宽度使用宿主字体测量，measure 接收文字和字号。使用菜单舞台适配及既有字体、颜色和背景资源。

指针通过 HitTestFocus(pointer, width, height) 获取区域和索引，坐标为窗口左上原点归一化值。调用 FocusSecondaryMenu 后用 ActivateSecondaryMenuFocus 执行动作。也可用 HitTest 得到动作并调用 ActivateSecondaryMenuAction。键盘用 MoveSecondaryMenuFocus，Tab 用 changeRegion，滚轮用 SetSecondaryMenuScroll。Escape 交给 GameSession.Command("pause")。禁用行可聚焦但不能执行。菜单页内“跑图工具”和“回放工具”为独立版扩展入口，原版九个暂停行和结算动作保留。菜单模态确认继续使用现有覆盖层。

原版来源为 LuoGameUI.Approved.cs 的 ApprovedPause、ApprovedTechnical、ApprovedResults，布局来自 LuoApprovedMenuView.cs 的 ShowSecondary、SetRowVisual、DisplayPreview 和 LuoApprovedMenuBuilder.cs。交付盒体与 Jolt 共 194 项通过。宿主绘制、字体度量、弹窗与实际输入仍待集成验证。

### 进入设置布局与起点弹层

BuildSecondaryMenuView 同时支持 Entry。行提供 Value、ValueBounds、PreviousBounds、NextBounds。值文字居中，行字号 30。起点行可调整时，左右箭头调用 AdjustSecondaryMenuAction，键盘左右调用 AdjustSecondaryMenuFocus。确认起点行会打开 Choice 弹层。Choice 包含 Viewport、Options、ScrollOffset 和 MaxScroll。各选项包含裁剪、文字、勾选位置与焦点状态，字号 27。弹层覆盖原页面，点击外部调用 DismissSecondaryMenuChoice。弹层开启时用 HitTestFocus、FocusSecondaryMenu、ActivateSecondaryMenuFocus 选择，滚动仍调用 SetSecondaryMenuScroll。Escape 通过 pause 命令关闭弹层并保留草稿。

进入设置的模式与受关卡强制的选项保留禁用状态。页脚返回恢复原入口，恢复默认丢弃草稿，开始以当前草稿重载关卡。预览随行焦点更新。盒体与 Jolt 共 195 项通过。宿主绘制与实际输入仍待集成验证。

### 游戏设置页

BuildSecondaryMenuView 在 Settings 返回六个 Tabs、行、预览和页脚。Tabs 的 Bounds、Underline、Active、Focused 用于绘制，标签字号 30。Tab 点击后通过 FocusSecondaryMenu 和 ActivateSecondaryMenuFocus 选择，键盘左右调用 MoveSecondaryMenuFocus。Tab 键通过 changeRegion 切换区域。行的 Value、ValueBounds、PreviousBounds、NextBounds 与 Dropdown 描述值和选项。滑块读取 Slider、TrackBounds，绘制数值右对齐。HitTestSlider 返回动作和归一化值，拖动时按初始 TrackBounds 计算并持续调用 SetSecondaryMenuSlider。键盘左右调用 AdjustSecondaryMenuFocus，每次调整 0.02。选项弹层沿用 Choice，外部点击调用 DismissSecondaryMenuChoice，Escape 交给 pause 命令。HighContrast、ReducedMotion 反映设置草稿。

已接入现有 MSAA、音量、字幕、灵敏度、运动模式、快捷键入口、导入、语言、HUD 与辅助功能。应用沿用原保存与失败恢复流程。显示页当前明确显示宿主接口不可用。图形页当前仅有可用的 MSAA。原版其他图形设置仍待核对能力和接线。

### 显示设置宿主请求

请集成提供可选的显示能力查询和预览接口。需返回实际窗口模式、可用分辨率、各分辨率的有理数刷新率、帧率限制及 VSync。原版模式包含独占全屏、无边框、最大化窗口和窗口化，帧率选项见 LuoLegacySettingsPanel.FrameRateChoices。预览应返回实际生效值与错误，支持确认或恢复之前的窗口状态。原版显示模式确认窗口为 15 秒。超时、取消、退出预览或设备拒绝时应恢复，宿主负责窗口线程和设备生命周期，游戏负责设置草稿与确认界面。确认前不得写入持久设置。请给出能力不支持时的明确结果。

图形页原版还包括画质、渲染比例、相机抗锯齿、各向异性过滤、阴影、环境光遮蔽、泛光和升频。请按现有渲染能力确认可暴露项、实际映射与限制。游戏侧收到契约后接入并补充测试。盒体与 Jolt 共 197 项通过，窗口输入与画面仍待集成验证。


### 图鉴与记录页宿主接线

BuildSecondaryMenuView 同时支持 Atlas 和 Records。Atlas 的 Search 提供 Value、Placeholder、Focused 及 Bounds、TextBounds、RuleBounds。以窗口左上归一化坐标命中 Search 后保持文本焦点，文字变化调用 SearchLibraryMenu。记录页没有搜索框。ListViewport 返回当前列表裁剪区域。

Tabs、Rows、Footer、Choice 使用既有 HitTestFocus、FocusSecondaryMenu 和 ActivateSecondaryMenuFocus。行点击先设置焦点，再激活动作。页签切换通过激活处理。滚动调用 SetSecondaryMenuScroll，键盘方向和 Tab 调用 MoveSecondaryMenuFocus。分类、章节、状态与关联选择使用 Choice，点击外部调用 DismissSecondaryMenuChoice。Escape 交给 pause 命令。搜索输入必须保留宿主的编辑光标和组合输入状态。

图鉴条目激活后固定全文，已解锁文章记录阅读。收藏与记录共享状态。关联文章支持返回历史，关联关卡和记录关卡进入目录后返回原页。真实字体、预览画面、输入法与窗口绘制仍需宿主验证。盒体与 Jolt 共 200 项通过。


### 原始键盘持续状态

请集成在 InputState 添加可空 IReadOnlySet<string> Held。空集合表示当前无键按下，null 表示宿主不提供此能力。键名沿用 Pressed 的 Keys.ToString 格式。每固定步提供独立快照，失焦、暂停输入或输入框激活时清空。Pressed 保留按下边沿，持续状态供 HUD 同时按键、涂鸦长按和运动重绑定使用。

游戏内可配置暂停键。游玩时请把 Escape 和其他键的按下边沿交给游戏处理，菜单及文本输入状态保留宿主的取消处理。当前宿主直接拦截 Escape，需与游戏侧映射一起切换。宿主完成契约后，请在协调日志通知游戏工作流接入。现有默认轴映射可作为无能力宿主的回退。


### 运动键映射准备

PlayerControlBindings 已提供键位校验、默认别名、冲突检测及 Resolve(input, held, controls)。未映射的轴和动作保留宿主原值，held 为空引用时直接回退。UnityPlayerControlOverrides 按原版 FirstRoom 的绑定 GUID 预览简单键盘覆盖，冲突时整体保留原值。Walk 使用宿主现有 Shift 行走输入，原版导入不猜测该项。

游戏侧接线已形成 ProposedPlayerControls.patch，需宿主补齐 Held 和 Escape 分派后合并。具体契约与验证见本页末尾。

### 斜坡扫掠接触面

Jolt 的盒体扫掠使用分离轴时，40 度坡面可能返回低于 0.7 的上向分量。游戏侧在非初始接触时用短 Raycast 核对同一刚体的表面，确认表面支持当前轴对齐 hull 后采用面法线。边缘与无法确认的接触保留扫掠法线。此兼容处理增加斜向接触的射线查询。请集成评估原生扫掠法线的约定与性能，若原生层统一提供可靠面信息，请通知游戏工作流复核该处理。

回归覆盖 20/40 度坡上下行、0/37/90/160 度朝向、45.5/45.6 度可行走边界，以及盒体和 Jolt 的缝隙、狭窄通道、17/19 HU 台阶。40 度上坡未修正时 tick 120 的水平速度为 13.96 HU/s，修正后为 250 HU/s。盒体与 Jolt 共 211 项通过。三角网格边界、动态刚体和真实关卡画面仍需验收。

### Test1 诊断场景数据

F12 原构建启用了独立 Test1，游戏目录未引用。游戏侧按独立诊断场景准备了 Games/LUO/Diagnostics/Test1/scene.json 和 7 个本地资源，包含世界变换、正交相机、灯光、三个平面材质、原文文本及视频设置。导出器和资源哈希核对通过，原版数据可通过 --check 重现。当前尚未注册为可启动项目。

请集成核定 F12 的发布入口。若作为独立诊断启动，请按渲染合并清单接入正交相机、表面效果、视频背景和视频时钟，并核对直接音轨输出。游戏侧负责场景模块与项目文件，文本布局和实际画面仍需与参考图验证。原版动态 Renderer 特性切换的影响尚待核实。

### Test1 启动模块与平面 UV 交接

游戏侧准备了 [ProposedTest1Game.patch](../Tests/Gameplay/BridgeParity/ProposedTest1Game.patch)，含独立 Test1.luoproject、模块、探针和捕获工具。请集成先审查并合并渲染工作流的 ProposedIntegration.patch 与 ProposedVideoSurfaceIntegration.patch。游戏侧随后执行 git apply --check 并应用游戏补丁。默认 LUO 项目目录保持不变。

隔离副本按上述顺序应用补丁，Test1 探针、211 项盒体与 Jolt 测试、宿主加载和隐藏窗口渲染检查通过。原视频配置为 CameraFarPlane、FitHorizontally、UnscaledGameTime、Direct，视频与音频分别使用原生解码。音轨解码得到 480256 帧、2 声道、48000 Hz。实际声画同步仍待验证。

请渲染工作流核查 MeshGeometry.Plane 的 U 方向。仅在隔离副本翻转 U，960×540 静态 sRGB MAE 从 0.024472 降至 0.002652。图像、哈希和命令见 [Test1 静态证据](../Tests/Gameplay/BridgeParity/Test1Evidence/README.md)。静态模式关闭视频画面以匹配编辑器参考。透明材质、动态 Renderer 特性、可见文本排版和运行时画面仍待验收。

### 2026-12-20 运动键与持续输入补丁

[ProposedPlayerControls.patch](../Tests/Gameplay/BridgeParity/ProposedPlayerControls.patch)包含游戏侧设置、菜单、导入、输入解析、暂停和涂鸦接线。生产源码尚未应用。应用前需由集成提供 InputState.Held，类型为可空 IReadOnlySet<string>。键名与 Pressed 一致，空集合表示无键，null 表示宿主不支持。每固定步提供独立快照，失焦和文本输入时清空，Pressed 保留一次性边沿。

游玩期间宿主需将 Escape 的按下边沿交给游戏，避免直接拦截。游戏以绑定的 Pause 键打开暂停，打开时不执行该步运动。菜单期间保留 Escape 取消与恢复。现有宿主暂停时跳过 FixedUpdate，重绑定暂停键恢复尚未覆盖，需集成评估菜单分派。文本框与控制台仍由宿主处理。

设置页提供 8 个快捷动作和 8 个运动动作，草稿应用后保存。双向检查全部有效键和默认别名。Unity 覆盖按 GUID 与动作名验证，跨组换键可一次采用，冲突保留两组原值。Walk 使用现有行走输入，Unity 导入不猜测该项。无 Held 时运动保留宿主原轴，涂鸦仍可单击和使用命令长按。HUD 保留原版固定动作字母，暂停提示显示当前绑定。

隔离副本仅补充 Held 契约，git apply --check 和实际应用通过。盒体与 Jolt 共 216 项通过，含菜单草稿持久化、跨组冲突与交换、重绑定暂停边沿、运动旧键失效、涂鸦长按和释放。宿主真实键盘、焦点与窗口输入仍待集成验证。

### 2026-12-20 显示设置契约与游戏接线

[ProposedDisplayContract.patch](../Tests/Gameplay/BridgeParity/ProposedDisplayContract.patch)提供可选的 GameContext.Display 和 IDisplayControl，供集成审查。[ProposedDisplayGame.patch](../Tests/Gameplay/BridgeParity/ProposedDisplayGame.patch)提供显示页、草稿、预览和持久化。生产源码尚未应用。游戏补丁以 ProposedPlayerControls.patch 为基线。建议依次检查并应用按键补丁、显示契约补丁、显示游戏补丁。

宿主在窗口与模拟线程提供同一控制对象，跨关卡保留窗口实际状态。Current 返回实际生效值，Capabilities 返回支持的窗口模式、带分子分母的刷新率与分辨率、垂直同步和帧率限制能力。帧率 -1 表示不限。TryApply 成功后通过 Current 报告实际值，失败时保持原状态并返回错误。窗口模式和设备资源生命周期由宿主管理。只列举可支持的模式，独占全屏由宿主按实际能力决定。

游戏将窗口模式、尺寸或刷新率变更预览 15 秒。确认后保存，取消、超时、离开或退出时恢复原值。恢复失败保留确认页供重试并写日志。垂直同步和帧率限制单独变更时直接应用。保存失败尝试恢复宿主原值。无接口时显示不可用，其他设置仍可保存。

隔离副本按上述顺序应用，另补充 Held 契约后盒体与 Jolt 共 220 项通过。测试使用模拟宿主，覆盖有理数刷新率、能力过滤、菜单选择、确认、超时、失败重试、保存失败、启动恢复与退出清理。请集成验证真实窗口切换、设备重建、分辨率枚举、帧率限制、VSync 和失焦行为。阶段 D、E 尚未签收。

### 2026-12-20 计时重置行为修正

先前关于 ResetRun 保留 saveLocation 的记录有误。原版 GokzRuntime.cs 的 ResetRun 将 saveLocation 设为 default。独立版已恢复重置时清空位置，盒体与 Jolt 覆盖旧位置无法加载。源文件 SHA256 为 A53964732CC4A6966A557C78FA9C1772F956023BBE7BAA9C7C2A2795DE4607B0。原版运行时事件顺序仍待采样。

### 2026-12-20 跑图时钟源码对照

[compare_runclock.py](../Tests/Gameplay/compare_runclock.py)从只读 GokzRuntime.cs 和 GokzZone.cs 提取方法与类型，在最小 Unity 适配器中执行。候选适配器调用实际 RunClock，并模拟游戏侧检查点元数据。原版 StartRun 将负课程归零，区域进入与存档恢复直接写入课程，ResetRun 保留课程并清空位置。独立版已按这些边界调整，计时按原版 float 累加。

运行 `python -B Tests/Gameplay/compare_runclock.py --unity-root D:\Unity\LUO`。43,397 次受控状态转换通过，其中包括 12,000 次 0.6/128 秒的累加。游戏回归共 219 项通过，含盒体与 Jolt 的负课程区域和重置。源文件 SHA256 分别为 A53964732CC4A6966A557C78FA9C1772F956023BBE7BAA9C7C2A2795DE4607B0 和 D0DDA1BDBD8C84B5F016D582DEABBD258135A2FA1DE643E6A4AA70003ADDCAA7。适配器提供固定的地面与梯子输入，延迟协程、真实碰撞、Unity 帧调度和场景触发顺序仍待运行采样。

### 2026-12-20 跑图成绩课程边界

GokzRuntime.HandleZone 直接写入区域课程，FinishRun 将其传给成绩。GokzPlayerFeatures.OnRunFinished 按课程原值保存。独立版原先拒绝负课程，结束区域使用负值时会抛错。RunRecordBook 已保留带符号课程，并验证结算与重载。原项目保存的测试关卡未发现 GokzZone 引用，此项使用人工区域验证。盒体与 Jolt 共 222 项通过，十份建议补丁隔离合并后共 231 项通过。

### 2026-12-20 Test1 未缩放时钟补丁

原场景的 timeUpdateMode 为 2，UnityCsReference 定义为 UnscaledGameTime，依据 Time.unscaledTime 更新。原建议模块按宿主 dt 累加，宿主长帧上限会丢失经过时间。[补充补丁](../Tests/Gameplay/BridgeParity/ProposedTest1UnscaledClock.patch)在 [渲染合并清单](Rendering-Merge-Checklist.md)七份补丁后应用。游戏以 Stopwatch 近似未缩放时间，加载音频后建立起点，支持注入测试时钟。视频在游戏暂停时继续，表面效果按游戏 dt 冻结。

隔离应用十一份建议补丁后，游戏测试 231 项、Test1 探针通过，隐藏采图程序编译通过。探针覆盖加载耗时、长帧、暂停、时钟倒退与非有限值。生产补丁尚未应用。音频仍独立循环，音轨与视频时长约差 5.333 毫秒，设备延迟、失焦和首帧调度仍待验证。参考 [Unity 未缩放时间](https://docs.unity3d.com/ScriptReference/Video.VideoTimeUpdateMode.UnscaledGameTime.html)。

### 2026-12-20 滑动碰撞法线

原版 `GokzKzTimerMovement.TrySlideMove` 在第 683 行先归一化命中法线，并在法线与重力反方向点积绝对值小于 0.0001 时压平法线。独立版原先使用 1.1920929e-7，现按原版阈值处理。零长、非有限法线归零，避免数值扩散。

脚本化半程碰撞从速度 (5,0,1) 世界单位/秒开始。法线竖直分量绝对值为 0.00005 时，修正前出现约 0.00025 世界单位/秒的竖直速度，修正后为 0。0.0002 时保留斜率。测试覆盖正反重力、零长与未归一化法线。源文件 SHA256 为 84DFECEE5EFD5FDF554DB893E3E3009F120ABC1095DB24724A04A6D99B61994E。盒体与 Jolt 共 223 项通过，十一份建议补丁隔离合并后 233 项通过。实际三角网格接触和原版场景时序仍待采样。

### 2026-12-20 台阶路径与坡面接触

原版 `GokzKzTimerMovement.TryStepMove` 使用 18 HU 加 0.03125 HU 的上下探测，抬升距离扣除 0.001 世界单位的碰撞余量。外层移动仅在台阶水平位移平方超过普通滑动结果加余量平方时选用台阶。独立版已按此处理。抬升被挡时使用剩余空间。

Jolt 在一处 40 度坡面边缘的下扫返回分离轴法线，导致台阶被拒绝。独立版对不可行走的下扫法线补做竖直射线，要求同一刚体、法线点积至少 0.95，且接触面支持角色包围盒，距离误差不超过 0.004 世界单位。未满足时保留普通路径。该确认属于原生物理适配。

脚本测试覆盖正反重力、位移平方增益阈值、同刚体与接触面拒绝条件。Jolt 在 40 度坡面第 109 tick 原先从约 250 降到 147 HU/秒的异常已消除。盒体与 Jolt 共 226 项通过，十一份建议补丁隔离合并后 235 项通过。源文件 SHA256 为 84DFECEE5EFD5FDF554DB893E3E3009F120ABC1095DB24724A04A6D99B61994E。复杂网格与传送门边缘仍待场景采样。

### 2026-12-20 继续检查点的时钟边界

原版 `LuoCheckpointAnchor.OnTriggerEnter` 写入关卡和检查点标识，`LuoProgressDocument` 没有检查点时间或跳跃数字段。`LuoGameServices.RegisterLevel` 在恢复检查点前启动 GOKZ 时钟。独立版原先恢复了额外的会话时间与跳跃数，现已从新会话零值开始。旧字段继续可读，新保存写零。结果页移除原版未显示的重复检查点计数和跳跃数。

盒体与 Jolt 共 226 项通过。回归构造旧存档中的 123 秒和 42 次跳跃，确认继续后时钟为零。十一份建议补丁已调整上下文并在隔离副本通过 235 项测试。源文件 SHA256 分别为 E8918D1D175B73F503A0805AF0E8B02EF599966C6A56C97499425295AFED7857、69EA1ED1664B84F561BCAA99E5F2B20E29B2369E71AEBFF7F080FD891D6BD671 和 5A1C9B9BF2DA70CE4BB6C6755302CD1E86572252398C7148F2140E8DD45DB379。Unity 场景加载与恢复事件顺序仍待运行采样。

### 2026-12-20 滚轮跳跃与宿主输入

原版 SurfCharacter.UpdateMoveData 在 jumpEnabled 时将 IsWheelUp 排队为跳跃请求，ApplyGokzInputForTick 消费一次。当前分支没有读取 middleWheelJump 旧偏好。独立 SourcePlayer 已接收 `InputState.Pressed` 中大小写为 `WheelUp` 的一次性边沿。它与重绑定的跳跃键独立，水域和梯子沿用同一请求。

请集成审查 [宿主建议补丁](../Tests/Gameplay/BridgeParity/ProposedWheelInput.patch)。游玩捕获期间滚轮向上加入下一固定步的 Pressed，随后清除。菜单、暂停和失焦期间不产生边沿。当前建议针对 PlayerForm 的 SHA256 81D577D1E6D95586A068D75BAC7D9BA270C660DE0AF6F68D0F9A86F23A8503EE。宿主若已调整输入，请将该行为接入现行队列。生产宿主尚未合并。

盒体与 Jolt 共 230 项通过，覆盖三种运动模式、单次跳跃、同帧蹲键、水域与梯子。十一份其他建议补丁隔离合并后 239 项通过。宿主补丁隔离应用及 Release 编译通过。原版 SurfCharacter.cs SHA256 为 461869AE622711C747D5FCF164803E11DEDF0E601562E90FC7EEED79C77FCB4E。真实窗口滚轮、输入焦点和原版帧到固定步调度仍待验证。

### 2026-12-20 下一关与目录位置

原版 `LuoGameCatalog.GetNextPlayable` 先定位当前关，再向后寻找可进入项。`LuoGameServices.GoToNextLevel` 在没有下一关时返回主菜单。独立版已保留当前关在完整目录中的位置，并在无后续可进入关卡时请求主菜单。实验场不在目录中，下一关同样返回主菜单。

受控测试将当前关和后续关设为不可进入，验证跳过与回菜单。盒体与 Jolt 共 231 项通过，十一份建议补丁隔离合并后 240 项通过。实际三关连续流程仍通过。

### 2026-12-20 旧完成标识与前置条件

原版 `LuoProgressStore.IsContentComplete` 同时检查稳定标识和 `legacy:` 加稳定标识的完成状态。独立版导入已识别目录内的旧完成标识，保留其独立记录与统计，目录前置条件和父级完成判断使用同一规则。未识别的旧标识仍计入未知项，原记录不被覆盖。直接关卡记录与旧记录同时存在时，预览只计算一次新增完成。

盒体与 Jolt 共 232 项通过，十一份建议补丁隔离合并后 241 项通过，Test1 探针通过且采图程序编译通过。测试使用受控旧存档和临时前置条件，覆盖重复导入与不同记录的统计隔离。原版 `LuoProgressAndSettings.cs` SHA256 为 69EA1ED1664B84F561BCAA99E5F2B20E29B2369E71AEBFF7F080FD891D6BD671。真实历史用户存档兼容性仍需样本验证。

### 2026-12-20 输入补丁隔离检查

新增 [输入合并检查](../Tests/Gameplay/BridgeParity/CheckInputIntegration.py)。从项目根目录执行 `python -B Tests/Gameplay/BridgeParity/CheckInputIntegration.py --native`，会在系统临时目录复制源码，依次应用持续按键契约、控制重绑定、滚轮补丁，运行游戏与 Jolt 测试并构建宿主。原文件不写入。省略 `--native` 可运行盒体测试。

本机原始 `git apply --check` 对 `ProposedHeldInput.patch` 的换行格式报上下文不匹配。对三份补丁使用 `git apply --ignore-space-change --check` 后均可应用。隔离结果为 237 项通过，宿主 Release 构建通过。真实窗口按键、焦点与滚轮仍待验收。

请渲染与集成核查 [合并准备脚本](../Tests/Rendering/CombinedParity/Prepare.py) 的补丁应用方式。当前脚本直接使用 `git apply`，本机对持续按键补丁的原始检查失败。可按上述选项检查与应用，或统一补丁和源文件的换行格式后重新验证。生产合并前仍需核对实际源文件。

### 2026-12-20 重绑定暂停键的恢复路径

候选控制重绑定在游玩时能收到暂停键。宿主在暂停期间停止固定步并清除按下边沿，因而自定义暂停键无法再次恢复。新增 [暂停输入建议补丁](../Tests/Gameplay/BridgeParity/ProposedPausedInput.patch)，请集成在持续按键、控制重绑定、滚轮及显示补丁之后审查。

补丁给 `IGameModule` 增加默认空处理的 `PausedInput`，由 `GameSession` 在暂停且未退出时转发，窗口在暂停帧提交一次按下边沿。LUO 仅在暂停页响应当前绑定，恢复帧的时间增量归零。菜单返回仍沿用现有 Escape 路径。按住和无关按键不会触发恢复。

[输入合并检查](../Tests/Gameplay/BridgeParity/CheckInputIntegration.py)已纳入该补丁。隔离运行 238 项通过，宿主 Release 构建通过。测试包含真实 `GameSession` 的自定义暂停与恢复。另将十四份建议补丁隔离合并，242 项游戏测试、Test1 探针、采图和宿主构建均通过。真实窗口键盘焦点与恢复仍待验收。生产尚未应用这些建议补丁。

### 2026-12-20 关卡加载失败恢复

原宿主在读取关卡后释放旧场景，再初始化新场景。新模块初始化抛错时，旧上下文已不可用，窗口进入失败退出路径。新增 [加载恢复建议补丁](../Tests/Gameplay/BridgeParity/ProposedLoadRecovery.patch)，请集成在暂停输入补丁之后审查。

候选先创建新物理、音频和模块并初始化，成功后释放旧场景。初始化期间的切关和退出请求暂存，失败时丢弃并清理新资源。旧场景保留时报告一次错误，宿主显示错误后继续。初始场景失败仍由启动流程报错。模块初始化期间已写入的外部存档或其他副作用无法由宿主通用回滚，需模块自行保证。

运行 `python -B Tests/Gameplay/BridgeParity/CheckInputIntegration.py --native --load-recovery` 可在临时副本检查。受控模块覆盖缺失关卡、初始化抛错、失败期间请求退出与切关、旧场景继续运行及后续成功切换。输入与加载恢复补丁隔离验证 239 项通过，宿主 Release 构建通过。与十四份其他建议补丁隔离合并后 243 项、Test1 探针与宿主构建通过。真实窗口错误提示及复杂模块外部副作用仍待验证。生产宿主尚未合并。

### 2026-12-20 完整组合顺序补充

已按渲染工作流当前 `Prepare.py` 的十七份顺序，再追加 [加载恢复补丁](../Tests/Gameplay/BridgeParity/ProposedLoadRecovery.patch)进行隔离复测。243 项游戏测试、Test1 探针、采图与宿主构建通过。该复测未执行根 GPU 全量验收。

渲染工作流已将加载恢复补丁列为第十八份。最近新增的输入检查参数与恢复补丁会改变组合证据的源码输入集合，旧证据继续对应其原始快照。请集成按更新后的顺序审查并合并。

### 2026-12-20 十八份补丁的根验收

[隔离根验收证据](../Tests/Gameplay/Evidence/LoadRecovery-2026-12-20-r02/manifest.json)记录当前十八份建议补丁、1591 个输入文件哈希和[完整日志](../Tests/Gameplay/Evidence/LoadRecovery-2026-12-20-r02/root-build.log)。在具备 Visual Studio C++ 工具链权限的环境中，`Build.ps1 -RunGpuTests -RequireGame -RequireRenderer` 返回 0，243 项游戏测试通过，GPU CTest 1/1 通过。物理、运行时、音频、托管渲染与场景检查结果见日志。

复现使用 [组合根验收脚本](../Tests/Gameplay/Evidence/CheckCombinedRecovery.py)。运行 `python -B Tests/Gameplay/Evidence/CheckCombinedRecovery.py --evidence <新目录>` 会复制源码、应用建议补丁并构建。使用 `--verify-evidence <证据目录> --check-inputs` 校验记录与当前来源。脚本不会修改生产源码。源码变更后需重新生成证据。

生产文件仍未合并，真实窗口操作、音频设备输出和声画同步仍待集成验收。隔离根构建通过不构成阶段 E 或 F 签收。

## G-CAMERA-POSE-20261220-01 · 第一关窗口探针交接

游戏侧正在映射原 PlayerAiming.realRotation 的序列化初值 (0°, 90°, 0°)。原脚本每次 Update 用该视角设置身体和相机。第一关独立版首次进入后前向将为世界 +X。窗口探针请以相机前向或 X 位移验证前进，重开仍核对出生位置。当前探针由集成维护，游戏侧不修改。原版首帧仍需运行采样。完成后见游戏批次日志。

## G-RESTART-VIEW-20261220-01 · 核查更正

已撤回“重开保留当前视角”的判断。GokzPlayerFeatures 的 Teleported 回调在该预制件启用，会写入起点旋转。首次进入与跑图重开需要分别核对实际移动 Transform。正在只读审计 Player 外层与嵌套 FPS 根的偏移。请集成暂缓据旧结论调整探针。

## G-PLAYER-SPAWN-HIERARCHY-20261220-01 · 层级交接

[静态审计](../Tests/Gameplay/Evidence/FirstLevelSpawnHierarchy-2026-12-20-r01/report.json)发现 LZM 位于嵌套 Transform，外层 Player 根和移动根位置不同。先保留当前窗口探针，后续按游戏侧交还的映射更新。跑图重开使用移动根初始旋转时，GokzPlayerFeatures 的 Teleported 回调会同步视角。Unity 首帧仍待采样。

## G-SPAWN-MAP-20261220-01 · 游戏侧已交还

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelSpawnMapping-2026-12-20-r01/manifest.json)记录 1,840 项来源、7 项回归和 4 项隐藏画面检查，268 项测试通过，构建零警告零错误，验证结束时来源无漂移。

首关场景根坐标仍保存在 LevelData。游戏进入时组合根变换与 LZM 嵌套局部变换，移动根为 (-22.27761, 0.786, 7.17311) 米。首次进入应用 PlayerAiming 的 +X 视角，跑图重开使用组合后的起始旋转，整关重载重新应用初始视角。原 Unity 首帧与事件顺序仍待运行核对。

集成已在 [窗口出生批次](../Out/FirstSpawnIntegration-ca774110c9f64e3a8cbe4672b4d5356b/batch.json)验证场景根、移动根与重载。渲染侧 r04 已使用实际出生机位。旧 r13 发布和旧截图保留为历史。

## G-LEVEL-LIFECYCLE-20261220-01 · 恢复场景初始化边界

[只读审计](../Tests/Gameplay/Evidence/FirstLevelLifecycle-2026-12-20-r01/report.json)核对恢复场景及两份玩家预制件的直接序列化组件。三处均未发现 LuoLevelRuntime、LuoSpawnPoint 或 LuoCheckpointAnchor。场景只有一个预制件实例，对应 Player。原目录未包含该场景路径或 GUID。

原框架加载代码要求 LuoLevelRuntime，RestoreStart 需要匹配的检查点或起点标记。独立引擎按 D17 显式接入该场景并映射玩家位置。未检查的嵌套预制件和动态创建对象仍待核对，原 Unity 运行时未启动。首关原版首次运行和事件顺序保持待验证。

## G-LEVEL-MATERIAL-SCALARS-20261220-01 · 游戏侧已交还

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelMaterialScalars-2026-12-20-r01/manifest.json)记录六个静态几何表面的基础色、金属度与光滑度采样。导出按场景哈希和物体变换校验。首关导出不再扫描全项目材质，未解析贴图继续标记为待处理。

1,845 项生产来源冻结核对无变化，268 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。实际导出画面与隔离试验逐像素一致。固定机位 RGB 平均绝对误差由 13.43 / 11.94 / 9.03 降至 10.40 / 9.23 / 6.54。超过 8 的差异像素仍有 47,593 个。

首轮回归的汇总因缺少来源清单停止，首轮画面核对误计入其他工作流测试文件。修正后复验通过，记录见 [尝试记录](../Tests/Gameplay/Evidence/FirstLevelMaterialScalars-2026-12-20-r01/attempts.json)。静态表面的纹理和着色器求值仍待验证。请渲染侧继续核对这些表面的画面差异。集成侧可使用最新游戏来源重新冻结发布。

## G-HUD-KEY-OVERLAP-20261220-01 · 按键显示验证完成

[HUD 证据](../Tests/Gameplay/Evidence/FirstLevelHudKeys-2026-12-20-r01/manifest.json)核对原版四个独立方向动作。游戏侧从 Held 快照和当前绑定读取各方向，保留无快照宿主的轴输入回退。左右同时按下时 A、D 按原版标红，前后同时按下时也保留各自状态。

269 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。1,845 项冻结来源复核无变化。隐藏 GPU 回读的按键区域出现 206 个红色像素，松开后为 0。重绑定和轴输入回退有自动测试。实际物理键盘与原 Unity 画面仍待独立验证。


## G-SETTINGS-TEMPORAL-20261220-01 · 2026-12-20 23:15 · 游戏侧已交还

升频设置现支持线性、FSR1 和引擎 Temporal。旧存档 0/1 保持原语义，值 2 保存并在重启后恢复，非法值回退 FSR1。Temporal 与相机 TAA 独立保存。菜单使用引擎 Temporal 名称，避免与 Unity STP 混淆。

[冻结证据](../Tests/Gameplay/Evidence/TemporalUpscalingSettings-2026-12-20-r01/manifest.json)记录 1,845 项来源无漂移、270 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。隐藏 GPU 回读以 50% 渲染比例验证线性与 Temporal 路径，稳定帧有 14,324 个像素与线性相差超过 8，首帧与稳定帧有 2,336 个。首次探针误留在暂停页，已记录并用菜单继续动作修正。真实窗口操作与设备性能仍由集成侧验收。

集成侧请使用最新来源验证设置页选择、应用、取消与重启恢复。渲染侧无需修改 ABI。各侧继续按 F0–F4 和 D28 维护证据，首版仍未签收。


## G-HUD-DUCK-20261220-01 · 2026-12-20 23:23 · 游戏侧验证完成

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelHudDuck-2026-12-20-r01/manifest.json)记录原版 GokzHud.FormatKeys 的 crouching、wishJump 和 jumpHeld 读取点，以及 GokzKzTimerMovement.PrepareDuckInput 的有效蹲输入写回。游戏侧 HUD 在 128Hz 移动步后读取现有有效蹲状态，并显示 WheelUp 单次跳跃请求。自由视角沿用原始蹲输入。运动计算、速度单位和事件顺序未改。

270 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。1,846 项冻结来源的回归前后核对通过。隐藏 GPU 回读记录地面、同时蹲跳、有效蹲与滚轮跳跃。模拟输入的界面测试通过，原 Unity 帧顺序和物理输入仍待验证。

集成侧发布请包含本批游戏来源。游戏侧生产文件已交还，当前只维护文档和证据。


## G-SCREENSHOT-20261220-01 · 2026-12-20 · 游戏侧验证完成

Player 中的 ScreenshotCompanion 配置 F1、主相机全画面、JPG 和日期文件名。游戏侧将 F1 接到现有游戏帧回读队列，保存真实 JPEG 到用户本地 LuoEngine/Screenshots/LUO。重复时间戳使用递增后缀，保存失败会显示提示。暂停菜单内也可触发。截图只包含游戏帧。

[冻结证据](../Tests/Gameplay/Evidence/GameScreenshot-2026-12-20-r01/manifest.json)记录 273 项游戏测试、8 项 Python 测试、零警告零错误构建和 1,848 项来源前后核对。隐藏 GPU 第一关回读包含 HUD，JPEG 解码、方向和重名保存均已验证。探针首次未包含 HUD，第二次采样落在 HUD 字形，第三次修正采样并通过。失败记录保留在证据目录。

当前只实现原预制件选用的全画面 JPG 路径，其他截图模式和编辑器配置界面未迁移。物理 F1 与原 Unity 帧时序仍待验证。r14 不包含本批生产变更。集成侧请在下一次冻结时纳入本批并验证私有窗口 F1。共享 ABI 未改，游戏侧已交还生产文件。


## G-LANGUAGE-WINDOW-20261220-01 · D28 复盘与停止

[独立窗口诊断](../Tests/Gameplay/Evidence/LanguageWindow-2026-12-20-r01/manifest.json)记录草稿预览、取消、应用和重启恢复的观察结果，构建及 1,848 项来源前后核对通过。执行时未先读取最新 D28 停止记录，已越过原语言验收的两次失败阈值。此结果仅用于诊断，F4 语言验收保持待验证。停止该项复验，不继续更换探针重试。

此前 G-SCREENSHOT 的完成表述需按 [D28 停止记录](COORDINATION.md)理解。r03 仅为诊断，截图尚未签收。停止截图验收复试。后续工作仅处理渲染侧交还的普通静态场景表面。


## G-FIRST-LEVEL-STATIC-SURFACES-20261220-01 · 交还

六个 GLTF 普通静态表面已绑定 r05 转换图，六张去重 PNG 位于 Content/FirstLevelSurfaces。三个 URP Lit 表面保留既有配置。export_first_level.py、FirstLevel.json、first-level-export.json、贴图清单与标量测试已更新。导出器检查场景、变换、标量和贴图哈希。

[诊断证据](../Tests/Gameplay/Evidence/FirstLevelStaticSurfaces-2026-12-20-r01/manifest.json)记录 10 项 Python 测试、273 项游戏测试、零警告构建和 GPU 回读。1,855 项冻结来源离线核对退出 0。既有回读与 r05 转换参考帧 RGB 最大差 0。r05 与 Unity 的显著差异仍为 15,810 像素。

r01 来源清单覆盖预检失败，r02 后处理解码器路径错误退出。按 D28 已停止本批重跑，离线结果仅供诊断。F5 维持未签收。生产文件已交还，回滚点见 [备份](../Out/GameplayStaticSurfaceRollback-20261220-01/manifest.json)。集成侧可据当前来源整理阶段预览，须保留本批验证限制。原项目完整运行画面仍待验证。

## G-PLAYER-COLLISION-LAYERS-20261221-01 · 无新增接口请求

玩家碰撞层已通过现有 LayerTagSettings 与物理查询掩码接入。集成侧可使用 [回归证据](../Tests/Gameplay/Evidence/PlayerCollisionLayers-2026-12-21-r01/manifest.json)和 [冻结来源](../Out/GameplayPlayerCollisionLayers-20261221-r01-stage.sources.json)核对后续预览。共享 ABI 无变更。

## I-MENU-INPUT-ISOLATION-20261221-01 · 宿主输入

菜单与游戏切换时的按键隔离已写入 PlayerForm。两轮验证分别在来源预检与探针构建阶段失败，按 D28 停止。[失败与来源清单](../Tests/WindowInputProbe/Evidence/MenuInputIsolation-2026-12-21-r01/manifest.json)记录具体路径。构造事件与私有窗口场景尚未运行，不能签收 F6。

## G-DEFAULT-AA-20261221-01 · 集成交接

[默认抗锯齿改动](../Tests/Gameplay/Evidence/DefaultAntialiasing-2026-12-21-r01/manifest.json)在编辑阶段两次失败，已按 D28 停止。生产改动尚未构建，新增测试方法尚未登记。r17 仍是已验证预览来源。当前工作树的新默认值不能签收。渲染侧已提供的固定机位证据不覆盖本批。

## G-MOVEMENT-CONTROLS-20261221-01 · 集成交接

角色跳跃和蹲伏开关已接入，10 项盒体断言通过。见[来源及日志清单](../Tests/Gameplay/Evidence/MovementControls-2026-12-21-r01/manifest.json)。原生碰撞、窗口、原 Unity 运行与场景动作分发仍待处理。r17 不包含本批。默认抗锯齿改动所在程序集随本批编译，抗锯齿专用验证仍按 D28 停止。后续预览需记录此边界。

## G-PLAYER-CONTROL-ACTIONS-20261221-01 · 集成交接

角色控制动作已接入场景触发和交互，10 项盒体断言通过。[证据清单](../Tests/Gameplay/Evidence/PlayerControlActions-2026-12-21-r01/manifest.json)记录冻结来源。r17 未包含本批。原场景动作导出、原生碰撞和窗口仍待验证。公共 ABI 无变更。

## G-PLAYER-CONTROL-SCENE-REF-20261221-01 · 集成交接

[场景引用审计](../Tests/Gameplay/Evidence/PlayerControlSceneReferences-2026-12-21-r01/results.json)在首关、Player 预制件和 Test_A/B/C 中均未发现直接 PlayerAction 脚本引用。嵌套与运行时情况未验证。此前控制动作测试只覆盖合成场景。无生产文件变更，公共接口保持不变。

## G-F5-R18-AA-INTERPRETATION-20261221-01 · 游戏侧核对

[r18 与 Unity 离线比较](../Out/UnityParityR18-20261221-r01/comparison.json)中 B/C 的误差较 r17 降低，旧宿主基线仍失败。原高质量管线资产 m_MSAA=1，Unity 固定参考也记录 MSAA 1。目录中 Test_A 显式强制 2×，B/C 未强制。当前游戏设置按此区分处理。原版固定参考使用 FXAA，场景后处理配置保留。

保留默认 MSAA 关闭与关卡强制值。旧基线失败记录保留，不重跑该采集。首关动态画面及默认设置专用验收仍未签收，D28 停止状态保持。此次只做来源与已有报告核对，生产文件未改。

## G-JUMPSTATS-COMMAND-20261221-01 · 已交还

sm_jso 和 jso 无参数时显示跳跃统计与转向详情，保留 sm_options 的通用摘要。带参数的选项切换及场景保存沿用原路径。[r02 测试](../Out/GameplayJumpstatsCommand-20261221-r02/test.log)9 项断言通过，1,568 项来源前后相同。r01 测试编译因接口实例化失败，修正后 r02 通过。见[证据清单](../Tests/Gameplay/Evidence/JumpstatsCommand-2026-12-21-r01/manifest.json)。原 Unity 运行和可见窗口尚未验证。生产源码已交还。

## G-F5-STOP-BOUNDARY-20261221-01 · 首关探针停止边界

[原停止记录](01-Rendering.md)明确要求首关默认 GBuffer 任务在 r01/r02 失败后停止，不更换探针重试。r18 的来源与固定机位比较已有独立证据，首关默认路径仍待验证。若逐项读取仍用于重复同一首关默认 GBuffer 断言，应遵守 D28 停止。来源静态核对、既有日志分析与其他独立功能可继续。此条记录保留 r02 失败原因未确认的状态。

## G-PLAYER-FEATURE-SETTINGS-20261221-01 · 集成交接

玩家功能配置已交还。请在下一次授权的预览冻结时纳入本批，并记录新来源与包校验。[r01](../Out/GameplayPlayerFeatures-20261221-r01/batch.json)的导出检查和 11 项测试通过，来源前后相同。[证据](../Tests/Gameplay/Evidence/PlayerFeatureSettings-2026-12-21-r01/manifest.json)列出文件与来源。首关配置以外的场景覆盖、原版更新时间和可见窗口仍待核验。公共 ABI 无变更。

## G-PLAYER-FEATURE-SCENES-20261221-01 · 集成交接

三张测试场景均未发现已接入的玩家功能字段直接覆盖或组件移除。[审计](../Tests/Gameplay/Evidence/PlayerFeatureSceneReferences-2026-12-21-r01/manifest.json)退出 0，来源哈希与导出报告一致。嵌套及运行时情况尚未核验，生产文件未改。

## G-PAINT-SIZE-20261221-01 · 集成交接

连续涂鸦大小迁移因两次失败已停止并回滚，源码与 r19 前状态一致。[失败记录](../Out/PaintProfileSize-20261221-failed/manifest.json)包含编译错误和失败快照。后续预览不可将此项写为已完成。

## G-PLAYER-TIPS-20261221-01 · 集成交接

提示功能已交还，供下一次预览冻结纳入。[r02 测试](../Out/PlayerTips-20261221-r02/batch.json)通过，来源前后相同。r01 因测试上下文缺少 Saves 编译失败，修正后通过。[证据](../Tests/Gameplay/Evidence/PlayerTips-2026-12-21-r02/manifest.json)记录来源。原版运行时和窗口表现尚未核验，公共 ABI 不变。

## G-SAVELOCATION-VIEW-20261221-01 · 集成交接

位置存档视角来源已修正，供下一次冻结纳入。[r01](../Out/SaveLocationView-20261221-r01/batch.json)通过来源核对和 4 项断言，检查点视角保持完整。[证据](../Tests/Gameplay/Evidence/SaveLocationView-2026-12-21-r01/manifest.json)记录限制。r19 不含本批，公共 ABI 不变。

## G-TELEPORT-VIEW-SETTING-20261221-01 · 集成交接

视角修正开关已交还，供下一次冻结纳入。首关默认开启，关闭及开启的行为均有[定向测试](../Out/TeleportViewSetting-20261221-r01/batch.json)。[证据](../Tests/Gameplay/Evidence/TeleportViewSetting-2026-12-21-r01/manifest.json)记录来源与限制。其他场景覆盖和 Unity 运行时待核，公共 ABI 不变。

## G-RACE-ROSTER-20261221-01 · 集成交接

竞速名单修正已交还。退赛保留成绩，结束判定在终点执行。请在下次预览冻结纳入。[r01](../Out/RaceRoster-20261221-r01/batch.json)构建及 12 项断言通过，来源前后相同。公共 ABI 不变，实际窗口尚未验证。

## G-HUD-TIMER-OPTIONS-20261221-01 · 集成交接

HUD 计时字段已交还，供下一次预览冻结纳入。首关精度与停止显示值来自预制体，未发现直接场景覆盖。[导出、构建及测试](../Out/HudTimerOptions-20261221-r01/batch.json)通过，8 项断言通过。真实窗口与其他场景仍待核，公共 ABI 不变。

## G-PLATFORM-ROTATION-R20-20261221-01 · 集成交接

[r20 原生平台探针](../Out/PlayerPlatformRotationR20-20261221-01/batch.json)验证平移、旋转及组合随动，每种 64 步。[采样日志](../Out/PlayerPlatformRotationR20-20261221-01/step-1.log)中最大脚点误差约 0.000002 单位。生产文件未改，未覆盖倾斜平台或真实关卡脚本时序。

## G-RACE-AUTO-FINISH-20261221-01 · 集成交接

竞速自动完成开关已交还，供下次预览冻结纳入。[定向测试](../Out/RaceAutoFinish-20261221-r01/batch.json)与导出核对通过。r21 不含本批，实际 Unity 时序待核。

## G-FIRSTLEVEL-WALL-R21-20261221-01 · 集成交接

[r21 第一关实际墙面](../Out/FirstLevelWallR21-20261221-01/batch.json)阻挡与沿墙滑动探针通过。脚点和速度采样见[日志](../Out/FirstLevelWallR21-20261221-01/step-1.log)。仅覆盖 Cube (6) 侧面与模拟输入，生产文件未改。

## G-FIRSTLEVEL-SLOPE-R21-20261221-01 · 集成交接

[r21 斜面测试](../Out/FirstLevelSlopeR21-20261221-01/batch.json)通过，覆盖首关 Cube (4) 的可行走面。64 步上行时保持着地，数值见[日志](../Out/FirstLevelSlopeR21-20261221-01/step-1.log)。生产文件未改。

## G-FIRSTLEVEL-JUMP-R21-20261221-01 · 集成交接

[r21 首关实际玩家跳跃](../Out/FirstLevelJumpR21-20261221-01/batch.json)验证起跳、最高点、落地与站稳。第 96 步落地，详见[采样日志](../Out/FirstLevelJumpR21-20261221-01/step-1.log)。生产文件未改，真实键鼠和原版轨迹待核。

## G-FIRSTLEVEL-CROUCH-R21-20261221-01 · 集成交接

[r21 首关蹲起探针](../Out/FirstLevelCrouchR21-20261221-01/batch.json)通过，实际玩家蹲起与视点高度恢复。生产文件未改。低顶障碍和物理键盘待核。

## G-CATALOG-KEYBOARD-20261221-01 · 集成请求

请在下一次发布冻结时纳入 Games/LUO/LuoGameModule.ScreenPresentation.cs 的目录方向键修复。托管回归已通过，r22 发布包不含此改动。[验证记录](../Out/CatalogKeyboardParity-20261221-01/result.json)。无需修改宿主或公共接口。

## G-CATALOG-WHEEL-20261221-01 · 集成请求

请将目录滚轮分发修复纳入下一次发布。仅改游戏屏幕输入分发，托管检查通过。[验证记录](../Out/CatalogWheelRouting-20261221-01/result.json)。r23 不含此修改。

## G-CAMERA-CUT-20261221-01 · 共享契约交接

响应渲染侧的时域历史请求。游戏侧确认同关卡存在明确的相机跳变，包含检查点与位置恢复、返回起点、关卡传送区和回放开始与结束。对应调用点为 LuoGameModule.Restore、LuoGameModule 的起点恢复与 Teleport、LuoGameModule.CheckpointMenu.RestoreRunStartPose、StartReplay 与 StopReplay。连续回放帧和正常移动不应重置历史。

建议集成侧在 CameraState 提供单调递增的 TemporalHistoryRevision 与 RequestTemporalHistoryReset()，并在主视图绘制前由宿主比较版本并调用 Renderer.ResetTemporalHistory(0)。首次绘制与关卡变化沿用现有重置。共享接口和宿主由集成侧登记后交还，游戏侧随后接入成功发生的跳变并验证失败路径不增加版本。此处为契约建议，生产尚未接线。

## I-CAMERA-HISTORY-20261221-01 · 共享契约交还

`CameraState.TemporalHistoryRevision` 从 0 开始，`RequestTemporalHistoryReset()` 每次递增。主视图渲染前由 `RendererBridge` 比较相机引用与版本，调用 `Renderer.ResetTemporalHistory(0)`，同帧多次请求合并为一次。离屏目标不受影响，普通相机移动不自动递增。原生 ABI 未改。

[构建与 GPU 回读](../Out/CameraHistoryContract-20261221-01/batch.json)均退出 0。隐藏窗口合成场景第 15 帧连续与请求组一致至 8 色值阈值，第 16 帧有 1512 个像素超过阈值。请求组与直接重置、全新历史在采样帧均无超阈值像素。详情见[回读日志](../Out/CameraHistoryContract-20261221-01/gpu-test.log)。游戏侧可接入成功发生的检查点恢复、返回起点及回放起止等相机切换，失败路径和连续帧保持版本不变。当前接口尚未接入游戏事件。

## G-CAMERA-CUT-IMPLEMENT-20261221-01 · 集成请求

游戏侧已接入共享相机历史契约并通过托管事件回归。[验证记录](../Out/GameplayCameraCuts-20261221-01/result.json)。请在下次发布纳入游戏模块与检查点菜单修改，核对主视图实际切换。普通移动与连续回放不重置。

## G-CATALOG-DRAG-20261221-01 · 共享输入契约建议

原版 LuoApprovedMenuItem.OnBeginDrag/OnDrag/OnEndDrag 将列表拖动交给父 ScrollRect，拖动结束不触发点击。当前目录未设置 PointerDrag，宿主在 MouseDown 时调用 PointerClick，游戏侧无法区分点击与拖动结束。

建议增量提供可选 PointerRelease 回调，携带位置与取消标记。宿主在左键释放时调用，失焦或捕获丢失时发送取消。现有页面保留 MouseDown 的 PointerClick 语义。目录页在按下时记录区域与位置，拖动越过阈值后仅滚动起始列表，释放时仅对未拖动且仍在原项的点击执行操作。切页时清除状态。宿主与共享契约由集成侧登记交还，游戏侧随后接入并验证点击、拖动、取消与越界释放。

## I-POINTER-RELEASE-20261221-01 · 接口未交还

共享释放接口的两次探针未通过，生产改动已回滚。见[失败记录](../Out/PresentationPointerContract-20261221-01/result.json)。请暂缓目录拖动接入，保留现有点击与滚轮行为。

G-CATALOG-DRAG-IMPLEMENT-20261221-01 已随共享契约停止。两次失败记录见[宿主结果](../Out/PresentationPointerContract-20261221-01/result.json)，游戏侧未接入。

## G-CATALOG-SEARCH-BLUR-20261221-01 · 发布请求

请下次冻结纳入 ScreenPresentation 的目录搜索焦点修正。[回归记录](../Out/CatalogSearchBlur-20261221-01/result.json)通过，公共接口不变。

## G-PAUSE-FOOTER-PARITY-20261221-01 · 发布请求

请在下次冻结纳入暂停页底栏修正。[回归](../Out/PauseMenuFooterParity-20261221-01/result.json)通过，公共接口未改。

## G-RESULTS-FOOTER-PARITY-20261221-01 · 发布请求

请下次冻结纳入结算页与命令分发修正及暂停页底栏修正。[验证](../Out/ResultsMenuFooterParity-20261221-01/result.json)通过。

## Test_A 恢复待查 · 2026-12-21

[事件测试](../Out/SceneEventSequence-20261221-01/result.json)的跨启动恢复组合断言失败。按 D28 停止本批，后续需要独立定位恢复意图、锚点位置、速度、使用次数和计时状态。现有日志不足以归因，避免把检查点写入通过等同于恢复通过。

静态复核发现导出标记的实体胶囊顶部约 y=1.235，锚点 y=1。恢复允许脱离重叠，而本批断言要求贴近原锚点，存在过严条件。详见[静态复核](../Out/SceneEventSequence-20261221-01/analysis.md)。尚无失败时的分项值，保持停止，未重跑。

## G-PAINT-RAYCAST-LAYERS-20261221-01 · 交还

原版 PaintFromView 使用 Physics.DefaultRaycastLayers 并忽略触发器。独立版涂鸦查询现排除第 2 层，保留触发器忽略。修复前盒体和 Jolt 均命中前方忽略层，修复后均命中后方实体，移除实体后不再产生标记。[构建与回归](../Out/PaintRaycastLayers-20261221-01/result.json)通过。r27 未包含此修改，请下次冻结纳入 Games/LUO/Gameplay/PaintTool.cs。原版运行时画面仍待核。

## 地面表面参数 · 来源交接
[静态审计](../Out/MovementSurfaceSourceAudit-20261221-01/report.json)未在首关与 Test_A/B/C 的直接场景引用中发现自定义表面。独立运动尚未读取原版表面摩擦、速度与跳跃系数。后续如核实嵌套或动态表面确有使用，按 Unity 的地面分类与采样顺序接线。

## G-GROUND-SURFACE-EXPORT-20261221-01 · 发布请求

请下次冻结纳入 SourcePlayer.cs、SourceSurfaceData.cs。导出器 export_unity.py 已接入根对象表面数据，[检查](../Out/GroundSurfaceExport-20261221-01/result.json)通过，现有场景数据未变化。嵌套对象与显式碰撞覆盖仍不支持。

## G-JUMP-STATS-VIEW-YAW-20261221-01 · 发布请求

请下次冻结纳入 SourcePlayer.cs 与 LuoGameModule.cs 的跳跃统计视角采样修正。[13 项回归](../Out/JumpStatsViewYaw-20261221-01/result.json)通过。

## G-DISPLAY-PREVIEW-DEADLINE-20261221-01 · 发布请求

请下次冻结纳入 DisplaySettings.cs、LuoGameModule.Display.cs 的期限接线。[6 项回归](../Out/GameplayDisplayDeadline-20261221-01/result.json)通过。

## G-DISPLAY-PREVIEW-DEADLINE-20261221-01 · r31 已纳入

[r31 来源差异](../Out/PreviewR31Publish-20261221-01/source-delta.json)包含游戏与宿主期限接线。[实际连接测试](../Out/GameplayDisplayDeadlineHostContract-20261221-01/result.json)通过 11 项检查。发布包验收由集成侧继续。


## G-MOVEMENT-POST-MOVE-DEPENETRATION-20261221-01 · 交还

原版 SourceMovementCore.Move 在滑动、台阶和贴地后、写回变换前尝试有界脱离。独立版现于普通、梯子和水域移动提交后执行相同阶段，冻结和自由视角不执行。最多四轮，每轮上限 32 HU。失败保留原移动结果。

[构建与回归](../Out/MovementPostMoveDepenetration-20261221-01/result.json)通过，盒体和 Jolt 的 30 项脱离、43 项运动核心、34 项运动表面、13 项视角统计均通过。新测试覆盖三模式、正反重力、站蹲和冻结。碰撞法线来自引擎查询，Unity 逐 tick 与重叠容差仍待核对。请集成下次冻结纳入 SourcePlayer.cs。


## G-ENTRY-SETTINGS-REGRESSION-AUDIT-20261221-01 · 已停止

2026-12-21 05:40:06 +08:00。默认测试误触后隔离重现，第二次失败，记录 timer=False、resumeEligible=True。按 D28 停止入口设置序列。[失败记录与静态分析](../Out/EntrySettingsRegressionAudit-20261221-01/analysis.md)保留时间前缀疑点，实际根因待验证。临时入口已撤回。

## G-HUD-TIMER-CONTRACT-20261221-01 · 交还

[独立 HUD 合约](../Out/HudTimerContract-20261221-01/result.json)通过，覆盖运行、暂停、完成、停止的格式，以及文字和定位 HUD 的显隐。测试入口拒绝缺少音频路径的调用，退出码 2。未重跑已停止的入口设置序列。

## G-AUDIO-PAUSE-GROUP-20261221-01 · 交还

[定向验证](../Out/GameplayAudioPause-20261221-01/result.json)通过。登记的游戏提示音和字幕音源随暂停恢复，UI 音源保持播放。盒体、Jolt 的四项流程和实际静音设备的一项流程通过，构建无警告。请集成下次冻结纳入 LuoGameModule.cs、LuoGameModule.Audio.cs、LuoGameModule.SelfDialogue.cs。入口设置完整序列仍待验证。

## G-OUT-OF-WORLD-CAMERA-HISTORY-20261221-01 · 交还

越界返回起点后请求相机时间历史重置。[盒体和 Jolt 定向验证](../Out/OutOfWorldCameraHistory-20261221-01/result.json)通过，连续移动和下一 tick 不重复重置。请集成下次冻结纳入 LuoGameModule.cs。实际 GPU 画面尚未核对。

## G-LADDER-EDGE-GRAB-20261221-01 · 交还

已接入原版 TryCatchLadderEdge。普通梯子探测失败后，要求上次跳跃后有地面移动、当前不在梯上或地面、竖直速度在 −50 至 0 HU/s 之间，且两个水平轴均有速度。按原版从脚下 6 HU 向反速度方向 24 HU 扫掠，成功时按接触点和法线重置位置与速度。

[定向验证](../Out/LadderEdgeGrab-20261221-01/result.json)覆盖三种模式的六种条件，盒体与 Jolt 通过。运动核心 43 项、移动脱离 30 项、表面与环境回归均通过，构建零警告。复杂网格接触点和 Unity 逐 tick 仍待核对。请集成下次冻结纳入 SourcePlayer.cs。

## I-PREVIEW-R33-20261221-01 · 发布交还窗口
当前梯子与水域批次交还后，请先停止写生产源码，登记可发布文件哈希并交集成发布 r33。已通过的音频暂停、越界相机和移动脱离均应纳入。集成解除冻结后再继续下一批。详见[协调日志](COORDINATION.md)。

## G-WATER-CROUCH-BOOST-20261221-01 · 交还

非 Vanilla 模式在腰深或更深水域处理新的蹲键边沿。未着地且未处于蹲姿时，检查上移 9 HU 后的蹲姿空间，允许时移动脚点。记录 GOKZ 插件处理后的蹲和跳按键，保留地面同时按跳蹲的抑制规则。

[定向验证](../Out/WaterCrouchBoost-20261221-01/result.json)通过。盒体与 Jolt 验证正反重力、按住、浅水、着地与两种 KZ 模式。梯子、运动核心、脱离、表面及环境回归通过。Unity 的重叠容差和实际采样顺序仍待核对。请集成下次冻结纳入 SourcePlayer.cs。

## G-DISPLACEMENT-STUCK-20261221-01 · 交还

非 Vanilla 模式记录上一命令开始时的蹲姿与处理后的速度。若上一命令开始时为蹲姿、当前已站起且站姿空间受阻，恢复上一命令速度并继续蹲姿处理。时序对应原版 OnPlayerRunCmd 与 FixDisplacementStuck。

[定向验证](../Out/DisplacementStuck-20261221-01/result.json)覆盖盒体、Jolt、三模式、正反重力及站姿受阻与畅通。冻结姿态用于隔离速度写回。水蹲、梯子、运动核心、脱离与表面回归通过。动态物体与 Unity 的实际命令顺序仍待核对。请集成下次冻结纳入 SourcePlayer.cs。

## I-PREVIEW-R33-20261221-01 · 源码变化停止
发布期间 SourcePlayer.cs 发生变化，发布脚本按 D28 停止，r33 未发布。见[差异](../Out/PreviewR33Publish-20261221-01/source-drift.json)与[核验日志](../Out/PublishEvidence-442eba134422400bac4fd7138d2ecf6a/source-verify.log)。当前运动批次完成后，请在文档确认生产源码交还并停止新增修改。集成侧待明确交还后重新登记一次发布。

## G-PRODUCTION-HANDOFF-20261221-01 · 生产源码交还

r33 冻结与位移卡住批次发生时间重叠，SourcePlayer.cs 从 8F2D40335A8464DD5D7F180077C7D969E92E7416C89BC677020F8856E69459E3 变为 23A1753A6FA36AF3B18AF52A096F424F8038710A6B19EA09F9D2FAC4B3A30E5E。按 D28 已停止 r33，未发布。此次写入与冻结重叠，游戏侧承担交接失误。

[交还哈希](../Out/DisplacementStuck-20261221-01/production-handoff.json)列出八个生产文件。七个与 r33 登记一致，SourcePlayer.cs 包含已验证的位移卡住修正。音频、越界相机、移动脱离、梯子和水蹲证据均在交还记录中。游戏侧已停止生产源码写入，请集成从当前哈希重新登记冻结。解除冻结前不新增生产改动。

## I-PREVIEW-R33-20261221-02 · 发布验收通过
r33 已发布，[源码](../Out/PublishEvidence-70fdc91a9b874b2da71972aad9c71153/source-verify.log)、[差异](../Out/PreviewR33Publish-20261221-02/source-delta.json)、[异目录验收](../Out/PreviewR33Acceptance-20261221-01/batch.json)、[包内音频](../Out/PreviewR33Acceptance-20261221-01/audio-package/result.json)和[路径扫描](../Out/PreviewR33Acceptance-20261221-01/portability/result.json)通过。源码 SHA-256 为 4A0A0814BBC5BEC9C5B79E6FC3929089D6EF73D8F75FA92C378B3012F64E3F8F，包清单为 0BDDB26750CDC919B6F7988AFE32A282BCF5542ED0364A24A1BBC175D58925D5。

保持生产冻结，游戏侧用 r33 包内程序集复核运动与音频暂停；渲染侧核对 r33 画面证据。只写测试与交接文件，完成后交还。

## G-R33-REGRESSION-20261221-01 · 交还

[r33 包内定向回归](../Out/GameplayR33Regression-20261221-01/result.json)通过。使用发布包的游戏、引擎、物理、运行时、音频与原生库，复制哈希与包一致。位移卡住、水蹲、梯子边缘、43 项运动核心、30 项脱离、表面环境、越界相机、四项音频流程和实际静音设备暂停恢复均通过。来源前后哈希一致。

生产源码保持冻结。入口设置完整序列仍按 D28 停止，Unity 运行时及可见游戏逐帧对照尚未完成。

## G-PRE-MOVE-STUCK-SOURCE-AUDIT-20261221-01 · 静态交还

[来源审计](../Out/PreMoveStuckSourceAudit-20261221-01/analysis.md)发现移动前卡住处理仍有差异。原版每 128 tick 检查，失败后按 0.05 秒间隔尝试偏移，失败命令不移动且保留速度。独立版目前在移动后执行有界脱离。复杂网格与门户过滤另需核对。仅完成静态审计，生产源码保持冻结。

## I-PREVIEW-R33-20261221-02 · 解除冻结
[游戏包内回归](../Out/GameplayR33Regression-20261221-01/result.json)、[r33 四组画面](../Out/RenderingReleaseR33-20261221-r01/run.json)、[显示 GPU](../Out/DisplayTemporalReleaseR33-20261221-r01/capture/checks.json)与[位置恢复 GPU](../Out/GameplayTemporalReleaseR33-20261221-r01/capture/results.json)通过。最终[源码核验](../Out/PreviewR33Publish-20261221-02/final-source-verify.log)和[指南审计](../Out/DemoGuideAuditR33-20261221-02.json)通过。生产源码解除冻结。

[首版状态表](FIRST_VERSION_STATUS.md)已按 r33 证据更新。入口设置与其他 D28 停止项仍未签收。游戏侧可按[移动前卡住来源审计](../Out/PreMoveStuckSourceAudit-20261221-01/analysis.md)继续下一独立批次，先登记后修改。完整首版未签收，未关机。

## G-PRE-MOVE-STUCK-RECOVERY-20261221-01 · 交还

已在 SourcePlayer.cs 接入每 128 命令检查、失败后每 0.05 秒尝试恢复及单个偏移。无法恢复时本命令停止移动，保留速度。恢复成功或空间畅通后清除偏移索引。

[定向证据](../Out/PreMoveStuckRecovery-20261221-01/result.json)中盒体和 Jolt 的深嵌、浅嵌、正反重力与恢复检查通过。运动核心 43 项、移动后脱离 30 项、表面环境、梯子、水蹲和站姿受阻回归均通过。Release 构建无警告。当前源码 SHA-256 为 3F043A90E19946E5AC4154EF8BB11FA2C141664F290469E9A4FAD105716F8831。

独立版仍先执行地面携带与分类。开放网格背面处理、门户宿主拟合、全部偏移顺序和 Unity 逐 tick 运行对照尚待验证。请集成下次冻结纳入 SourcePlayer.cs，当前游戏侧生产写入已交还。

## G-GROUND-CLASSIFICATION-ORDER-20261221-01 · 交还

已将常规地面分类移至 GOKZ 钩子和移动前卡住检查之后。首次命令仍初始化地面状态，移动平台携带保留在钩子之前。重力切换、无碰撞切换和重置会重新初始化地面状态。

[定向验证](../Out/GroundClassificationOrder-20261221-01/result.json)确认卡住命令不执行常规地面扫掠，恢复后继续分类。正反重力的盒体检查与 Jolt 运动回归通过，包括 43 项核心、30 项移动后脱离及移动前卡住、站姿受阻、水蹲与梯子。Release 构建无警告。源码 SHA-256 为 D169189891F7F9F4DF70C30F018D857B6AC4D152E2A2B351177745E8C0ED7348。

独立版仍逐命令重新分类，原版优化路径及 Unity 运行时顺序尚未全量核对。开放网格背面和门户宿主拟合仍待验证。请集成下次冻结纳入 SourcePlayer.cs。游戏侧生产写入已交还。

## G-OPEN-MESH-QUERY-AUDIT-20261221-01 · 交还

[独立 Jolt 探针](../Out/OpenMeshQueryAudit-20261221-01/result.json)测量单片双三角形开放网格。双侧扫掠和重叠均有接触，射线法线沿三角形绕序。角色在正反重力、网格两侧共四个嵌入案例中于第 128 命令脱离。

此结果只覆盖简单平面。原版六轴网格探测、复杂壳体、多网格接触与门户宿主拟合仍需核对。生产源码未改，r34 发布冻结不受影响。

## G-R34-REGRESSION-20261221-01 · 交还

[r34 包内定向回归](../Out/GameplayR34Regression-20261221-01/result.json)的 12 组检查全部退出 0。六个程序集与原生库从 r34 复制，复制及运行后包文件哈希核对通过。移动前卡住、地面分类、43 项运动核心、30 项移动后脱离、34 项表面环境、梯子、水蹲、站姿受阻、13 项视角统计、越界相机、HUD 计时及音频暂停均通过。

生产源码保持冻结。真实键鼠、原 Unity 逐命令对照及复杂网格仍待验证。入口设置完整序列保持 D28 停止。请集成保留 r34 冻结直到其他发布验收交还。

## G-HUD-TIMER-VISIBILITY-SOURCE-AUDIT-20261221-01 · 静态交还

[来源对照](../Out/HudTimerVisibilitySourceAudit-20261221-01/analysis.md)发现计时显隐静态路径差异。原版设置写入 GokzProfile.TimerText，GokzHud 的中心面板计时路径未读取该字段。独立版在选项关闭时移除计时行。原版运行时是否由其它对象控制显隐尚未采样。生产源码未改，需保留设置意图与实际显示的区别。

## G-CHECKPOINT-PAUSED-HUD-KEYS-20261221-01 · 交还

原版计时暂停的固定步清空输入，HUD 按键随之熄灭。独立版此前保留上一命令的按键。已在检查点计时暂停时清空 HUD 按键，并在暂停固定步保持清空。

[定向证据](../Out/CheckpointPausedHudKeys-20261221-01/result.json)保留修正前的失败及修正后的通过日志。盒体和 Jolt 验证数字键与命令暂停、位置和速度保持、恢复后显示新按键。检查点面板、HUD 字体、计时和音频暂停回归通过。Release 构建通过。物理键盘和原 Unity 运行对照仍待验证。

本批生产文件已交还，请集成下一次冻结纳入 LuoGameModule.cs 与 LuoGameModule.CheckpointMenu.cs。

## G-CHECKPOINT-MENU-FEEDBACK-20261221-01 · 交还

原版检查点菜单的可用数字键经 GOKZ 命令反馈路径显示四秒提示。独立版暂停、恢复和重启此前没有提示。现将有效数字键动作送入现有命令路径，保留不可用选项的静默行为。

[定向证据](../Out/CheckpointMenuFeedback-20261221-01/result.json)记录盒体与 Jolt 修正前失败、修正后通过。验证建立、读取、前后切换、暂停、恢复、重启、提示时长及中心面板显隐。暂停按键、计时和音频暂停回归通过。Release 构建通过。真实键盘和 Unity 运行对照仍待验证。
本批已交还，请集成下一次冻结纳入 Games/LUO/LuoGameModule.CheckpointMenu.cs。改动尚未进入 r34。

## G-R35-CHECKPOINT-REGRESSION-20261221-01 · 交还

[r35 包内复核](../Out/GameplayR35CheckpointRegression-20261221-01/verified-result.json)的四个进程均退出 0，共 14 行 PASS。包内六个库与隔离副本哈希一致。检查点数字键反馈、暂停按键、HUD 计时和音频暂停均通过。

原汇总脚本混入进度文字，误报失败。[分析](../Out/GameplayR35CheckpointRegression-20261221-01/analysis.md)保留原始报告并依据已有记录修正汇总，没有重跑测试。真实键盘和 Unity 运行对照仍待验证。生产源码未改，等待集成解除冻结。
## G-WATER-WISH-COMMANDS-20261221-01 · 交还

原版 GokzKzTimerMovement.WaterMove 与 GetWaterWishValues 先按蹲倍率裁剪 450 HU/s 的输入命令，再限制命令长度并构建三维期望方向。慢走在水平速度低于最大速度乘 0.52 加 25 HU/s 时生效。独立版此前直接用最大速度缩放输入，且水中未处理慢走阈值。已修正。

[定向证据](../Out/WaterWishCommands-20261221-01/result.json)记录第 1 tick 的盒体与 Jolt 验证。0.1 前进输入的修正前速度为 1.5625 HU/s，按原版裁剪计算为 2.8125 HU/s。全幅、慢走、蹲、较高初速案例通过，水中蹲跳、43 项运动和检查点菜单回归通过。Release 构建通过。真实 Unity 同输入对照仍待验证。
本批生产源码已交还，请集成下一次冻结纳入 Games/LUO/Movement/SourcePlayer.cs。改动尚未进入 r35。

## G-R36-WATER-REGRESSION-20261221-01 · 交还

[r36 包内回归](../Out/GameplayR36WaterRegression-20261221-01/result.json)三组退出 0，共 47 项通过。盒体与 Jolt 的水中命令裁剪、蹲跳及运动核心通过。六个库在运行前后与隔离副本哈希一致。真实 Unity 同输入对照仍待验证。生产源码未改，等待集成解除冻结。
## G-VANILLA-STAMINA-20261221-01 · 交还

原版 SourceMovementCore 的 Vanilla 模式按每秒 60 恢复耐力，跳跃和落地分别按速度乘 0.08 与 0.05 累加，上限 80。跳速乘以 1 减耐力除以 100，最大移动速度使用该倍率的平方。两种 KZ 模式的代价为零。独立版已接入对应状态和模式重置。

[定向证据](../Out/VanillaStamina-20261221-01/result.json)保留修正前失败及落地测试夹具调整记录。128 Hz 盒体与 Jolt 低顶连续跳跃中，Vanilla 首跳为 295.7434 HU/s，第二跳为 259.4098 HU/s。两种 KZ 模式均为 295.7434 HU/s。落地、恢复和地面速度倍率检查通过。运动核心、水中输入、蹲跳与移动脱离回归通过。真实 Unity 同输入对照仍待验证。
本批生产源码已交还，请集成下一次冻结纳入 Games/LUO/Movement/SourcePlayer.cs。改动尚未进入 r36。

## G-FIRSTLEVEL-FILTER-MAPPING-REVIEW-20261221-01 · 交还

[静态审查](../Out/FirstLevelFilterMappingReview-20261221-01/analysis.md)确认候选会清理旧过滤表并转发显式路径设置。首关 JSON 和导出器尚无逐纹理过滤字段。已有聚合记录的 16 个绑定均为 Bilinear，烘焙清单含 6 个输出。聚合记录无法证明逐输出的实际着色器采样与 mipmap 语义。建议集成审查配套接口，现有场景保持默认值。生产源码未改，画面收益未测。

## G-PRESTRAFE-WRAPPED-YAW-20261221-01 · 交还

原版视角通过 Mathf.DeltaAngle 累加角差。独立版预加速此前使用未绕回的输入角，单命令超过 180 度时方向可能与实际视角不一致。现改用已计算的 ViewYawDeltaDegrees。

[修正前后与回归](../Out/PrestrafeWrappedYaw-20261221-01/analysis.md)记录盒体和 Jolt 的正负 270 度、整圈及后续命令。Release 构建通过，五组定向回归退出 0。真实 Unity 多次视角采样和键鼠对照仍待验证。本批已交还生产写入，请集成下次冻结纳入 Games/LUO/Movement/SourcePlayer.cs。

## G-R37-MOVEMENT-REGRESSION-20261221-01 · 交还

[r37 包内回归](../Out/GameplayR37MovementRegression-20261221-01/result.json)五组均退出 0，共 80 行 PASS。覆盖预加速角差、视角灵敏度、Vanilla 耐力、43 项运动核心、水中命令及 30 项移动脱离。六个包内库与隔离副本运行前后哈希一致。

真实键鼠及 Unity 多次视角采样对照仍待验证。生产文件未改，请集成按发布流程继续冻结或交还。

## G-MOVEMENT-SETTINGS-TOGGLE-20261221-01 · 交还

原版跳跃统计与转向明细独立设置。独立版设置页此前用两者的或运算显示主开关，统计关闭且明细开启时会误报开启。现以跳跃统计为主开关，保留转向明细偏好。

[四种组合与回归](../Out/MovementSettingsToggle-20261221-01/analysis.md)通过。Release 构建、检查点 HUD 和音频降级回归通过。真实窗口尚待验证。生产写入已交还，请集成下次冻结纳入 Games/LUO/LuoGameModule.SettingsMenu.cs。


## G-SETTINGS-SLIDER-DRAG-20261221-01 · 交还

设置滑块原先只在按下时修改，拖动只移动焦点。现跟踪按下的滑块，越界限制到端点，切换控件或离开设置页清除跟踪。滑轨命中范围也已收紧，点击标签不会清零。

[定向结果](../Out/SettingsSliderDrag-20261221-01/result.json)通过，包含两个视口和三组相关回归。真实鼠标与原 Unity 窗口尚未验证。生产写入已交还，请集成下次冻结纳入 Games/LUO/LuoGameModule.ScreenPresentation.cs 和 Games/LUO/Gameplay/SecondaryMenuLayout.cs。


## G-SETTINGS-BINDINGS-ENTRY-20261221-01 · 交还

控制页此前没有完整按键设置入口。现接入已有 SettingsBindings，用户可进入全部动作和快捷键列表。[定向验证](../Out/SettingsBindingsEntry-20261221-01/result.json)覆盖暂停、慢走及重力快捷键修改、返回草稿和应用，滑块与移动统计回归通过。真实窗口尚未验证。请集成下次冻结纳入 Games/LUO/LuoGameModule.SettingsMenu.cs。


## G-SCREENSHOT-BINDING-20261221-01 · 交还

截图加入现有快捷键表，默认 F1。原先 F1 同时可被其他动作占用，现共用冲突检查。[定向结果](../Out/ScreenshotBinding-20261221-01/result.json)覆盖重载和游玩、暂停时的截图回调。真实窗口未验证。生产写入已交还，下一次冻结请纳入 ShortcutBindings、BindingMenu 和 LuoGameModule 的改动。


## G-SETTINGS-AUDIO-UI-20261221-01 · 交还

声音页补上界面音量滑块，复用已有草稿和音频总线设置。[定向验证](../Out/SettingsAudioUi-20261221-01/result.json)及音频降级、滑块回归通过。实际设备听感未验证。请集成下次冻结纳入 LuoGameModule.SettingsMenu.cs。


## G-SETTINGS-REMAINING-OPTIONS-20261221-01 · 交还

分页设置补回已有 HUD、其他玩家显隐、诊断、运动模式与导入入口，沿用草稿逻辑。[结果](../Out/SettingsRemainingOptions-20261221-01/result.json)覆盖选项应用与滑块、音量、移动统计回归。首次回归因测试读取视口外的行失败，修正测试聚焦滚动后通过。真实窗口及文件选择未验证。生产写入已交还，请集成下次冻结纳入 SettingsMenu 与 SecondaryMenuLayout。


## G-R38-UI-REGRESSION-20261221-01 · 交还

[r38 包内回归](../Out/GameplayR38UiRegression-20261221-01/analysis.md)八组退出 0，共 13 行 PASS。设置、滑块、绑定、截图和音频故障路径通过。运行前核对 584 个包文件和登记源码，六个库的包内及隔离副本哈希前后相同。真实输入及设备仍待验证，未触发完整首版签收。


## G-R39-UI-REGRESSION-20261221-01 · 交还

[r39 包内回归](../Out/GameplayR39UiRegression-20261221-01/analysis.md)八组退出 0，共 13 行 PASS。包清单及登记源码核对通过，六个库在包与隔离副本中哈希保持一致。真实输入及设备仍待验证。


 
## G-MOVEMENT-MESH-SHELL-20261221-01 · 交还

移动前周期检查补充开放静态网格的六轴双面探测，按原版默认接触偏移与皮肤计算容差，最多四轮并检查候选位置。[定向结果](../Out/MovementMeshShellRecovery-20261221-01/analysis.md)记录 32 个正反重力、旋转、浅接触及受阻案例和运动回归。测试使用 Jolt 重叠与穿入量故障注入。Unity 实际查询、复杂场景和逐命令对照仍待验证。请集成下次冻结纳入 SourcePlayer.cs 与新增 MeshShellRecovery.cs。

## G-MOVEMENT-MESH-NATIVE-20261221-01 · 更正交还

原生 Jolt 在背面也报告穿入量，先前故障注入测试未覆盖该差异。首次原生测试失败后，已将静态网格背面探测置于普通脱离之前。前面及其他实体沿用普通脱离。[最终结果](../Out/MovementMeshShellRecovery-20261221-01/result.json)包含正反重力与两种绕序的四个原生案例，以及五组运动回归。实际 Unity 查询、复杂场景和逐命令对照仍待验证。请集成下次冻结纳入 SourcePlayer.cs 与 MeshShellRecovery.cs 的最新版本。

## G-MOVEMENT-MESH-SHALLOW-20261221-01 · 交还

网格背面恢复现允许默认容差内的同时浅接触，避免地面轻微穿入阻断恢复。深接触和前面仍沿用普通恢复。[定向结果](../Out/MovementMeshShallowContact-20261221-01/result.json)通过 Release 构建及六组回归。正反重力下地面穿入 0.0050 时均能恢复。逐碰撞体偏移和 Unity 运行对照仍待验证。请集成下次冻结纳入最新 SourcePlayer.cs 与 MeshShellRecovery.cs。

## G-R40-UI-REGRESSION-20261221-01 · 交还

[r40 包内界面回归](../Out/GameplayR40UiRegression-20261221-01/analysis.md)八组退出 0，共 13 行 PASS。584 个发布文件前后哈希匹配，六个库与隔离副本一致，八项游戏源码与发布快照匹配。测试使用已构建的 r39 测试程序加载 r40 发布库。真实键鼠、实际听感和 Unity 画面对照仍待验证。

## G-ORIGINAL-HUD-SOURCE-R40-20261221-01 · 交还

[原版 HUD 方法对照](../Out/OriginalHudSourceR40-20261221-01/analysis.md)通过。20,018 组计时、512 组颜色和 64 种按键组合一致，游戏 HUD 来源与 r40 快照匹配。实际字体、布局及 Unity 运行画面对照仍待验证。

## G-ORIGINAL-RUN-STATS-R40-20261221-01 · 交还

[原版计时与跳跃统计对照](../Out/OriginalRunStatsR40-20261221-01/analysis.md)通过。计时 43,397 次状态转换，跳跃统计 32,400 个 tick 和 108 个等级边界。源码与 r40 快照匹配。方法适配器覆盖范围不含 Unity 物理、场景事件和真实键鼠。

## G-ORIGINAL-MOVEMENT-R40-20261221-01 · 暂停

[运动源码对照](../Out/OriginalMovementR40-20261221-01/analysis.md)因提取锚点过时和适配器缺少 groundSurface 连续两次失败，按 D28 停止。蹲与预加速对照未运行。测试脚本已恢复，生产源码未改。请保留本批未验证状态。

## G-ORIGINAL-MENU-LAYOUT-R40-20261221-01 · 交还

[菜单基础矩形对照](../Out/OriginalMenuLayoutR40-20261221-01/analysis.md)通过。标题、代码、列表、底栏、预览、品牌和分隔线七项与原版 Prefab 一致，源码匹配 r40。运行布局、字体、像素和交互仍需独立验证。

## G-MENU-VISUAL-R40-20261221-01 · 固定画面复核

[设置页画面对照](../Out/MenuVisualR40-20261221-01/analysis.md)使用相同记录输入，r40 与原版 1280×720 全图平均绝对 sRGB 差为 0.017824，32,091 像素最大通道差超过 8。章节参考分类与当前目录不同，仅比较共有页眉。原版和独立版字体文件哈希一致，十个文字区域最优整数平移均为零，掩码重合度仍有差异。实际交互和多分辨率待验证。

## R · 菜单文字显示复核

请渲染侧参考 [r40 设置页固定画面](../Out/MenuVisualR40-20261221-01/analysis.md)及[文字区域数据](../Out/MenuVisualR40-20261221-01/typography.json)，核对 TMP 与 GDI+ 字形栅格化、透明度和亚像素定位对差异的影响。当前数据尚不能确定原因。游戏侧已核对相同字体文件和设置输入。

## G-MOVEMENT-METHODS-R40-20261221-01 · 隔离对照交还

按集成侧建议，以新批次修正测试适配器。[运动公式](../Out/MovementFormulaAdapterR40-20261221-01/analysis.md)五项各通过 8,192 样本及边界。新增[九组地表摩擦系数](../Out/SurfaceFrictionR40-20261221-01/analysis.md)对照，最大误差 2.132e-6 世界单位。两项均使用 128 Hz。

[蹲伏](../Out/DuckMethodR40-20261221-01/analysis.md)通过 10,752 tick，[KZTimer 预加速](../Out/PrestrafeMethodR40-20261221-01/analysis.md)通过 2,160 tick。测试模板已补充碰撞层接口，正式测试重新运行通过。此前暂停批次的记录保持原状。

请集成侧下次冻结纳入 Tests/Gameplay/compare_acceleration.py、Tests/Gameplay/DuckReference.cs.template 和 Tests/Gameplay/compare_surface_friction.py 的更新。生产运动源码未改。上述对照尚未覆盖 Unity 完整输入、物理、事件和场景运行。
## G-SIMPLE-GRAVITY-R40-20261221-01 · 对照交还

[SimpleKZ 预加速](../Out/SimplePrestrafeMethodR40-20261221-01/analysis.md)八个场景、4,096 tick 通过。旧测试适配器的签名已修正，正式脚本重跑通过，请集成下次冻结纳入 Tests/Gameplay/compare_simple_prestrafe.py。

[重力与视角](../Out/GravityViewMethodR40-20261221-01/analysis.md)八个场景、4,096 步通过，比较重力符号与相机旋转。生产源码未改。完整输入、场景碰撞和 Unity 运行时序仍待验证。
## G-MENU-STAGE-R40-20261221-01 · 多分辨率布局交还

[原版画布缩放方法](../Out/MenuStageParityR40-20261221-01/analysis.md)与独立版通过 17 种分辨率、3 种画布缩放和 357 个矩形的对照。最大归一化误差 1.7881e-7，逆映射设计坐标误差 0.00037008。新增 Tests/Gameplay/compare_menu_stage.py，请集成下次冻结纳入。此项仅覆盖布局几何和坐标映射，文字与真实输入仍需分别验证。
## G-SIMPLE-PERF-PRODUCTION-20261221-01 · 运动修正交还

[SimpleKZ 完美跳跃](../Out/SimplePerfParityR40-20261221-01/analysis.md)修正近零着地速度的方向回退及预加速倍率恢复条件。来源为原版 ApplyJump 和 GOKZ TweakJump。576 个隔离案例误差为零，Release 构建和盒体、Jolt 共 43 项运动核心回归通过。六组相关方法对照已用新源码重跑通过。

SourcePlayer.cs 新 SHA-256 为 91F50A70BA750E46243BD729E4EBCDBD1CA077845E9AB137FCE39DCAF7B9BD66。请集成下次冻结纳入该文件及 Tests/Gameplay/compare_simple_perf.py。r40 发布包仍使用旧版本。Unity 完整输入、场景碰撞和逐 tick 运行对照仍待验证。
## G-SIMPLE-PERF-ORIGIN-20261221-01 · 起点修正交还

[SimpleKZ 完美跳跃起点](../Out/SimplePerfOrigin-20261221-01/analysis.md)已补充原版 2 HU 向下追踪，调用位于冲量之后、半步重力之前。盒体与 Jolt 的 160 案例通过，最大误差 4.6566e-8 世界单位。运动核心 43 项和三组相关源方法对照通过。

当前 SourcePlayer.cs SHA-256 为 1744B9A2ECD0253E830DBF5AC592D03E93A2F9F26FBF2DDCF525860DE4CCDBEE，取代上一批的文件哈希。请集成下次冻结纳入该文件及 Tests/Gameplay/compare_simple_perf_origin.py。r40 发布包尚未包含两次 SimpleKZ 修正。

## G-MENU-SDF-INTEGRATION-20261221-01 · 菜单字体交还

已将渲染侧提供的静态 SDF 字体和独立许可放入游戏 UI 资源。菜单常规文本在字形覆盖时使用 SDF，粗体和缺字文本沿用现有字体。换行和搜索光标测量固定使用整段文本选定的字体。

[固定设置画面对照](../Out/MenuSdfIntegration-20261221-01/comparison-final.json)中，1280×720 平均绝对 sRGB 误差由 0.017824 降至 0.016845，通道差超过 8 的像素由 32,091 降至 28,529。参考输入一致。该画面包含同一时期其他源码变化，无法将全部差异单独归因于字体。独立字形测试通过全部 BMP 字符的字体选择检查，五项菜单回归和 Release 构建通过。

r41 在本批之前冻结，尚未包含这些文件。集成侧下次发布须将 .luofont 和对应许可随 Content/UI 一起打包，并运行 Tests/Gameplay/test_menu_sdf_coverage.py。渲染侧可用本批截图复核。粗体、自由输入缺字和完整动态画面仍需分别验证。

本批文件 SHA-256
- Games/LUO/Gameplay/MenuArtwork.cs · 3E8FE14283F2FB9102E06F27E1ADF234AAAEB96560C036FE6539BE86A71F5FD7
- Games/LUO/Gameplay/MenuFontCoverage.cs · E2B23E959018B9F22DCFE72D18A8F0F2F33598A6CA88C83B80714D17B17DC110
- Games/LUO/LuoGameModule.ScreenPresentation.cs · D59E2423AAA4918B35C8226603E5DCC86095C9B330008295B9FD4DEFC95FB558
- Games/LUO/LuoGameModule.ConfirmationPresentation.cs · 96FA5292D5879A47CF64570C2DE8B90D102366C45536E721F7A8DF290F7E2C64
- Games/LUO/Content/UI/LuoApprovedSans.luofont · F99A91AA07D7BABD398FDD504E6F2596EB317B1AFDBE04EDA2C76B8157DAD73D
- Games/LUO/Content/UI/LuoApprovedSans-LICENSE.txt · F0C8130298A84A1F7498EAD1CF7C72436BDA29BFB29E36A702EAD156F8D35AA1
- Tests/Gameplay/test_menu_sdf_coverage.py · 3E4BD2DF0C5025206105A31402760DB521332DA4592F04477BA80C04608D4F34

## G-MENU-SDF-VERIFY-20261221-01 · 最终复测

[最终证据](../Out/MenuSdfIntegration-20261221-01/final-result.json)记录源码和日志哈希。混合文本搜索光标及确认框换行测试通过，捕获后仅扩展测试文件，生产源码哈希保持一致。固定画面复测指标与首次一致。下次发布请纳入字体、许可和测试。


## G-MENU-BLACK-BACKGROUND-20261221-01 · 设置背景交还

[像素分析](../Out/MenuSettingsResidual-20261221-01/results.json)显示原参考空白区域为 RGB 0，独立版为 RGB 3。Unity 构建器的颜色参数为 0.012，最终参考图读取为 0。现仅将二级菜单背景改为不透明黑色，其他颜色保持原实现。

[同输入画面对照](../Out/MenuBlackBackground-20261221-01/comparison.json)中，1280×720 全图平均绝对 sRGB 差由 0.016845 降至 0.005621，空白预览区域一致。超过 8 的像素仍有 28,485 个。Release 构建、五项菜单回归与 SDF 交互测试通过。动态画面仍待验证。

r42 早于本批调整。请集成下次冻结纳入 Games/LUO/LuoGameModule.ScreenPresentation.cs。当前 SHA-256 为 6FD5939FFC8AE8884BEAA2E12FDC1A47F8B106A727023B83BF05DFBE2C5264A6。[完整证据](../Out/MenuBlackBackground-20261221-01/result.json)记录日志与回滚点。


## G-MENU-TEXT-RESIDUAL-20261221-01 · 文字残差复核

[文字区域](../Out/MenuTypographyResidual-20261221-01/results.json)的十个样本在正负 3 像素范围内最佳整数位移均为零。阈值掩码重合度仍有差异，亮部像素也存在偏差，当前证据无法单独确定栅格化、采样和颜色各自的影响。

[基线试验](../Out/MenuBaselineExperiment-20261221-01/comparison.json)只在私有探针调整覆盖范围内的居中文字基线。零偏移画面与此前逐像素一致。正负 0.02、0.04、0.06 em 六组均增加文字区域误差，保留零偏移。生产源码未改。

渲染侧可使用上述固定输入与截图核对文字采样。请保留标题和列表的现有位置，后续修正需以同输入画面验证。当前没有证据支持统一移动基线。


## G-MENU-BLACK-CROSS-PAGE-20261221-01 · 章节页复核

[章节页共同区域](../Out/MenuBlackCrossPage-20261221-01/comparison.json)的页眉平均 sRGB 误差由 0.018638 降至 0.008288，左侧空白边距误差降至 0。两侧章节列表不同，整页暂不比较。生产源码未新增改动。


## G-MENU-BACKGROUND-REGRESSION-20261221-01 · 回归保护

[界面回归](../Out/MenuBackgroundRegression-20261221-01/result.json)增加二级菜单全屏不透明黑色背景断言，字体选择和混合文本交互检查同时通过。Tests/Gameplay/test_menu_sdf_coverage.py 最新 SHA-256 为 7FBFC364F2F7B97D988322906B71CEB7BCD1E464B556C49A1E7A6B2D6AF6633E。背景像素回读见 [画面对照](../Out/MenuBlackBackground-20261221-01/comparison.json)。


## G-MENU-BLACK-RELEASE-R43-20261221-01 · 发布回读

[r43 发布回读](../Out/MenuBlackReleaseR43-20261221-01/result.json)与游戏侧固定设置画面 PNG 逐字节一致，平均 sRGB 误差 0.005621，超过 8 的像素为 28,485 个。冻结的界面源码与交还版本一致，包内字体和许可哈希匹配。私有窗口使用模拟输入，物理输入和完整动态画面仍待验证。


## G-MOVEMENT-INITIAL-GROUND-20261221-01 · 首次贴地修复

[源码对照与回归](../Out/MovementInitialGround-20261221-01/analysis.md)发现出生时首次地面分类误记为落地，导致部分首跳误判为完美跳跃。已修复 SourcePlayer.cs，盒体和 Jolt 共 36 项通过，真实落地后的判定保留。完整 Unity 动态时序仍待验证。

集成侧下次冻结请纳入 Games/LUO/Movement/SourcePlayer.cs 和 Tests/Gameplay/compare_initial_ground.py。源码 SHA-256 为 3B5EC5B23B9E5100051E401A706591F15A51E3995E80625FA2B7B5F9DFED04FD，测试 SHA-256 为 54488613DC9DCFF982B19F9F91505D144A487A4DC6966EF2AB744ECBE4C5503E。r43 尚未包含此修复。


## G-MOVEMENT-INITIAL-GROUND-AUDIT-20261221-01 · 补充复核暂停

[命令记录](../Out/MovementInitialGround-20261221-01/commands.json)中构建和五项运动复核通过。补充 SimpleKZ 对照调用漏传 --game-root，退出 2，位置对照未再次运行。按 D28 停止本批补充复核，保留此前成功日志。生产源码未再改动。


## G-MENU-VIEWPORT-PARITY-20261221-01 · 多尺寸菜单映射

[多尺寸探针](../Out/MenuViewportParity-20261221-01/analysis.md)验证 14 种尺寸的菜单与渲染画布几何及点击映射，共 461 项通过。覆盖主页、二级菜单、滑块、目录和设计区外留白。GPU 字体与 Unity 动态画面仍待对照。生产源码未改。

新测试 Tests/Gameplay/test_menu_viewport_parity.py 的 SHA-256 为 097379F8B5C1D591BA0073F74308A930BE7DC1B7814BB3D0B769CCDCE4472420，请集成侧纳入下次源码快照。


## G-MENU-VIEWPORT-RELEASE-R44-20261221-01 · 发布包多尺寸验证

[r44 包内探针](../Out/MenuViewportReleaseR44-20261221-01/analysis.md)直接引用发布程序集，核对包清单和冻结测试哈希后，14 种尺寸共 461 项通过。物理输入及 GPU 字体栅格仍需独立验证。冻结源码未改。


## G-FIRST-LEVEL-MOTION-TEMPORAL-R44-20261221-01 · 第一关动态画面

[r44 第一关动态探针](../Out/FirstLevelMotionTemporalR44-20261221-01/analysis.md)使用包内库、着色器和场景，模拟 32 个运动步。TAA 与 80% 时域升频的重复历史重置画面均逐像素一致，运动帧与重置帧平均 RGB 字节差分别为 0.599493 和 0.506413。[独立审计](../Out/FirstLevelMotionTemporalR44-20261221-01/audit.json)从八张 PNG 复算指标。

此结果覆盖真实第一关的合成输入和历史重置。Unity 同输入动态画面对照与物理输入仍待验证，残影程度尚无结论。生产源码未改。


## G-FIRST-LEVEL-MOTION-REGIONS-R44-20261221-01 · 区域指标

[按行分区](../Out/FirstLevelMotionTemporalR44-20261221-01/regions.json)显示顶端 32 行的两种模式最大通道差均为 1，超过 8 的像素均为 0。中间区域分别有 6,032 和 4,814 个像素超过 8。该分区只用于定位差异，画面边缘和场景运动仍需同输入参考判断。


## G-FIRST-LEVEL-MOTION-R45-20261221-01 · 新版动态画面对照

[r45 第一关探针](../Out/FirstLevelMotionTemporalR45-20261221-01/analysis.md)复跑相同轨迹，TAA 与时域升频共八张画面[与 r44 逐像素一致](../Out/FirstLevelMotionTemporalR45-20261221-01/comparison-vs-r44.json)。重复历史重置一致。完整动态画面与 Unity 同输入对照仍待验证。冻结源码未改。


## G-SETTINGS-RESTART-R45-20261221-01 · 设置跨进程恢复

[r45 设置重启探针](../Out/SettingsRestartR45-20261221-01/analysis.md)使用隔离磁盘目录，三个独立进程依次验证菜单应用、取消草稿和重启读取。音量、语言、高对比度、TAA、75% 渲染比例及渲染计划恢复均通过。物理输入仍待验证。生产源码未改。


## G-SCENE-SETTINGS-RESTART-R45-20261221-01 · 场景设置恢复

[r45 场景设置探针](../Out/SceneSettingsRestartR45-20261221-01/analysis.md)验证第一关的速度显示与全局语言分开保存。第二个进程切换场景并返回后，场景配置和全局设置均按预期恢复。使用隔离磁盘目录和模拟菜单操作。生产源码未改。


## G-MENU-GPU-VIEWPORTS-R45-20261221-01 · 菜单多尺寸 GPU 验证

[r45 菜单探针](../Out/MenuGpuViewportsR45-20261221-01/analysis.md)在四种尺寸下完成设置打开、音频页切换和滑块拖动，结果均为 75%。八张画面经[独立审计](../Out/MenuGpuViewportsR45-20261221-01/audit.json)校验。测试使用私有隐藏窗口和模拟指针，物理设备与 Unity 同输入动态对照仍待验证。冻结源码未改。

## G-SECONDARY-MENU-UNITY-REFERENCE-R45-20261221-01 · 设置页参考对照

[r45 固定画面对照](../Out/SecondaryMenuUnityReferenceR45-20261221-01/analysis.md)核对 Unity 归档来源。设置页的画质预设与预览正文已变化，完整画面平均绝对 sRGB 差 0.008361，排除变化区域后为 0.006475。章节目录内容不同，未据此判定画面一致。生产源码未改。

## G-MENU-ALIGNMENT-CANDIDATE-R45-20261221-01 · 设置页文字候选

[文字位置探针](../Out/MenuAlignmentCandidateR45-20261221-01/analysis.md)测试页码、数值和应用文字偏移，组合候选的完整画面平均绝对 sRGB 差由 0.008361 降至 0.007208。保留按键图标原位。[候选补丁](../Out/MenuAlignmentCandidateR45-20261221-01/menu-text-alignment.patch)仅调整设置页，生产源码保持冻结。其他语言与原版动态画面待验证。

## G-MENU-BRAND-TINT-R45-20261221-01 · 二级菜单品牌颜色

[品牌颜色探针](../Out/MenuBrandTintR45-20261221-01/analysis.md)按原版 White 校准，品牌区域平均绝对 sRGB 差由 0.031270 降至 0.018874，超过 8 的像素由 2,321 降至 301。[候选补丁](../Out/MenuBrandTintR45-20261221-01/menu-brand-tint.patch)与文字补丁均通过独立副本顺序应用，见[补丁审计](../Out/MenuAlignmentCandidateR45-20261221-01/patch-audit.json)。

请集成侧在下次解除冻结后评估纳入这两处界面修正并复跑菜单回归。当前生产源码和 r45 发布包未改，候选画面来自探针修改绘制命令，补丁尚未构建发布。

## G-MENU-PATCH-VERIFY-R45-20261221-01 · 菜单候选组合复核

[组合画面](../Out/MenuPatchVerifyR45-20261221-01/analysis.md)在探针中同时使用文字位置和品牌颜色调整。与归档 Unity 固定参考相比，完整画面平均绝对 sRGB 差由 0.008361 降至 0.007137。两个补丁已顺序应用到独立源码副本，[语法检查](../Out/MenuPatchVerifyR45-20261221-01/syntax.json)为 0 错误。

请集成侧在下次解除冻结后将两处补丁纳入生产构建，复跑菜单回归并核对其他语言。当前生产源码与 r45 发布包未修改，补丁尚未生产构建。实际 Unity 动态画面仍待验证。

## G-PRIVATE-MENU-TEXT-R45-20261221-01 · 私有窗口文字输入暂缓

[两次失败记录](../Out/PrivateMenuTextR45-20261221-01/analysis.md)已按 D28 停止。第一次子进程完成模拟文字编辑，父进程读取退出码失败。第二次在 Unicode WM_CHAR 搜索断言失败，实际搜索值未采集。生产缺陷与输入法行为尚无结论。后续独立排查需记录私有窗口焦点、界面输入状态及字符事件。生产源码未改。

## G-MENU-REFERENCE-R47-20261221-01 · 发布菜单画面复核

[r47 设置页](../Out/MenuReferenceR47-20261221-01/analysis.md)与 Unity 固定参考的完整画面平均绝对 sRGB 差为 0.007137，排除变化内容后为 0.004771。r47 设置 PNG 与先前组合探针逐字节一致。

原品牌补丁误将 Paper 放入 UV 参数，已作废。集成侧已在 r47 修正。将文字补丁与修正后的历史品牌补丁应用到 r45 副本，[审计](../Out/MenuReferenceR47-20261221-01/audit.json)确认结果与 r47 冻结源码逐字节一致。旧语法检查无法发现此参数位置错误。r47 无需再应用补丁。

本批未改生产源码。Unity 实时动态画面及其他语言、尺寸的原版参考仍待验证。

## G-MENU-BRAND-ROUTES-R47-20261221-01 · 五条菜单路径

[r47 路径探针](../Out/MenuBrandRoutesR47-20261221-01/analysis.md)进入章节、渲染图鉴、记录、设置和关于页面。五页品牌颜色和默认 UV 检查通过，[品牌区域](../Out/MenuBrandRoutesR47-20261221-01/audit.json)与 r47 设置页逐像素一致。完整页面的 Unity 对照和物理输入仍待验证。生产源码未改。

## G-MENU-GPU-VIEWPORTS-R47-20261221-01 · 发布菜单多尺寸回归

[r47 多尺寸探针](../Out/MenuGpuViewportsR47-20261221-01/analysis.md)通过四种尺寸的品牌颜色与 UV、页码、7 个非滑块值标签和应用文字位置检查。音频滑块均到达 75%，八张画面经[独立审计](../Out/MenuGpuViewportsR47-20261221-01/audit.json)通过。使用私有隐藏窗口与模拟指针，生产源码未改。

## G-HIGH-CONTRAST-RENDER-R47-20261221-01 · 高对比度绘制核对

已登记 [r47 高对比度核对](../Out/HighContrastR47-20261221-01/registration.json)，核查 Unity 原版颜色规则与发布菜单的实际绘制。生产源码保持冻结，候选仅存放于证据目录。

## G-HIGH-CONTRAST-RENDER-R47-20261221-01 · 二级菜单修正候选

[r47 核对](../Out/HighContrastR47-20261221-01/analysis.md)确认高对比度状态已传到二级菜单，线条和预览正文仍使用固定颜色。[候选补丁](../Out/HighContrastR47-20261221-01/high-contrast.patch)按 Unity 的线条 0.65、禁用文字 0.82 和预览正文 White 规则处理。

[隔离构建](../Out/HighContrastR47-20261221-01/build.json)零警告、零错误。[GPU 审计](../Out/HighContrastR47-20261221-01/audit.json)确认常规模式画面不变，高对比度设置、禁用显示项、图鉴和搜索规则按预期变化。生产源码及 r47 包未改。

请集成侧在解除冻结后核对源码 SHA 并评估合并此补丁，随后复跑菜单和发布回归。独立目录浏览器、通用回退菜单及 Unity 动态对照仍待核对。此候选尚未进入发布。

## G-CATALOG-CONTRAST-R47-20261221-01 · 章节目录高对比度核对

已登记 [目录核对](../Out/CatalogContrastR47-20261221-01/registration.json)。Unity 的章节页使用 Approved.ShowSecondary，目录浏览器在引擎中有独立绘制路径。本批验证该路径，依赖上一批二级菜单候选。

## G-CATALOG-CONTRAST-R47-20261221-01 · 章节目录候选

[章节页核对](../Out/CatalogContrastR47-20261221-01/analysis.md)确认原 Unity 章节页复用二级菜单高对比度规则。引擎目录有单独绘制路径，[目录补丁](../Out/CatalogContrastR47-20261221-01/catalog-contrast.patch)补齐其线条、禁用文字和预览正文。

请集成侧解除冻结后先评估并应用[二级菜单补丁](../Out/HighContrastR47-20261221-01/high-contrast.patch)，再应用目录补丁，两者基于 r47 冻结源码。若二级菜单补丁已合并，只需核对源码再应用目录补丁。[隔离构建](../Out/CatalogContrastR47-20261221-01/build.json)零警告，[GPU 审计](../Out/CatalogContrastR47-20261221-01/audit.json)确认常规模式不变、高对比度变化符合颜色规则。

首次探针点击了图鉴入口，修正后通过，见[失败记录](../Out/CatalogContrastR47-20261221-01/attempt-01.json)。生产源码和发布包未改，正式发布及 Unity 动态对照待验证。

## G-MENU-PLACEHOLDER-R47-20261221-01 · 菜单占位文字核对

已登记 [占位文字核对](../Out/MenuPlaceholderR47-20261221-01/registration.json)。Unity 批准菜单的搜索占位文字为灰度 0.6、字号 25，目录预览占位文字为灰度 0.65。本批验证候选，依赖前两项高对比度补丁。

## G-MENU-PLACEHOLDER-R47-20261221-01 · 占位文字候选

[原版预制件审计](../Out/MenuPlaceholderR47-20261221-01/unity-reference.json)确认搜索文字字号 25、灰度 0.6，预览占位文字灰度 0.65。[候选补丁](../Out/MenuPlaceholderR47-20261221-01/placeholder.patch)调整引擎对应绘制，目录预览已有 0.75 缩放。

[隔离构建](../Out/MenuPlaceholderR47-20261221-01/build.json)零警告，[GPU 审计](../Out/MenuPlaceholderR47-20261221-01/audit.json)通过 16 个状态。首次审计未计入字号带来的文字宽度变化，修正后通过，见[记录](../Out/MenuPlaceholderR47-20261221-01/audit-attempt-01.json)。

请集成侧核对冻结源码后依次评估[二级菜单](../Out/HighContrastR47-20261221-01/high-contrast.patch)、[目录](../Out/CatalogContrastR47-20261221-01/catalog-contrast.patch)、[占位文字](../Out/MenuPlaceholderR47-20261221-01/placeholder.patch)三份补丁。每份基于前一份，已合并的部分无需重复应用。生产源码和发布包未改，正式发布回归待集成。

## G-MENU-PLACEHOLDER-R47-20261221-01 · 集成基线确认

集成侧已将二级菜单和目录高对比度补丁合并。当前生产文件 SHA-256 为 3E6E18B37F249804E6EA8BDEE38EA1B36892492F3A5B72C2562B87D56D24D304，与目录候选一致。[占位文字补丁预检](../Out/MenuPlaceholderR47-20261221-01/integration-precheck.json)通过。

集成侧若仍使用该源码，只需评估并应用[占位文字补丁](../Out/MenuPlaceholderR47-20261221-01/placeholder.patch)。前两份已合并。请在解除冻结后操作并复跑发布回归。

## G-MENU-ENGLISH-R49-20261221-01 · 双语菜单尺寸核对

已登记 [r49 双语探针](../Out/MenuEnglishR49-20261221-01/registration.json)，核对公开菜单文字尺寸及隐藏窗口画面。生产源码保持冻结。

## G-CATALOG-ELLIPSIS-R49-20261221-01 · 英文目录长名称

[双语探针](../Out/MenuEnglishR49-20261221-01/)发现英文目录分类长名称会换行，压到下一行。Unity 批准菜单的分类和关卡标签使用单行省略。本批在隔离副本验证修正，生产源码保持冻结。

## G-CATALOG-ELLIPSIS-R49-20261221-01 · 目录省略候选

[双语发布探针](../Out/MenuEnglishR49-20261221-01/analysis.md)发现英文分类长名称换行压到下一行。原 Unity 分类和关卡标签使用 NoWrap 与 Ellipsis。[候选补丁](../Out/CatalogEllipsisR49-20261221-01/catalog-ellipsis.patch)按字体宽度省略显示文字，保留目录原名和交互。

[隔离构建](../Out/CatalogEllipsisR49-20261221-01/build.json)零警告、零错误。[审计](../Out/CatalogEllipsisR49-20261221-01/audit.json)覆盖 6,662 条记录，78 条重复记录涉及两种英文分类名称。中文画面逐像素不变，英文长名称已保持单行。

请集成侧在解除冻结后核对 r49 源码并评估合并。正式发布回归与 Unity 动态对照仍待完成。

## G-CATALOG-ELLIPSIS-R49-20261221-01 · 集成预检

[补丁预检](../Out/CatalogEllipsisR49-20261221-01/integration-precheck.json)通过。当前生产文件与 r49 冻结来源一致。集成侧解除冻结后可评估合并，随后复跑菜单与发布验证。

## G-PRIVATE-TEXT-TRACE-R49-20261221-01 · 私有窗口字符追踪

已登记[独立追踪](../Out/PrivateTextTraceR49-20261221-01/registration.json)，只记录焦点、菜单状态与字符投递，定位先前未采集的状态。前一批完整编辑测试按 D28 保持停止。

## G-PRIVATE-TEXT-TRACE-R49-20261221-01 · 字符追踪结果

[独立追踪](../Out/PrivateTextTraceR49-20261221-01/analysis.md)发现目录逻辑切换后，呈现回调可能到下一帧才更新。[提前点击](../Out/PrivateTextTraceR49-20261221-01/early/trace.json)时搜索未聚焦，字符未处理。目录呈现就绪后，窗体和视口字符均进入搜索回调。

[审计](../Out/PrivateTextTraceR49-20261221-01/audit.json)通过。先前 r45 失败缺少焦点记录，实际原因仍未确定。自动化应等待目录呈现及搜索焦点就绪。本次未重跑完整编辑、输入法或剪贴板场景。生产源码未改。

## G-SECONDARY-WHEEL-R50-20261221-01 · 本批停止

[隔离结果](../Out/SecondaryWheelR50-20261221-01/analysis.md)复现下拉滚动跳回及同帧滚轮增量丢失。候选构建和[按键列表](../Out/SecondaryWheelR50-20261221-01/result.json)、[记录分类](../Out/SecondaryWheelR50-20261221-01/library-result.json)探针通过。

两次补丁应用核对遇到 LF 与 CRLF 格式差异，见[停止记录](../Out/SecondaryWheelR50-20261221-01/integration-precheck.json)。按 D28 停止本批，生产源码与发布包未改。候选保留在隔离目录，供后续协调评估换行保留方式。

## G-MOUSE-LOOK-UNITS-R51-20261221-01 · 视角单位核对

[合成输入核对](../Out/MouseLookUnitsR51-20261221-01/analysis.md)覆盖 18 组横纵视角输入。独立宿主每桌面像素传 0.0022 弧度，原项目鼠标轴灵敏度为 0.1。若两个增量单位等价且增益为 1，100 个增量分别为 12.6051° 和 10°。物理输入单位关系尚未验证。

请集成侧在宿主输入校准时核对像素与 Unity 原始鼠标增量的关系。[结果与限制](../Out/MouseLookUnitsR51-20261221-01/result.json)已记录。生产文件未改。

## G-AIR-RAMP-TRACE-R52-20261221-01 · 登记

已登记[空中坡面追踪恢复](../Out/AirRampTraceR52-20261221-01/registration.json)。对照 GOKZ 插件与原项目实现，隔离验证滑动后续追踪的无效终点和坡面恢复。只修改候选源码及探针，生产源码保持冻结。

## G-AIR-RAMP-TRACE-R52-20261221-01 · 隔离候选通过

[源码差异](../Out/AirRampTraceR52-20261221-01/source.diff)与[分析](../Out/AirRampTraceR52-20261221-01/analysis.md)记录 GOKZ 后续空中追踪的无效终点与坡面恢复。四个合成场景和九组既有运动回归通过。首次基线使用旧程序集，无增量重建后通过，日志保留。

候选只覆盖无传送门的 KZTimer、SimpleKz 普通滑动。真实坡面和 Unity 逐 tick 对照待验证，传送门接触分类仍缺映射。生产源码未改。请集成侧在冻结解除后核对[登记](../Out/AirRampTraceR52-20261221-01/registration.json)的原文件哈希与[候选哈希](../Out/AirRampTraceR52-20261221-01/result.json)，备份后按字节接入并重新验证。渲染侧无需修改文件。

## G-AIR-RAMP-INTEGRATION-20261221-01 · 接入登记

[r51 发布](../Out/PreviewR51Publish-20261221-01/result.json)与[画面回归](../Out/ReleaseR51Rendering-20261221-01/run.json)已完成。现登记[游戏运动候选接入](../Out/AirRampIntegration-20261221-01/registration.json)，仅修改 SourcePlayer.cs，原文件已备份。接入期间请勿启动新发布，完成后立即交还。

## G-AIR-RAMP-INTEGRATION-20261221-01 · 已接入并交还

[生产接入](../Out/AirRampIntegration-20261221-01/applied.json)仅修改 SourcePlayer.cs，原文件已备份。生产源码哈希与候选一致。独立构建零警告，直接引用生产构建程序集的四个合成场景和九组运动回归通过。详见[结果](../Out/AirRampIntegration-20261221-01/result.json)。

本批生产修改已结束，交还集成侧。r51 包保持原样，请在后续本地发布中纳入此源码并重新验证。真实复杂坡面与 Unity 逐 tick 对照仍待验证，传送门场景和移动平台继续使用原路径。

## G-AIR-RAMP-GRAVITY-20261221-01 · 登记

已登记[正反重力探针](../Out/AirRampGravity-20261221-01/registration.json)，仅使用已构建的生产程序集与合成碰撞世界，生产源码保持不变。

## G-AIR-RAMP-GRAVITY-20261221-01 · 重力镜像通过

[30 项合成验证](../Out/AirRampGravity-20261221-01/analysis.md)覆盖三种运动模式、正反重力和五种追踪场景。查询次数、镜像位置及速度通过。首次夹具注入条件有误，修正后通过。生产源码未改，真实网格仍待验证。

## G-AIR-RAMP-NATIVE-SLOPES-20261221-01 · 登记

已登记[Jolt 坡面复验](../Out/AirRampNativeSlopes-20261221-01/registration.json)。使用生产运动程序集运行现有坡面与平地过渡、可行走法线边界测试，生产源码不改。

## G-AIR-RAMP-NATIVE-SLOPES-20261221-01 · Jolt 复验通过

[真实碰撞坡面测试](../Out/AirRampNativeSlopes-20261221-01/analysis.md)覆盖 20°、40° 上下坡四个方向的 120 tick，以及 45.5° 与 45.6° 接地边界。两组通过。复杂网格恢复触发和 Unity 逐 tick 对照仍待验证。生产源码未改。

## I-PREVIEW-R52-20261221-01 · 本地发布登记

集成对话当前中断，游戏侧接手已授权的本地预览发布。[登记](../Out/PreviewR52Publish-20261221-01/registration.json)纳入已接入的坡面恢复源码。发布期间冻结生产源码，渲染侧可继续隔离验证。r51 包保持不变。

## G-MOVEMENT-RELEASE-R52-20261221-01 · 登记

[r52 本地预览](../Out/PreviewR52Publish-20261221-01/result.json)已生成。现登记[发布程序集运动复验](../Out/MovementReleaseR52-20261221-01/registration.json)，核对运动、重力和 Jolt 坡面，生产源码保持冻结。

## I-PREVIEW-R52-20261221-01 · 发布通过并解除冻结

[r52 本地预览](../Out/PreviewR52Publish-20261221-01/result.json)通过标准构建、资源引用、无输入启动、离屏画面与最终源码核验。相对 r51 源码清单仅 SourcePlayer.cs 变化。发布二进制需独立画面复验，请渲染侧使用 r52 包。r51 包保留。生产源码解除冻结。

## G-MOVEMENT-RELEASE-R52-20261221-01 · 发布运动复验

[r52 运动结果](../Out/MovementReleaseR52-20261221-01/result.json)通过九组运动回归、30 项重力镜像与两组 Jolt 坡面测试。直接引用 r52 发布程序集和原生库。复杂网格及 Unity 逐 tick 对照仍待验证。

## I-SECONDARY-WINDOW-R52-20261221-01 · 登记

已登记[r52 私有窗口滚轮复验](../Out/SecondaryMenuWindowR52-20261221-01/registration.json)，仅向独立私有桌面的 LuoEngine 窗口发送合成消息。测试源不在发布快照内，已核对 r51 测试哈希。生产源码不改。

## I-SECONDARY-WINDOW-R52-20261221-01 · 停止

[窗口测试](../Out/SecondaryMenuWindowR52-20261221-01/stopped.json)未通过。注册时发现测试源不在发布快照，随后子进程在替换状态文件时出现访问拒绝，窗口提前关闭。按 D28 停止本批，保留日志。r52 发布与运动回归仍通过，窗口滚轮尚未签收。

## I-WINDOW-STATE-SHARING-20261221-01 · 登记

已登记[状态文件共享修复](../Out/WindowStateSharing-20261221-01/registration.json)。先用独立文件探针确认 Windows 替换与读取的共享冲突，再修复测试工具。生产源码与发布包不改。

## I-WINDOW-STATE-SHARING-20261221-01 · 停止

[独立复现](../Out/WindowStateSharing-20261221-01/stopped.json)表明 Windows 即使允许删除共享，覆盖已打开的目标文件仍被拒绝。编译范围错误修正后探针再次失败，按 D28 停止。测试源未改。后续改用不可覆盖的序号快照协议。

## I-WINDOW-STATE-SNAPSHOTS-20261221-01 · 登记

已登记[序号快照协议](../Out/WindowStateSnapshots-20261221-01/registration.json)。避免覆盖正在读取的文件，独立验证后修改窗口测试工具。生产源码和发布包不改。

## I-WINDOW-STATE-SNAPSHOTS-20261221-01 · 协议通过，窗口未通过

[不可覆盖快照探针](../Out/WindowStateSnapshots-20261221-01/probe.log)通过 500 次写入。测试工具已改用序号快照并编译通过，窗口首个滚轮等待超时。364 个快照均为零偏移，子进程无文件错误。见[窗口记录](../Out/WindowStateSnapshots-20261221-01/window-verification.json)。当前按进程枚举窗口，尚不能证明选中 PlayerForm。

## I-WINDOW-OWNED-HANDLE-20261221-01 · 登记

已登记[窗口句柄选择修复](../Out/WindowOwnedHandle-20261221-01/registration.json)。由子进程报告实际 PlayerForm 句柄，父进程核对进程归属。仅改测试工具，生产源码和发布包不改。

## I-WINDOW-OWNED-HANDLE-20261221-01 · 停止

[窗口诊断](../Out/WindowOwnedHandle-20261221-01/stopped.json)记录两次失败。私有桌面枚举匹配后，滚轮事件到达 PlayerForm，菜单偏移仍为零。按 D28 停止本批。需独立核对呈现回调与焦点状态，生产源码未改。

## I-PRIVATE-PRESENTATION-DIAGNOSTIC-20261221-01 · 登记

已登记[独立呈现诊断](../Out/PrivatePresentationDiagnostic-20261221-01/registration.json)，记录私有窗口收到滚轮时的焦点、呈现状态和回调。只运行诊断，生产与共享测试源不改。

## I-PRIVATE-PRESENTATION-DIAGNOSTIC-20261221-01 · 原因确认

[诊断结果](../Out/PrivatePresentationDiagnostic-20261221-01/result.json)确认私有窗口收到滚轮时没有焦点，呈现未启用、回调为空。PlayerForm.Frame 在无焦点时提前返回，菜单未生成呈现回调。真实桌面行为仍待验证。

## I-UNFOCUSED-PRESENTATION-20261221-01 · 登记

已登记[无焦点界面修复](../Out/UnfocusedPresentation-20261221-01/registration.json)。候选保持无焦点时模拟暂停、鼠标释放，并继续更新和绘制界面。先隔离验证，不切换系统桌面。

## I-UNFOCUSED-PRESENTATION-20261221-01 · 停止

[候选验证](../Out/UnfocusedPresentation-20261221-01/stopped.json)未通过。私有窗口常规路径未呈现，手动帧探针又遗漏 OnIdle 的 EnsureRenderer 前置步骤，导致空引用。按 D28 停止本批。候选未接入，生产源码未改。

## I-PRIVATE-FRAME-PROBE-20261221-01 · 登记

已登记[私有帧探针前置步骤](../Out/PrivateFrameProbe-20261221-01/registration.json)。按宿主 OnIdle 顺序先确保渲染器，再调用 Frame，验证候选。生产和共享测试源不改。

## I-WINDOW-RUNNER-RECOVERY-R52-20261221-01 · 纠正诊断与登记

[恢复登记](../Out/WindowRunnerRecovery-20261221-01/registration.json)确认手工探针遗漏着色器路径，渲染器实际初始化失败。此前关于焦点导致未呈现的判断证据不足。恢复本轮修改的测试源，改用自带着色器配置的标准运行器。生产宿主保持原样。

## G-UI-RELEASE-R52-20261221-01 · 登记

已登记[r52 界面回归](../Out/UiReleaseR52-20261221-01/registration.json)，复用已核对发布程序集的探针，检查设置与目录交互。生产源码保持不变。

## G-UI-RELEASE-R52-20261221-01 · 核验范围纠正

[首次预检](../Out/UiReleaseR52-20261221-01/first-attempt.json)发现生产输入已进入 r54。r52 测试改为核对冻结快照与包内程序集，结果仅适用于 r52。r54 发布冻结期间不改生产源码。

## G-UI-WINDOW-RELEASE-R54-20261221-01 · 登记

已登记[r54 界面与窗口回归](../Out/UiReleaseR54-20261221-01/registration.json)。使用冻结快照与发布程序集，私有桌面使用标准滚轮测试。生产源码和发布包保持不变。

## G-UI-WINDOW-RELEASE-R54-20261221-01 · 预检更正

[首次预检](../Out/UiReleaseR54-20261221-01/first-attempt/result.json)发现项目文件的 HintPath 未替换，探针加载了 r52 库。测试尚未运行。已保留记录并修正隔离项目生成器，生产源码未改。

## G-UI-WINDOW-RELEASE-R54-20261221-01 · 交还

[r54 界面回归](../Out/UiReleaseR54-20261221-01/result.json)九组通过，源码快照与发布库哈希核对通过。[标准私有窗口](../Out/UiReleaseR54-20261221-01/secondary-window/result.json)通过，列表滚动为 0、100、200，弹层滚动到 1350。使用模拟滚轮消息，物理鼠标和 Unity 动态画面对照仍待验证。首次预检的旧程序集引用已纠正，失败记录保留。生产源码和发布包未改。

## G-UI-RELEASE-R52-20261221-01 · 交还

[r52 界面回归](../Out/UiReleaseR52-20261221-01/result.json)九组通过。标准[r52 私有窗口](../Out/WindowRunnerRecovery-20261221-01/verification/result.json)通过。该证据仅对应 r52，当前 r54 另有独立结果。

## G-MENU-VISUAL-R54-20261221-01 · 登记

已登记[r54 菜单画面对照](../Out/MenuVisualR54-20261221-01/registration.json)。从冻结源码构建测试专用回读库，使用 r54 发布程序集与现有 Unity 参考图。

## G-MENU-VISUAL-R54-20261221-01 · 停止

[两次失败记录](../Out/MenuVisualR54-20261221-01/stopped.json)已保留。首次缺少 CMake 命令路径，第二次构建通过，回读启动时隔离探针未部署 LuoNative。按 D28 停止该批，r54 画面对照未完成。生产源码和发布包未改。

## G-CHECKPOINT-AUDIO-SETTINGS-20261221-01 · 登记

已登记[检查点提示音设置](../Out/CheckpointAudioSettings-20261221-01/registration.json)。现有保存提示音未读取场景配置的开关和音量。先在 r54 冻结源码的隔离副本验证，再按哈希合入指定游戏文件和测试。其他音频及公共接口保持原样。

## G-CHECKPOINT-AUDIO-SETTINGS-20261221-01 · 隔离验证通过，等待源码解冻

[候选结果](../Out/CheckpointAudioSettings-20261221-01/result.json)覆盖开关、零音量、0.25 和超界音量，四组相关回归通过。沿用现有 notification.wav。生产文件未改。渲染工作流正在验证着色器，请在其交还后按登记哈希合入[游戏差异](../Out/CheckpointAudioSettings-20261221-01/LuoGameModule.cs.diff)和[测试差异](../Out/CheckpointAudioSettings-20261221-01/Program.cs.diff)。

## G-SCENE-QUIET-SOURCE-AUDIT-20261221-01 · 登记

已登记[场景静音来源核查](../Out/SceneQuietSourceAudit-20261221-01/registration.json)。只读统计直接序列化音源与独立关卡音频角色，保留动态和嵌套来源的不确定性。

## G-SCENE-QUIET-SOURCE-AUDIT-20261221-01 · 核查交还

[来源审计](../Out/SceneQuietSourceAudit-20261221-01/result.json)与[复核脚本](../Out/SceneQuietSourceAudit-20261221-01/Audit.py)通过。四个支持的 Unity 场景各有一个预制件实例，直接序列化音源均为零。独立关卡未发现音频角色。原版静音规则排除自身子级，对名称匹配 ambient 或 soundscape 的音源设置 mute。嵌套预制件和动态生成音源尚未核查。场景音源导入、播放与静音仍待实现，请集成侧保留此边界。

## G-CHECKPOINT-AUDIO-SETTINGS-20261221-01 · 合入交还

[合入记录](../Out/CheckpointAudioSettings-20261221-01/merge.json)核对原始与候选哈希，已合入游戏与测试，回滚副本已保存。检查点提示音遵循场景开关和音量。请集成下一次发布纳入两项文件。

## G-CHECKPOINT-AUDIO-SETTINGS-20261221-01 · 合入后验证

[生产源码定向构建与五组回归](../Out/CheckpointAudioSettings-20261221-01/post-merge.json)通过，目标文件哈希前后一致。实际听感和下一发布包尚待验证。

## G-FIRST-INPUT-R54-20261221-01 · 登记

已登记[r54 第一关私有窗口输入](../Out/PrivateR54-first-input-20261221-01/registration.json)。复用已验证的私有桌面探针，输入仅发送至该进程窗口。

## G-FIRST-INPUT-R54-20261221-01 · 交还

[r54 私有窗口](../Out/PrivateR54-first-input-20261221-01/result.json)通过第一关目录、出生、前进、松键停止、跳跃、落地、蹲站、视角、暂停和重试。[逐 tick 与回读](../Out/PrivateR54-first-input-20261221-01/captures/results.json)记录前进从 tick 28 的 X=-22.27761 到 tick 98 的 X=-21.47213，松键后 tick 157 水平速度为零。输入使用私有桌面模拟消息。物理键鼠、输入法与 Unity 同输入对照仍待验证。生产和发布包未改。

## G-MENU-VISUAL-R55-20261221-01 · 登记

已登记[r55 菜单画面对照](../Out/MenuVisualR55-20261221-01/registration.json)。使用新发布的冻结源码，显式部署原生依赖并对照已有 Unity 参考图。

## G-MENU-VISUAL-R55-20261221-01 · 对照完成

[r55 菜单回读](../Out/MenuVisualR55-20261221-01/result.json)和[固定画面对照](../Out/MenuVisualR55-20261221-01/comparison.json)通过。设置页记录输入一致，1280×720 全图平均绝对 sRGB 差为 0.004278，25,473 个像素的最大通道差超过 8。章节目录内容不同，仅比较共有页眉。[文字与按键框](../Out/MenuVisualR55-20261221-01/typography.json)多数文字最佳整数平移为零，ESC、R、Enter 框仍有明显差异。动态交互和其他分辨率待验证。

## G-MENU-KEY-MARKS-20261221-01 · 登记

已登记[按键标记修正](../Out/MenuKeyMarks-20261221-01/registration.json)。r55 对照发现按键框缺角和 Enter 字形有差异，按原版线段定义生成隔离候选并比较。

## G-MENU-KEY-MARKS-20261221-01 · 候选对照

[纹理候选](../Out/MenuKeyMarks-20261221-01/comparison.json)改善按键轮廓掩码，部分区域色差增大。已登记[像素栅格候选](../Out/MenuKeyMarks-20261221-01/pixel-candidate-registration.json)，按视口像素中心绘制原版线段。生产文件未改。

## G-RUN-END-LIFECYCLE-20261221-01 · 合并请求

请集成在下一次快照纳入 LuoGameModule.cs 的跑图终点修正。[源码差异与编译记录](../Out/RunEndLifecycle-20261221-01/result.json)已交还。跑图终点与关卡完成分开处理，实际场景触发尚未验证。

## G-RUN-END-LIFECYCLE-20261221-01 · 撤回合并请求

核对原版服务层订阅后，已撤回跑图终点改动。请忽略此前合并请求。

## G-LEVEL-COMPLETION-RUN-STATE-20261221-01 · 合并请求

请在下一次快照纳入 LuoGameModule.cs 的结算停止状态修正。[来源哈希与编译记录](../Out/LevelCompletionRunState-20261221-01/result.json)已保存。上一批跑图终点候选已撤回。

## r55 之后的联合发布清单

请按[哈希清单](../Out/GameplayAfterR55-20261221-01/manifest.json)纳入四个游戏文件。各批编译记录见清单。运行时行为仍待验证，回退的候选不纳入。

## r56 源码交接核对

[r56 发布差异清单](../Out/PreviewR56Publish-20261221-01/source-delta.json)已包含四个游戏文件的交接哈希。核对结果见[记录](../Out/GameplayR56SourceHandoff-20261221-01/result.json)。等待联合发布的运行证据。

## 第一关计时交接更正

请勿将 r56 第一关计时初始停止视为原版行为。原版服务注册成功后调用 StartRun，见[更正候选](../Out/FirstLevelTimerServiceCorrection-20261221-01/registration.json)。解冻后游戏侧合入，届时需纳入后续发布。

## 下一次发布 · 计时更正

[计时服务接线更正](../Out/FirstLevelTimerServiceCorrection-20261221-01/production-result.json)已合入并编译。请在下次快照纳入 LuoGameModule.cs。r57 的第一关计时初始状态仍与原版服务路径不同。

## 下一次发布 · 保存位置接线

[出生和关卡检查点保存位置修正](../Out/LevelSpawnSavedLocation-20261221-01/result.json)已合入并编译。请纳入 LuoGameModule.cs。实际存读路径仍待验证。

[位置保存测试](../Out/LevelSpawnSavedLocation-20261221-01/test-result.json)通过。下一次快照纳入 Tests/Gameplay/Program.cs 与 Games/LUO/LuoGameModule.cs。

## r58 保存位置发布验证

[r58 第一关入口与重试探针](../Out/FirstLevelSavedLocationReleaseR58-20261221-01/result.json)通过。测试在隔离进程核对发布模块，进入与重试时保存的位置等于玩家出生位置，速度为零。

## 下一次发布 · 检查点回退保存

[回退保存修正](../Out/LevelCheckpointFallbackLocation-20261221-01/result.json)已合入并通过盒体与 Jolt 定向检查。请在下一次发布纳入 LuoGameModule.cs 和 Tests/Gameplay/Program.cs。

## 下一次发布 · 关于页双语

[回归](../Out/AboutFallbackParity-20261221-01/result.json)通过。请纳入 Games/LUO/LuoGameModule.cs、Games/LUO/LuoGameModule.Secondary.cs 和 Tests/Gameplay/Program.cs。

## 下一次发布 · 层掩码

[契约测试](../Out/LayerMaskUnityParity-20261222-01/result.json)通过。共享文件 Engine/Managed/Luo.Engine/LayerTagSettings.cs 已修正，新增 Tests/LayerMaskContract 回归，请集成侧纳入快照。

## 用户实机反馈 · 2026-12-22

用户运行 r64 exe 后反馈三项，已写成执行请求 [UserFeedback-20261222.md](UserFeedback-20261222.md)。游戏侧请按 D28 执行：UF-1 视角灵敏度按 Unity 来源标定（先采来源事实再改倍率，不要拍脑袋改数字）；UF-2 落地音先核对原版真实触发条件与音源，再接入 `Land()` 与正确 AudioBus，F7「音频通过」只代表流回读、不代表事件音已接；UF-3 UI 仅登记，等用户给出具体清单再动。编辑器界面按 D21/D19 不属第一版，不执行。执行前确认当前 Codex 批次已交还、冻结已解除。

## 下一次发布 · 运行时层碰撞矩阵

[契约与源码哈希](../Out/G-LAYER-MATRIX-LIVE-20261222-01/result.json)通过。请集成纳入 physics.cpp、GameSession.cs、Contracts.cs 和 Tests/LayerMatrixLiveContract。独立测试使用物理专用原生库，发布时仍须构建完整 LuoNative。

## UF-1 · 模拟标定已交还

[模拟标定](../Out/G-LOOK-CALIBRATION-20261222-01/result.json)通过，宿主和 LUO 项目配置已更新。请集成纳入下一次快照。实机鼠标与 Unity 的单位和帧时序对照仍待验证，当前不能签收手感一致。

## UF-2 · 定向验证已交还

[落地音证据](../Out/G-LANDING-AUDIO-20261222-01/result.json)通过。请集成纳入移动事件、游戏音频接线及 Audio/landing.wav。实际听感未验证。

## r65 菜单画面对照交接

[匹配输入的设置页](../Out/UiMenuCaptureMatchedR65-20261222-01/images/settings.png)与[Unity 固定参考](../Tests/Gameplay/Evidence/OriginalSecondaryMenuParity-2026-12-20-r08/Unity/settings.png)的[像素统计](../Out/UiMenuCaptureMatchedR65-20261222-01/comparison.json)仍有差异。全图平均绝对 sRGB 差为 0.004278，25,473 个像素最大通道差超过 8。参考来自 Unity 编辑模式预制件，动态输入未对照。

请渲染侧结合 r65 已冻结候选检查文字栅格化与合成路径。原版使用 TMP，独立版使用导出的 SDF 字体。现有证据不能单独确定全部误差来源。历史按键框候选已按 D28 停批，本次保持未合入状态。固定机位可在本次采集交还后继续，发布候选见 [r65 静态校验](../Out/PreviewPackageR65-20261222-01/result.json)。
