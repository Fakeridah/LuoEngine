# LUO 功能与内容清单

2026-12-20 静态核对。原工程位于 D:\Unity\LUO，独立项目位于 D:\Unity\LuoEngine。来源路径相对于原工程。下列状态区分场景引用、文档记录、代码存在和独立版实测。表中 GameFramework、RidahPlayer、RidahGameplay、RidahAudio、RidahUI、RidahRendering 开头的来源路径相对于 Assets/Ridah。独立模块路径相对于 Games/LUO，明确写出引擎目录的路径除外。已实现的独立功能仍需按本表完成原版对照。来源中的可选组件未找到当前场景挂载时保留待查。

## 证据与范围

- 场景和目录依据 Assets/Ridah/GameFramework/Scenes、Resources/LuoGameCatalog.asset、ProjectSettings/EditorBuildSettings.asset 和 Docs/PROJECT_MAP.md。当前目录有三张已关联测试关卡。848 个关卡条目没有场景路径，其中 847 个为数字编号，另 1 个为非数字编号。[目录复核](../Tests/Gameplay/Evidence/CatalogScope/manifest.json)确认独立目录保留全部原始 ID，三个已注册场景的可运行标记与项目一致。动态加载仍待核对。
- 玩家依据 Assets/Ridah/RidahPlayer/Prefabs/Player.prefab。序列化 GokzRuntime.mode 为 1，三个测试场景文档记录为 SimpleKz。实际运行覆盖仍需当次核查。
- 文档依据 Docs/MOVEMENT.md、PLAYER_FEATURES.md、GAMEPLAY_AND_EVENTS.md、UI_AND_SETTINGS.md、CONSOLE.md、RENDERING_AND_AUDIO.md。历史 Play Mode 记录可用于定位，不能代替本次实测。
- 独立数据和来源哈希见 Games/LUO/Content/export-report.json。导出检查只覆盖已保存的 Test_A/B/C 根层对象。独立项目运行时不读取原工程。
- 原版运行、同机位画面、声音设备和可见窗口验收尚未完成。代码存在且自动测试通过的条目保持原版对照待查。
- **D26 修正**：武器本体和用户的换武器系统属于第一版硬门槛，不能再写成“武器不进第一版”。原 Player 预制件已挂的 PortalGun / PortalPlacement、MagnetGun / Magnetor、LaserWeapon / Glow / LaserSpark 与 RingMenu / RingElement / PickupAction 必须实现并切验证。未挂/未导出的额外武器继续按完整范围补齐，整体仍不能因第一版通过而签收。

## 场景与框架

| 编号 | 原版来源与状态 | 独立位置 | 验证与差异 |
| --- | --- | --- | --- |
| F01 | Assets/Ridah/GameFramework/LuoGameServices.cs，Bootstrap 场景常驻服务 | Apps/Player、Luo.Runtime、LuoGameModule | 菜单和切关自动测试通过。原版加载遮罩及错误恢复待窗口对照。 |
| F02 | GameFramework/LuoGameCatalog.cs 与 Resources/LuoGameCatalog.asset，目录关联三张测试图 | Content/catalog.json、Model.cs 的 GameCatalog | ID、前置条件、发布状态和分类名称搜索已测。章节浏览器按原目录分组，支持跨分类搜索、分页和选择。空地图条目不可进入。 |
| F03 | GameFramework/LuoMainMenuRuntime.cs、LuoGameUI.Approved.cs、UI/Menu/Scripts/LuoMenuPrefabView.cs，主菜单与导航 | LuoGameModule.ShowMain、ShowAbout、ConfirmAction、ShowList、ShowDetail、MenuArtwork | A→B→C→菜单三轮自动通过。关于页、退出与暂停重开及返回确认已测。主菜单图、字体、阶段图标及设计区域已导出核验，侧栏使用原版标签。关卡详情显示技术说明与记录，收藏与图鉴、关卡记录共用。文字、图标和命中布局已备，画面内绘制及输入等待宿主契约。菜单文字已转换为线性颜色，居中阶段标题提供 0.056 em 基线偏移。主按钮逐项高亮、展开布局、鼠标命中、标记与文字中线已有游戏侧数据和测试。真实字体测量、宿主绘制及输入待接线。CatalogBrowser 已覆盖分类、关卡与页脚焦点、滚动偏移、搜索、收藏和进入设置。游戏侧提供三栏行裁剪、页脚、指针命中及预览占位布局。原目录 1735 个预览引用与 851 个加载背景引用均为空，审计见 catalog-preview-audit.json。**2026-12-20 20:16 更新**：生产窗口已绘制主菜单、章节、设置、暂停，见 `Out/WindowCaptureRun-20261220-r01/captures/menu/`；主菜单与原版 `OriginalMenuParity-2026-12-20-r01/home.png` 视觉一致（1280×720，RGB MAE 2.00061/1.52045/1.17565，差异集中左侧文字抗锯齿）。用户确认 UI 目前一模一样。真实输入、设置持久化与多分辨率仍待签收。 |
| F04 | GameFramework/Scenes/Test_A.unity、Test_B.unity、Test_C.unity，场景启用 | Levels/Test_A.json、Test_B.json、Test_C.json | 导出 --check 与 Jolt 路线通过。A 有 7 个渲染器、6 个实体盒、1 个实体胶囊、2 个触发盒。B/C 各 6 个渲染器、6 个实体盒、1 个触发盒。直接脚本和触发标识审计通过。 |
| F05 | GameFramework/LuoLevelRuntime.cs、LuoSpawnPoint.cs，出生和重试 | LuoGameModule.Initialize、Request、SourcePlayer.Reset | 场景加载、重试和重进已自动覆盖。Test_A 可从 checkpoint-a 进入，重开保留本次设置；Jolt 验证该路线。原版动态加载顺序待采样。 |
| F06 | GameFramework/LuoCheckpointAnchor.cs，A 关检查点 | LuoGameModule.CheckTriggers、Restore、GameProgress | 存档、禁止自动保存、跨会话恢复已测。原版碰撞细节待对照。 |
| F07 | GameFramework/LuoFinishTrigger.cs、LuoSceneTransitionAction.cs、LuoGameServices.cs，关卡完成和切换 | LuoGameModule.Complete、Next、Request | 三关结算、重试和返回菜单已测。宿主加载失败会关闭窗口。可选探针证实初始化失败后旧 Context 已释放，集成恢复待修复。 |
| F08 | GameFramework/LuoProgressAndSettings.cs，独立进度和设置 | Model.cs、Luo.Runtime/SaveStore.cs | 原子写入、独立项目存储、跨会话恢复、自动保存关闭、完成后继续、实验场隔离与损坏存档保留已测。主菜单已提供原版全局设置与进度 JSON 的预览、确认和保留本地数据的合并。图鉴页可另行合并原版收藏与阅读状态。键位、显示与高倍采样迁移及恢复文件管理仍待扩展。 |
| F09 | GameFramework/LuoAtlasCatalog.cs、LuoAtlasEntryStateStore.cs、UI/Menu/Scripts/LuoLegacyUtilityPanel.cs，图鉴与记录页 | Gameplay/Atlas.cs、LuoGameModule.Atlas.cs、RunRecordBook | 4 篇原版文章及关联、851 个关卡条目已导出。双语检索、分类、已读、收藏、最近、未完成与关卡记录已测。原版阅读、收藏与查看时间可预览合并。关联内容支持单项直达、多项选择、文章返回历史及关卡定位。图鉴与记录提供分类、标签、搜索、裁剪列表、预览及关联返回的游戏侧布局和输入。盒体与 Jolt 共 200 项通过。宿主窗口绘制、文本输入及画面对照待验证。 |
| F10 | GameFramework/UI/Menu/Scripts/LuoLegacySettingsPanel.cs、LuoDisplayModes.cs，设置草稿及显示模式 | LuoGameModule.ShowSettings、ScenePlayerProfile、GameSettings；宿主窗口 | 自动保存、速度、计时、提示、主音量、音乐、界面、效果音量、减少动态效果、高对比度和运动模式可调。玩家显示和涂鸦按关卡保存，跨关恢复已测。进入设置支持起点、计时、速度、移动数据、提示与自动保存的本次覆盖。MSAA 全局与关卡强制值已接入，Test_A 强制 2 倍。设备能力枚举与高采样设置、显示模式及完整设置映射待核。草稿应用、取消、恢复默认和写入失败恢复已测。 |
| F11 | GameFramework/Scenes/MainMenu.unity、Resources/Menu/LuoMenuShell.prefab、LuoMainMenuRuntime.cs，菜单加载 | Levels/MainMenu.json、LuoGameModule.ShowMain、Tools/audit_menu.py | 保存资源中批准视图与纹理引用存在。源码在条件成立时创建黑色相机，条件失败才加载 MenuBackground。主菜单导航已测。**2026-12-20 20:16 更新**：原版画面与生产窗口画面已对照，主菜单视觉一致；D23 将主菜单列为第一版必选项。运行时分支与真实窗口输入仍待核。 |
| F12 | ProjectSettings/EditorBuildSettings.asset 中启用的 Test1 场景 | Content/scene-scope-audit.json、Tests/Rendering/UnityReference/Test1.md | Test1 有 1 个相机和 10 个网格渲染器，目录无引用。已导出独立诊断数据和 7 个资源。游戏模块与宿主探针在隔离副本通过，待合并渲染契约与游戏补丁。静态回读发现平面 UV 方向差异，动态画面、声画同步与发布入口仍待验收。 |

## 运动与玩家功能

| 编号 | 原版来源与状态 | 独立位置 | 验证与差异 |
| --- | --- | --- | --- |
| P01 | RidahPlayer/Movement/SurfCharacter.cs、GokzKzTimerMovement.cs，玩家 Prefab 引用运动 | Movement/SourcePlayer.cs | 128 Hz 地面、空中、摩擦、预加速与跳跃已测。KZTimer 的临时返回值、转向窗口与空中累计值已测。GOKZ 坡面落地修正、逐轴速度边界、蹲走加速和模拟输入裁剪已测。三模式逐 tick 原版采样待做。 |
| P02 | 同文件的蹲起、碰撞与台阶 | SourcePlayer.UpdateDuck、Slide、TryStep、FindGround | 盒体和 Jolt 的头顶阻挡、墙滑、台阶、双墙与离开已测。蹲速、连蹲间隔、空中与梯上蹲起、落地解除延迟及有限向上重叠恢复已测。源方法对照覆盖三种模式共 10752 tick，采用脚本化地面与障碍输入。GOKZ 平面裁剪和坡面落地修正已接入。坡面、接缝和狭缝已有 Jolt 回归。三角网格边缘、射线性能和原版运行采样待核。 |
| P03 | RidahPlayer/Movement/GokzWaterVolume.cs、GokzLadder.cs 及运动核心 | SourcePlayer.RefreshWater、TryLadder、Swim | 水位、游泳、水跃、梯子与离梯已测。测试场景实际挂载范围待查。 |
| P04 | SurfCharacter.cs、PlayerAiming.cs、GokzKzTimerMovement.cs 的重力与自由移动 | SourcePlayer.SetGravity、SetNoclip、CameraRotation | 重力翻转保持碰撞盒中心，视线方向连续，画面横滚按固定步渐变。原版重力与视角源方法对照 4096 步通过，包含反复翻转和视角限制。真实 Unity 更新顺序仍待核。 |
| P05 | GokzKzTimerMovement.cs 的移动地面和碰撞 | SourcePlayer.CarryGround、RememberGround、Slide | 盒体与 Jolt 已测移动平台碰墙滑动、双墙夹角及跳跃继承速度。Jolt 128 步旋转平台已测。平台速度由相邻姿态估算，刚体瞬时角速度及挤压行为仍待核。 |
| P06 | RidahPlayer/Movement/GokzRuntime.cs、GokzZone.cs，跑图状态与区域 | Gameplay/RunClock.cs、LuoGameModule.CheckTriggers、Tools/export_unity.py | 关卡启动、暂停、恢复、停止、结算时钟和传送区域选项已测。根级区域序列化映射通过原版枚举核对及合成 YAML 测试。保存的文本场景、预制体和资源中未发现 GokzZone 脚本 GUID 引用。区域边界与动态事件顺序待原版采样。 |
| P07 | GokzRuntime.cs、GokzPlayerFeatures.cs 的检查点与位置存读 | LuoGameModule.MakeCheckpoint、LoadCheckpoint、SaveLocation、Restore | 关卡锚点按 ID 恢复变换，重叠时执行有界脱离。手动检查点清零速度，位置存档在当前运行时保留速度，重置和切关后清除。限制区域、传送后 0.15 秒限制、课程恢复与重启清空已测。Test_A 锚点与实体标记重叠，Jolt 恢复与离开已测。原版传送时间窗仍待运行对照。 |
| P08 | GokzPlayerFeatures.cs 的 RecordMovementTick 与 GetJumpTier | Gameplay/JumpStatistics.cs、SourcePlayer 起跳分支 | 起跳速度、等级、转向、同步、时间和距离已测。原版统计源方法对照 32400 tick 及 108 个等级边界通过，覆盖禁用区域的采样冻结。完整场景逐步采样仍待做。 |
| P09 | GokzPlayerFeatures.cs 的 Measure | Gameplay/MeasureTool.cs | 三维距离按 HU 显示。暂停页记录两点与跨重置边界已测。 |
| P10 | GokzPlayerFeatures.cs 的 OnRunFinished、GokzLocalRecords.cs 独立组件 | Gameplay/RunRecordBook.cs | 本地每关 100 项、有效性、课程排名、旧最佳迁移、清空及跨会话已测。保存的文本场景、预制体和资源无 GokzLocalRecords 脚本 GUID 引用，C# 中仅见该组件定义。 |
| P11 | GokzPlayerFeatures.cs 的回放录制与播放 | LuoGameModule.Replay、ReplayValidation、StartReplay、StopReplay | 结算及手动录制、保存、载入、播放和恢复已测。支持预览导入原版 128 Hz GokzReplayClip 的位置、旋转、速度和蹲状态。原文件无关卡、重力和梯子信息，需确认当前关卡及整段重力。最多五分钟，长时回放待核。 |
| P12 | GokzPlayerFeatures.cs 的竞速、GokzRaceSession.cs 独立组件 | Gameplay/RaceSession.cs、LuoGameModule | 本地参与者注册、开始、计时、名次、结束及事件已测。保存的文本场景、预制体和资源无 GokzRaceSession 脚本 GUID 引用，C# 中仅见该组件定义。动态创建及联网行为待查。 |
| P13 | GokzPlayerFeatures.cs 的运动诊断 | Gameplay/MovementDiagnostics.cs、LuoGameModule | 默认关闭，步末位移采样、模式阈值、异常事件及可选成绩失效已测。原版同输入时序待采集。 |
| P14 | GokzPlayerFeatures.cs 的涂鸦与资源加载 | Gameplay/PaintTool.cs、LuoGameModule.Paint.cs、Content/GokzPaintDecal.png | 0.1 秒采样、1 HU 间距、512 项上限、颜色、大小和清除已测。P 单击可用，持续按键待宿主契约。贴花画面待人工核验。 |
| P15 | GokzPlayerFeatures.cs 的消息、提示、安静选项 | LuoGameModule.Publish、Gameplay/PlayerHud.cs、GameEvent | 本地消息、可选跑图检查点消息、45 秒轮换提示已测。滚轮跳跃提示等待输入支持。其他玩家显隐及隐藏后的碰撞已测。环境声音范围和其他安静选项仍待核。 |
| P16 | GokzProfile.cs、GokzHud.cs，玩家 HUD 与按场景选项 | Gameplay/PlayerHud.cs、CheckpointMenu.cs、ScenePlayerProfile.cs、UpdateHud | 速度、计时、蹲、统计、按键及死转向状态已测。完美跳标记保留到下一跳，计时按原版截断毫秒并处理小时。检查点菜单支持 1–6 键、暂停恢复、重开与显隐。HUD 选项命令支持速度、按键、死转向及跳跃统计开关。跳跃摘要与每行三项的转向明细显示 6 秒，最后结果保留供查询。原版 GOKZ 场景配置可预览导入，玩家选项按关卡保存。中心、底部速度及检查点布局已有游戏侧像素数据和颜色。速度字号支持全局设置与导入。字体度量、宿主绘制与窗口对照待完成，同时按键需独立持续状态。 |
| P17 | GokzJumpStats.cs 等独立组件 | JumpStatistics.cs 对应集成层行为 | 保存的文本场景、预制体和资源无 GokzJumpStats 脚本 GUID 引用，C# 中仅见该组件定义。集成层跳跃统计已实现。动态创建待查。 |
| P18 | RidahGameplay/Time/TimeKeeper.cs、TimeKeeperAction.cs、TimeKeeperDisplay.cs | 尚无独立场景计时器 | 三个脚本在保存的文本场景、预制体和资源中均无 GUID 引用。GokzHud 每秒查找 TimeKeeper 作为无 GokzRuntime 时的备用显示。动态创建和二进制资源待查。 |
| P19 | RidahGameplay/CustomTrick、LevelLogic；PlayerAction.cs、RaycastInteract.cs | LuoGameModule 的区域动作和 Interact | 常用动作已测。三张发布关卡的直接脚本及检查点、完成触发器已与导出和游戏方法逐项核对。见 scene-behaviour-audit.json。其他启用场景、嵌套预制体和动态回调仍待核。 |

## 输入、音频与视觉

| 编号 | 原版来源与状态 | 独立位置 | 验证与差异 |
| --- | --- | --- | --- |
| I01 | Assets/Ridah/RidahPlayer/RidahPlayerInput.inputactions，玩家动作 | Luo.Engine/InputState、Apps/Player/PlayerForm.cs | 默认键鼠映射已接入。实际按键、焦点丢失和重绑定待窗口验证。 |
| I02 | RidahUI/Input/Rebinding、游戏框架设置面板，重绑定和持久化 | GameSettings、Gameplay/ShortcutBindings.cs、宿主输入 | 游戏快捷键设置页已提供选项弹层、冲突过滤、草稿重置与返回。游戏快捷键可在设置草稿中调整并持久化。支持预览原 Unity 按键覆盖并导入可表示的交互、重力与涂鸦键。涂鸦目前仅按下触发。运动、跳跃、蹲、行走和暂停的完整重绑定仍需宿主原始持续输入与焦点支持。 |
| I03 | RidahPlayer/Movement/GokzConsoleCommand.cs、Docs/CONSOLE.md，命令入口 | LuoGameModule.Command | 游戏命令可由宿主 API 调用。窗口文本输入与焦点隔离待集成。 |
| I04 | UI/Menu/Scripts/LuoLegacySettingsPanel.cs、LuoGameUI.Approved.cs，图鉴检索和列表 | Gameplay/Atlas.cs、LuoGameModule.Atlas.cs | 双语检索、分类、详情、收藏及分页已测。键盘文字入口和原版页面布局待验。 |
| A01 | RidahAudio/Scripts/AudioManager.cs、Scripts/Cues/SubtitleManager.cs，音频与字幕 | Luo.Audio、Audio/、GameContext.Audio | 本地界面与通知音调用已测构建。主音量乘各总线音量，模拟音频验证设置和失败回滚。真实设备输出、音乐播放、暂停和字幕待验。 |
| A02 | Docs/RENDERING_AND_AUDIO.md、RidahRendering/SceneRenderSettings，画质与后处理资源 | Engine/Native、Luo.Rendering、RendererBridge | 方向光阴影设置已导出并传入主视图与门洞视图的 NonShadowCasters，菜单清屏为黑色。六个固定机位已有 Unity 编辑模式对照。运行时相机和 Volume 修改仍待采样。 |
| A03 | Test_A/B/C 保存场景的网格、材质、光照和天空 | Levels/Test_A/B/C.json、Gameplay/UnityTestEnvironment.cs | 天空与图像环境光已配置，九项探针数据已随游戏嵌入。19 个可见对象的材质 RGB 单次解码与 Unity 诊断最大误差低于 0.0000001，alpha 保留。方向光 RGB 单次解码，URP 最终光色最大误差约 0.000000226。共享探针接线和正式固定机位复测待完成。 |
| A04 | 原工程门洞场景行为需单独核对 | Gameplay/PortalNetwork.cs、PortalViews.cs、PortalLab.luoproject | 固定门对、出口阻挡、远端角色碰撞、视图计划和投影参数传递已测。渲染工作流已实现屏幕投影，公共 ABI 合并待集成。**D24 已被 D25 修正：固定门对 `luo.portal-lab` 只作辅助夹具；首版硬门槛是玩家用鼠标左/右键自行放置两门并穿越，按原 PortalPlacement.cs / Portal.cs / PortalPair.cs 实现射线、PlacementMask、准星、贴墙合法性、旧门重放、成对开洞、RT 门面与穿越。D26 修正：武器与换武器系统也属于第一版硬门槛，不得再写“武器不进第一版”。** 视口比例、跨门动态物体、远端平台携带与任意倾斜门仍待完成。 |
| A05 | RidahAudio/Scripts/Cues/SubtitleManager.cs、AudioCue.cs，字幕随音频和暂停消息 | Gameplay/SubtitleTimeline.cs、LuoGameModule.Audio.cs | 绝对时间、覆盖、隐藏、暂停与开关已测。已检查音频、游戏框架及玩法目录，尚未找到发布场景引用的字幕条目。动态引用和音画同步待核。 |
| A06 | D26：武器本体与换武器系统。来源 `RidahWeapons/DecalWeapon/WeaponController.cs`、`RidahUI/RadialMenu/.../RingMenu.cs` / `RingElement.cs`、`RidahGameplay/CustomTrick/Actions/PickupAction.cs`、`PortalPlacement.cs`、`MagnetGun.cs`、`LaserWeapon.cs`；Player.prefab / Canvas.prefab 径向菜单绑定 | 待在 `Games/LUO/Gameplay` 新增武器/环菜单/拾取动作系统；当前引擎未见 RingMenu / WeaponSwitch 实现 | **第一版硬门槛**：RingMenu 8 段、鼠标角度选中、子环、`RingElement.events`；PickupAction 的 `PutIntoMenu / CleanAll / AddElement / SetActive / DropItem / SetTrigger`；已挂武器 PortalGun/PortalPlacement、MagnetGun/Magnetor、LaserWeapon/Glow/LaserSpark 可切换、手持、开火/放门。未挂/未导出额外武器按完整范围后续补齐。 |

## 验收方法

1. 每项先核对来源文件、场景和 Prefab 引用，再核对运行时创建与事件订阅。无法确定是否在用的项保留待查。
2. 在相同输入下记录 Unity 的步前状态、输入、查询结果和步后状态。比较首个差异 tick、位置、速度、模式和事件。原版采样未取得时记录原因和替代证据。
3. 使用 Tests/Gameplay 的盒体与 Jolt 路径、导出器 --check、宿主场景检查。实际窗口、音频与固定机位图像单独验收。
4. 视觉映射与渲染证据由渲染工作流核对。共享接口由集成工作流合并。修改本表后在 COORDINATION.md 追加记录。
5. 清单仍有待查和未实现项。各项自动测试通过不能作为全项目签收依据。

## 2026-12-20 台阶头部空间复核

- P02 已补充 Source CGameMovement::StepMove 的受限上升行为。SourcePlayer.TryStep 使用向上扫掠命中的可用高度，明显起点穿透时保留普通移动结果。台阶上限 18 HU，碰撞皮肤 0.001 世界单位。
- 盒体与 Jolt 第 55 tick 验证 0.18 世界单位台阶。顶面距地 1.60 时通过，步后水平速度 250 HU/s。顶面距地 1.49 时受阻，速度 0。共 115 项测试通过。原版逐 tick 对照仍待完成。

## 2026-12-20 地面边缘复核

- P02 已加入完整 hull 可站立面筛选和四象限重试。对应 Source TracePlayerBBoxForGround、Unity GokzKzTimerMovement.CategorizePosition 与独立 SourcePlayer.FindGround。保留完整 hull 的命中比例及 0.7 法线阈值。
- 模拟查询覆盖第四象限、全陡面与多命中，盒体和 Jolt 回归共 116 项通过。复杂网格和 Unity 同输入逐 tick 对照仍待验证。

## 2026-12-20 跑图课程更新复核

- GokzRuntime.HandleZone 先写入区域课程，再处理类型。独立版 RunClock.EnterZone 与 LuoGameModule.CheckTriggers 已对应。重置保留课程并清除跑图状态。
- 盒体和 Jolt 验证跨课程检查点、限制区、结束成绩键及重置，共 116 项通过。测试区域为人工构造，原场景引用与事件采样仍待核对。

## 2026-12-20 手动回放复核

- P11 已接入手动录制、停止、保存、载入与播放。独立角色承载播放姿态，实时角色保留原运动状态。按关卡存储，128 Hz 最多五分钟。
- 盒体与 Jolt 共 119 项通过，含输入隔离、暂停恢复和真实磁盘姿态读回。原版文件格式与长时行为仍待核对。

结算页已提供回放工具，完成时停止手动录制。盒体与 Jolt 验证结算后保存及返回结算页。

P11 回放结束时会复核移动平台附着。盒体与 Jolt 验证平台在播放期间移走后不会带动实时角色跳到远处。

## 2026-12-20 KZTimer 预加速源码对照

P01 已增加可重复的源方法对照。六组输入在 128 Hz 下比较 2160 tick 的返回倍率、保存倍率与转向计数，容差 0.00002，全部通过。速度在函数入口采样，单位 HU/s。原方法由保存的 Unity 源文件提取并在最小数学适配器下执行。完整输入、物理和场景时序仍待验证，阶段 D 尚未签收。

## 2026-12-20 SimpleKZ 预加速源码对照

P01 增加源方法对照脚本。八组输入共 4096 tick 通过，比较倍率、奖励速度、转向速率、间隔计数与方向，容差 0.00004。连续 0.4 度转向的第 128 tick 倍率约 1.060400。速度在预加速入口采样。此项采用最小数学适配器，完整输入和物理场景运行仍待核。阶段 D 尚未签收。

## 2026-12-20 构建场景与模式审计

scene-scope-audit.json 记录 8 条构建场景，其中 7 条启用，3 条与游戏目录关联。Test_A/B/C 各有一个 Player 实例，预制体中启用的 GokzRuntime.mode 为 1，场景没有模式覆盖，静态对应 SimpleKz。继承根对象与父对象启用状态已核查，运行时修改仍待验证。

F11 的 MenuBackground 是条件加载路径，构建设置 GUID 与路径旁 .meta GUID 不一致。F12 的 Test1 是启用的渲染测试，目录中无引用。请集成核实 GUID 对原版构建和备用加载的影响，并确定 Test1 是否属于本期可启动内容。渲染工作流已在 Tests/Rendering/UnityReference/Test1.md 核对视觉效果和静态引用。原版文件保持只读。审计命令见 Games/LUO/README.md，阶段 A、C、D 尚未因此签收。

## 2026-12-20 视角灵敏度

I02 的全局灵敏度已接入设置草稿和固定步。原版 PlayerAiming 使用 3x + 0.1，默认设置 0.3 对应倍率 1。独立版缩放视角、预加速转向和跳跃统计。121 项测试通过。键鼠物理标定、完整重绑定及滚轮跳跃仍需宿主接口与验证。

## 2026-12-20 界面语言

全局语言已接入设置草稿、菜单、HUD、提示及目录名称。AtlasEnglish 保留作兼容存储。原版目录英文名称或正文为空时保留中文。122 项测试通过，涵盖预览、取消、保存、重新载入和常见菜单。画面内菜单仍待宿主接线。

## 2026-12-20 运动公式源码对照

- P01/P03 新增 Tests/Gameplay/compare_acceleration.py。原 GokzMovementRules 与 SourcePlayer 的地面加速、摩擦、空中加速、水摩擦和水加速各比较 8192 组输入，并覆盖低速边界。最大误差约 0.000000954 世界单位每秒。
- 修复水摩擦后的 0.1 HU/s 清零、水加速最小愿望速度以及地面摩擦阈值比较。采用三种模式默认参数、表面摩擦 1、128 Hz。速度在公式入口采样，完整物理与事件时序仍待核。
- 盒体与 Jolt 共 123 项回归通过，两组预加速源方法对照继续通过。

## 2026-12-20 目录预览引用审计

源 LuoGameCatalog.asset 的 35 个分类、849 个章节和 851 个关卡均未赋值 previewImage，851 个关卡均未赋值 loadingBackground。批准视图对可进入关卡显示预览占位，其他状态收起预览区。游戏侧已提供占位、角标、标题和正文裁剪布局及不可进入原因。报告见 Games/LUO/Content/catalog-preview-audit.json。窗口绘制待集成验证。

## 2026-12-20 暂停与结算界面

原 ApprovedPause 的章节信息、关卡设置与返回章节确认已接入。关卡设置以当前会话为草稿，开始后重载并保留选项。返回章节卸载当前关卡并定位原关卡。结算记录当前时间、最佳时间、尝试和检查点次数。游戏侧提供行、页脚、预览、滚动及命中布局，独立版工具从扩展入口进入。盒体与 Jolt 共 194 项通过。宿主绘制、原版字体与窗口输入仍待验证。

## 2026-12-20 进入设置布局

ApprovedEntry 的模式、起点、计时、速度、移动、提示和自动保存已提供独立布局与操作。起点弹层支持选项、取消、滚动和勾选。受关卡限制的设置禁用，草稿恢复与开始重载已测。盒体与 Jolt 共 195 项通过。宿主窗口绘制与输入仍待验证。

## 2026-12-20 游戏设置布局

ApprovedSettings 的六个分类已有游戏侧布局。已支持现有 MSAA、音量、字幕、灵敏度、快捷键入口、语言、HUD 与辅助功能草稿。提供滑块、方向调整、选项弹层、滚动、预览和应用。显示模式需要宿主能力接口，其他图形选项尚待映射。盒体与 Jolt 共 197 项通过，真实窗口绘制与输入待验证。接口请求见 Gameplay-Requests.md。

## 2026-12-20 运动几何回归

P01/P03 新增盒体与 Jolt 的地面缝隙、32 HU 玩家通道和 18 HU 台阶边界测试。Jolt 坡面覆盖四个朝向及 0.7 法线阈值附近。40 度上坡的扫掠分离轴偶尔偏离接触面，游戏侧通过同刚体射线和 hull 支撑距离核验后使用面法线。修正前后 tick 120 的水平速度为 13.96 和 250 HU/s。211 项通过。原生法线约定、三角网格边界与实际关卡仍待验证，详见 Gameplay-Requests.md。

## 2026-12-20 Test1 诊断数据

F12 已导出独立场景的世界变换、相机、灯光、三个平面材质、文本、视频和 7 个资源。源文件与资源哈希核对通过，3 项离线测试通过。该数据尚未注册为可启动场景。发布入口、正交和视频桥接、文本及实际画面仍待集成验证。详见 Games/LUO/Diagnostics/Test1/README.md。

### 2026-12-20 游戏工作流 · 运动键与持续输入

F08、F10、P14、P16、I01 的游戏侧后续接线已形成 [按键补丁](../Tests/Gameplay/BridgeParity/ProposedPlayerControls.patch)。隔离副本 216 项通过，含持续涂鸦、运动和暂停重绑定、冲突及设置导入。生产仍待宿主 Held 快照、游玩时 Escape 分派与补丁合并。HUD 原版固定动作字母保留，真实窗口输入和焦点行为仍待验证。接口说明见 Gameplay-Requests.md。

### 2026-12-20 游戏工作流 · 显示设置

F08、F10 已提供 [显示游戏补丁](../Tests/Gameplay/BridgeParity/ProposedDisplayGame.patch)和 [契约建议](../Tests/Gameplay/BridgeParity/ProposedDisplayContract.patch)。游戏侧支持能力过滤、窗口模式、尺寸、刷新率、帧率限制、垂直同步及 15 秒预览还原。隔离合并按键与显示补丁后 220 项通过。真实窗口操作和设备能力仍需集成实现及验收。详见 Gameplay-Requests.md。

### 2026-12-20 计时重置与位置存档

先前关于 ResetRun 保留 saveLocation 的记录有误。原版将 saveLocation 设为 default，清空计时、检查点和传送次数，恢复有效状态并保留课程。独立版已恢复该行为。盒体和 Jolt 覆盖重置后无法加载旧位置。完整 Unity 运行时事件顺序待核。

### 2026-12-20 跑图时钟源码对照

P06/P07 增加原版运行时方法的受控对照，共 43,397 次状态转换通过。独立版按原版保留重置时的课程，区域与位置恢复保留原始课程值，开始跑图仍将负课程归零。计时采用 float 累加。盒体与 Jolt 共 219 项通过。真实地面、延迟协程、帧调度和场景触发顺序仍待运行采样，阶段 D 尚未签收。

### 2026-12-20 成绩课程边界

P06/P10 的结束区域可传入带符号课程。独立版修正成绩校验，覆盖负课程的完成、保存、排名和重载。人工区域的盒体与 Jolt 回归共 222 项通过。原保存场景未发现 GokzZone 引用，动态创建仍待核。

### 2026-12-20 Test1 未缩放时钟

F12 的源视频使用 UnscaledGameTime。游戏侧新增 [时钟补丁](../Tests/Gameplay/BridgeParity/ProposedTest1UnscaledClock.patch)，修正宿主 dt 上限造成的视频时间丢失。隔离合并后 231 项游戏测试、Test1 探针通过，采图程序编译通过。生产尚未合并，音频独立循环及失焦、设备延迟与首帧行为待验。

### 2026-12-20 滑动法线阈值

P02 按原版 GokzKzTimerMovement.TrySlideMove 的 0.0001 点积阈值压平近垂直墙面法线，并归一化命中法线。脚本化碰撞覆盖正反重力、阈值两侧和退化法线。盒体与 Jolt 共 223 项通过。真实网格边缘与原版场景时序仍待核。

### 2026-12-20 台阶路径验证

已按原版台阶探测距离和水平位移增益阈值调整。Jolt 坡面边缘使用同刚体射线和包围盒支持距离确认接触面。盒体与 Jolt 226 项通过，十一份建议补丁隔离合并后 235 项通过。复杂网格与传送门边缘仍待场景采样。见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 检查点继续的计时

原版只保存检查点标识，继续关卡时重新启动时钟。独立版不再恢复旧存档中的时间和跳跃字段。盒体与 Jolt 226 项通过，十一份建议补丁隔离合并后 235 项通过。实际加载时序仍待采样。

### 2026-12-20 滚轮跳跃

P15/P01 的游戏侧已接收一次性 WheelUp 边沿，覆盖地面、水域和梯子。宿主建议补丁隔离编译通过，生产接线与实际滚轮验证待集成。盒体与 Jolt 共 230 项通过，十一份其他建议补丁隔离合并后 239 项通过。见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 目录下一关

已修正下一关从完整目录定位、跳过不可进入项及末关返回主菜单。盒体与 Jolt 231 项通过，十一份建议补丁隔离合并后 240 项通过。未知目录 ID 与独立实验场均返回主菜单。

### 2026-12-20 旧完成标识

进度导入已保留目录内旧完成标识的独立记录，前置条件与父级完成判断兼容原版的 `legacy:` 回退。盒体与 Jolt 232 项通过，十一份建议补丁隔离合并后 241 项通过。真实历史用户存档仍待样本验证。详见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 输入合并检查

持续按键、控制重绑定和滚轮建议补丁在隔离副本中依次应用后，237 项游戏与 Jolt 测试通过，宿主 Release 构建通过。原始补丁与源文件存在换行格式差异，检查和应用使用 `--ignore-space-change`。见 [输入合并检查](../Tests/Gameplay/BridgeParity/CheckInputIntegration.py)。生产接线及真实窗口输入仍待验收。

### 2026-12-20 重绑定暂停恢复

候选 [暂停输入补丁](../Tests/Gameplay/BridgeParity/ProposedPausedInput.patch)将暂停期间的按下边沿经宿主和运行时交给游戏，暂停页可用当前绑定恢复。输入补丁隔离检查 238 项通过，十四份建议补丁隔离合并后 242 项通过。生产接线与真实窗口操作仍待验收。

### 2026-12-20 关卡加载恢复

F07 的初始化失败恢复已有[候选补丁](../Tests/Gameplay/BridgeParity/ProposedLoadRecovery.patch)。隔离测试验证旧场景继续运行、失败资源清理和后续切换。生产宿主尚未合并，窗口提示与模块外部副作用仍待验证。详见 [游戏交接](Gameplay-Requests.md)。

按渲染工作流十七份顺序追加加载恢复补丁，隔离复测 243 项游戏测试、Test1 探针与宿主构建通过。隔离根 GPU 全量验收及真实窗口仍需分别记录。生产合并后须重跑根验收。

### 2026-12-20 十八份补丁隔离根验收

十八份建议补丁在隔离副本完成根 Release、GPU 和游戏验收，243 项游戏测试通过。来源哈希、命令和日志见[加载恢复组合证据](../Tests/Gameplay/Evidence/LoadRecovery-2026-12-20-r02/manifest.json)。生产尚未合并，真实窗口与音频设备仍待验收。


## 2026-12-20 界面与设置当前证据

| 范围 | 当前实现与证据 | 仍需核对 |
| --- | --- | --- |
| 批准菜单 | 主菜单、章节、设置及 HUD 已接入屏幕路径。固定画面见[原版对照 r05](../Tests/Gameplay/Evidence/OriginalSecondaryMenuParity-2026-12-20-r05/)。 | 字体、动画、多分辨率和真实窗口输入。r05 早于最新设置变更。 |
| 图形设置 | FXAA、各向异性、阴影、AO、泛光、MSAA、渲染比例已有游戏设置和保存路径。阴影与各向异性 GPU 桥接见[阴影](../Out/ShadowBridge-Production-20261220-r04/manifest.json)及[过滤](../Out/AnisotropyBridge-Production-20261220-r03/manifest.json)。 | 完整质量预设、SMAA、TAA、STP 待接入。FSR1 的公共和游戏接线按协调日志确认。 |
| 操作设置 | 原版行顺序、键盘布局旧版偏好、八项绑定、重置、Choose 导入与宿主 Tab 路由已接入。13 项定向宿主测试通过。 | 真实键鼠与焦点验收；原动作交互键 F 与当前默认 E 有差异。 |
| 音频设置 | 主音量、音乐、通用效果与字幕可调。界面音量通过 audio ui 命令保留。 | 原版专用音量语义、设备输出与失焦恢复未完成。 |

功能总表仍含历史待查项。场景引用、组件生命周期、Layer/Tag、真实粒子、设备音频、发布及动态加载仍需各自的当次证据。涉及武器及其组件的范围保留未完成，整体不能签收。


## 2026-12-20 14:10 · 界面与设置复核

FSR1 公共契约及游戏设置已接入，Auto 使用线性回退，STP 禁用。交互默认键现为 F，与原动作资源一致。原版旧版操作偏好仍按原项目的现有读取路径保留。通用宿主定向测试 21/0，生产 Release 构建通过，见 [r03 日志](../Out/GraphicsSettings-20261220-r03/)。

[原版预制体与生产固定帧对照 r06](../Tests/Gameplay/Evidence/OriginalSecondaryMenuParity-2026-12-20-r06/)记录章节和设置画面、来源哈希与差异。此证据仅覆盖 1280×720 固定帧。完整质量预设、SMAA、TAA、STP、真实键鼠操作、动画、多分辨率和设备音频仍待验证或实现。涉及武器及其组件的原范围保留未完成，整体未签收。


## 2026-12-20 14:30 · 画质预设复核

画质预设可选择、持久化并恢复阴影、AO、泛光覆盖。原版三个档位实际均解析到 High 管线，前两档管线 GUID 在隔离参考中无法解析。[原版探针](../Tests/Gameplay/Evidence/OriginalQualitySettings-2026-12-20-r01/)记录 LOD 偏置 0.4、1、2，当前独立版未实现对应的 LOD 行为。默认选 High Fidelity 对齐原编辑器初始状态，原版 Standalone 平台默认配置为 Performant。

[最新固定帧](../Tests/Gameplay/Evidence/OriginalSecondaryMenuParity-2026-12-20-r08/)与[生产构建和定向测试](../Out/GraphicsSettings-20261220-r06/)已归档。SMAA/TAA/STP 的游戏侧启用仍需各自后端证据和公共接线。


## 2026-12-20 14:55 · 图形设置现状

画质预设、FSR1、FXAA 和 SMAA 1x 已接入游戏设置、保存与恢复。[SMAA 定向证据](../Tests/Gameplay/Evidence/SmaaSettings-2026-12-20-r01/manifest.json)覆盖 3 项设置测试、托管构建和生产桥接 GPU 读回。TAA、STP、LOD 偏置、真实动态画面及多分辨率仍待完成。完整项目尚未签收。


## 2026-12-20 · 章节目录来源复核

章节页每次从主页打开时恢复原版渲染目录。原版的目录切换按钮可进入原有目录，三张已注册场景可从该目录启动。原版依据 LuoGameUI.ShowChapterBrowser 和 ApprovedChapters。该调整不改变场景配置。

[章节行为证据](../Tests/Gameplay/Evidence/CatalogBrowserParity-2026-12-20-r01/manifest.json)包含托管 Release 构建、2 项界面流程测试及 7 项目录校验单元测试。[目录复核](../Tests/Gameplay/Evidence/CatalogScope/manifest.json)确认 1735 个条目与原版 ID 一致，851 个关卡中 3 个有场景路径。其余 848 个中有 847 个数字编号和 1 个非数字编号。

开发时可运行 python -B Games/LUO/Tools/audit_catalog_scope.py --unity-root D:\Unity\LUO --check。该检查读取原版保存的目录，动态加载和可见窗口仍待验收。


## 2026-12-20 · TAA 预览与层级标签现状

- F10 的 TAA 选择、保存、恢复和对比预览已接线。[预览证据](../Tests/Gameplay/Evidence/TaaPreview-2026-12-20-r01/manifest.json)包含原始素材哈希、生产源码清单、隐藏 GPU 图像和定向测试。真实窗口操作与原版动态画面对照仍待验证。STP 和画质预设的 LOD 行为仍未完成。
- [层级标签复核](../Tests/Gameplay/Evidence/LayerTagScope/manifest.json)确认原项目 15 个命名层、22 个含内置项的标签和 32 行碰撞掩码已写入三个项目入口。三张导出场景的 23 个静态对象保留来源层与标签，均为默认值。Prefab 层级、动态实例和各调用方的过滤行为仍待核对。


## 2026-12-20 · 关于页现状

F03 的关于页已使用原版二行菜单、说明区和返回页脚。[隐藏 GPU 采集](../Tests/Gameplay/Evidence/AboutMenu-2026-12-20-r01/manifest.json)与宿主流程通过。真实窗口输入和原版逐像素对照仍待验证。

## 2026-12-20 · 确认弹窗现状

F03 的确认弹窗保留底层页面，使用原版标题、正文、横线和取消及确认按键布局。默认焦点为取消，输入回调与隐藏 GPU 采集已验证。[证据](../Tests/Gameplay/Evidence/ConfirmationMenu-2026-12-20-r01/manifest.json)记录 35 项定向测试通过。原版逐像素对照和真实窗口操作仍待验证。

## 2026-12-20 · 加载失败页面

F01 的加载失败已接入游戏菜单，支持显示原因、重试和返回主菜单。[恢复证据](../Tests/Gameplay/Evidence/LoadRecovery-2026-12-20-r01/manifest.json)覆盖菜单和关卡内失败及恢复。同步加载仍无原版异步进度画面。真实窗口和原版画面对照待验证。

## 2026-12-20 · 第一关与传送门演示状态

原始目录的 1,735 个条目保持原有内容。独立项目另注册恢复场景 `luo.first-level` 和演示场景 `luo.portal-lab`，均不冒充原目录条目。章节菜单默认显示第一关。场景九个网格对象的来源、碰撞、层与标签、方向光及出生点已用独立脚本核对，默认运动模式为 KZTimer。Jolt 在出生时将脚底恢复至 y=0.5 米。四个原始材质引用未解析，当前采用保留 GUID 的中性材质。

[第一关证据](../Tests/Gameplay/Evidence/FirstLevelFromMenu-2026-12-20-r01/manifest.json)包含菜单进入、运动、重开和隐藏 GPU 画面。单独演示场景的周期移动角色及远端查询见[传送门证据](../Tests/Gameplay/Evidence/PortalDemoFromMenu-2026-12-20-r01/manifest.json)。完整 Player 功能、原版动态画面对照及实际发布窗口验收仍待完成。
## 2026-12-20 · 自述对话（D27 排除首版）

来源说明：原 Player.prefab 嵌套了 `Dialogue UI.prefab` / `SpeakSelfUI.prefab`，脚本包括 `DialogueTrigger.cs` / `DialogSpeakSelf.cs` / `SpeakSelfUI.cs`。Codex 据此做了一个 F 键触发、逐字显示、翻句冷却、语音切换和退出的简化原型，并使用独立示例文本；它不是 `0.unity` 场景实际剧情内容。

用户 20:42 明确“自述对话暂时不需要，后面对话功能需要做新的，这个太简陋了”。决策 D27：当前 `SelfDialogue` 原型不计入第一版硬门槛、不作为验收项、不再继续打磨；对话功能保留在完整范围，后续按新方案重做。D18/D22 中“Player 预制件全部实现”对这四个对话相关项单独豁免。历史证据 `SelfDialogue-2026-12-20-r01/r02` 与切片验证仅作原型记录，不支撑首版通过。

## 第一关与界面复核

第一关已接入程序化天空、场景专用 HUD 默认配置和窗口标题。常驻图形 HUD 不再显示额外的关卡名与跑图状态。四个材质引用未解析，天空和环境探针使用 Test_A 近似数据。内置精灵的独立发行权限尚未确认。对话相关原型按 D27 不参与首版验收。

## 2026-12-20 · P15 与 P16 玩家显隐

GokzProfile.showPlayers 已映射，第一关默认开启。原版 GokzQuiet 的渲染显隐与 GOKZ sm_hide 的切换语义已接入场景角色。隐藏时 Jolt 碰撞、移动与传送门远端查询仍有效。原配置已映射 14 项，22 项序列化字段尚未映射。详见 [来源审计](../Games/LUO/Content/first-level-player-profile-audit.json)和[回归证据](../Tests/Gameplay/Evidence/PlayerVisibility-2026-12-20-r02/manifest.json)。

现有角色使用场景中的简化可视部件。多人网络传输、其他角色模型、环境声音和其余安静选项仍待实现或验证。

## 2026-12-20 · 第一关材质

Cube (3) 的一项材质已映射到锁定 URP 包的 Lit.mat。其余 3 个 GUID 仍未解析。来源和导出检查通过，GPU 对照探针未通过编译。批次已按 D28 暂停，详见 [游戏批次日志](Gameplay-Batches.md)。完整材质与场景外观验收仍未通过。

## G-MAT-GPU-20261220-02 · 第一关材质

Cube (3) 的 URP Lit 导入色已通过[独立 GPU 固定视角对照](../Tests/Gameplay/Evidence/FirstLevelMaterial-2026-12-20-r02/manifest.json)。原版完整 URP 画面和其他 3 项材质仍待核验。
