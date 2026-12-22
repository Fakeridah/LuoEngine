# LUO 游戏模块

本目录为 LuoEngine 的独立 LUO 游戏内容。运行时使用 .NET 8 和引擎契约，无需 Unity。原工程 D:\Unity\LUO 仅用于导出和源码核对。

## 入口

- LUO.luoproject 定义入口、128 Hz 固定步长和关卡路径。
- LUO.Game.csproj 构建 LUO.Game.dll，模块为 LUO.Game.LuoGameModule。
- Movement/SourcePlayer.cs 保存角色状态和运动规则。物理查询通过 IPhysicsWorld 完成。
- Gameplay/RunClock.cs 管理独立跑图计时。Gameplay/PortalSpace.cs 和 PortalNetwork.cs 处理固定门洞与角色穿越。PortalViews.cs 建立递归视图计划。
- Levels/ 包含主菜单和 Test_A、Test_B、Test_C。Content/catalog.json 保留原目录的稳定 ID 和发布状态。
- Tools/export_unity.py 从已保存的 Unity YAML 导出当前三关。Content/export-report.json 保存来源哈希和对象统计。
- Audio/ 使用原工程的界面与通知音频。音量分别由界面和效果总线控制。

## 运行与操作

在 LuoEngine 根目录运行根构建脚本后，选择 Games/LUO/LUO.luoproject，或向启动器传入该路径。

    .\Build.ps1 -RunTests -RequireGame -RequireRenderer
    .\Out\player\LuoPlayer.exe --project .\Games\LUO\LUO.luoproject

WASD 或方向键移动，鼠标调整视角，空格跳跃，Ctrl 或 C 蹲，Shift 调整速度。Esc 打开暂停菜单。Q 反转重力，N 切换自由视角，K/L 建立和读取检查点，F5/F9 保存和读取含速度的位置。E 使用交互对象。

主菜单支持逐级浏览目录、设置、继续和退出。原版目录中有三个已导出且已发布的场景。LUO 项目另有独立标记的传送门实验场，可在章节选择中搜索“传送门实验场”进入。暂停菜单可管理跑图检查点。关卡结算支持重试、下一关、最佳回放和返回菜单。

模块命令可经宿主的 GameSession.Command 调用。search 后接搜索词，mode 接 Vanilla、SimpleKz 或 KzTimer。另有 restart、next、menu、continue、checkpoint、loadcheckpoint、prevcheckpoint、nextcheckpoint、saveloc、loadloc、noclip、gravity、interact、replay、stopreplay、runstart、runpause、runresume、runstop、runreset。replay 可接 start、stop、save、play、load。当前宿主尚未提供文本命令输入框。

## 运动来源与单位

原工程路径相对于 D:\Unity\LUO。对应实现位于 Movement/SourcePlayer.cs 的 Step、UpdatePrestrafe、UpdateDuck、TryLadder、Swim、TryWaterJump、Slide、TryStep、FindGround 和 CarryGround。

| 原始位置 | 对应行为 |
| --- | --- |
| Assets/Ridah/RidahPlayer/Movement/GokzKzTimerMovement.cs 的 Process、Move、Finish | 输入、状态、扫掠和落地处理 |
| 同文件 CheckJumpButton、GroundMove、AirMove、ApplyJump、UpdatePrestrafeModifier | 跳跃、摩擦、加速和模式分支 |
| 同文件 TryLadderMove、RefreshSourceWaterLevel、WaterMove、TryWaterJump、WaterJump | 梯子、水位、游泳和水跃 |
| Assets/Ridah/RidahPlayer/Movement/GokzModeSettings.cs、GokzMovementRules.cs | 模式参数和运动公式 |
| ThirdParty/gokz-master/addons/sourcemod/scripting/gokz-mode-kztimer.sp 的 CalcPrestrafeVelMod、Movement_OnJumpPre | KZTimer 预加速和完美跳跃分支 |
| ThirdParty/gokz-master/addons/sourcemod/scripting/gokz-mode-simplekz.sp 的同名分支 | SimpleKz 预加速和跳跃分支 |
| ThirdParty/cstrike15_src-master/game/shared/gamemovement.cpp 的 WalkMove、AirAccelerate、StepMove、LadderMove、WaterMove、TryPlayerMove | Source 运动与碰撞参考 |
| ThirdParty/cstrike15_src-master/game/shared/cstrike15/cs_gamemovement.cpp 的 WalkMove、CheckJumpButton、Accelerate | CS:GO 运动分支参考 |

每世界单位对应 52.493438 HU。每步 0.0078125 秒。站立和蹲下盒高分别为 72 和 54 HU，半宽 16 HU，眼高 64 和 46 HU，台阶 18 HU，重力 800 HU/s²，跳跃冲量 301.993377 HU/s。250 HU/s 是普通地面目标速度，276 HU/s 对应 KZTimer 的 1.104 预加速倍率，380 HU/s 仅用于 KZTimer 的完美跳跃分支。默认 SimpleKz 与原 Player.prefab 的序列化模式相符。

上述实现为独立数值移植。原版逐 tick 对照尚未采集，坡面接缝、蹲起时序、预加速、完美跳跃和不同碰撞后端的细节仍需核验。

## 场景与区域

Test_A 导出 7 个可见网格、6 个实体盒、1 个实体胶囊、2 个触发盒。圆盘的胶囊与检查点触发盒分别导出。Test_B、Test_C 各有 6 个可见网格、6 个实体盒和 1 个触发盒。出生点、光照和材质来自已保存场景。主菜单使用宿主侧栏。三关使用 Unity 采样天空和环境光配置，探针接线状态见下文。

触发器通过 SceneObject.Role 和重叠查询处理。checkpoint、finish、gravity、teleport、interact 支持关卡动作。run-start、run-checkpoint、run-stop、run-reset、run-end 管理独立跑图计时。anti-bhop、anti-checkpoint、anti-pause、anti-jumpstats 在区域内生效，bhop-reset 清除竖直速度。跑图区域可用 course、checkpoint 属性指定编号。传送目标使用 targetId，keepVelocity 控制速度保留。

水域使用 Role 为 water 的传感器，waterType 可设为 slime。梯子使用 Role 为 ladder 的实体碰撞体。区域进入和离开通过 GameEvent 发出。普通检查点不保留速度，位置存档保留速度。关卡自动检查点和跑图临时检查点分别管理。

## 验证

在 LuoEngine 根目录执行以下命令。真实 Jolt 测试需要先构建 LuoNative。

    dotnet run --project .\Tests\Gameplay\Luo.Gameplay.Tests.csproj -c Release
    $env:LUO_NATIVE_DIR = (Resolve-Path .\Out\native\Release).Path
    dotnet run --project .\Tests\Gameplay\Luo.Gameplay.Tests.csproj -c Release -- --native
    python .\Games\LUO\Tools\export_unity.py --unity-root D:\Unity\LUO --check
    python -B .\Tests\Gameplay\test_material_colors.py
    python .\Games\LUO\Tools\audit_material_colors.py --check

2026-12-20 在独立临时构建目录使用当时的共享契约和原生 Jolt 执行 48 项测试，全部通过。测试覆盖盒体规则、真实碰撞、运动模式、蹲跳、台阶、反重力、自由视角、水域、梯子、移动平台、区域限制、检查点、回放、磁盘跨会话恢复及 A→B→C→菜单三轮流程。

固定步采样在角色 Step 结束后读取水平速度。平地前进第 1 tick 为 12.6953 HU/s，第 128 tick 为 250.0000 HU/s。起跳后第 1 tick 的竖直速度为 295.743 HU/s。第 188 tick 的同一转向输入下，Vanilla、SimpleKz、KzTimer 分别为 248.7471、251.9044、273.7239 HU/s。Jolt 的 Test_A 路线在第 288 tick 结算，脚点约为 (0.99216, 0, 7.16777)。

以上均为独立版测试结果。尚未执行 Unity Play Mode 逐步采样或独立版画面人工验收。静态导出检查不验证动态事件。

## 当前范围

导出器仅覆盖当前三张根层测试场景。更多嵌套 Prefab、任意场景脚本和完整输入重绑定仍待迁移。图鉴、竞速、诊断、涂鸦和字幕的独立实现与剩余差异见后文。回放保存最多五分钟的姿态，回放不重模拟输入。固定场景传送门支持角色穿越、出口阻挡和远端部分碰撞。跨门动态物体、远端平台携带和任意倾斜门的角色穿越尚未接入。渲染工作流已实现屏幕投影，公共 ABI 合并与视口尺寸接口仍待集成。实际音频输出与原版音画时序尚未人工验证。

接口与集成记录见 ../../Workstreams/Gameplay-Requests.md。


## 固定传送门实验场

    .\Out\player\LuoPlayer.exe --project .\Games\LUO\PortalLab.luoproject

从出生点朝前走穿过墙面开口，转身可返回。沿另一侧通道到达终点。实验场使用独立项目和存档，不进入正式目录。

场景的非碰撞标记使用 Role 为 portal。Properties 中的 targetId 指向配对标记，surfaceId 指向静态实体，halfWidth 和 halfHeight 使用世界单位。标记的局部 +Z 指向门的正面。角色当前只支持将世界竖直轴映射到正 Y 或负 Y 的门对。移动每步最多处理四次穿越。触发 portal-traversal 时跑图成绩失效。

PortalNetwork 检查入口、出口开口和出口占用。SourcePlayer 在扫掠和移动阶段处理门面与剩余速度。PortalViews 默认递归两层，最多 24 个离屏视图，按由深到浅提交。当前目标为 960×540。渲染工作流已实现 baseTextureProjection=screen，公共 ABI 和视口比例仍需集成。ABI 合并前显示效果待完整构建和窗口验收。

两种物理后端的门洞测试均在第 42 tick 首次穿越，步后脚点约为 (10, 0, 0.98352)，速度约为 (0, 0, -4.7625) 世界单位/秒。隐藏窗口的 --render-check 已成功提交实验场三帧并调整窗口目标尺寸。该检查未评价门内图像正确性。真实显示画面与 Unity 同机位对照仍待验证。

接口请求、验收证据及剩余任务见 ../../Workstreams/Gameplay-Requests.md。


## 跳跃统计与本地跑图成绩

暂停菜单的跳跃统计与测距可查看上次跳跃、各次转向和两点距离。记录测距起点后继续移动，再暂停记录终点。距离使用角色脚点的三维距离，换算为 HU。命令 measure1、measure2、measure、measureclear 和 jumpstats 提供相同查询。

JumpStatistics 以运动前状态和步末状态采样。起跳速度在完美跳跃规则调整后读取。正常跳跃距离为水平位移乘 HU 比例再加 32 HU 盒宽。转向以输入偏航的角度增量划分，统计包含落地 tick。等级阈值按模式和跳跃类型读取源码中的数组。自由视角、重力切换、传送和读档会取消正在进行的统计。

跑图成绩按关卡保存最近可用的排序前 100 项，保留无效成绩、模式、课程、传送次数及 UTC 时间。排名按同课程中更快成绩计数。暂停菜单可分页查看并确认清空。旧的分课程最佳成绩在首次遇到该课程和模式时迁入。清空后停止导入旧成绩。

2026-12-20 共 57 项自动测试通过。新增测试覆盖等级边界、转向累计、三维测距、限制区、读档取消、记录排序与容量、旧成绩迁移、清空和跨会话恢复。盒体和 Jolt 的同一跳跃测试在第 128 tick 完成，距离为 203.70 HU，空中时间为 0.7500 秒，转向 8 次。该数值来自独立版测试输入，原版同输入对照仍待采集。

## 本地竞速、诊断与图鉴

RaceSession 支持注册本地参与者、开始、固定步计时、完成名次和结束事件。跑图结束时可自动结束本地参赛者。额外参与者通过 Register 与 Finish 接入。原版独立竞速组件的实际挂载与联机行为仍待核对。

MovementDiagnostics 在角色运动结束后采样两次脚点之间的距离。Vanilla 和 SimpleKz 的阈值为 3500 HU/s × 1/128 秒加 8 HU，KzTimer 为 2000 HU/s × 1/128 秒加 8 HU。诊断默认关闭。异常通过 movement-violation 事件报告，可选使当前跑图成绩失效。诊断不会限制速度。传送等恢复操作需要单独核对原版采样时序。

图鉴通过 Tools/export_atlas.py 导出原版四篇文章和分类，关联独立目录中的 851 个关卡条目。文章、关联、双语搜索、分类、已读、收藏、最近和未完成筛选由 Gameplay/Atlas.cs 管理。关卡记录显示尝试次数、完成状态、最佳及上次用时。旧存档没有最近游玩时间时，该时间保持未知。图鉴语言只影响内容语言。

    python .\Games\LUO\Tools\export_atlas.py --unity-root D:\Unity\LUO --check

2026-12-20 盒体与真实 Jolt 测试共 63 项通过。两个导出器的 --check 通过。暂停菜单可打开竞速、图鉴及关卡记录。atlas-search 和 search 需要宿主文本命令入口。原版界面布局、竞速额外参与者、原版诊断采样及真实窗口显示仍待核验。

## 表面涂鸦与字幕

PaintTool 从视角向实体表面发出查询，忽略触发区。每次投影沿表面法线偏移 0.002 世界单位，投影深度为 0.02 世界单位。默认大小为 4 HU，颜色与大小可在暂停菜单调整。连续采样间隔为 0.1 秒，至少相隔 1 HU，最多保留 512 个标记。主视图和离屏视图共享这些标记，清除只移除游戏创建的标记。

来源为 GokzPlayerFeatures.PaintFromView、CreatePaintMark 和 RidahPlayer/Movement/Resources/GokzPaintDecal.png。贴图 SHA256 为 2F635CC75D59E2ED5EC4FEE295BDAEAA06FCD415151ECCA82C3BFD3EDEECDBA0。独立查询距离上限为 1000 世界单位。P 当前单击放置。持续按键状态待宿主提供。通过命令 +paint 和 -paint 可开始及停止连续放置。paint color、paint size、paint clear 提供设置和清除。投影显示和原版图像仍待可见画面对照。

SubtitleTimeline 按音频开始后的秒数安排字幕，空文本隐藏当前行。新序列替换旧序列。暂停时隐藏并冻结时间，恢复后继续，关闭字幕立即清除。LuoGameModule.PlaySubtitledCue 接收音频路径和字幕序列。已检查音频、游戏框架与玩法目录，尚未找到发布场景引用的字幕条目。现有提示音不附加虚构对白。动态字幕引用和音频暂停同步仍待核验。

2026-12-20 盒体与真实 Jolt 共 70 项测试通过。新增测试涵盖投影方向与 HU 大小、颜色、采样间隔、标记上限、视图同步、清除、暂停、字幕排序、覆盖和开关。实际贴花画面和音频设备未验证。

## 按关卡保存的玩家设置与提示

ScenePlayerProfile 按关卡稳定 ID 保存速度、计时、按键、死转向、操作说明、定时提示、跑图消息、跳跃统计和涂鸦选项。主菜单的玩家设置作为未保存关卡的默认值。字幕、音量和运动模式仍为全局设置。首次读取旧版全局设置时，原有玩家选项作为默认值。仅修改全局设置不会为当前关卡创建玩家配置。

PlayerHud 按原版 A/W/S/D/C/J 顺序显示动作。死转向状态在空中向上速度大于 0 且小于 140 HU/s 时触发，水位达到腰部或落地时关闭。当前宿主提供纯文本 HUD，速度状态使用文字标记。方向输入合并后无法显示同时按住 A/D 的状态，原版颜色和布局仍待宿主支持。

GokzPlayerFeatures 的定时提示间隔为 45 秒，使用未缩放时间。独立版轮换已适用的预加速和位置存档提示。滚轮跳跃提示等待输入支持。跑图开始和检查点消息由独立选项控制，默认关闭。提示与消息通过日志和 message 事件提供。

2026-12-20 盒体与真实 Jolt 共 73 项测试通过。新增 HUD 阈值、反重力、水位、提示间隔、消息开关和跨关卡配置测试。原版 HUD 颜色、同时按键和可见窗口布局仍待验证。


## 2026-12-20 门洞远端角色碰撞

固定门洞是独立实验功能。PortalNetwork.TraceRemote 在角色中心越过门面前，将盒体扫掠映射到出口，过滤出口背面和门宿主表面，再将命中法线与位置映回入口。IsHullClear 同时检查入口和出口的占用，供 SourcePlayer 的站起、落地等查询使用。门洞尺寸和盒体投影在世界单位下计算。非直角偏航使用旋转盒查询，穿越时角色仍使用世界轴对齐盒。竖直方向必须映射到正 Y 或负 Y。

Tests/Gameplay 使用盒体和真实 Jolt 验证远端正面与侧面接触、背面遮挡、占用和斜向出口。两种后端的正面阻挡均在第 38 tick 首次使步后速度归零，脚点为 (0, 0, 0.8452)。Jolt 斜向出口在第 100 tick 的脚点约为 (0, 0, 0.8452005)，步后速度为零。无阻挡穿越测试仍在第 42 tick 首次触发。盒体与 Jolt 共 80 项测试通过。

远端接触目前不传递平台姿态，动态物体自身穿越和跨门克隆尚未实现。碰撞查询不能证明刚体经过门洞时的求解器行为。原版同机位画面和运行时门洞逻辑仍需单独核验。


## 2026-12-20 主菜单与加载分支

主菜单增加关于游戏页面。退出游戏需要确认，确认时保存进度。暂停菜单的重新开始、返回主菜单和退出均提供确认与取消，Esc 可返回原页面。相关导航已纳入游戏测试。

原版 LuoMainMenuRuntime.Awake 先检查 Resources 中的菜单壳、批准视图与 Stage/HomeArtwork 的纹理。保存的场景和 Prefab 引用满足静态条件，源码在条件成立时创建黑色相机，失败时尝试加载 MenuBackground。Tools/audit_menu.py 检查这些引用并保存来源哈希。该检查未运行 Unity，实际资源加载与画面仍待验证。独立版主菜单目前使用宿主侧栏，原版画面布局和字体尚未验收。

    python .\Games\LUO\Tools\audit_menu.py --unity-root D:\Unity\LUO --check

2026-12-20 共 81 项盒体和 Jolt 游戏测试通过。新增测试覆盖关于页返回、确认与取消、Esc、退出前保存和暂停菜单切换。加载失败后的宿主恢复仍待集成。


## 2026-12-20 设置草稿

游戏设置打开时复制当前值。切换选项和恢复默认只修改草稿。应用更改后，音量、运动模式、诊断、跳跃统计和字幕按需更新。取消并返回或 Esc 丢弃未应用的修改。主菜单设置作为新关卡默认值，关卡中的玩家显示和涂鸦选项继续按关卡保存。

全局设置与关卡配置使用两个存储键。任一写入失败时保留草稿，恢复运行中的旧值，并尝试恢复已写入的键。恢复写入也失败时会记录日志，存储可能保留部分更新。原生显示模式、完整按键重绑定和原版设置页面布局仍待接入或核验。

82 项游戏测试通过。新增测试覆盖取消、应用、默认值、全局与关卡配置分离、两个存储键分别写入失败后的恢复和重试。


## 2026-12-20 KZTimer 预加速分支

Movement/KzTimerPrestrafe.cs 对应 ThirdParty/gokz-master/addons/sourcemod/scripting/gokz-mode-kztimer.sp 的 CalcPrestrafeVelMod，以及原 Unity GokzKzTimerMovement.UpdatePrestrafeModifier。SourcePlayer 在地面摩擦前采样水平速度，使用当前视角和完整速度判断前后方向，视角俯仰限制为 ±70 度。输入侧向键当前来自合并后的 Move，同时按住相反方向的情况仍依赖宿主提供独立按键状态。

每条命令的返回倍率与内部累计倍率分别保存。转向时没有侧移或速度不超过 248.9 HU/s，当前命令返回 1，累计值保留。空中使用累计值。有效转向按源码的 75 tick 窗口增减，未转向且距上次处理超过 0.2 秒时重置。地面目标速度为 250 HU/s 乘当前倍率。

独立分支测试第 74 次有效转向的倍率为 1.101406，第 75 次为 1.096906。盒体和 Jolt 的角色测试均在第 5 tick 步后读到倍率 1.001800、水平速度 249.9995 HU/s。相同连续转向输入在第 188 tick 的步后 KzTimer 速度为 273.7239 HU/s。共 85 项游戏测试通过。原版同输入逐 tick 数据仍待采集。

## 2026-12-20 碰撞平面与场景光照

SourcePlayer.Slide 使用 GOKZ momsufix 的八次碰撞尝试和五个平面上限。每次前进后重置平面集合，并以原速度求可行的裁剪结果。双平面使用交线方向。ClipVelocity 的修正下限为 0.03125 HU/s。地面首个平面的反弹系数按零处理。实现依赖物理后端的扫掠法线与接触容差，尚未包含原版的坡面修复重试和全部初始重叠处理。

盒体与 Jolt 在双墙夹角处的第 128 tick 均停止于脚点约 (1.09549, 0, 1.09549)。反向移动至第 160 tick，脚点约 (0.63389, 0, 0.63389)，步后水平速度约 226.1126 HU/s。坡面接缝和原版同输入轨迹仍待采样。

导出器读取方向光的 m_Shadows.m_Type 和渲染器的 m_CastShadows。Test_A/B/C 的方向光均关闭阴影，导出对象携带 castsMainShadow=false。SceneLighting 为主视图和门洞视图添加对应 NonShadowCasters，保留动态表面的独立标记。MainMenu.json 明确使用黑色清屏，场景为空且无天空设置。渲染器的实际宿主传递和原版画面对照仍需验证。

2026-12-20 共 88 项游戏测试通过，导出器 --check 通过。新增测试覆盖双墙与离开、各场景阴影标记、门洞视图标记和菜单清屏色。

## 2026-12-20 坡面落地与菜单素材

GokzSlopeFix 对应 gokz-mode-kztimer.sp 和 gokz-mode-simplekz.sp 的 SlopeFix。角色从空中进入地面时，以蹲姿盒向下查询，KzTimer 距离为 2000 HU，SimpleKz 为 3500 HU。法线与重力反方向的点积在 0.7 到 0.999999 之间时，使用完整速度计算水平裁剪，只有水平速度增加才采用修正。Vanilla 不调用该修正。已知动态物体、玩家和敌人角色被排除，门洞远端不参与该查询。物理扫掠与源引擎的接触容差仍有差异。

Jolt 的 20 度坡测试中，初始速度 (0, -4, 4) 世界单位/秒的数学修正得到 (0, 0, 4.817664)。贴近坡面时第 1 tick 步后 KzTimer 水平速度为 243.0170 HU/s。高处落地测试在第 25 tick 读到 KzTimer 和 SimpleKz 为 302.1092 HU/s，Vanilla 为 209.9738 HU/s。原版同输入采样仍待做。

菜单图从原工程按 HomeArtwork 的 RawImage 引用复制到 Content/UI/ApprovedMenuArtwork.png。audit_menu.py 核对 GUID、来源哈希、1672 × 941 设计区域、图像锚点及保存结果。MenuArtwork 提供按窗口尺寸居中适配的归一化矩形和七行菜单位置。宿主尚未提供屏幕贴图公共契约与视口尺寸，当前菜单仍由侧栏显示。外边缘渐隐、文字、焦点和点击布局仍待接入并核验。

2026-12-20 共 91 项游戏测试通过，场景导出和菜单审计 --check 通过。测试核对素材哈希、宽窄窗口适配、落地速度和模式分支。


## 2026-12-20 速度边界与蹲起时序

Movement/SourcePlayer.cs 的 CheckVelocity 对应 cstrike15_src 的 CGameMovement::CheckVelocity。KzTimer 的轴向上限为 2000 HU/s，SimpleKz 和 Vanilla 为 3500 HU/s。逐分量处理非有限值并限制各轴。地面摩擦后、空中加速前和移动结束后采样，水中分支也执行检查。HU 与世界单位使用 52.4934383202 HU/单位转换。斜向总速度可超过单轴限制。

UpdateDuck 对应 CCSGameMovement::CheckParameters、Duck 与原 Unity 的 PrepareDuckInput、UpdateDuckState。原始按键变化扣除 2 点蹲速，基础恢复为每秒 3 点。全蹲或站立状态移动超过 64 HU 时额外按每秒 6 点恢复。Vanilla 使用 0.4 秒连续蹲间隔，SimpleKz 和 KzTimer 使用各自的恢复规则。蹲姿重叠恢复最多向上探测 36 HU。地面蹲起、空中切换、落地后解除延迟和视角平滑均有测试。

地面加速在按下蹲、蹲起过渡或处于蹲姿时使用 0.34 倍加速尺度。行走使用 0.52 倍尺度，并按摩擦前速度与预加速倍率判断行走上限，接近行走目标时衰减加速。模拟输入按原 Unity 的 450 HU/s 命令速度裁剪。空气分支保留原始期望速度与 30 HU/s 加速判定上限的区别。

盒体与 Jolt 共 99 项测试通过。第 1 tick 蹲起时水平速度为 4.3164 HU/s，行走为 6.6016 HU/s，0.01 轴输入的空中加速为 3.5156 HU/s。第 27 tick 完成首次蹲起。再次按蹲时 Vanilla 蹲量为 0.720947，另外两模式为 0.740930。第 1 tick 限制后的斜向速度分别为 4949.7476 和 2828.4275 HU/s。原版同输入逐 tick 采样、接缝与复杂重叠仍待验证。

菜单贴图的渲染层已支持 DesignSize 和 FadeOutsideDesign。主菜单待公共契约和宿主映射合并后提交贴图。先前请求独立视口尺寸的方案已由渲染层设计区域适配取代。


## 2026-12-20 跑图检查点与传送区域

LuoGameModule 对照 GokzRuntime.CanMakeCheckpoint、MakeCheckpoint、TeleportCheckpoint、StartRun、ResetRun、HandleZone 和 BeginZoneTeleport。手动检查点要求落地或梯子，运行中受 anti-checkpoint 限制。传送区域进入后 0.15 秒禁止创建检查点，MultiBhop、SingleBhop、SequentialBhop 区域内也禁止创建。读取检查点清零速度，恢复课程和检查点编号。开始或重置跑图会清空手动检查点列表。

teleport 角色区域使用 targetId 指向目标。teleportDelay 以秒表示，按固定步倒计时，离开区域后仍执行。useDestinationAngles 默认 true，resetVelocity 默认 true。旧 keepVelocity 属性仍可指定保留速度。relativeDestination 为 true 时，目标 Position 作为角色身体坐标系内的位移。目标旋转仍按 useDestinationAngles 处理。目的地被实体占用时跳过传送。延迟按游戏固定步执行，原 Unity 使用 WaitForSeconds，渲染帧边界可能产生差异。

已检查 Test_A/B/C 和 Player.prefab 中 GokzZone 脚本 GUID，未找到直接引用。导出器现支持根级 GokzZone 的区域类型、课程、检查点和传送参数。目标 Transform 可以处于未激活状态，仍须为根级。脚本冲突、嵌套目标及自动启动覆盖会明确报错。合成 YAML 和原版枚举对照已测。动态创建、原版边界与事件顺序待核。

盒体与 Jolt 共 103 项测试通过。新增测试覆盖相对坐标、保留速度与视角、延迟离区后执行、传送后检查点限制、跑图重启清空及课程恢复。


## 2026-12-20 玩家与门洞相机投影

原 RidahFPS.prefab 保存相机垂直视场角 65 度、近裁剪面 0.01、远裁剪面 1000。PlayerAiming.ApplySourceCameraSettings 在找到子相机时覆盖视场角为 73.73979 度，活动门对存在时近裁剪面为 0.01905，否则为 0.01。原玩家 Prefab 引用 RidahFPS。独立版在 UpdateCamera 写入相同参数，固定门对存在时采用活动近裁剪面。PortalViews 将主视图投影参数传递给各级离屏相机。

盒体与 Jolt 共 105 项游戏测试通过。测试覆盖无门、活动门对和各级离屏投影参数。已核对保存值与源码覆盖路径，实际 Unity 相机选择及窗口画面仍待运行采样。


## 2026-12-20 关卡锚点与计时

LuoGameServices.RegisterLevel 在恢复起点后启动 GokzRuntime。独立版在关卡初始化时启动 RunClock，暂停时调用暂停分支，继续时恢复。关卡结算时间与 HUD 使用 Run.Seconds。加载关卡检查点后，本次运行时钟从零开始。显式停止计时后继续移动，结算保留停止时的读数。

LuoCheckpointAnchor 保存锚点 ID，并调用 GokzRuntime.SaveCurrentLocation 保存进入时的姿态和速度。LuoLevelRuntime.RestoreCheckpoint 按 ID 查找锚点，移动到锚点位置与旋转并清零速度。独立版分别保存进入位置和锚点变换。关卡暂停页读取关卡锚点，跑图检查点菜单使用独立的手动列表。恢复时重新解析当前场景中的锚点。锚点缺失或无法脱离重叠时回到关卡起点。

Test_A 的锚点为 (0, 1, 4)，其位置与实体标记重叠。SourcePlayer.TryRecoverPosition 参照原 Unity TryDepenetrateHull，以每次最多 32 HU 的分离修正进行四次尝试。Jolt 在该锚点测得约 0.234 世界单位的向上重叠，恢复后的眼点约为 (0, 2.4542, 4)。继续输入 64 tick 后横向到达约 1.832 世界单位。独立版在恢复时执行修正，原版移动路径的检测时机仍需运行采样。

盒体与 Jolt 共 109 项测试通过。覆盖锚点变更、缺失回退、实体重叠、跨会话恢复、离开锚点、时钟暂停与停止后的结算。原 Unity 窗口运行与事件逐帧采样仍待完成。


## 2026-12-20 关卡多重采样

LuoProgressAndSettings.ApplyGlobalValues 优先使用关卡强制值，随后调用 NormalizeMsaaSamples 和 LuoRuntimeRenderSettings.Apply。独立版 MsaaPolicy 保留原始归一化规则，将关闭映射为 SceneRenderPlan.Samples 的 1。Test_A 的目录数据强制 2 倍，Test_B 和 Test_C 使用全局设置。离开关卡后恢复全局值。独立版默认采用原工程 Standalone 默认质量配置的 Low 管线 2 倍采样。

当前设置页提供关闭和 2 倍的草稿选择。原版会按设备枚举 2、4、8 倍。独立版尚无设备能力查询，4、8 倍设置页选项及不支持采样数的回退仍待集成。当前 RTX 4070 Ti SUPER 的独立隐藏窗口探测成功渲染 1、2、4、8 倍。该结果仅适用于本次设备。盒体与 Jolt 共 110 项测试通过，包含关卡覆盖、草稿、全局保存和返回菜单后的恢复。


## 2026-12-20 进度与位置保存边界

LuoGameServices.StartLevel 与 RegisterLevel 在自动保存开启时写入最近关卡和尝试次数，继续也计一次尝试。关闭时，开始另一关保留原来的最近关卡和检查点。进入可保存的检查点时更新最近关卡。CompleteCurrentLevel 在允许保存完成时记录时间、清除当前关卡检查点并更新最近关卡。继续已完成关卡从起点开始。

GokzRuntime.SaveCurrentLocation 的位置、旋转、速度和课程状态保存在运行时。独立版也只在当前运行时保留该位置，重置跑图或重新加载场景时清除。关卡检查点 ID 独立持久化。恢复锚点不会重新生成位置存档。传送门实验场的位置操作与结束流程不改写常规关卡进度。

盒体与 Jolt 共 111 项测试通过。覆盖关闭自动保存后切关、完成后继续、恢复次数、位置重置及实验场隔离。原版可见窗口和逐事件时序仍待核验。


## 2026-12-20 主菜单文字与素材

按 LuoApprovedMenuView、LuoApprovedMenuItem、LuoApprovedMenuBuilder 的设计区域和预制体引用，导出常规与粗体 Noto Sans CJK SC、SIL OFL 授权和八张阶段图标。Tools/audit_menu.py 核验 TMP 字体源 GUID、预制体图标引用与输出 SHA256。

MenuArtwork 提供七行中文与英文标签、图标和文字矩形、焦点样式与禁用颜色。HitHomeItem 按实际视口等比适配后的区域命中，支持宽屏与 4:3。主菜单侧栏已使用原版中文标签。文字矩形为防止字体裁切保留额外高度，GDI+ 与 TMP 字形基线仍需画面对照。

**2026-12-20 20:16 更新**：屏幕文字、贴图已通过 `ScreenPresentation` 接入生产窗口，主菜单、章节、设置、暂停页可在 `Out/WindowCaptureRun-20261220-r01/captures/menu/` 看到实际画面。主菜单与原版 `Tests/Gameplay/Evidence/OriginalMenuParity-2026-12-20-r01/home.png` 视觉一致：同为 1280×720，布局/素材一致，RGB MAE 为 `2.00061 / 1.52045 / 1.17565`，差异集中在左侧文字抗锯齿区域，非逐字节相同。用户确认 UI 目前一模一样，D23 已把主菜单列为第一版必选项。真实窗口输入、设置持久化、多分辨率与焦点动画仍待最终签收。


## 2026-12-20 存档恢复与版本保护

LuoProgressStore.Load 在读取失败时保留损坏文件并使用空进度。独立版 SaveRecovery 保留原键，将后续写入放入同名 .recovered.v1 键。再次启动优先读取有效恢复键。原键与恢复键都损坏时停止写入。版本不受支持或关键集合缺失时保留原键并停止写入。菜单提示检查存档，日志记录键名。

独立版对进度、设置、关卡配置、图鉴、成绩和回放使用相同保护。恢复键需要手动核对后处理，当前没有覆盖或合并原文件的界面。跨进程同时写入仍需宿主存储提供协调。

盒体与 Jolt 共 113 项测试通过。测试覆盖真实磁盘损坏后的跨会话恢复、未来版本、两个键均损坏，以及尚未读取就写入的回放。

## 2026-12-20 台阶与有限头部空间

Source CGameMovement::StepMove 在向上扫掠受阻时使用实际可到达的终点，再尝试水平移动和向下落地。SourcePlayer.TryStep 现按命中比例限制上升距离，保留 0.001 世界单位碰撞皮肤，并拒绝明显起点穿透。台阶上限仍为 18 HU，地面法线阈值仍为 0.7。

盒体和 Jolt 在 128 Hz 第 55 tick 验证。台阶高 0.18 世界单位，顶面距地 1.60 时脚点到达约 (0,0.18,1.5121)，步后水平速度 250 HU/s。顶面距地 1.49 时脚点停在 z≈0.6952，水平速度 0。修改前两种后端均无法跨过第一种台阶。共 115 项测试通过。原版相同几何的逐 tick 采样尚未取得。

## 2026-12-20 地面边缘复核

Source CGameMovement::CategorizePosition 与 TracePlayerBBoxForGround 在完整 hull 无可站立面时按固定顺序重试四个水平象限。原 Unity GokzKzTimerMovement.CategorizePosition 也有同类重试。SourcePlayer.FindGround 已接入完整 hull 的可站立命中筛选与象限重试，顺序为负 X/负 Z、正 X/正 Z、负 X/正 Z、正 X/负 Z。已有完整 hull 命中时保留其扫掠比例，避免把脚点移过先接触的表面。站立法线阈值保持 0.7，探测范围保持 2 HU 加已落地时的 18 HU 台阶距离。

确定性模拟查询验证第四象限可站立、全部过陡时拒绝，以及完整 hull 同时命中陡面和平面时选取可站立面。盒体与 Jolt 共 116 项通过，导出与菜单审计通过。模拟查询只验证分支和顺序，复杂网格边缘的原版逐 tick 对照仍待采集。

## 2026-12-20 跑图区域课程编号

原 Unity GokzRuntime.HandleZone 在处理区域类型前写入该区域的 course。独立版在跑图开始、检查点、停止、重置、结束和限制区域进入时更新 Run.Course。带 course 的传送区域也更新课程。普通场景传送未指定课程时保留当前值。ResetRun 保留课程编号，同时清除计时、有效性和手动检查点。

盒体与 Jolt 的区域测试覆盖从课程 2 进入课程 4 的检查点和限制区，再在课程 7 结束。成绩写入课程 7。重置测试验证保留课程 4。共 116 项通过。原版区域的实际场景挂载和运行事件顺序仍待核验。

## 2026-12-20 手动回放

依据 GokzPlayerFeatures 的 StartRecording、StopRecording、SaveCurrentReplay、StartReplay 和 TickReplay。暂停页的回放入口支持开始录制、停止、保存、播放当前录制和载入已保存录制。命令 replay start、replay stop、replay save、replay play、replay load 提供相同操作。无参数 replay 播放关卡最佳回放，stopreplay 结束播放。

独立版按关卡存储手动录制，最多 38400 个 128 Hz 姿态帧。保存使用项目存档和损坏保护。载入检查关卡、版本、步长、帧数及有限数值。播放使用独立的角色实例，保留实时角色的运动状态。播放期间忽略游玩按键并冻结跑图时钟。结束后恢复原先的暂停或游玩状态。实时位置在播放期间被实体占用时进入暂停页并提示恢复。

盒体与 Jolt 共 119 项测试通过。验证录制、停止后不追加、跨会话载入、播放期间输入隔离、实时角色身份与速度恢复、暂停状态恢复。Jolt 路径另通过真实磁盘存档读回姿态。原版回放文件格式和超长录制行为仍待对照。

结算页也可打开回放工具，保存或播放本次录制。关卡完成时停止手动录制。返回或按 Esc 回到结算页。盒体与 Jolt 已覆盖此路径。

回放期间平台继续运动时，结束播放会复核实时角色脚下的原地面。原地面仍可站立时刷新平台姿态基准，已离开时解除附着，避免恢复后的首步把角色带到远处。盒体与 Jolt 均验证平台在回放期间移开后的恢复。

## 2026-12-20 KZTimer 预加速源码对照

Tests/Gameplay/compare_prestrafe.py 从原 Unity 的 GokzKzTimerMovement.cs 提取 UpdatePrestrafeModifier 和 GetClientMovingDirection，使用最小向量与角度适配器编译，并与独立 KzTimerPrestrafe 比较。运行需要 Python 3、.NET 8 和原 Unity 项目。命令为 python Tests/Gameplay/compare_prestrafe.py --unity-root D:\\Unity\\LUO。

六组输入共 2160 tick 通过，逐 tick 比较返回倍率、保存倍率和转向计数，浮点容差 0.00002。采样在预加速函数调用时，速度单位 HU/s，频率 128 Hz。连续有效转向的第 74 tick 保存倍率约 1.101406，第 75 tick 因窗口规则衰减至约 1.096906。脚本核对源配置中的开关、倍率上限、阈值、频率和关键常量，并打印源文件哈希。源代码在 Unity 数学适配器下执行，尚未验证 Unity 物理、完整输入链与场景时序。

## 2026-12-20 SimpleKZ 预加速源码对照

Tests/Gameplay/compare_simple_prestrafe.py 提取原 Unity 的 UpdateSimplePrestrafeModifier、CalculateSimplePrestrafeReward 和独立版 SourcePlayer.UpdatePrestrafe，在最小数学适配器下运行两侧方法。命令为 python Tests/Gameplay/compare_simple_prestrafe.py --unity-root D:\\Unity\\LUO。

八组输入共 4096 tick 通过，比较返回倍率、奖励速度、转向速率、间隔计数和转向方向。浮点容差 0.00004，速度在预加速入口采样并以 HU/s 显示。连续 0.4 度转向的第 128 tick 保存倍率约 1.060400，第 512 tick 仍约 1.060400。脚本校验原版常量与模式设置并输出文件哈希。完整输入处理、碰撞和 Unity 场景运行仍待对照。

## 2026-12-20 场景范围与玩家模式审计

运行 python Games/LUO/Tools/audit_scene_scope.py --unity-root D:\\Unity\\LUO --check 可重查构建设置、目录、场景 GUID 和玩家预制体。报告位于 Content/scene-scope-audit.json。三张目录关卡均引用一个 Player 实例，保存的 GokzRuntime.mode 为 1，枚举对应 SimpleKz。脚本检查组件启用状态、继承根对象及场景模式覆盖。实际运行时修改仍需运行验证。

构建设置中的 Test1 是未被游戏目录引用的渲染测试场景，包含 1 个直接相机和 10 个直接网格渲染器。MenuBackground 由菜单源码条件加载。其构建设置 GUID 为 e611e43f453606d46bf22dd6435ba521，路径旁 .meta GUID 为 7a13b4a2d2b75c7418cb8ac380509bd6。原工程保持只读，备用菜单场景的构建与加载行为待核验。菜单正常分支的静态资源检查见 menu-audit.json。

## 2026-12-20 视角灵敏度

设置草稿提供 0.01 至 2 的全局视角灵敏度，默认 0.3。原 PlayerAiming.cs 使用灵敏度乘 3 再加 0.1 的倍率，独立版在固定步进入 SourcePlayer 前采用同一倍率。缩放同时作用于视角、预加速转向和跳跃统计。宿主 Look 以弧度传入，默认设置倍率为 1。界面提供 0.01 与 0.05 的增减按钮，超范围值限制在端点，非有限值恢复默认。

盒体和 Jolt 回归共 121 项通过。新增测试覆盖设置取消、应用、持久化、重新载入以及 128 tick 的两种运动模式缩放对照。KZTimer 2160 tick 和 SimpleKZ 4096 tick 源方法对照仍通过。宿主鼠标原始轴与 Unity 输入轴的物理灵敏度标定仍需实机核验。

## 2026-12-20 界面语言

设置中的语言控制游戏界面、提示、HUD 和目录的中英文显示。语言先在设置草稿中预览，应用后全局保存。沿用已有 AtlasEnglish 存储字段以兼容旧设置。目录与图鉴使用来源的英文名称和正文，原字段为空时保留中文。原版目录中有大量技术条目的英文名称为空，显示结果会保留这些中文名称。

GameText 负责游戏自带界面文本和带数值的常见提示。用户提供的搜索词与字幕保留原文。盒体和 Jolt 共 122 项测试通过，新增覆盖语言预览、取消、应用、持久化、菜单导航和原字段缺失时的回退。完整画面内菜单与窗口呈现仍需宿主接线及验收。

## 2026-12-20 场景环境与材质

导出器按 sRGB 传递函数将 _BaseColor 的 RGB 解码一次，alpha 保留。三个测试场景的方向光 RGB 同样解码一次，强度保留原值。当前导出材质发光均为零，非零发光与 HDR 需要独立核对。

三关共用 Content/UnityProcedural.hdr。UnityTestEnvironment 为三关设置天空和图像环境光。天空与探针来源哈希见 Content/UnityProcedural.json、UnityAmbientProbe.json 和 UnityEnvironmentEquivalence.json。探针为单位世界法线上的九项线性 RGB 系数。运行时从游戏程序集加载探针数据。主视图和离屏视图的共享探针字段仍需集成工作流接线。

Content/material-color-audit.json 比较 19 个可见对象和三盏方向光与 Unity 编辑模式诊断。材质最大线性 RGB 误差约 0.000000094，alpha 误差为零。方向光另用 URP VisibleLight.finalColor 对照，最大误差约 0.000000226。运行 python Games/LUO/Tools/audit_material_colors.py --check 可复核。诊断文件来自 Tests/Rendering/Captures/Unity-2026-12-20/Diagnostics。更新源场景后须重新采集，场景哈希不一致时审计会失败。

盒体与 Jolt 共 123 项测试通过。正式导出已转换 RGB，固定机位截图工具应省略 --srgb-materials。渲染工作流需用新关卡哈希复测。编辑模式证据不覆盖运行时相机及 Volume 修改。

## 2026-12-20 可选组件引用审计

运行 python -B Games/LUO/Tools/audit_optional_features.py --unity-root D:\Unity\LUO --check。报告 Content/optional-feature-audit.json 核对跳跃统计、局部记录、竞速、跑图区和场景计时器的脚本 GUID 及 C# 类型引用。七个组件在保存的文本场景、预制体和资源中均无 GUID 引用。跳跃统计、局部记录和竞速的独立组件仅见定义。GokzZone 由运行时处理方法引用，TimeKeeper 还由 HUD 在无 GokzRuntime 时查询。

审计跳过两个二进制资源。外部包、反射、运行时创建和回调顺序仍需单独验证。已使用的玩家功能由游戏模块集成，独立组件的运行范围保持待查。

## 2026-12-20 加速与摩擦源码对照

运行 python -B Tests/Gameplay/compare_acceleration.py --unity-root D:\Unity\LUO。脚本从原 GokzMovementRules.cs 提取地面加速、地面摩擦、空中加速、水摩擦和水加速方法，从 SourcePlayer.cs 提取对应实现。三种模式按默认参数、表面摩擦 1、128 Hz 测试。每条规则 8192 组确定性输入，另测低速边界。速度以世界单位每秒进入测试。

最大向量误差约 0.000000954 世界单位每秒。低速对照发现水摩擦在计算后需要再次检查 0.1 HU/s 阈值，水加速也需要检查最小愿望速度。已修复两处，并使地面摩擦使用相同的阈值比较。1 世界单位为 52.493438 HU。

测试执行独立的源方法和代码片段，使用最小向量适配器。完整输入、表面参数、碰撞和 Unity 调用时序仍需场景采样。盒体和 Jolt 共 123 项回归通过，KZTimer 2160 tick 和 SimpleKZ 4096 tick 预加速对照仍通过。

## 2026-12-20 游戏快捷键

设置页的快捷键设置可调整自由视角、重力、建立和读取检查点、保存和读取位置、交互与涂鸦。选择按键后返回设置页，应用更改才写入全局设置。重复键和宿主移动用键不可选。恢复默认、取消、保存失败和重启均有测试。HUD 操作说明随设置更新。

当前快捷键处理按下边沿。运动、跳跃、蹲、行走、暂停及鼠标的完整重绑定需要宿主原始持续输入与焦点契约。旧 Unity rebinds 存档尚未迁移。接口请求见 Workstreams/Gameplay-Requests.md。

## 2026-12-20 关卡进入设置

原版 LuoGameUI.Approved.ApprovedEntry、LuoGameServices.StartLevel 和 LuoLevelRuntime.RestoreStart 支持本次游玩的起点、计时、速度、移动数据、提示和自动保存设置。导出器从目录读取三个发布关卡的起点、检查点及设置限制。进入设置页支持切换和恢复默认，重开和越界恢复保留本次出生点，重新进入恢复默认。显式覆盖不会写入全局设置或玩家配置。

Test_A 的 checkpoint-a 锚点为 (0, 1, 4)。该位置与实体标记有重叠，独立版使用现有有界脱离查询，将角色恢复到约 (0, 1.235, 4)。此处为独立物理后端的适配，原版碰撞与回调顺序仍待运行采样。Jolt 第 100 tick 到达完成触发器。盒体与 Jolt 共 126 项通过。导出、菜单及场景审计通过。

## 2026-12-20 目录搜索与收藏

关卡目录搜索支持名称、编号、别名、分类和章节。关卡详情显示技术说明与进度，收藏与图鉴和关卡记录共享。写入失败时恢复独立快照，保留原收藏和浏览时间。盒体与 Jolt 共 127 项通过，含跨页面、写入失败和重新载入测试。

## 2026-12-20 音频设置

音频设置草稿支持主音量、音乐、界面和效果总线，每次调整 5%。应用成功后将主音量乘各总线音量传给宿主。取消或保存失败保持原音量。静音时不创建新的提示音播放请求。

盒体与 Jolt 共 128 项通过，含模拟音频的混音、静音和失败回滚。当前游戏无已接入的音乐播放，真实音频设备输出与暂停时序仍待验证。

## 2026-12-20 原版全局设置导入

主菜单打开游戏设置，选择“导入 Unity 设置”。将 Unity 的 `LUO.GameFramework.Settings.v3`、`v2` 或 `v1` PlayerPrefs 字符串值保存为 UTF-8 JSON，放到宿主程序所在目录的 `Imports/UnitySettings.json`。也可由宿主通过游戏命令接口传入 `import-settings <文件路径>`。当前窗口的文本命令入口仍待宿主提供。

导入会显示字段和值。采用后先进入设置草稿，点击应用才写入独立版存档。取消或保存失败时维持原设置。源文件只读。导入仅在主菜单设置中开放，已有的关卡专用配置仍优先。

支持速度、计时、移动统计、提示、字幕、自动保存、语言、视角灵敏度、主音量、音乐、效果音量和关闭或 2 倍多重采样。版本 1 按原迁移规则启用字幕。原版显示与画质设置、键位覆盖等未映射字段在预览中列出。高倍采样需宿主设备能力接口。界面音量和现有快捷键保持原值。输入限制为 64 KiB 的 UTF-8 JSON，未知版本和格式错误会拒绝导入。

## 2026-12-20 原版进度合并

从主菜单打开游戏记录，选择导入 Unity 进度。将原版 `Application.persistentDataPath/LUO/Progress.json` 的副本放到宿主程序所在目录的 `Imports/UnityProgress.json`。宿主也可通过游戏命令接口调用 `import-progress <文件路径>`。

支持原版进度版本 1。预览显示匹配、新完成和未知条目数。确认后合并到独立版存档。已有完成状态保留，尝试次数和检查点使用次数取较大值，最佳时间取较快值。已有继续位置优先。没有本地继续位置时，才采用可进入的关卡及其有效检查点。原版进度只保存检查点标识，导入后的检查点计时与跳跃数从零开始。

未知标识、收藏和最近列表不导入。源文件只读。格式错误、版本不支持或文件超过 4 MiB 时拒绝导入。保存失败保留本地进度，预览可重试。盒体和 Jolt 均验证了确认、失败重试、继续与检查点恢复。

## 2026-12-20 发布关卡事件审计

运行 `python -B Games/LUO/Tools/audit_scene_behaviours.py --unity-root D:\Unity\LUO --check` 可核对三张发布关卡直接保存的游戏脚本、启用状态、出生变换、检查点标识与完成触发器。报告位于 Content/scene-behaviour-audit.json，列出原脚本哈希和对应游戏方法。

Test_A 有一个运行时、一个出生点、一个完成触发器和一个检查点。Test_B、Test_C 各有一个运行时、一个出生点和一个完成触发器。审计不涵盖玩家预制体内部、动态创建、反射和 Unity 物理事件顺序。实际独立版路线另由盒体与 Jolt 测试验证。

## 2026-12-20 原版图鉴与收藏合并

从主菜单打开图鉴，选择导入 Unity 图鉴。将原版 `Application.persistentDataPath/LUO/AtlasEntries.json` 的副本放到宿主程序目录的 `Imports/UnityAtlas.json`，可合并阅读、收藏和最后查看时间。

同一入口也接受原版 `Progress.json`，此时仅合并关卡收藏。需要同时导入两份文件时可依次操作。宿主也可通过游戏命令接口调用 `import-atlas <文件路径>`。

预览会显示匹配、新阅读、新收藏、更新时间和未知条目数。确认后合并，已有阅读与收藏状态保留，查看时间取较晚值。进度文件的最近列表顺序不会导入。未知标识跳过，源文件只读，保存失败可重试。

## 2026-12-20 蹲起源码对照

运行 `python -B Tests/Gameplay/compare_duck.py --unity-root D:\Unity\LUO`。脚本提取原版的蹲输入、蹲状态、完成蹲起、解除蹲起和站起许可方法，并执行独立版 SourcePlayer.UpdateDuck。三种模式各运行七组 512 tick 输入，共 10752 tick。对照蹲速、蹲量、眼高曲线、碰撞体状态、上次蹲起时间、位置和速度恢复点。速度单位为源码中的蹲速系数，位置为世界单位，固定步为 1/128 秒。

测试脚本提供地面、梯子、落地、站立空间与位移输入。原版数学、碰撞和地面分类由适配器提供。该测试发现并修正了梯上松开蹲键时提前完成起身的问题。盒体和 Jolt 的梯子场景也有回归测试。真实 Unity 物理、梯子接触和事件顺序仍待运行采样。

## 2026-12-20 Unity 按键覆盖导入

从主菜单的设置、快捷键页面选择“导入 Unity 按键”。将 Unity PlayerPrefs 的 `rebinds` 字符串值保存为 UTF-8 JSON，放到宿主目录的 `Imports/UnityBindings.json`，或调用 `import-bindings <文件路径>`。原版全局设置中的 `bindingOverridesJson` 也可随设置一起预览。

按保存的动作名称和绑定 GUID 核对 LUO 的重力、交互和涂鸦快捷键。仅导入当前宿主可表示的键盘键，其他设备、复杂交互、处理器和未映射动作跳过。冲突时保留本地快捷键。涂鸦键目前只支持按下触发，持续按住需要宿主持续输入接口。运动和暂停的完整重绑定仍待宿主支持。采用仅修改设置草稿，应用后保存，源文件保持只读。

运行 `python -B Tests/Gameplay/audit_unity_bindings.py --unity-root D:\Unity\LUO` 核对三个映射的原始动作及绑定标识。

## 2026-12-20 跳跃统计源码对照

运行 `python -B Tests/Gameplay/compare_jumpstats.py --unity-root D:\Unity\LUO`。脚本提取原版 RecordMovementTick、GetHorizontalSpeedHu 和 GetJumpTier，使用脚本化运动样本执行原方法与独立版 JumpStatistics。三模式九组共 32400 tick，另测 108 个等级阈值边界。按 128 Hz 采样，速度单位 HU/s，距离单位 HU，位置为世界单位。

原版禁用统计时跳过整个观察，包括上次地面状态和速度。独立版此前会取消当前跳跃，现保留采样直到恢复。跨禁用区域的计时与转向按实际观察到的 tick 计算。显式重置、传送、自由视角和统计设置切换仍清空独立版的活动统计，避免跨位置累积。真实 Unity 运动与区域事件顺序仍待运行采样。

## 2026-12-20 Unity 回放导入

进入对应关卡后，在暂停菜单的回放工具中选择“导入 Unity 回放”。将原版 `gokz-replay.json` 复制到宿主目录的 `Imports/UnityReplay.json`，或调用 `import-replay <文件路径>`。文件以只读方式打开，支持 128 Hz、最多 38400 帧和 32 MiB。

原 GokzReplayClip 保存位置、角色旋转、速度、地面与蹲状态、跳跃数。播放采用位置、旋转、速度和蹲状态。原文件缺少关卡标识、重力和梯子状态，预览要求确认当前关卡，并选择整段普通或反向重力。无法恢复逐帧重力切换、梯子附着或未记录的相机俯仰。时间戳变化时仍按每固定步一帧播放。

采用后替换内存中的手动录制。可在回放工具中播放或另行保存，取消不改变录制和源文件。播放结束恢复原角色。

## 2026-12-20 重力与视角

运行 `python -B Tests/Gameplay/compare_gravity_view.py --unity-root D:\Unity\LUO`。脚本提取原版重力切换、重力横滚与瞄准更新方法，使用简化的 Unity 数学适配器与独立版固定步比较。八组共 4096 步，覆盖持续和快速翻转、鼠标输入、俯仰限制及两种步长。

重力切换保持碰撞盒中心和世界视线方向。相机横滚在固定步以 `clamp(5 × dt, 0, 1)` 向 0° 或 −180° 渐变。自由视角进入时按当前重力直接设置横滚。传送、重置和回放姿态恢复时按重力方向设置横滚。运动输入使用稳定重力坐标系。真实 Unity Update 与 FixedUpdate 的排列及窗口观感仍待运行采样。

## 2026-12-20 菜单颜色与文字

`MenuArtwork.HomeTexts` 的颜色已经从原版 sRGB 色值做 8 位量化并解码为线性 RGB。alpha 保持线性。纹理由渲染器按 sRGB 视图解码，白色纹理着色无需再次转换。接入屏幕文字时请直接传递这些线性颜色。

居中阶段标题提供 `BaselineOffsetEm = 0.056`，主菜单按钮保持默认 0。偏移依据渲染工作流的 Noto 字体居中样本。按钮的左对齐及实际菜单窗口仍需对照。宿主屏幕绘制、文字及输入契约接线仍待集成。

## 2026-12-20 移动平台接触

平台携带使用相邻固定步的姿态差估算局部点位移。携带遇墙时，通过与角色移动相同的平面滑动处理剩余位移，并排除承载平台自身。盒体和 Jolt 测试覆盖单墙切向滑动、双墙夹角及跳跃继承的平台速度。Jolt 另验证旋转平台 128 步的离轴位置。

Unity 的刚体路径使用 GetPointVelocity，普通 Transform 路径采样位置差。独立版的姿态差估算在大角步、瞬时角速度与挤压场景中可能有差异。动态物体互推、天花板挤压及真实 Unity 更新顺序仍待验证。

## 2026-12-20 HUD 计时与完美跳

运行 `python -B Tests/Gameplay/compare_hud.py --unity-root D:\Unity\LUO`。脚本提取原版 HUD 的计时格式、速度颜色与按键格式方法，使用轻量数学及状态适配器对照。20018 组时间样本、512 组颜色样本和 64 种按键组合通过。盒体和 Jolt 均验证跳跃后持续显示完美跳，落地恢复普通速度样式，下次跳跃更新标记。

计时显示按原版先截断 float 毫秒，小时存在时显示三位小数。独立版在超出 uint 毫秒范围时饱和处理。跑图状态行不再重复输出计时，关闭计时显示后不会从状态行泄漏时间。完整 HUD 布局、颜色和持续按键仍待宿主屏幕接口接线验证。

## 2026-12-20 检查点快捷菜单

GokzHud 的检查点菜单默认可见。游玩时数字键 1 建立检查点，2 返回当前检查点，3 和 4 前后切换，5 暂停或恢复跑图，6 返回本次出生点并重新计时。主键盘和数字键盘均可使用。`gokz menu [on|off|toggle]` 控制菜单显隐，隐藏后数字键不执行菜单动作。菜单暂停冻结运动和跑图时间，普通暂停界面返回后保留该状态。反检查点、反暂停和传送限制继续生效。

`CheckpointPanel` 提供时间、传送类型、六项标签及可用状态，供后续屏幕绘制接线。当前宿主使用文字列表回退，菜单位置、背景和启用颜色仍待屏幕接口与画面对照。原版 HUD 的菜单时间独立于关卡计时显示设置。盒体与 Jolt 已验证数字键、限制区、保存位置后检查点选择、暂停恢复和重开。

## 2026-12-20 HUD 选项命令

游玩时支持 `sm_speed [on|off|toggle]`、`sm_options <speed|keys|deadstrafe|jumpstats|strafe> [on|off|toggle]` 和 `sm_jso`。也可使用 `gokz` 前缀。省略值时切换当前值。保留原版的常用别名和布尔值写法。

设置保存到当前关卡的玩家配置。跳跃统计开关变化时取消正在收集的统计。无效参数不更改设置，写入失败时恢复原值。跨会话与其他关卡默认值已测试。

## 2026-12-20 Unity GOKZ 场景配置导入

在关卡暂停设置选择「导入 GOKZ 配置」，默认读取宿主目录的 `Imports/GokzProfile.json`。也可调用 `import-gokz-profile <路径>`。原版 PlayerPrefs 的键为 `GOKZ.profile.` 加场景路径，JSON 值不含场景标识。预览需确认当前关卡，采用到草稿后还须应用设置才能保存。

支持中心面板、跑图类型标记、计时、速度、按键、死转向、统计、提示及操作说明。标准调色板和三档涂鸦尺寸可准确映射。自定义颜色、其他尺寸及未支持字段保留现值，并在预览列出。文件限 64 KiB，重复字段或无效类型会拒绝。源文件保持只读。

中心面板关闭时隐藏中心计时与按键，速度仍可显示。检查点菜单的类型标记独立控制。完整中心与底部布局等待宿主屏幕绘制。

## 2026-12-20 切关失败探针

运行 `dotnet run --project Tests/Gameplay/Luo.Gameplay.Tests.csproj -c Release -- --probe-load-failure`，并将 LUO_NATIVE_DIR 设为原生库目录。探针在测试输出的 Levels 目录创建唯一临时文件，结束时删除该文件。它检查未知关卡和初始化失败后原关卡是否保留。

2026-12-20 未知关卡保留成功，初始化失败后旧 Context 已释放，探针退出 2。常规回归不含该探针。宿主异常路径及恢复请求见 Workstreams/Gameplay-Requests.md。

## 主菜单动画与无障碍

`LuoGameModule.HomeMenu` 保存选中项、逐项高亮和布局。主菜单打开时保留选中项，禁用继续时将该项退回章节选择。上下导航循环经过全部七项，点击禁用项不会激活。鼠标在移动至少 1.5 像素并进入另一项时改变焦点。

`HomeMenu.Tick` 在游戏 Update 中推进。布局以 1 − exp(−24 × dt) 插值，高亮进入和退出分别为 0.18 秒与 0.14 秒，并采用三次缓出。减少动态效果开关使布局和高亮立即到位。高对比度将禁用项的原版灰色从 0.54 改为 0.82。两项作为全局设置保存，并支持 Unity 设置 JSON 导入。

`MenuArtwork.HomeSprites()` 包含背景、品牌、边框、方块和阶段图标。品牌图来自渲染工作流的 LuoMenuMark 生成图，SHA-256 为 `034f9a88400159cb2d010eac1ab0d5d8565f4310bf827db1e2d56ab5f875cc18`。白色单像素图为本项目生成，供矩形着色使用。

`HomeMenu.Texts` 返回设计区域内归一化的文字。按钮使用 Midline 布局，阶段标题保留 0.056 em 基线。传入以设计像素返回首选宽度的测量函数后，选中标签最多宽 300 像素。`HomeMenu.TrailSprites` 使用同一测量函数放置十二个渐隐方块。贴图的 Tint 为线性 RGB 与直通 alpha，空值表示白色。

宿主提供视口与输入后，导航调用 `HomeMenu.Move`，指针调用 `PointerMove`，点击调用 `Click`。有效点击返回索引，确认键使用 `FocusedIndex`，由 `ActivateHomeMenu` 执行。进入页面时用 `ResetPointer` 同步当前指针。当前窗口仍用侧栏回退，画面内布局与操作尚待宿主接线和可见窗口验证。高对比度与减少动态效果在其他菜单页的视觉效果仍待实现。

## 章节浏览

主菜单、暂停页和结算页的章节入口打开分类与关卡浏览器。按原批准视图分为渲染目录与原有目录，默认渲染目录。类别、章节和关卡按原排序展开，每页最多 50 项。搜索跨当前目录，匹配显示编号、当前语言名称、分类名称及别名。英文内容缺失时保留原中文。

选中关卡立即更新预览与可用操作。收藏沿用图鉴存档，进入设置返回后保留浏览位置。控制台 `search <文本>` 在浏览器内更新查询，其他页面保留原有搜索流程。

`Browser` 提供分类、当前页、选中项、焦点与滚动偏移。上下导航即时选择分类或关卡，Tab 在分类、关卡和页脚间切换。鼠标进入可调用 `Browser.Focus`，点击或确认调用 `ActivateCatalogFocus`。移动调用 `MoveCatalogFocus`，切换区域调用 `CycleCatalogFocus`，搜索调用 `SearchCatalog`。页脚数据由 `CatalogFooter` 提供，禁用项可获焦点但不会执行。

原设计区域为 1672 × 941。分类视口为 (75, 244, 355, 514)，关卡搜索为 (463, 238, 550, 54)，关卡视口为 (463, 306, 550, 450)。分类和关卡行高均为 48。详情区以 (1050, 244) 为起点，将 746 × 560 的预览缩放至 0.75。当前仍以侧栏回退提供操作，三栏绘制、裁剪和窗口输入待宿主接线。

### HUD 屏幕布局

`BuildHudScreen(context, width, height, measure)` 输出物理像素坐标的背景和文字片段。坐标原点位于视口左上角，颜色为线性 RGB 与直通 alpha。宿主须提供同一字体的文字宽度和行进高度，宽度应包含尾随空格。中心面板、底部速度及检查点面板各自按原 RectTransform 锚定。现有 HudLines 继续提供文字回退。速度字号为全局设置，默认 0.5，范围 0.1–1.0，支持 Unity 设置导入。

跳跃统计 HUD 在落地完成后显示 6 秒。报告保留在统计对象中供暂停菜单查看。转向明细每行最多三项，屏幕布局使用 18 像素字号并以视口中心向下 250 像素为中心。

章节浏览可通过 `BuildCatalogBrowserView(measure)` 获取设计像素行、裁剪矩形、页脚和预览文本。按 `CatalogBrowserView.HitTest` 使用归一化视口指针，返回搜索、分类、关卡、页脚或预览命中。行的完整 Bounds 与 Clip 分开保留，绘制时使用裁剪区域。页脚测量采用设计像素。

图鉴的关联内容在仅有一项时直接进入，多项时先显示选择列表。文章间可逐层返回。关联关卡定位到所属分类和分页，返回后恢复原图鉴页面。

### HUD 补充文字

BuildHudScreen 的 SupplementalLines 只包含关卡名、操作说明、状态、字幕等尚未布局的补充文字。宿主可按现有提示区域绘制。HudLines 仍提供完整纯文字回退，使用屏幕布局时无需解析该列表。中心面板开启时提示已在屏幕布局内。关闭时一般提示进入 SupplementalLines，GOKZ 命令反馈随中心面板隐藏。

### 章节预览布局与资源审计

原版目录的 35 个分类、849 个章节、851 个关卡的 previewImage 均为空，851 个 loadingBackground 也均为空。源引用和哈希记录在 Content/catalog-preview-audit.json。运行 python -B Games/LUO/Tools/audit_catalog_previews.py --unity-root D:\\Unity\\LUO --check 可复核。原资源加入图片后需重新审查导出和显示。

CatalogBrowserView.Preview 提供原版预览占位、标题、正文裁剪与角标矩形，使用 1672×941 设计像素。可进入的关卡显示预览图未配置提示和角标。其余状态及空结果收起预览区。正文包含不可进入原因和技术说明。文字字号按设计缩放后为标题 23.25、正文及占位 18。窗口绘制仍待宿主验证。

### GOKZ 命令分派

支持 gokz 前缀和常用直接别名。gokz startpos、returnstart 返回本次起点，清零速度、保留计时并使本次成绩失效。gokz restart 返回起点并重新计时。gokz next、prev 在跑图检查点间移动。gokz mode 支持 vnl、skz、kzt 及完整名称。gokz replay、saveloc、loadloc、measure 系列和 HUD 命令均通过对应处理器执行。

应用自身的 menu、next、restart 保留主菜单、下一关和重载关卡的含义。与跑图同名的操作请使用 gokz 前缀。起点被占用时独立版尝试安全出生点恢复，仍被阻挡则保留当前位置。

### GOKZ 命令反馈

按 GokzHud.OnCommandCompleted，命令反馈显示 4 秒，仅在中心面板开启时显示。一般游戏提示保留独立的 3 秒窗口。无效检查点、暂停和导航命令通过 command-feedback 事件报告，避免触发游戏消息事件。命令结果支持中英文。盒体与 Jolt 共 190 项通过。

## 2026-12-20 检查点继续

原版进度文件记录关卡与检查点标识。重新进入关卡时，GOKZ 时钟从零开始。独立版继续时也从零计时，旧独立版存档中的检查点时间和跳跃字段仅为兼容保留。运行中的手动检查点读取仍遵循各自的运动状态规则。

## 2026-12-20 滚轮跳跃

原版 SurfCharacter 在输入更新时将滚轮向上排队为一次跳跃请求。独立运动已接收 Pressed 中的 WheelUp 边沿，沿用键盘跳跃的地面、水域和梯子分支。宿主需要提供该边沿，建议补丁见 Tests/Gameplay/BridgeParity/ProposedWheelInput.patch。原版的旧滚轮偏好只保存设置，当前输入分支没有读取它。真实窗口滚轮与焦点仍待验证。

## 传送门实验场

实验场包含一对固定门和出口旁的观察角色。角色由场景胶囊碰撞体与基础图形组成，沿局部 X 轴周期移动。进入后按 W 穿过蓝色门，转身可返回。此场景和角色为独立编写的演示资源，原项目角色外观及动态行为的一致性仍待核验。

**D25/D26 修正**：固定门对实验场只是辅助回归夹具，不能替代玩家放门。第一版必须实现 `PortalPlacement` 武器链，玩家用鼠标左/右键自行放置两个门并穿越；同时必须实现原 Player 预制件已挂的武器本体和径向换武器系统（RingMenu / RingElement / PickupAction，PortalGun / MagnetGun / LaserWeapon），可切换、手持、开火/放门。D26 已废弃“完整武器矩阵仍非首版门槛”的说法；未挂/未导出的额外武器按完整范围后续补齐。

## 第一关与演示场景

在 LUO 章节菜单选择“第一关”即可进入原项目的 `Assets/_Recovery/0.unity`。场景数据见 `Levels/FirstLevel.json`，来源报告见 `Content/first-level-export.json`。该场景默认使用 KZTimer 模式，场景专用设置独立保存。九个网格对象与静态碰撞已核对，四个未解析材质暂使用中性颜色并保留原 GUID。

传送门实验场位于章节菜单的“引擎演示”分类。按 W 穿过蓝色门，转身可返回。出口附近的观察角色沿局部 X 轴周期移动，是演示资源。

在项目根目录执行以下只读核验。

```powershell
python -B Games/LUO/Tools/export_first_level.py --unity-root D:\Unity\LUO --check
python -B Tests/FirstLevelAudit/Verify.py --level Games/LUO/Levels/FirstLevel.json --check-source D:\Unity\LUO
python -B Games/LUO/Tools/audit_catalog_scope.py --unity-root D:\Unity\LUO --check
```

[第一关回归和画面](../../Tests/Gameplay/Evidence/FirstLevelFromMenu-2026-12-20-r01/manifest.json)记录当前验证范围。完整 Player 功能和原版动态外观仍待逐项验证。
## 自述对话

场景对象设置 `role` 为 `self-dialogue`，使用启用传感标记的碰撞体。在 `properties` 的 `dialogue` 字段中保存序列化后的 `SelfDialogueDefinition` JSON。可用 `JsonSerializer.Serialize` 生成，字段包含 `Trigger`、`ActionKey`、`AnimateText`、`AnimationSpeed` 和 `Lines`。每句包含 `Text` 和可选的项目音频路径 `Audio`。

`Trigger` 支持 `Collision` 和 `Input`。默认输入键为 F，动画速度为 0.5，翻句间隔为 0.5 秒。进入区域后按键开始或翻句，离开区域结束。事件通过游戏模块的 Event 发布。原始场景内容和事件连接仍需逐项迁移。

[布局与测试证据](../../Tests/Gameplay/Evidence/SelfDialogue-2026-12-20-r01/manifest.json)使用示例文本。当前将参考画布等比放入视口，字体和切片背景采用引擎绘制，原版动态画面对照仍待完成。
自述对话的拉丁文字使用原项目的 Liberation Sans TTF，许可见 `Content/UI/LiberationSans - OFL.txt`。中文使用现有 CJK 字体。字体来源与布局见[最新证据](../../Tests/Gameplay/Evidence/SelfDialogue-2026-12-20-r02/manifest.json)。
## 角色控制动作

场景对象的 Role 可设为 player-action，使用 Properties 中的 action 和 value 指定动作。action 支持 lock-jump 和 freeze，value 为 true 或 false，省略时为 true。Role 为 interact 的对象也支持这两种动作。锁跳只改变跳跃输入。冻结同时关闭移动、跳跃和蹲伏，解除冻结会重新打开三项。动作在进入传感器或执行交互时处理。

对应原 PlayerAction 的 LockJump 和 Freeze。当前场景动作导出与原 Unity 运行时顺序尚待核对。[盒体测试](../../Out/GameplayPlayerControlActions-20261221-r01/batch.json)覆盖触发、交互、HUD 和恢复。

## 章节详情换行

[字体探针](../../Out/ChapterTextWrap-20261221-01/probe.log)复现参考图中的换行差异并验证候选算法。生产接入构建失败后已按 D28 回滚，尚未通过生产画面对照。见[停止记录](../../Out/ChapterTextWrap-20261221-01/stopped.json)。
