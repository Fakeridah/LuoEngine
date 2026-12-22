# 对话二　LUO 游戏逻辑与内容

<!-- LUO-DECISIONS-20261220 -->
## 三方已确认决定

用户已保留完整原项目范围，武器功能必须有，相关受限工作保留未完成且整体不签收。用户已授权游戏对话接手本轮共享接口、宿主合并和仅限 LuoEngine 窗口的验收。请勿重复询问这两项。最新分工、文件归属与交接见 [三方协调入口](COORDINATION.md)。旧记录中的等待授权状态已被上述决定取代。

## 任务

实现独立 LuoEngine 上的 LUO 游戏模块和自有场景数据。以当前 LUO 的行为为基准，逐项迁移并测试。游戏运行期间无需 Unity。原工程仅供只读参考。

## 先读

- ../Engine/Managed/Luo.Engine/Contracts.cs 是共享 C# 契约
- ../Engine/Native/include/luo_api.h 是集成接口
- ../MILESTONES.md 的功能验收表
- D:\Unity\LUO\Docs\MOVEMENT.md、PLAYER_FEATURES.md、GAMEPLAY_AND_EVENTS.md、UI_AND_SETTINGS.md、RENDERING_AND_AUDIO.md
- D:\Unity\LUO\Assets\Ridah\RidahPlayer\Movement
- D:\Unity\LUO\Assets\Ridah\GameFramework

## 文件所有权

游戏侧维护 Games/LUO/、Tests/Gameplay/ 和游戏交接文档。用户已授权本对话接手共享接口与宿主合并，当前归属以 COORDINATION.md 的最新交接为准。渲染文件按交接边界协作。原 Unity 项目仅作只读参考。

## 首轮交付

1. 建立 Games/LUO/LUO.Game.csproj，引用 Engine/Managed/Luo.Engine/Luo.Engine.csproj，目标 net8.0。提供 public LuoGameModule : IGameModule，无参构造。项目配置的 moduleType 使用 LUO.Game.LuoGameModule, LUO.Game。
2. 创建 Games/LUO/LUO.luoproject 与 Levels 下的 Test_A、B、C 数据。使用 Contracts.cs 的字段和 JSON 序列化形式。向量为 {x,y,z}，四元数为 {x,y,z,w}，颜色为 {x,y,z,w}。场景 ID 分别为 test.coordinate.start、test.coordinate.checkpoint、test.progress.finish。核对原场景几何、碰撞、触发区、出生点和灯光。A 的检查点圆柱有独立实体胶囊，另有盒形触发区。
3. 实现 128 Hz 角色运动，复用原有规则的数学行为，按查询接口执行扫掠、滑动、台阶、地面、蹲起和跳跃。默认模式核对 SimpleKz。逐步补齐 Vanilla、KzTimer、预加速、梯子、水、反重力、移动平台与无碰撞视角。原项目使用 HU，统一在边界换算。FixedUpdate 由宿主调用，游戏模块拥有角色位置与速度。
4. 用 GameContext 的 Overlay、HudLines、RequestLevel、Saves 和 Paused 实现主菜单、选关、暂停、重试、结算和继续。输入 Look 为弧度，局部 +Z 前进，+Y 向上。触发区通过 OverlapBox 检查并依据 Entity ID 和 SceneObject.Role 处理进入、离开，避免重复结算。
5. 逐步补齐跑图计时、检查点与存读点、统计、回放、提示、区域与事件、通用交互及传送门空间变换。每项维护独立测试。其余场景脚本和效果逐个登记，按实际使用补齐。绘制特殊效果需要与渲染对话协调接口。
6. 目录保留稳定 ID 和发布状态。未关联场景的条目允许浏览，禁用进入。进度与设置通过独立存储，避免改写 Unity 的存档。

## 验证

优先用可重复输入测试角色状态、地面与墙面、蹲起、触发顺序、检查点、重试、跨启动进度。记录每步状态与原版差异。测试可先使用测试物理实现，集成后必须用真实 Jolt 查询复测。没有完整复现的功能列为待做。

## 交接

完成后更新本文件末尾的进度记录，列出文件、命令、结果、未完成项和接口请求。不要修改其他对话负责的文件。
## 当前集成接口

GameContext.Audio 提供项目内音频加载与播放。GameContext.Rendering 提供 SceneRenderPlan，宿主按 Views 顺序绘制离屏目标。材质 BaseTexture 可引用目标名。PortalLink 提供刚性空间映射，游戏模块负责穿越规则与相机视图。

宿主在 Esc 按下时调用 Command(context, "pause")。其他按键由 InputState.Pressed 传入固定步。根构建支持 .\Build.ps1 -RunGpuTests -RequireGame -RequireRenderer。游戏项目存在时会执行 --verify。
## 2026-12-20 游戏工作流最新状态

- Games/LUO 已实现关卡目录、场景导出、玩家运动、事件、进度、跑图、回放、图鉴、设置和菜单逻辑。Tests/Gameplay 的盒体与 Jolt 共 111 项通过，导出与菜单审计通过。
- Test_A 强制 2 倍多重采样。关卡进度和运行时位置的生命周期已与源码分开处理。细节与剩余差异见 Games/LUO/README.md 和 FEATURE-INVENTORY.md。
- 多重采样设备能力、屏幕贴图与菜单交互、显示模式和输入重绑定仍有宿主依赖。请求见 Gameplay-Requests.md。原版逐 tick、可见窗口、音频和固定机位对照尚未完成。
- 当前尚未签收阶段 D。未完成的功能与证据继续按 PROJECT_PLAN.md 的验收门跟踪。

## 2026-12-20 游戏工作流存档保护

- 已交付进度生命周期、运行时位置、菜单字体与布局、关卡多重采样和存档保护。盒体与 Jolt 共 113 项测试通过，导出和菜单审计通过。
- 真实磁盘损坏后保留原键并使用恢复键。未来版本和双键损坏时停止写入。原 Unity 存档迁移、恢复文件管理和多进程协调仍待完成。
- 菜单画面内绘制及输入、采样能力、显示模式和重绑定仍依赖宿主接线，详见 Gameplay-Requests.md。阶段 D 尚未签收。

## 2026-12-20 游戏工作流台阶头部空间

- Source StepMove 的有限头部空间分支已接入，盒体与 Jolt 共 115 项测试通过。第 55 tick 的通过速度为 250 HU/s，头顶空间不足时为 0。
- 原版同几何逐 tick 对照仍待取得。阶段 D 尚未签收。

## 2026-12-20 游戏工作流地面边缘检测

- 已实现完整 hull 可站立面筛选及四象限重试，保留先接触的完整 hull 扫掠比例。盒体与 Jolt 共 116 项通过，导出与菜单审计通过。
- 模拟查询覆盖分支和顺序。复杂网格及 Unity 同输入逐 tick 对照待完成，阶段 D 尚未签收。

## 2026-12-20 游戏工作流跑图课程编号

- 区域进入时按源实现更新课程，重置保留课程。盒体与 Jolt 的跨课程及成绩保存验证通过，共 116 项通过。
- 区域为测试构造，原版实际挂载与事件顺序仍待核对。阶段 D 尚未签收。

## 2026-12-20 游戏工作流手动回放

- 手动录制、保存、载入、播放及实时角色隔离已接入。盒体与 Jolt 共 119 项通过，含真实磁盘读回与暂停状态恢复。导出和菜单审计通过。
- 按关卡保存，128 Hz 最多五分钟。原版长时行为与文件格式待核。阶段 D 尚未签收。

## 2026-12-20 结算回放入口

- 结算页保留手动录制并提供保存和播放。盒体与 Jolt 119 项通过。原版长时行为仍待核对。

## 2026-12-20 回放平台附着

- 恢复实时角色时重新核对地面平台，平台已移开时解除附着。盒体与 Jolt 共 119 项通过。

## 2026-12-20 游戏工作流 KZTimer 预加速源码对照

- Tests/Gameplay/compare_prestrafe.py 提取原 Unity 方法，使用数学适配器逐 tick 对照独立实现。六组 2160 tick 通过，容差 0.00002。
- 128 Hz 第 74 tick 保存倍率约 1.101406，第 75 tick 约 1.096906。速度采样在预加速方法入口，单位 HU/s。原版完整输入链、物理和场景时序仍需验证。
- 盒体与 Jolt 共 119 项通过，导出和菜单审计通过。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 SimpleKZ 预加速源码对照

- Tests/Gameplay/compare_simple_prestrafe.py 对照原 Unity 与独立 SourcePlayer 的实际预加速方法。八组 4096 tick 的倍率、奖励速度、转向速率、计数和方向均通过，容差 0.00004。
- 速度在预加速入口采样，单位 HU/s。连续 0.4 度转向第 128 tick 倍率约 1.060400。
- 使用最小数学适配器，完整输入、碰撞和 Unity 场景时序待验证。阶段 D 尚未签收。

## 2026-12-20 游戏工作流构建场景与模式审计

- Games/LUO/Tools/audit_scene_scope.py 检查构建设置、目录、玩家预制体和场景覆盖，报告见 Content/scene-scope-audit.json。8 条场景中 7 条启用，3 条为目录关卡。三张关卡保存的 GokzRuntime.mode 均对应 SimpleKz。
- MenuBackground 的构建 GUID 与路径旁 .meta GUID 不一致，已交接集成核查备用加载。Test1 未被目录引用，作为渲染测试留待渲染工作流核对。
- 场景审计、菜单审计和导出检查通过。运行时覆盖、备用场景加载与实际画面仍待核验。阶段 D 尚未签收。

## 2026-12-20 游戏工作流视角灵敏度

- 全局设置采用原版 3x + 0.1 倍率，范围 0.01 至 2，默认 0.3。视角、预加速与跳跃统计采用同一缩放。设置草稿可按 0.01 和 0.05 调整。
- 盒体与 Jolt 共 121 项通过，含设置取消、持久化和 128 tick 运动缩放对照。KZTimer 2160 tick 与 SimpleKZ 4096 tick 源方法对照通过。
- 宿主鼠标轴物理标定、重绑定与滚轮跳跃仍待接口和实机验证。阶段 D 尚未签收。

## 2026-12-20 游戏工作流全局界面语言

- 已将原图鉴语言字段扩展为全局界面语言，支持设置草稿预览、取消、应用与持久化。菜单、提示、HUD 和目录使用该设置。
- 原版目录的大量英文名称为空，按原行为保留中文。搜索词与外部字幕保留原文。
- 盒体与 Jolt 共 122 项通过。常见页面导航、语言保存与回退已测。画面内菜单与窗口呈现仍需宿主验收。

## 2026-12-20 游戏工作流三关材质与环境资源

- 已将三关 _BaseColor RGB 解码一次，alpha、方向光颜色和强度保持原值。19 个可见对象的线性 RGB 与 Unity 诊断最大误差约 0.000000094。当前发光均为零，非零发光和 HDR 待核。
- 三关配置 UnityProcedural.hdr 与图像环境光。九项线性环境探针已嵌入游戏程序集，等待共享契约提供 AmbientProbe 后接入主视图及门洞视图。
- 盒体与 Jolt 共 123 项通过，导出和材质审计通过。请渲染工作流使用新关卡哈希并省略 --srgb-materials 复测。运行时相机与 Volume 仍待采样。
- F12 已关联 Test1 的编辑模式报告，是否纳入可启动内容待集成核定。阶段仍未签收。

## 2026-12-20 游戏工作流可选组件引用审计

- 七个跳跃统计、局部记录、竞速、跑图区和计时器脚本在 Assets 的文本场景、预制体和资源中均无 GUID 引用。C# 词法引用和源码哈希见 Games/LUO/Content/optional-feature-audit.json。
- 已更新 P06/P10/P12/P17/P18。原 HUD 在没有 GokzRuntime 时查找 TimeKeeper。两个二进制资源未扫描，反射、外部包和动态创建仍待核。
- python -B Games/LUO/Tools/audit_optional_features.py --unity-root D:\Unity\LUO --check 通过。

## 2026-12-20 游戏工作流加速与摩擦源码对照

- Tests/Gameplay/compare_acceleration.py 对照 Unity GokzMovementRules 和 SourcePlayer 的实际方法及片段。三种模式、128 Hz、表面摩擦 1，每条规则 8192 组及低速边界通过，最大误差约 0.000000954 世界单位每秒。
- SourcePlayer 已修正水摩擦后 0.1 HU/s 清零、水加速最小愿望速度和地面摩擦阈值比较。
- 盒体与 Jolt 共 123 项通过。KZTimer 2160 tick 和 SimpleKZ 4096 tick 预加速源方法对照通过。完整场景时序仍待采样。

## 2026-12-20 游戏工作流快捷键设置

- 已接入八项游戏快捷键，设置草稿支持选择、冲突检查、重置、取消、持久化和失败重试。HUD 说明跟随键位。
- 盒体与 Jolt 共 124 项通过。运动、跳跃、蹲、行走、暂停与鼠标的完整重绑定仍待宿主接口，见 Gameplay-Requests.md。原 Unity rebinds 格式尚未迁移。

## 2026-12-20 关卡进入设置与方向光

- 已导出起点、检查点和设置限制。进入设置可调整本次计时、速度、移动数据、提示和自动保存。重开保留选择，重新进入恢复默认。
- Test_A 的 checkpoint-a 与实体标记重叠，Jolt 有界脱离到约 (0, 1.235, 4)，第 100 tick 到达完成触发器。原版碰撞和事件时序待运行采样。
- 方向光 RGB 在导出时解码一次，三关与 URP 最终光色最大误差约 0.000000226。请渲染工作流用新关卡哈希复测，省略额外光色解码。
- 盒体与 Jolt 共 126 项通过，导出、材质、方向光、菜单及场景检查通过。阶段 D 尚未签收。

## 2026-12-20 目录搜索与收藏

- 已接入关卡详情收藏、技术说明和进度。分类及章节名称可用于搜索，收藏与图鉴及关卡记录共用。
- 已修复图鉴状态快照的写入失败回滚。盒体与 Jolt 共 127 项通过。阶段 D 尚未签收。

## 2026-12-20 音频设置与总线

主音量与音乐、界面、效果音量按乘法联动宿主总线。设置草稿支持 5% 调整，取消和保存失败维持原值。盒体与 Jolt 共 128 项通过，音频采用模拟接口验收。真实设备输出、音乐播放和暂停时序仍待验。

## 2026-12-20 游戏工作流 原版设置导入

- 已实现 Unity 设置版本 1 至 3 的只读 JSON 导入预览。主菜单可采用到设置草稿，应用后持久化。现有关卡专用配置保持优先。
- 支持可映射的显示、移动统计、字幕、提示、自动保存、语言、视角灵敏度和音量。仅导入已开放的关闭或 2 倍 MSAA。其他字段在预览列出。
- 盒体与 Jolt 共 132 项通过，含无效输入、文件限制、版本迁移、取消、写入失败和重载。导出、材质、菜单、场景及可选组件检查通过。加速摩擦、KZTimer 和 SimpleKZ 源方法对照通过。
- 使用路径与限制见 Games/LUO/README.md。键位、显示设置和恢复文件管理仍待扩展。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 原版进度合并

- 已实现版本 1 的 Unity Progress.json 导入预览、显式合并和失败重试。保留本地完成状态、较高次数、较快最佳时间及已有继续位置。
- 没有本地继续位置时，检查目录开放条件并采用有效的检查点标识。检查点时间与跳跃数从零开始。未知标识、收藏和最近列表不导入。
- 盒体与 Jolt 共 138 项通过，含跨会话检查点恢复和写入失败重试。源文件保持只读。使用说明见 Games/LUO/README.md。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 发布关卡事件审计与图鉴合并

- 三张发布关卡的直接脚本、启用状态、出生变换、检查点与完成触发映射通过静态审计。运行时创建、反射和原版物理回调顺序仍待验证。
- 已增加图鉴阅读、收藏和查看时间的导入预览。进度文件可单独合并收藏，已有状态保留。盒体与 Jolt 共 142 项通过，含失败重试与重载。
- 使用说明与复现见 Games/LUO/README.md。共享接口仍待集成，阶段 D 尚未签收。

## 2026-12-20 游戏工作流 蹲起逐步对照

- 已按 Unity GokzKzTimerMovement.UpdateDuckState、GOKZ 模式钩子和 CS:GO CCSGameMovement::Duck 核对梯上起身，修复提前结束过渡。
- 源方法对照三模式七组共 10752 tick 通过。盒体和 Jolt 共 144 项通过，含梯上释放蹲键。脚本化地面、障碍与位移不能证明 Unity 实际碰撞和回调顺序。
- 已确认渲染工作流的离屏投影比例请求。公共字段合并后由游戏侧接线。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 Unity 按键覆盖导入

- 已支持原版设置中的 bindingOverridesJson 和单独 rebinds JSON 只读预览，按动作与 GUID 映射重力、交互和涂鸦的可用键盘键。
- 冲突保留原绑定，复杂交互、其他设备及未映射动作跳过。涂鸦仅按下触发。运动、暂停和涂鸦持续按住仍需宿主接口。
- 三个绑定身份审计通过。盒体与 Jolt 共 149 项通过，含预览取消、写入失败重试、重载和实际触发。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 跳跃统计源码对照

- 三模式九组共 32400 tick 与 108 个等级边界通过源方法对照。样本包含转向、逆重力、速度变化和禁用区间。
- 修复禁用区间清空统计的问题，按原版冻结上次观察状态。显式传送、重置和设置切换仍清空独立统计。
- 盒体与 Jolt 共 150 项通过。真实 Unity 区域事件和物理顺序仍待验证。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 Unity 回放导入

- 已接入 GokzReplayClip 只读预览，支持 128 Hz、最多五分钟、32 MiB 内的有限数值帧。覆盖位置、旋转、速度和蹲状态，用户确认当前关卡与整段重力后可导入手动片段。
- 原文件不提供关卡、重力、梯子和视角俯仰。可变帧时间按固定步每次一帧播放。保存须显式操作。
- 盒体与 Jolt 共 156 项通过。完整 Unity 采样与长时播放仍待验证。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 重力视角与菜单颜色

- 修复重力翻转时世界视线跳变，按固定步将相机横滚渐变至 0° 或 −180°。自由视角进入时直接设置横滚。原版源方法适配器对照 4096 步通过。
- 菜单文字规格输出线性 RGB，居中阶段标题提供 0.056 em 基线偏移。左对齐按钮保持默认，等待实际画面验证。宿主接线需传递颜色和偏移。
- 盒体与 Jolt 共 157 项通过。真实 Unity 更新顺序与窗口仍待验证。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 移动平台多接触

- 修复平台携带遇墙时丢失切向位移的问题。使用碰撞平面滑动并排除承载平台自身。
- 盒体与 Jolt 共 162 项通过，含单墙、双墙角与跳跃继承速度。Jolt 旋转平台 128 步通过。
- 姿态差估算与原版刚体瞬时点速度仍可能有差异。动态互推和挤压待核。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 · HUD 计时与完美跳

- 按 GokzHud.Update 与 GetSpeedColor 缓存上一次跳跃的完美状态。运动 PerfectJump 保持单步脉冲供统计使用，HUD 使用 LastJumpWasPerfect。
- 按 FormatSeconds 截断毫秒并处理小时。跑图状态行移除重复计时，避免关闭计时显示后仍显示时间。
- Tests/Gameplay/compare_hud.py 提取源方法，20018 组计时、512 组颜色样本通过。dotnet run --project Tests/Gameplay/Luo.Gameplay.Tests.csproj -c Release -- --native 共 166 项通过，含盒体与 Jolt 的 HUD 流程。
- 完整 HUD 布局、颜色及持续按键需要宿主屏幕和输入契约，阶段 D 尚未签收。

## 2026-12-20 游戏工作流 · 检查点快捷菜单

- 按 GokzHud.HandleCheckpointMenuInput、RefreshCheckpointMenuText 与 GokzRuntime 的检查点和暂停分支，接入 1–6 键、菜单显隐及跑图重开。
- 菜单暂停冻结角色与跑图计时，普通暂停界面返回后保留该状态。位置读回同步检查点选择。反暂停和反检查点区域阻止相应操作。
- `dotnet run --project Tests/Gameplay/Luo.Gameplay.Tests.csproj -c Release -- --native` 共 169 项通过，含盒体与 Jolt 的数字键、重开、位置读回和限制区。
- CheckpointPanel 提供显示数据，现用 HudLines 回退。定位、背景和原版颜色待宿主屏幕接口接线与窗口验证。阶段 D 尚未签收。

## 2026-12-20 游戏工作流 · HUD 选项命令

- 按 GokzPlayerFeatures.ExecuteSpeedDisplayCommand、ExecuteHudOptionsCommand 和 ExecuteJumpstatsOptionsCommand 接入速度、按键、死转向、跳跃统计和转向细节开关。
- 支持直接别名和 gokz 前缀，省略值时切换，非法参数保留设置。沿用按关卡保存与失败回滚。
- `dotnet run --project Tests/Gameplay/Luo.Gameplay.Tests.csproj -c Release -- --native` 共 170 项通过，含跨会话配置与其他关卡默认值。

## 2026-12-20 游戏工作流 · GOKZ 场景配置导入

- 按 GokzProfile 的 PlayerPrefs JSON 增加按当前关卡的只读预览。场景路径位于原键名，文件不含场景标识，采用后需应用草稿才保存。
- 支持 HUD、统计、提示、标准颜色及三档尺寸。自定义颜色与尺寸、未知字段保留现值并列出。
- 中心面板和跑图类型标记现有独立设置，供宿主屏幕布局使用。173 项盒体与 Jolt 回归通过，含导入取消、保存、错误输入和 HUD 状态。

## 2026-12-20 游戏工作流 · 切关失败探针

- 新增可选 `--probe-load-failure`。未知关卡在 ReadLevel 失败时旧 Context 保留，未发布关卡在 Initialize 失败后旧 Context 已释放。探针退出 2。
- PlayerForm 的 ApplyPendingLevel 异常进入 Fail 并关闭窗口。请集成处理失败后的可操作状态、错误提示与重试，详见 Gameplay-Requests.md。
- 常规盒体与 Jolt 回归共 173 项通过，HUD 源方法对照 20018 组时间和 512 组颜色通过。失败探针未纳入常规测试。

## 2026-12-20 主菜单动画与无障碍

- 按 LuoApprovedMenuView.RefreshFocus 和 LuoApprovedMenuItem.Highlight 实现逐项高亮与展开布局。鼠标进入、点击、禁用项和循环导航已测试，游戏侧与原侧栏共用动作。
- 全局设置增加减少动态效果与高对比度，支持 Unity 设置 JSON 导入。主菜单采用即时布局及禁用项亮度调整。其他页面的视觉效果仍待实现。
- 品牌使用渲染工作流生成的贴图，已核对哈希。边框、方块及选中装饰采用原设计坐标。选中标签按首选宽度缩至 300 设计像素。
- 盒体与 Jolt 回归共 176 项通过。真实文字测量、屏幕绘制和暂停时输入仍待集成接线。请求见 Gameplay-Requests.md，阶段 D 尚未签收。

## 2026-12-20 章节浏览与导航

- 主菜单、暂停与结算章节入口共用 CatalogBrowser。按原 ID 前缀分组渲染目录与原有目录，支持跨分类搜索、每页 50 项、预览、收藏、进入设置和启动。
- 分类、关卡和页脚支持焦点与 Tab 切换。上下移动即时选择，保留分类与关卡滚动偏移。禁用页脚不执行。
- 盒体与 Jolt 回归共 180 项通过，含键盘导航、滚动、空搜索、收藏、设置返回和启动。
- 当前侧栏提供操作回退。原三栏坐标与游戏接口见 Gameplay-Requests.md，绘制、裁剪和实际输入仍待宿主接线。阶段 D 尚未签收。

## 2026-12-20 HUD 屏幕布局

- 按 GokzHud.EnsureUi 和刷新分支提供中心面板、底部速度、检查点背景与彩色文字片段。游戏侧 BuildHudScreen 接收视口尺寸及字体度量。保留现有文字回退。
- 全局速度字号默认 0.5，限制 0.1–1.0，设置草稿和 Unity 导入已接入。盒体与 Jolt 回归共 184 项通过。
- 宿主绘制、原版字体行高与字距、同时按键及窗口对照仍待验证。详见 Gameplay-Requests.md，阶段 D 尚未签收。

## 2026-12-20 跳跃统计显示窗口

- 落地完成后按原 GokzHud.OnJumpCompleted 显示 6 秒。摘要包含距离、等级、转向数、同步、起跳与最高速度及时间，明细每行三项。
- 屏幕布局与文字回退共用报告。统计结果在显示超时后仍保留供菜单查询。
- 交付目录盒体与 Jolt 回归共 185 项通过，含超时及结果保留测试。宿主绘制仍待验证。

## 2026-12-20 章节裁剪与命中

- 游戏侧提供 BuildCatalogBrowserView，含行的完整与裁剪矩形、状态、文字、页脚和预览。HitTest 使用主菜单舞台适配，返回搜索、分类、关卡、页脚或预览。
- 盒体与 Jolt 回归共 186 项通过，覆盖 16:9、4:3 和超宽适配。宿主绘制、实际输入及预览图仍待核验。

## 2026-12-20 图鉴关联历史

- 关联内容支持单项直达与多项选择。文章返回恢复上一文章，关联关卡打开章节浏览并可返回原文章。
- 交付目录盒体与 Jolt 共 186 项通过，含选择取消、历史与分页定位测试。界面布局与图像对照仍待宿主验证。

## 2026-12-20 HUD 源码按键对照

- 按原 FormatKeys 为同时按下的 A/D 着红色。源方法对照通过 20018 组时间、512 组速度颜色和 64 种按键组合。
- 交付目录盒体与 Jolt 共 186 项通过。实际输入需宿主交付独立持续按键状态。字体与窗口对照仍待完成。

## 2026-12-20 HUD 补充文字分离

BuildHudScreen 新增 SupplementalLines，返回屏幕布局以外的状态、字幕和操作提示。宿主可保留纯文字回退或采用片段与补充文字组合。通知在中心面板开启时只由布局绘制，关闭时通过补充文字提供。交付目录的盒体与 Jolt 共 186 项通过。窗口排版待集成验证。

## 2026-12-20 章节预览占位

源目录的 1735 个预览引用与 851 个加载背景引用均为空，已保留源哈希和审计命令。章节浏览视图现提供原版占位、角标、标题及正文裁剪坐标，按可进入状态显示占位或收起区域。不可进入原因随正文返回。交付目录资源审计和 187 项盒体与 Jolt 测试通过。窗口映射待验。

## 2026-12-20 GOKZ 命令分派

补齐 gokz 前缀的模式、回放、位置、测距和涂鸦入口，以及 startpos/returnstart 和模式缩写。应用菜单与关卡命令保留原行为，跑图同名命令使用前缀。盒体与 Jolt 共 189 项通过，覆盖计时失效、检查点保留、位置和回放。宿主命令输入待集成验证。

## 2026-12-20 GOKZ 命令反馈

按源 HUD 命令反馈的 4 秒窗口和中心面板显隐处理。一般通知保留 3 秒。失败的命令反馈通过 command-feedback 事件报告。交付目录盒体与 Jolt 共 190 项通过，含中英文与限制区回归。

## 2026-12-20 暂停与结算布局

- 补齐原版暂停页章节信息、关卡设置、返回章节确认及检查点可用状态。会话设置取消时丢弃草稿，开始时重载并保留选项。
- 结算保留完成时刻时间、最佳、尝试与检查点次数。游戏侧提供行、页脚、预览、滚动与指针命中数据，扩展工具保留独立入口。
- 交付目录盒体与 Jolt 共 194 项通过。宿主绘制、字体、模态和实际输入待验证，接线说明见 Gameplay-Requests.md。

## 2026-12-20 进入设置弹层

- 进入设置补齐原版各行的值、禁用状态、预览和起点选项弹层。支持方向调整、弹层选择与取消、恢复默认及重载。
- 提供 Choice 布局与输入接口，交接见 Gameplay-Requests.md。交付目录盒体与 Jolt 共 195 项通过。实际窗口仍待集成验证。

## 2026-12-20 游戏设置分类与滑块

- 设置页提供六个分类、行预览、音频与灵敏度滑块、选项弹层、草稿应用与取消。MSAA、输入、界面与辅助功能沿用现有设置逻辑。
- 显示页当前等待宿主窗口能力。其余图形选项仍需核对实际映射。接口请求见 Gameplay-Requests.md。
- 交付目录盒体与 Jolt 共 197 项通过。宿主绘制、窗口输入及原版显示设置验收未完成。

## 2026-12-20 图鉴与记录菜单布局

- 图鉴提供四个标签、搜索、分类弹层、滚动裁剪、阅读固定、收藏与关联导航。记录提供三个标签和分类、章节、状态筛选。
- 共用布局返回 Search、ListViewport、Tabs、Rows、Footer 和 Choice。搜索由 SearchLibraryMenu 接收，其他焦点与滚动复用 SecondaryMenu 接口。
- 关联关卡和记录关卡进入目录后返回原页。旧文字覆盖层继续可用。具体接线见 Gameplay-Requests.md。
- 交付目录执行游戏测试，盒体与 Jolt 共 200 项通过。宿主窗口绘制、字体、输入法及画面对照待验证。

## 2026-12-20 快捷键菜单

- 快捷键设置页提供八项绑定、可用键弹层、冲突过滤、恢复默认、导入和返回。
- 修改保留在设置草稿，应用后保存。交付目录盒体与 Jolt 共 201 项通过。
- 完整运动重绑定与涂鸦长按需要宿主独立持续键快照。契约请求已写入 Gameplay-Requests.md。

## 2026-12-20 运动键映射模型

- 已交付 PlayerControlBindings 的键位校验、默认别名、轴与按键解析，UnityPlayerControlOverrides 的原版绑定 GUID 预览。
- 盒体与 Jolt 共 203 项通过。当前模型仅由测试调用，尚未接入设置或运行时。
- 等待 InputState.Held 与宿主暂停分派后，接入设置保存、键位菜单、导入和 FixedUpdate，并处理快捷键双向冲突。请求见 Gameplay-Requests.md。

## 2026-12-20 运动几何回归交付

- 新增盒体与 Jolt 的缝隙、32 HU 通道和 18 HU 台阶边界测试。Jolt 覆盖 20/40 度坡上下行、四种朝向和 45.5/45.6 度阈值。
- Jolt 40 度坡面的扫掠分离轴曾导致 tick 120 水平速度降至 13.96 HU/s。游戏侧核对同刚体表面与 hull 支撑距离后，tick 120 为 250 HU/s。源码 StepMove 的水平距离比较也已按严格大于调整。
- 交付目录 211 项通过。额外射线性能、网格边缘、动态刚体及实际关卡仍待验证。原生法线合同评估请求见 Gameplay-Requests.md。

## 2026-12-20 Test1 诊断数据交付

- Games/LUO/Tools/export_test1.py 从只读 Unity 场景导出世界变换、正交相机、灯光、三个平面、文本和视频设置。七个原始资源已存入 Games/LUO/Diagnostics/Test1，清单记录源路径与 SHA256。
- 交付目录执行导出器 --check 与 Tests/Gameplay/test_export_test1.py，资源核对和 3 项测试通过。
- 目前未注册可启动项目。集成需确认诊断入口并合并渲染契约，随后游戏侧接线。文本排版、音轨和完整画面待验证，原版动态 Renderer 切换仍待核。

## 2026-12-20 Test1 宿主补丁与静态回读

- 导出器补全材质透明与剔除参数、视频相机目标和时钟设置。4 项离线测试及原版哈希核对通过。
- 游戏侧启动模块、独立项目与宿主探针见 Tests/Gameplay/BridgeParity/ProposedTest1Game.patch。两份渲染契约补丁合并后的隔离副本通过 Test1 探针、211 项游戏测试、宿主加载和三帧渲染。生产补丁尚未应用。
- 960×540 静态回读中，隔离翻转平面 U 后 sRGB MAE 从 0.024472 降至 0.002652。渲染工作流需核查全局平面 UV。视频运行画面、声画同步、透明材质和可见文本排版仍待验收。证据见 Tests/Gameplay/BridgeParity/Test1Evidence/README.md。

## 2026-12-20 运动键与持续输入补丁

- 游戏侧 [ProposedPlayerControls.patch](../Tests/Gameplay/BridgeParity/ProposedPlayerControls.patch)已通过隔离应用，盒体与 Jolt 共 216 项通过。覆盖重绑定、导入、暂停边沿和持续涂鸦。
- 集成需提供 InputState.Held 与游玩时 Escape 边沿。生产尚未合并，真实窗口输入与焦点待验证。见 [交接说明](Gameplay-Requests.md)。

## 2026-12-20 显示设置补丁

- 已交付 [显示游戏补丁](../Tests/Gameplay/BridgeParity/ProposedDisplayGame.patch)和[共享契约建议](../Tests/Gameplay/BridgeParity/ProposedDisplayContract.patch)。先应用按键补丁，再应用显示契约和游戏补丁。
- 隔离合并后 220 项通过。显示预览、超时还原、失败重试和持久化使用模拟宿主。真实窗口能力及设备切换待集成。详见 [交接说明](Gameplay-Requests.md)。

## 2026-12-20 计时重置修正

- 已对照 GokzRuntime.ResetRun 保留位置存档的行为，修正 ResetRun 和回归断言。盒体与 Jolt 共 213 项通过。切关初始化仍清除位置。

### 2026-12-20 游戏工作流 · 计时重置更正

先前关于 ResetRun 保留 saveLocation 的记录有误。原版 GokzRuntime.ResetRun 将 saveLocation 设为 default。独立版已恢复重置清空位置，保留课程。盒体与 Jolt 共 213 项通过，验证重置后旧位置不可加载。详见 Gameplay-Requests.md。此前相关记录以本条更正为准。

### 2026-12-20 游戏工作流 · 跑图时钟源码对照

- 从 GokzRuntime.cs 与 GokzZone.cs 提取原方法，受控适配器与实际 RunClock 共比较 43,397 次状态转换，含 12,000 次 0.6/128 秒累加。修复区域与存档课程被截断、重置丢失课程和计时累加精度。
- 游戏盒体与 Jolt 共 219 项通过。十份渲染、Test1、按键及显示建议补丁在隔离副本依次检查并应用，补充宿主 Held 契约后 228 项通过。生产共享接口和建议补丁仍待各责任方合并。
- 原版地面与梯子输入由适配器脚本控制。真实碰撞、延迟协程、Unity 帧调度与场景触发顺序仍待采样。详见 [游戏交接](Gameplay-Requests.md)。阶段 D、E 尚未签收。

### 2026-12-20 游戏工作流 · 成绩课程边界

结束区域可写入原版带符号课程。已修正 RunRecordBook 对负课程的拒绝，盒体与 Jolt 验证结算、保存和重载。游戏共 222 项通过，十份建议补丁隔离合并后 231 项通过。该测试使用人工区域，实际场景与动态创建仍待验证。详见 Gameplay-Requests.md。

### 2026-12-20 游戏工作流 · Test1 未缩放时钟

- 原场景 timeUpdateMode=2 对应 Unity UnscaledGameTime。新增 [时钟补丁](../Tests/Gameplay/BridgeParity/ProposedTest1UnscaledClock.patch)，在 [渲染合并清单](Rendering-Merge-Checklist.md)七份补丁之后应用。游戏以 Stopwatch 近似未缩放时钟，避免宿主长帧 dt 上限丢失时间。
- 十一份建议补丁隔离合并后 231 项游戏测试、Test1 探针通过，采图程序编译通过。探针覆盖加载时间、暂停、长帧和异常时钟。
- 音轨仍独立循环，解码时长与视频差约 5.333 毫秒。实际设备延迟、失焦、首帧准备和声画同步待运行核验。请集成和渲染审查 [游戏交接](Gameplay-Requests.md)，生产补丁尚待合并。

### 2026-12-20 游戏工作流 · 滑动碰撞法线

原版 TrySlideMove 归一化命中法线，按 0.0001 的竖直点积阈值压平近垂直墙面。独立版已修正阈值和零长法线处理。脚本化半程碰撞覆盖正反重力、阈值两侧和退化法线。盒体与 Jolt 共 223 项通过，十一份建议补丁隔离合并后 233 项通过。网格边缘与原版运行时序仍待验证。详见 Gameplay-Requests.md。

### 2026-12-20 游戏工作流 · 台阶路径与坡面接触

已按原版 18.03125 HU 探测距离和水平位移平方增益阈值调整台阶选择。Jolt 坡面边缘下扫法线偏离实际面时，补做同刚体射线并验证包围盒支持距离。原先 40 度坡面第 109 tick 的速度损失已消除。盒体与 Jolt 共 226 项通过，十一份建议补丁隔离合并后 235 项通过。复杂网格与传送门边缘仍待场景采样。详见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 游戏工作流 · 继续检查点的时钟边界

原版进度只保存检查点标识，重新进入关卡后 GOKZ 时钟从零开始。独立版已忽略旧存档中的检查点时间和跳跃字段，结果页移除重复计数。盒体与 Jolt 共 226 项通过，十一份建议补丁隔离合并后 235 项通过。请集成留意跨会话计时结果。实际 Unity 加载顺序仍待采样。详见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 游戏工作流 · 滚轮跳跃

- 原版 SurfCharacter 将滚轮向上排队为一次跳跃请求。独立 SourcePlayer 已接收 Pressed 的 WheelUp 边沿，覆盖地面、水域和梯子。旧偏好在当前原版输入分支未被读取。
- 请集成审查 [宿主补丁](../Tests/Gameplay/BridgeParity/ProposedWheelInput.patch)，游玩捕获时向下一固定步提交边沿。宿主隔离编译通过。盒体与 Jolt 共 230 项通过，十一份其他建议补丁隔离合并后 239 项通过。真实窗口滚轮与失焦待验证。详见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 游戏工作流 · 下一关与目录位置

已按原版先定位当前关再向后寻找可进入项，末关和实验场的 next 返回主菜单。盒体与 Jolt 共 231 项通过，十一份建议补丁隔离合并后 240 项通过。三关流程仍通过。详见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 游戏工作流 · 旧完成标识

原版 IsContentComplete 检查稳定标识及 legacy: 稳定标识。独立版已保留已识别旧记录的独立统计，并在前置条件和父级完成判断中使用回退。未知旧标识仍计为未知。盒体与 Jolt 共 232 项通过，十一份建议补丁隔离合并后 241 项通过，Test1 探针与采图构建通过。真实历史存档仍待样本验证。修改和来源见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 游戏工作流 · 输入补丁隔离检查

- [输入合并检查](../Tests/Gameplay/BridgeParity/CheckInputIntegration.py)已在交付目录运行，持续按键、控制重绑定、滚轮补丁依次应用后 237 项通过，宿主 Release 构建通过。真实窗口输入仍待验收。
- 本机原始 git apply --check 对 ProposedHeldInput.patch 报换行格式导致的上下文不匹配。使用 --ignore-space-change 检查和应用三份补丁均通过。请渲染与集成核查 [合并准备脚本](../Tests/Rendering/CombinedParity/Prepare.py) 的原始 git apply 调用，并在实际源文件上复核。生产尚未合并。

### 2026-12-20 游戏工作流 · 重绑定暂停恢复

- [暂停输入补丁](../Tests/Gameplay/BridgeParity/ProposedPausedInput.patch)解决候选重绑定暂停键在暂停期间被宿主丢弃的问题。公共模块提供默认空处理，运行时转发，LUO 暂停页按当前绑定恢复。
- 请集成在持续按键、控制重绑定、滚轮和显示补丁之后审查。使用 --ignore-space-change 检查和应用。输入检查 238 项通过，宿主构建通过。十四份建议补丁隔离合并后 242 项、Test1 探针和宿主构建通过。真实窗口输入仍待验证。详见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 游戏工作流 · 关卡加载恢复

- [加载恢复补丁](../Tests/Gameplay/BridgeParity/ProposedLoadRecovery.patch)在新模块初始化成功后释放旧场景。失败时清理新资源，保留旧场景并向窗口报告。初始化中的切关和退出请求在失败时丢弃。
- 请集成在暂停输入补丁之后审查。输入及恢复补丁隔离测试 239 项通过，宿主构建通过。十五份建议补丁隔离合并后 243 项、Test1 探针与宿主构建通过。模块外部副作用无法通用回滚，真实窗口错误提示仍待验收。详见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 游戏工作流 · 完整组合顺序补充

按当前 [Prepare.py](../Tests/Rendering/CombinedParity/Prepare.py) 十七份顺序追加加载恢复补丁，243 项游戏测试、Test1 探针、采图和宿主构建通过。请渲染将 [加载恢复补丁](../Tests/Gameplay/BridgeParity/ProposedLoadRecovery.patch)纳入第十八份，并更新输入哈希与组合证据。根 GPU 全量验收尚未执行，生产尚未合并。请集成审查后执行根验收。

### 2026-12-20 游戏工作流 · 十八份补丁隔离根验收

- [隔离根验收证据](../Tests/Gameplay/Evidence/LoadRecovery-2026-12-20-r02/manifest.json)记录十八份建议补丁、1591 个输入哈希及完整日志。根命令 Build.ps1 -RunGpuTests -RequireGame -RequireRenderer 返回 0，243 项游戏测试、GPU CTest 1/1 通过。
- [组合根验收脚本](../Tests/Gameplay/Evidence/CheckCombinedRecovery.py)与证据已交付，来源哈希复核通过。首次非提升环境 CMake 未识别编译器，使用本机 Visual Studio 工具链权限重试成功。
- 生产文件仍未合并。请集成审查后执行生产根验收与真实窗口、音频设备和声画同步检查。模块初始化的外部副作用仍需单独验证。详见 [游戏交接](Gameplay-Requests.md)。

### 2026-12-20 游戏工作流 · 等待验收范围与集成授权

十八份补丁的隔离根验收已通过，生产共享文件尚未合并。集成对话状态显示等待审批，具体操作需在该对话查看。已请用户决定本期是否排除尚未迁移且无法由本工作流协助的武器相关范围，并确认由谁处理生产合并与可见窗口验收。答复前不扩大工作流权限，不操作桌面，不签收阶段 F，不关机。其余证据见 [游戏交接](Gameplay-Requests.md) 与 [根验收记录](../Tests/Gameplay/Evidence/LoadRecovery-2026-12-20-r02/manifest.json)。

## 2026-12-20 · 全功能方案与界面缺口

[总计划](../PROJECT_PLAN.md)已更新。生产合并清单记录十八份通用建议的 46 个文件，生产 Release 构建、物理、运行时、静音音频和五项宿主定向测试通过。显示设置测试的可空警告随后已修正，需重跑编译确认。

窗口打开后只显示备用侧栏。主菜单场景为空，现有设计画面和 HUD 尚未接入屏幕绘制。Test_A/B/C 有网格，847 个渲染目录条目无场景路径。请按总计划优先处理实际场景与游戏 UI，继续审计对象 Layer、Tag、组件、粒子和其他功能。窗口操作已停止。原范围保留，整体未签收。

## 2026-12-20 集成对话 · 用户授权状态校正

本工作流早前“等待验收范围与集成授权”的记录已被用户后续明确指示取代。用户已授权本轮游戏对话临时接手共享契约、宿主补丁合并和 LuoEngine 窗口验收，目标是让 LuoEngine 独立运行 LUO 当前已实现功能。武器、传送门与抓取不得整类排除，须按实际启用状态和运行入口继续审计。无需等待重复授权。

12:34:49 的 ScreenPresentation 源码接线仍缺包含该批源码的生产根构建、完整测试退出码和生产菜单 GPU 回读证据。请将 `Games/LUO/LuoGameModule.ScreenPresentation.cs` 纳入本轮来源清单，先完成根构建与测试并在协调日志交付完整证据，再通知渲染工作流重跑真实会话菜单探针。目录场景路径空项的 847/848 数量差异仍需核实。集成工作流不会在未确认当前构建空闲时启动并发构建。


### 2026-12-20 12:49 游戏对话 · 原界面对照

参照原项目的 LuoApprovedMenuView.prefab、LuoApprovedMenuView.cs、LuoGameUI.Approved.cs 和 HUD 源码。生产屏幕接线已修正原版菜单布局、预览和样式，7 个基础矩形与 Prefab 匹配。宿主定向测试 7 项通过，生产菜单 GPU 黑屏探针通过。截图及报告见 [证据](../Tests/Gameplay/Evidence/OriginalMenuParity-2026-12-20-r01/)。

待继续核对各页原始条目、默认值、操作、焦点、动画与多分辨率。图形页现仅接入多重采样，其他设置的真实能力和界面仍需逐项对接。实时原版画面与像素对照未完成。三方依据 [共同参考](Original-Project-Reference.md) 协作。


### 2026-12-20 12:53 游戏对话 · 环境修复

已合并渲染工作流的场景环境修复到 Gameplay/UnityTestEnvironment.cs。三个场景的严格配置检查通过，六张固定机位 GPU 回读与既有渲染基线一致。证据见 Out/ScreenPresentation-20261220-r01/environment-merge/。原 Unity 画面的完整像素对照仍待验证。


## 2026-12-20 游戏界面与图形设置复核

批准菜单的操作页已按原版行顺序接入灵敏度、键盘布局、旧版偏好、八项绑定和重置。Choose 默认 Tab，支持原 Unity 绑定导入。宿主拦截 WinForms 的 Tab 对话键消息。旧版布局、自动连跳和滚轮跳跃在原批准菜单说明中也属于旧版偏好，当前 KZ 运动使用独立配置。交互默认仍为独立版 E，原动作资源为 F，需通过绑定调整。

图形页已连接 FXAA、各向异性、方向光阴影、环境光遮蔽、泛光、MSAA 和主场景渲染比例。阴影低、中、高对应 1024、2048、4096 像素。原项目质量索引 2 对应 High Fidelity 的 4096 主光阴影图，游戏默认跟随此值。比例范围 50–100%，默认 100%。完整质量预设、SMAA、TAA、STP 仍缺少完整后端。FSR1 公共接线由集成合并后接入游戏。

音频页恢复原版四行结构。效果音量当前控制通用音效总线，原版专用音量语义尚未实现。通用界面音量通过 audio ui 0–100 命令调整，设置草稿内执行时随应用保存。

[定向测试](../Out/GraphicsSettings-20261220-r01/scale-game-smoke.log)共 13 项通过，包含绑定、设置草稿、持久化和恢复。[阴影桥接](../Out/ShadowBridge-Production-20261220-r04/manifest.json)及[各向异性桥接](../Out/AnisotropyBridge-Production-20261220-r03/manifest.json)的隐藏 GPU 检查通过。此前[固定画面对照 r05](../Tests/Gameplay/Evidence/OriginalSecondaryMenuParity-2026-12-20-r05/)使用原版隔离编辑模式 Prefab 和生产派生输入，章节与设置平均 sRGB 误差分别为 0.017777 和 0.018070。该图早于本次阴影、比例和音频行变更，需在接线稳定后重采。真实窗口输入与原版运行时动态画面尚未验证。


## 2026-12-20 14:10 · FSR、绑定及固定画面对照

FSR1 公共枚举、计划重置和宿主映射已合并。游戏设置默认 FSR，Auto 使用线性回退，STP 显示为禁用。原动作资源的 Interact 默认 F 已接入；未显式保存交互键的旧设置会使用 F，显式绑定保持原值。SMAA、TAA 和完整质量预设仍未接入。

[生产宿主 Release 构建](../Out/GraphicsSettings-20261220-r03/production-build.log)通过。通用宿主定向测试 [21/0](../Out/GraphicsSettings-20261220-r03/host-smoke.log)，覆盖设置草稿、保存、恢复和绑定。首次定向运行缺少原生库，复制依赖后重跑通过。

[固定帧对照 r06](../Tests/Gameplay/Evidence/OriginalSecondaryMenuParity-2026-12-20-r06/)使用原版隔离编辑模式预制体与生产派生输入，1280×720 章节、图形设置平均 sRGB 误差分别为 0.017777、0.017788。[生产菜单 GPU 探针](../Out/ProductionMenuProbe-20261220-r07/)通过，201 项输入哈希复核一致。实时交互、动画、多分辨率、音频设备及完整 UI 一致性仍待验证。


## 2026-12-20 14:30 · 画质预设与最新验证

[原版画质探针](../Tests/Gameplay/Evidence/OriginalQualitySettings-2026-12-20-r01/manifest.json)在隔离 Unity 编辑模式读取三个档位。Performant 和 Balanced 的序列化管线 GUID 无法解析，三个档位均使用图形默认 High 管线，主光阴影 4096，SSAO 关闭。LOD 偏置分别为 0.4、1、2。编辑器初始档为 2，原版 Standalone 平台默认配置为 0。

游戏设置已接入三个预设、Custom 状态、选择后清除阴影/AO/泛光覆盖、保存与重载。独立版默认选 2 以对齐编辑器参考。当前场景与渲染管线尚无 LOD 偏置实现，三个档位之间的这一差异未生效。其他独立图形选项保持原值。

[定向测试 r06](../Out/GraphicsSettings-20261220-r06/host-smoke.log)22/0，[生产构建](../Out/GraphicsSettings-20261220-r05/production-build.log)与[菜单 GPU 探针 r09](../Out/ProductionMenuProbe-20261220-r09/)通过。[固定帧对照 r08](../Tests/Gameplay/Evidence/OriginalSecondaryMenuParity-2026-12-20-r08/)在 1280×720 的章节、设置平均 sRGB 误差为 0.017777、0.017824。最新引擎帧与原版采集所用引擎帧逐字节一致。实时交互、动画及多分辨率仍待验证。


## 2026-12-20 14:55 · SMAA 合并与交还

游戏已启用 SMAA 1x 设置，接入显式抗锯齿模式及旧配置恢复。共享 RenderContracts.cs、RendererBridge.cs、CMakeLists.txt 的本轮改动已合并，交还集成维护。TAA 与 STP 仍不可用。

[定向证据](../Tests/Gameplay/Evidence/SmaaSettings-2026-12-20-r01/manifest.json)记录设置测试 3/0、游戏和宿主托管 Release 构建零警告零错误。未打补丁的生产桥接 GPU 读回相对关闭有 1,244 个像素变化，相对 FXAA 有 487 个，恢复与计划重置通过。该证据覆盖隐藏窗口合成场景，完整根构建与原版动态画面仍待验证。


## 2026-12-20 · 章节默认目录对齐

章节页每次从主页打开时恢复原版渲染目录。原版的目录切换按钮可进入原有目录，三张已注册场景可从该目录启动。原版依据 LuoGameUI.ShowChapterBrowser 和 ApprovedChapters。该调整不改变场景配置。

[章节行为证据](../Tests/Gameplay/Evidence/CatalogBrowserParity-2026-12-20-r01/manifest.json)包含托管 Release 构建、2 项界面流程测试及 7 项目录校验单元测试。[目录复核](../Tests/Gameplay/Evidence/CatalogScope/manifest.json)确认 1735 个条目与原版 ID 一致，851 个关卡中 3 个有场景路径。其余 848 个中有 847 个数字编号和 1 个非数字编号。

开发时可运行 python -B Games/LUO/Tools/audit_catalog_scope.py --unity-root D:\Unity\LUO --check。该检查读取原版保存的目录，动态加载和可见窗口仍待验收。


## 2026-12-20 · TAA 预览与层级标签导入

- 游戏设置已接入 TAA 选择、保存、恢复及原版对比预览。预览使用原项目的两张校准素材，支持鼠标点击拖动和键盘调整。ScreenPresentation.cs 与 PlayerForm.cs 的拖动回调已交还集成。
- [预览证据](../Tests/Gameplay/Evidence/TaaPreview-2026-12-20-r01/manifest.json)记录隐藏 GPU 回读和定向测试。分界移动产生 4,171 个超过阈值的像素差异。实际窗口输入与原版动态画面对照仍待验收。
- [层级标签证据](../Tests/Gameplay/Evidence/LayerTagImport-2026-12-20-r01/manifest.json)记录项目设置、三张静态场景与三个项目入口。运行 python -B Games/LUO/Tools/audit_layer_tags.py --unity-root D:\Unity\LUO --check 可复核来源。Prefab 层级和动态对象仍待覆盖。


## 2026-12-20 · 关于页布局

关于页使用原版二行菜单、说明区和返回页脚。25 项宿主流程与隐藏 GPU 采集通过，见 [证据](../Tests/Gameplay/Evidence/AboutMenu-2026-12-20-r01/manifest.json)。真实窗口输入和原版逐像素对照仍待验证。

## 2026-12-20 · 确认弹窗

确认操作使用原版弹窗的标题、横线、正文和按键布局，保留并遮暗打开弹窗的页面。取消为默认焦点，键盘和指针回调可切换或执行操作。显示设置倒计时继续使用实时正文。

[确认弹窗证据](../Tests/Gameplay/Evidence/ConfirmationMenu-2026-12-20-r01/manifest.json)记录隐藏 GPU 图像、25 项宿主流程、5 项目录与文本测试和 5 项图形测试。1,780 项源码在采集及测试后复核一致。原版逐像素对照和真实窗口输入仍待验证。

## 2026-12-20 · 关卡加载失败恢复

加载失败使用原版次级菜单布局显示原因，支持重试和返回主菜单。返回前保留旧关卡，重试沿用原请求。未知关卡在中文界面显示中文提示。加载过程仍为同步执行，原版异步进度显示尚未接入。

[恢复证据](../Tests/Gameplay/Evidence/LoadRecovery-2026-12-20-r01/manifest.json)记录 26 项宿主流程、5 项目录与文本测试、5 项图形测试及隐藏 GPU 图像。覆盖菜单和关卡内失败、重复加载与返回菜单。原版逐像素和真实窗口输入仍待验证。

[新快照回归](../Tests/Gameplay/Evidence/LoadRecoveryValidation-2026-12-20-r01/manifest.json)中游戏和 Jolt 共 255 项通过，宿主构建零警告零错误，运行时恢复测试通过。

## 2026-12-20 19:47 · 第一关与传送门演示交接

`luo.first-level` 对应原项目 `Assets/_Recovery/0.unity`，菜单的第一关使用该场景数据。导出脚本为 `Games/LUO/Tools/export_first_level.py`，独立核验位于 `Tests/FirstLevelAudit/Verify.py`。九个网格对象、碰撞、层与标签、方向光和出生点已核验。原始锚点为 (-4.23061, 0, 0.48611) 米，实际 Jolt 初始脚底恢复到 y=0.5 米。模式 2 对应 KZTimer，用户更改此关模式后保存在关卡专用设置中。

[第一关证据](../Tests/Gameplay/Evidence/FirstLevelFromMenu-2026-12-20-r01/manifest.json)包括隐藏 GPU 菜单与游玩截图、来源清单和回归日志。259 项游戏与 Jolt、28 项宿主流程、5 项目录与文本、5 项图形设置、9 项 Python 目录测试及运行时测试通过。宿主 Release 构建零警告零错误。四个原始材质引用暂未解析，现用中性材质并保留 GUID。原版动态画面与物理桌面输入待核验。完整 Player 功能仍需逐项核对。

传送门实验场为单独演示入口。场景角色随物理步移动，Jolt 射线与远端映射查询已测。[较早传送门证据](../Tests/Gameplay/Evidence/PortalDemoFromMenu-2026-12-20-r01/manifest.json)保留固定门测试和六视图回读；最新菜单画面见第一关证据。

共享协调记录见 [COORDINATION.md](COORDINATION.md)。集成负责窗口输入、冻结与发布验证，渲染对话负责渲染回归。第一版尚未整体签收。
## 2026-12-20 20:00 · 自述对话交接

`SelfDialogue` 管理句子、逐字显示与翻句冷却。`LuoGameModule.SelfDialogue.cs` 在 `self-dialogue` 传感区处理碰撞或输入触发，离开区域后结束，切换句子时停止上一段语音。事件名为 `dialogue-start`、`dialogue-line`、`dialogue-next`、`dialogue-end`。暂停时冻结文字与冷却。

[自述对话证据](../Tests/Gameplay/Evidence/SelfDialogue-2026-12-20-r01/manifest.json)包含盒体和 Jolt 流程、布局回读、原文件哈希及来源差异。原版动态画面、字体和切片背景仍待对照。原场景中的对话内容与事件绑定尚未全面迁移，语音暂停控制尚未验证。
2026-12-20 20:06 已解析自述界面 TMP 字体来源。拉丁文字改用原始 Liberation Sans TTF，许可随资源保存。CJK 使用现有字体。最新回归和 GPU 回读见[自述对话 r02](../Tests/Gameplay/Evidence/SelfDialogue-2026-12-20-r02/manifest.json)。参考画布适配和切片背景仍与原版存在待验证差异。阶段清单见 [PlayerPrefabInventory.md](PlayerPrefabInventory.md)。
## 2026-12-20 20:39 · 第一关与界面交接
## 第一关配置、画面与自述对话

第一关默认 HUD 从原 Player.prefab 的 GokzProfile 导出。13 项已映射，23 项序列化字段尚未映射或实现，逐项见 [配置审计](../Games/LUO/Content/first-level-player-profile-audit.json)。场景专用设置会覆盖全局默认，修改后按关卡保存。原项目 PlayerPrefs 覆盖值未导入。

原场景使用 Unity 默认程序化天空和 Skybox 环境光。引擎使用 Test_A 的同类天空与环境探针作为近似，太阳方向和原场景略有差异。四个原始材质引用仍使用保留 GUID 的中性回退。

图形 HUD 移除额外常驻的关卡名和跑图状态。第一关名称显示在宿主窗口标题。自述对话使用原背景切片、原预制件文字边距和 Expand 画布缩放。原版 TMP 字形、末尾换行及动态画面尚待对照。

[最新回归与画面](../Tests/Gameplay/Evidence/DialogueSliceAndFirstLevel-2026-12-20-r02/manifest.json)覆盖游戏、Jolt、宿主、标题探针和隐藏 GPU 回读。自述对话截图使用独立示例文本。场景内容与事件绑定仍待核对。独立发布和物理键鼠验收交由集成复核。

## 2026-12-20 · 玩家显隐与场景配置

原版 GokzQuiet 只切换其他玩家的 Renderer，GOKZ 的 sm_hide 切换 ShowPlayers。独立版已接入该命令、配置导入、首次关卡默认值和按场景保存。场景中标记 characterVisual=primitive 的角色在隐藏后继续移动，实体碰撞与穿过传送门的查询保持有效。玩家本人的相机不受影响。

[本轮证据](../Tests/Gameplay/Evidence/PlayerVisibility-2026-12-20-r02/manifest.json)记录 1,823 项来源、当前原生库构建、260 项游戏与 Jolt 测试、30 项宿主流程、目录与图形设置各 5 项。GPU 隐藏前后在角色区域有 5,926 个像素变化，恢复后的整帧与原可见帧相同。直接构建发现归档探针被测试项目自动纳入编译，已在测试项目中排除 Evidence 目录。

游戏侧继续处理未映射的场景配置与事件。多人网络传输、环境声音及其余安静选项仍需独立实现和验证。完整范围保持未签收。

## 2026-12-20 · G-MAT-20261220-01

第一关 Cube (3) 已按 [URP 来源记录](../Tests/Rendering/FirstLevelLitMaterial/SourceAudit.json)映射通用 Lit 材质。基础色采用项目现有 sRGB 解码规则，0.5 转为约 0.21404114。独立导出与来源核对通过，4 项 Python 测试通过。其余 3 项材质仍未解析。

GPU 对照探针编译失败，修正脚本也失败，按 D28 停止该批并恢复探针。此项的 GPU 画面及原版运行时颜色解释仍待验证。命令、退出码和回滚记录见 [游戏批次日志](Gameplay-Batches.md)及[证据](../Tests/Gameplay/Evidence/FirstLevelMaterial-2026-12-20-r01/manifest.json)。

## 2026-12-20 · G-HANDOFF-20261220-01 交还

[五项核对](../Tests/Gameplay/Evidence/GameHandoff-2026-12-20-r01/manifest.json)全部通过。渲染侧的 Unity Color 探针证实基础色 0.5 在 GPU 线性目标上约为 0.21404114，与第一关导出一致。完整场景画面仍待对照，另 3 项材质未解析。

切片已接线，mip 尚未由 HudScreenBackground 透传。当前唯一使用背景纹理的是 D27 排除的自述原型，因此保留原型现状。游戏生产文件交还集成冻结。

## G-MAT-GPU-20261220-02 · 固定视角材质对照

[GPU 证据](../Tests/Gameplay/Evidence/FirstLevelMaterial-2026-12-20-r02/manifest.json)确认第一关 Cube (3) 使用导入基础色。中性回退产生 36,365 个变化像素，恢复后整帧一致。Unity 探针已验证线性 Color 转换。原版完整场景画面仍待对照，另 3 项材质未解析。生产文件已交还，批次记录见[游戏日志](Gameplay-Batches.md)。

## G-GOKZZONE-20261220-01 · 区域导出

[区域导出证据](../Tests/Gameplay/Evidence/GokzZoneExport-2026-12-20-r01/manifest.json)记录 13 种区域类型、4 种传送类型和 Player 自动启动配置的来源。导出器支持根级目标 Transform，保留未激活目标的位置。区域碰撞按原版 Awake 强制为触发器。冲突脚本、嵌套目标和未映射的自动启动覆盖会明确报错。

Python 编译检查、3 项区域导出测试、原版枚举对照、既有三关导出核对及 2 项材质测试均通过。保存的原场景未发现该组件引用。动态创建、边界和事件顺序仍待原版运行采样。reorientPlayer 仅保留数据，原 HandleZone 未读取该字段。

现有运行时区域逻辑沿用。真实场景与动态事件仍待验证，P06 不作完整签收。

## G-CAMERA-20261220-01 · 第一关相机

[相机来源与回归](../Tests/Gameplay/Evidence/PlayerCameraSettings-2026-12-20-r02/manifest.json)核对第一关 Player 嵌套 RidahFPS 的 PlayerAiming 和 Camera。有效视野为 73.73979°，近平面为 0.01 米，门激活时为 0.01905 米，远平面为 1000 米。横纵灵敏度均为 1，视角限制为 -90° 至 90°，锁定状态关闭。Camera 序列化视野为 65°，运行时由脚本覆盖。

游戏从嵌入配置读取投影参数。角色应用横纵灵敏度和锁定状态，按世界视角处理非对称上下限及反向重力。预加速使用实际横向视角倍率。原版滚轮缩放调用处于注释状态。原项目 Mouse X/Y 轴配置灵敏度均为 0.1，全局默认灵敏度为 0.3。物理鼠标单位与 Unity 帧时序仍待采样。

冻结快照共 1,834 项。导出核对、构建及测试通过，盒体与 Jolt 合计 268 项通过，构建 0 警告、0 错误。当前来源核对退出 1，原因是集成对话在验证期间更新了 4 个窗口探针文件。游戏源码与快照一致。差异见 [source-drift.json](../Tests/Gameplay/Evidence/PlayerCameraSettings-2026-12-20-r02/source-drift.json)。本批按冻结快照结束，后续发布需使用各工作流最新文件重新冻结。

## 第一关初始视角

PlayerAiming.realRotation 的序列化值为 (0°, 90°, 0°)。独立版第一关在出生位置应用此视角，之后的检查点恢复保留原有优先级。原 Unity 首帧仍待采样。见[冻结验证](../Tests/Gameplay/Evidence/PlayerCameraPose-2026-12-20-r01/manifest.json)。

## 第一关视野与场景可见性

[隐藏窗口回读](../Tests/Gameplay/Evidence/FirstLevelVisibility-2026-12-20-r01/manifest.json)显示出生朝 +X 时主要可见地面和天空。转身后可见原场景墙体及平台。原版相机父级关系已静态核对，Unity 首帧仍待验证。HUD 视觉一致性尚未签收。

## 首关移动根层级差异

[审计](../Tests/Gameplay/Evidence/FirstLevelSpawnHierarchy-2026-12-20-r01/report.json)发现 Player 外层根与 LZM 所在嵌套根位置不同。场景根位置与实际移动根需要分别保存和验证。当前独立版使用外层根。运行时顺序待验证。

## 第一关地面基础色

[Unity 采样与 GPU 对照](../Tests/Gameplay/Evidence/FirstLevelGroundColor-2026-12-20-r01/manifest.json)已核对。Cube 和 Cube (6) 共用已采样材质，导出线性基础色。固定机位地面区域的平均 RGB 绝对误差为 1.204。金属度、光滑度及其他属性仍待采样。

## G-SPAWN-MAP-20261220-01 · 首关出生映射验证

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelSpawnMapping-2026-12-20-r01/manifest.json)记录场景根与嵌套移动根的来源、回滚清单、来源快照和回归日志。首关初始视角为世界 +X，64 个 128Hz tick 后相机 X 从 -22.27761 移至 -21.12096 米。跑图重开与返回起点使用嵌套根旋转，整关重载重新应用初始视角。

268 项测试通过，构建零警告零错误，1,840 项生产来源核对无变化。隐藏画面已回读。原 Unity 首帧、实际键鼠与发布包仍待独立核验。集成与渲染交接见 [协调记录](COORDINATION.md)。

## G-LEVEL-LIFECYCLE-20261220-01 · 恢复场景初始化边界

[只读审计](../Tests/Gameplay/Evidence/FirstLevelLifecycle-2026-12-20-r01/report.json)核对恢复场景及两份玩家预制件的直接序列化组件。三处均未发现 LuoLevelRuntime、LuoSpawnPoint 或 LuoCheckpointAnchor。场景只有一个预制件实例，对应 Player。原目录未包含该场景路径或 GUID。

原框架加载代码要求 LuoLevelRuntime，RestoreStart 需要匹配的检查点或起点标记。独立引擎按 D17 显式接入该场景并映射玩家位置。未检查的嵌套预制件和动态创建对象仍待核对，原 Unity 运行时未启动。首关原版首次运行和事件顺序保持待验证。

## G-SETTINGS-TEMPORAL-20261220-01 · 下一项设置交接

游戏侧完成当前材质导出核对后，请处理 F4 升频设置。现状 SceneGraphicsSettings.Apply 只映射 0/1，设置菜单将第三项 STP 标为不可用，读取和选择会把 2 归一化为 1。渲染桥接现有 SceneUpscalingMode.Temporal=2，已有独立 GPU 证据。请保留旧 0/1 存档语义，明确将新选项命名为引擎 Temporal，避免将其称为 Unity STP；核对草稿取消、应用、重启恢复与 TAA 的独立状态。无需修改渲染 ABI。集成侧在交还后验证窗口设置路径。

## G-LEVEL-MATERIAL-SCALARS-20261220-01 · 游戏侧已交还

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelMaterialScalars-2026-12-20-r01/manifest.json)记录六个静态几何表面的基础色、金属度与光滑度采样。导出按场景哈希和物体变换校验。首关导出不再扫描全项目材质，未解析贴图继续标记为待处理。

1,845 项生产来源冻结核对无变化，268 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。实际导出画面与隔离试验逐像素一致。固定机位 RGB 平均绝对误差由 13.43 / 11.94 / 9.03 降至 10.40 / 9.23 / 6.54。超过 8 的差异像素仍有 47,593 个。

首轮回归的汇总因缺少来源清单停止，首轮画面核对误计入其他工作流测试文件。修正后复验通过，记录见 [尝试记录](../Tests/Gameplay/Evidence/FirstLevelMaterialScalars-2026-12-20-r01/attempts.json)。静态表面的纹理和着色器求值仍待验证。请渲染侧继续核对这些表面的画面差异。集成侧可使用最新游戏来源重新冻结发布。

## G-HUD-KEY-OVERLAP-20261220-01 · 按键显示验证完成

[HUD 证据](../Tests/Gameplay/Evidence/FirstLevelHudKeys-2026-12-20-r01/manifest.json)核对原版四个独立方向动作。游戏侧从 Held 快照和当前绑定读取各方向，保留无快照宿主的轴输入回退。左右同时按下时 A、D 按原版标红，前后同时按下时也保留各自状态。

269 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。1,845 项冻结来源复核无变化。隐藏 GPU 回读的按键区域出现 206 个红色像素，松开后为 0。重绑定和轴输入回退有自动测试。实际物理键盘与原 Unity 画面仍待独立验证。

## 首版收敛与交接顺序 · 2026-12-20

现阶段先完成已登记的材质标量和 HUD 输入修正，各自记录来源、回归与交还点。游戏侧随后完成 G-SETTINGS-TEMPORAL-20261220-01。集成侧负责设置窗口与新预览包验证。渲染侧在材质交还后复采实际出生机位，保留纹理差异和来源限制。各侧将剩余首版差异列为待验证项，避免继续扩展到首版范围之外。


## G-SETTINGS-TEMPORAL-20261220-01 · 2026-12-20 23:15 · 游戏侧已交还

升频设置现支持线性、FSR1 和引擎 Temporal。旧存档 0/1 保持原语义，值 2 保存并在重启后恢复，非法值回退 FSR1。Temporal 与相机 TAA 独立保存。菜单使用引擎 Temporal 名称，避免与 Unity STP 混淆。

[冻结证据](../Tests/Gameplay/Evidence/TemporalUpscalingSettings-2026-12-20-r01/manifest.json)记录 1,845 项来源无漂移、270 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。隐藏 GPU 回读以 50% 渲染比例验证线性与 Temporal 路径，稳定帧有 14,324 个像素与线性相差超过 8，首帧与稳定帧有 2,336 个。首次探针误留在暂停页，已记录并用菜单继续动作修正。真实窗口操作与设备性能仍由集成侧验收。

集成侧请使用最新来源验证设置页选择、应用、取消与重启恢复。渲染侧无需修改 ABI。各侧继续按 F0–F4 和 D28 维护证据，首版仍未签收。

## I-TEMPORAL-WINDOW-20261220-01 · 窗口验证通过

[批次](../Out/TemporalWindowIntegration-35e5c8373a2943de9066d8ecaed605cf/batch.json)中快照、原生来源、构建、私有桌面窗口与当前来源核对均退出 0。源清单 SHA-256 为 42DC7E283269F439DC07AF2D75906011BF03B8F9BDA422C0F536FBB384E184F7。窗口选择 Temporal 后取消，保存和渲染值保持 1；应用 Temporal 与 TAA 后，保存和渲染值分别为 2 和 3，重启恢复一致。详见 [结果](../Out/TemporalWindowIntegration-35e5c8373a2943de9066d8ecaed605cf/window/results.json)。探针源文件已交还。使用合成输入，物理设备仍待验证。

## I-PREVIEW-20261220-r14 · 预览发布登记

冻结已通过窗口验证的生产来源，生成新目录 Out/release/LuoEngine-preview-20261220-r14。发布脚本核对源码、独立包与场景启动，保留现有正式目录。发布期间各侧只读生产来源。完成后核对异目录启动与退出，记录包哈希和已知差异。


## G-HUD-DUCK-20261220-01 · 2026-12-20 23:23 · 游戏侧验证完成

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelHudDuck-2026-12-20-r01/manifest.json)记录原版 GokzHud.FormatKeys 的 crouching、wishJump 和 jumpHeld 读取点，以及 GokzKzTimerMovement.PrepareDuckInput 的有效蹲输入写回。游戏侧 HUD 在 128Hz 移动步后读取现有有效蹲状态，并显示 WheelUp 单次跳跃请求。自由视角沿用原始蹲输入。运动计算、速度单位和事件顺序未改。

270 项游戏测试和 8 项 Python 测试通过，构建零警告零错误。1,846 项冻结来源的回归前后核对通过。隐藏 GPU 回读记录地面、同时蹲跳、有效蹲与滚轮跳跃。模拟输入的界面测试通过，原 Unity 帧顺序和物理输入仍待验证。

集成侧发布请包含本批游戏来源。游戏侧生产文件已交还，当前只维护文档和证据。


## G-SCREENSHOT-20261220-01 · 2026-12-20 · 游戏侧验证完成

Player 中的 ScreenshotCompanion 配置 F1、主相机全画面、JPG 和日期文件名。游戏侧将 F1 接到现有游戏帧回读队列，保存真实 JPEG 到用户本地 LuoEngine/Screenshots/LUO。重复时间戳使用递增后缀，保存失败会显示提示。暂停菜单内也可触发。截图只包含游戏帧。

[冻结证据](../Tests/Gameplay/Evidence/GameScreenshot-2026-12-20-r01/manifest.json)记录 273 项游戏测试、8 项 Python 测试、零警告零错误构建和 1,848 项来源前后核对。隐藏 GPU 第一关回读包含 HUD，JPEG 解码、方向和重名保存均已验证。探针首次未包含 HUD，第二次采样落在 HUD 字形，第三次修正采样并通过。失败记录保留在证据目录。

当前只实现原预制件选用的全画面 JPG 路径，其他截图模式和编辑器配置界面未迁移。物理 F1 与原 Unity 帧时序仍待验证。r14 不包含本批生产变更。集成侧请在下一次冻结时纳入本批并验证私有窗口 F1。共享 ABI 未改，游戏侧已交还生产文件。

## D28 · 语言窗口检查停止边界

I-LANGUAGE 已在 [原批次](../Out/LanguageBatch-7733ee65607142b9ba0b7d45a39bcf8d/batch.json)连续失败两次，按 D28 保留语言应用与重启恢复为待验证。换探针或换工作流再次执行同一验收会绕过停止阈值，请停止该项复验并保留现有日志。截图功能与语言验收相互独立，截图交接可继续。

## D28 · 截图检查停止边界

[G-SCREENSHOT 尝试记录](../Tests/Gameplay/Evidence/GameScreenshot-2026-12-20-r01/attempts.json)显示 r01 未包含 HUD，r02 的方向断言采到 HUD 字形，随后又执行 r03。按 D28，同一任务第二次失败后应停止并登记。r03 保留为诊断记录，截图功能尚未完成签收。集成侧不继续执行同一截图验收的窗口复验，生产变更保留供后续处理。

## G-FIRST-LEVEL-STATIC-SURFACES · 下一批交接

游戏侧可在停止语言复验后，核对渲染侧 [r05 静态表面清单](../Out/FirstLevelStaticSurface-20261220-r05/maps/maps.json)与当前首关的九个内置静态网格。仅对来源与网格匹配的普通场景表面接入已生成的转换贴图，先留回滚清单，核对法线与参数，再复测实际出生机位。范围限于这些静态场景表面。集成侧在交还后更新预览。源数据或画面结论冲突时按 D28 登记并停止。


## G-LANGUAGE-WINDOW-20261220-01 · D28 复盘与停止

[独立窗口诊断](../Tests/Gameplay/Evidence/LanguageWindow-2026-12-20-r01/manifest.json)记录草稿预览、取消、应用和重启恢复的观察结果，构建及 1,848 项来源前后核对通过。执行时未先读取最新 D28 停止记录，已越过原语言验收的两次失败阈值。此结果仅用于诊断，F4 语言验收保持待验证。停止该项复验，不继续更换探针重试。

此前 G-SCREENSHOT 的完成表述需按 [D28 停止记录](COORDINATION.md)理解。r03 仅为诊断，截图尚未签收。停止截图验收复试。后续工作仅处理渲染侧交还的普通静态场景表面。


## G-FIRST-LEVEL-STATIC-SURFACES-20261220-01 · 交还

六个 GLTF 普通静态表面已绑定 r05 转换图，六张去重 PNG 位于 Content/FirstLevelSurfaces。三个 URP Lit 表面保留既有配置。export_first_level.py、FirstLevel.json、first-level-export.json、贴图清单与标量测试已更新。导出器检查场景、变换、标量和贴图哈希。

[诊断证据](../Tests/Gameplay/Evidence/FirstLevelStaticSurfaces-2026-12-20-r01/manifest.json)记录 10 项 Python 测试、273 项游戏测试、零警告构建和 GPU 回读。1,855 项冻结来源离线核对退出 0。既有回读与 r05 转换参考帧 RGB 最大差 0。r05 与 Unity 的显著差异仍为 15,810 像素。

r01 来源清单覆盖预检失败，r02 后处理解码器路径错误退出。按 D28 已停止本批重跑，离线结果仅供诊断。F5 维持未签收。生产文件已交还，回滚点见 [备份](../Out/GameplayStaticSurfaceRollback-20261220-01/manifest.json)。集成侧可据当前来源整理阶段预览，须保留本批验证限制。原项目完整运行画面仍待验证。

## I-PREVIEW-20261220-r15 · 阶段发布登记

游戏侧已交还普通静态表面与截图源码。冻结当前来源，生成新目录 Out/release/LuoEngine-preview-20261220-r15，仅执行通用构建、包校验和场景启动。截图、语言与材质诊断的 D28 停止记录保留，相关功能不作完整签收。正式目录保持原样。发布期间生产源码只读。

r15 发布与包内验证已结束，生产源码冻结已交还。游戏侧已登记的玩家碰撞层工作可独立继续。集成侧将在交还后核对该项来源与普通移动回归。首版完整签收仍受已登记的范围与验证限制，关机条件尚未触发。

## G-PLAYER-COLLISION-LAYERS-20261221-01 · 玩家碰撞层

原 SurfCharacter 的移动 Transform 对应预制体覆盖的第 9 层。GokzKzTimerMovement.GetCollisionMask 在默认射线层上排除与该层忽略碰撞的层。场景未覆盖该层，原项目矩阵全开。

FirstLevelPlayerSpawn 导出并保存移动层。SourcePlayer 在每次实体查询时读取 LayerTagSettings 的对应矩阵行。传送门出口及远端查询沿用同一掩码。水体查询保留全部层。非第一关按 Player 层名称解析，缺失时使用第 0 层，场景覆盖仍待核验。

[证据](../Tests/Gameplay/Evidence/PlayerCollisionLayers-2026-12-21-r01/manifest.json)包含源码审计、导出检查、零警告构建和 51 项盒体与 Jolt 回归。未采集原 Unity 的逐 tick 碰撞结果。生产文件已交还集成。

## G-TEST-SCENE-PLAYER-LAYERS-20261221-01 · 测试场景

[静态审计](../Tests/Gameplay/Evidence/TestScenePlayerLayers-2026-12-21-r01/manifest.json)确认 Test_A、Test_B、Test_C 的移动对象继承第 9 层，场景没有覆盖。独立项目的 Player 层与矩阵匹配。其他未导出的场景仍需分别核对。

## I-PREVIEW-20261221-r16 · 碰撞层预览登记

游戏侧已交还玩家碰撞层，三个测试场景的层覆盖静态核对无差异。集成侧冻结 1,856 项来源，生成 Out/release/LuoEngine-preview-20261221-r16。执行通用发布与包校验、异目录启动和第一关移动检查。保留 D28 停止项和正式目录。

## G-DEFAULT-AA-20261221-01 · 待验证

新设置的 MSAA 默认已改为关闭。无作者后处理配置的场景已写入 SMAA 默认，原版 FXAA 场景和显式设置保留。两次编辑脚本失败后按 D28 停止，尚未构建或测试。新增测试方法尚未登记入口。见[批次清单](../Tests/Gameplay/Evidence/DefaultAntialiasing-2026-12-21-r01/manifest.json)。

## G-MOVEMENT-CONTROLS-20261221-01 · 已交还

[盒体测试](../Out/GameplayMovementControls-20261221-r01/batch.json)10 项断言通过，覆盖跳跃按下、保持、滚轮、蹲伏开关与顶头时站立限制。SourcePlayer 和 HUD 已接入开关。原 Unity 运行、原生碰撞与窗口仍待验证，场景动作分发尚未连接。[证据](../Tests/Gameplay/Evidence/MovementControls-2026-12-21-r01/manifest.json)记录来源与日志。生产文件已交还。

## G-PLAYER-CONTROL-ACTIONS-20261221-01 · 已交还

[场景控制动作](../Out/GameplayPlayerControlActions-20261221-r01/batch.json)10 项盒体断言通过，覆盖跳跃锁、冻结、解冻、交互与无效值。场景可使用 player-action 或 interact，action 为 lock-jump 或 freeze，value 为布尔值。原场景导出、原生碰撞及窗口尚待验证。见[证据](../Tests/Gameplay/Evidence/PlayerControlActions-2026-12-21-r01/manifest.json)。

## G-PLAYER-CONTROL-SCENE-REF-20261221-01 · 场景引用核对

[只读审计](../Tests/Gameplay/Evidence/PlayerControlSceneReferences-2026-12-21-r01/results.json)检查首关、Player 预制件和 Test_A/B/C 的直接 PlayerAction 脚本引用，五个文件均为 0。复现命令为 `python -B Tests/Gameplay/Evidence/PlayerControlSceneReferences-2026-12-21-r01/SourceCheck.py D:/Unity/LUO`，退出 0。嵌套预制件、覆盖值和运行时创建未解析。前一批控制动作仅有合成场景证据，原场景导出仍待核对。生产源码未改。

默认抗锯齿改动所在程序集已随后续角色盒体测试编译成功。专用测试仍未登记和执行，D28 停止状态保持。

## G-F5-R18-AA-INTERPRETATION-20261221-01 · 游戏侧核对

[r18 与 Unity 离线比较](../Out/UnityParityR18-20261221-r01/comparison.json)中 B/C 的误差较 r17 降低，旧宿主基线仍失败。原高质量管线资产 m_MSAA=1，Unity 固定参考也记录 MSAA 1。目录中 Test_A 显式强制 2×，B/C 未强制。当前游戏设置按此区分处理。原版固定参考使用 FXAA，场景后处理配置保留。

保留默认 MSAA 关闭与关卡强制值。旧基线失败记录保留，不重跑该采集。首关动态画面及默认设置专用验收仍未签收，D28 停止状态保持。此次只做来源与已有报告核对，生产文件未改。

## G-JUMPSTATS-COMMAND-20261221-01 · 已交还

sm_jso 和 jso 无参数时显示跳跃统计与转向详情，保留 sm_options 的通用摘要。带参数的选项切换及场景保存沿用原路径。[r02 测试](../Out/GameplayJumpstatsCommand-20261221-r02/test.log)9 项断言通过，1,568 项来源前后相同。r01 测试编译因接口实例化失败，修正后 r02 通过。见[证据清单](../Tests/Gameplay/Evidence/JumpstatsCommand-2026-12-21-r01/manifest.json)。原 Unity 运行和可见窗口尚未验证。生产源码已交还。

## G-PLAYER-FEATURE-SETTINGS-20261221-01 · 已交还

首关 GokzPlayerFeatures 的跳跃统计与涂鸦开关、0.1 秒涂鸦间隔、512 个涂鸦上限、100 条成绩上限和默认关闭的自动录制已接入。配置校验保留 0.02 秒与 1 条的下限。用户 HUD 选项及关卡设置继续生效。

[导出与测试](../Out/GameplayPlayerFeatures-20261221-r01/batch.json)通过，11 项断言覆盖默认值、边界值、涂鸦采样和容量、跳跃统计、自动录制及成绩重新载入。[来源和日志清单](../Tests/Gameplay/Evidence/PlayerFeatureSettings-2026-12-21-r01/manifest.json)记录 SHA-256 与限制。首关以外覆盖未核验，涂鸦采用固定步长，原 Unity 更新时间与窗口表现待验证。r18 不含本批。

## G-PLAYER-FEATURE-SCENES-20261221-01 · 场景直接引用

[Test_A/B/C 只读核对](../Tests/Gameplay/Evidence/PlayerFeatureSceneReferences-2026-12-21-r01/manifest.json)退出 0。三个场景各有一个直接 Player 实例，六项功能设置无直接覆盖，组件未被移除。嵌套和运行时行为待验证。无生产改动。

## G-PAINT-SIZE-20261221-01 · 已回滚

原版 paintSize 为 1 至 32 HU 浮点值，当前独立版仅支持三档。编辑定位和构建分别失败，按 D28 停止并恢复原源码。[失败证据](../Out/PaintProfileSize-20261221-failed/manifest.json)保留。连续数值仍待实现。

## G-PLAYER-TIPS-20261221-01 · 已交还

首关原版三条提示、45 秒间隔和 [GOKZ] 前缀已接入。轮换、禁用后恢复、重置、配置边界与前缀通过 10 项测试。[来源及日志](../Tests/Gameplay/Evidence/PlayerTips-2026-12-21-r02/manifest.json)记录 r01 编译失败和 r02 通过结果。原 Unity 更新时序与可见窗口仍待验证。r19 不含本批。

## G-SAVELOCATION-VIEW-20261221-01 · 已交还

原版 saveloc 保存移动 Transform 的旋转，检查点另存视角。独立版位置存档现保存身体偏航，载入恢复偏航和速度，检查点保留俯仰。首关预制件启用视角修正。[来源及测试](../Tests/Gameplay/Evidence/SaveLocationView-2026-12-21-r01/manifest.json)通过 4 项断言，来源快照一致。原版运行、反向重力与禁用修正配置待核。r19 不含本批。

## G-TELEPORT-VIEW-SETTING-20261221-01 · 已交还

首关视角修正开关已接入位置载入、检查点、返回起点与 GOKZ 区域传送。区域未启用目标角度时按身体旋转处理。普通场景传送维持原行为。[测试](../Out/TeleportViewSetting-20261221-r01/batch.json)和[来源清单](../Tests/Gameplay/Evidence/TeleportViewSetting-2026-12-21-r01/manifest.json)记录 13 项断言通过。Unity 帧内顺序与反向重力待验证。r20 不含本批。

## G-RACE-ROSTER-20261221-01 · 已交还

按原版 RegisterRacer、UnregisterRacer 和 FinishRacer 修正名单与成绩。退赛保留成绩且不立即结束，终点按完成数判断结束。首关名单为空，单人可正常结束。[定向测试](../Out/RaceRoster-20261221-r01/step-1.log)12 项通过，[来源清单](../Tests/Gameplay/Evidence/RaceRoster-2026-12-21-r01/manifest.json)记录限制。Unity 帧顺序与其他场景配置待验证。

## G-HUD-TIMER-OPTIONS-20261221-01 · 已交还

接入 GokzHud 的精确计时与停止状态显示字段。首关为两位小数并显示停止状态。中心 HUD 与检查点时间均使用精度设置。[测试](../Out/HudTimerOptions-20261221-r01/step-2.log)8 项通过，[来源](../Tests/Gameplay/Evidence/HudTimerOptions-2026-12-21-r01/manifest.json)前后相同。其他场景与原 Unity 显示时序待验证。

## G-PLATFORM-ROTATION-R20-20261221-01 · 已交还

[r20 平台随动测试](../Out/PlayerPlatformRotationR20-20261221-01/step-1.log)覆盖静止角色在平移、旋转及组合平台上的 64 步随动。旋转与组合的最大脚点误差约 0.000002 单位。[构建及来源检查](../Out/PlayerPlatformRotationR20-20261221-01/batch.json)通过。平台由探针逐步设置姿态，关卡脚本时序与倾斜平台待验证。

## G-RACE-AUTO-FINISH-20261221-01 · 已交还

按原版 OnRunFinished 的 autoFinishLocalRuntime 字段控制竞速自动完成。首关开启，关闭时可手动完成。[6 项检查](../Out/RaceAutoFinish-20261221-r01/step-2.log)通过，包含事件顺序与手动完成。[来源清单](../Tests/Gameplay/Evidence/RaceAutoFinish-2026-12-21-r01/manifest.json)记录来源与限制。

## G-FIRSTLEVEL-WALL-R21-20261221-01 · 已交还

[r21 第一关实景碰撞](../Out/FirstLevelWallR21-20261221-01/step-1.log)中，角色在 Cube (6) 侧面停止，128 与 256 步脚点 x=-27.6452。斜向移动 48 步后沿墙 z 增加 0.86759，保持着地。[构建和来源核对](../Out/FirstLevelWallR21-20261221-01/batch.json)通过。真实键鼠、其他墙面和窗口表现待核。

## G-FIRSTLEVEL-SLOPE-R21-20261221-01 · 已交还

[r21 首关坡面探针](../Out/FirstLevelSlopeR21-20261221-01/step-1.log)使用 Cube (4) 实际斜面，法线 y=0.940955。角色 64 步上行 1.84693 单位，升高 0.66448 单位，全程着地。[来源与构建](../Out/FirstLevelSlopeR21-20261221-01/batch.json)通过。Unity 逐步轨迹和真实窗口待核。

## G-FIRSTLEVEL-JUMP-R21-20261221-01 · 已交还

[r21 首关跳跃](../Out/FirstLevelJumpR21-20261221-01/step-1.log)从脚点 y=0.5 起跳，最高脚点 y=1.585803，第 96 步回到同一地面并保持着地。[来源和构建](../Out/FirstLevelJumpR21-20261221-01/batch.json)通过。使用模拟输入，原版轨迹和真实键盘待核。

## G-FIRSTLEVEL-CROUCH-R21-20261221-01 · 已交还

[r21 首关蹲起](../Out/FirstLevelCrouchR21-20261221-01/step-1.log)验证实际玩家进入蹲伏、恢复站立与摄像机 18 HU 高度变化。[构建和来源](../Out/FirstLevelCrouchR21-20261221-01/batch.json)通过。低顶障碍及物理键盘待核。

## G-CATALOG-KEYBOARD-20261221-01 · 已交还

按原版目录输入分支修正左右键。分类区域切换分类并更新列表，关卡与底栏区域保持焦点，Tab 与 Shift+Tab 继续切换区域。原版依据为 LuoApprovedMenuView.cs 的 Update 和 LuoGameUI.cs 的 MenuSelectCategory。修复前定向测试失败，修复后通过，目录回归 5 项通过。[验证记录](../Out/CatalogKeyboardParity-20261221-01/result.json)包含哈希、命令与日志。物理键盘和画面未验证，尚未进入 r22 发布包。

## G-CATALOG-WHEEL-20261221-01 · 已交还

目录滚轮按指针所在列表分发，详情、搜索与底栏不会改变关卡滚动位置。原版分类与关卡分别使用 ScrollRect。修正后托管滚轮、键盘与目录回归通过。[验证记录](../Out/CatalogWheelRouting-20261221-01/result.json)。首次测试选择的目录数据不足，已调整测试数据并保留日志。物理鼠标与惯性待验，r23 不含此改动。

## G-CATALOG-SOURCE-AUDIT-20261221-01 · 已交还

[原版目录审计](../Out/OriginalCatalogAudit-20261221-01/result.json)核对 1735 条静态记录的编号、双语名称与描述、排序、状态、类型和父级，均一致。原版预览图引用为 0。脚本位于 Tests/Gameplay/OriginalUiParity/VerifyOriginalCatalog.py，可重新运行。未核对运行时布局与切换时序。

## G-CAMERA-CUT-IMPLEMENT-20261221-01 · 已交还

游戏在明确的相机跳变后调用 CameraState.RequestTemporalHistoryReset()。恢复失败与普通移动保持版本不变，回放连续帧不重置。[定向测试](../Out/GameplayCameraCuts-20261221-01/result.json)覆盖位置和检查点恢复、起点、重力、传送区与回放起止。使用盒体测试世界，穿越回调和实际 GPU 画面待验。

## G-CATALOG-SETTINGS-AUDIT-20261221-01 · 已交还

[目录设置审计](../Out/OriginalCatalogSettingsAudit-20261221-01/result.json)进一步核对 851 个关卡的搜索别名、技术说明、HUD 权限和强制值、抗锯齿与保存开关。按 CatalogEntry 默认值处理省略字段，检查通过。仅静态来源证据。

## I-POINTER-RELEASE-20261221-01 · 接口未交还

共享释放接口的两次探针未通过，生产改动已回滚。见[失败记录](../Out/PresentationPointerContract-20261221-01/result.json)。请暂缓目录拖动接入，保留现有点击与滚轮行为。

## G-CATALOG-SEARCH-BLUR-20261221-01 · 交还

目录搜索点击外部空白时释放文本焦点，再次点击搜索可继续输入。[修复前后与目录回归](../Out/CatalogSearchBlur-20261221-01/result.json)符合预期。物理输入与窗口未验证，r24 未包含此改动。

## G-PAUSE-FOOTER-PARITY-20261221-01 · 交还

暂停页底栏恢复原版单个继续入口。工具逻辑仍保留。[托管回归](../Out/PauseMenuFooterParity-20261221-01/result.json)覆盖底栏与恢复流程，修复前失败，修复后通过。

## G-RESULTS-FOOTER-PARITY-20261221-01 · 交还

按原版 ApprovedResults 移除额外回放工具底栏。回放工具可通过 Command 的 replay tools 调用，暂停页跑图工具可通过 runtools 调用。[暂停、结算与目录回归](../Out/ResultsMenuFooterParity-20261221-01/result.json)通过。仅托管逻辑验证。

## G-SCENE-EVENT-SEQUENCE-20261221-01 · 停止登记

[Test_A 事件序列](../Out/SceneEventSequence-20261221-01/result.json)使用 Jolt 模拟导出关卡。tick 191 进入并保存检查点，228 离开，299 进入完成区并结算。暂停期间角色 tick、计时、事件和写入保持不变。结算事件前已持久化完成记录并清除检查点。

首次断言误将通知事件当作不应出现的事件。修正顺序断言后，继续启动的组合断言失败，尚未采集各子条件的值。按 D28 两次失败规则停止本批，保留两份日志。检查点跨启动恢复未通过，原因待查。生产源码未改，r26 未纳入测试改动，原版 Unity 事件调度未运行验证。

失败探针已归档至[本批证据](../Out/SceneEventSequence-20261221-01/Program.cs.stopped.txt)，测试文件已按登记回滚。

## G-DEMO-GUIDE-VERIFIER-20261221-01 · 交还

[指南校验](../Tools/audit_demo_guide.py)与[单测](../Out/DemoGuideVerifier-20261221-01/manifest.json)通过，覆盖本地链接、清单哈希及报告状态。r27 指南补充后续工作。发布包未修改。

## G-PAINT-RAYCAST-LAYERS-20261221-01 · 交还

原版 PaintFromView 使用 Physics.DefaultRaycastLayers 并忽略触发器。独立版涂鸦查询现排除第 2 层，保留触发器忽略。修复前盒体和 Jolt 均命中前方忽略层，修复后均命中后方实体，移除实体后不再产生标记。[构建与回归](../Out/PaintRaycastLayers-20261221-01/result.json)通过。r27 未包含此修改，请下次冻结纳入 Games/LUO/Gameplay/PaintTool.cs。原版运行时画面仍待核。

## I-MOVEMENT-SURFACE-SOURCE-AUDIT-20261221-01 · 交还
[静态来源审计](../Out/MovementSurfaceSourceAudit-20261221-01/report.json)核对首关与 Test_A/B/C。Unity 场景直接序列化的表面组件、运动体积、Ice/Ladder 标签均为 0，导出对象中也未见相应字段。原 Unity 在每次地面分类后读取表面摩擦、速度和跳跃系数；独立 SourcePlayer 尚无这些表面字段，默认摩擦按模式取 5 或 5.2。嵌套预制件和动态对象未解析，无法据此认定当前场景实际使用自定义表面。未改运动代码，未运行 Unity 或物理模拟。

## G-FIRSTLEVEL-COLLIDER-LAYERS-20261221-01 · 交还

第一关审计现检查每个导出碰撞体层号与原对象层号一致。5 项单测通过，包含错误及缺失层号。原版来源与 9 个导出对象核对通过。[结果](../Out/FirstLevelColliderLayers-20261221-01/result.json)。项目加载会按对象层号规范化碰撞体，新增检查用于发现导出数据分歧。生产代码未修改。
## G-CHAPTER-TEXT-WRAP-20261221-01 · 登记

章节固定帧对照显示，中英文混排的详情在独立版过早换行。当前逻辑回退到最近空格，可能把空格后的整段中文移至下一行。r28 发布期间生产源码冻结，本批仅在 Out 下准备与测试候选补丁，完成后交还集成。见[登记](../Out/ChapterTextWrap-20261221-01/registration.json)。

r28 已解除冻结。独立字体探针复现旧换行并通过候选检查，现登记仅对章节详情接入。[生产登记与回滚](../Out/ChapterTextWrap-20261221-01/production-registration.json)。

## G-CHAPTER-TEXT-WRAP-20261221-01 · 停止并回滚

字体探针用原有 Noto 字体复现旧首行在“现有”结束，候选首行与参考图一致。候选覆盖中英文、标点、长单词与组合字形。生产接入预检因已创建测试文件失败，随后构建遇到 CS0136 局部变量冲突。按 D28 两次失败停止，生产与测试文件已[回滚](../Out/ChapterTextWrap-20261221-01/rollback.log)，失败源码和[构建日志](../Out/ChapterTextWrap-20261221-01/build.log)已归档。尚无生产 GPU 对照或菜单回归通过证据。此项保持未完成。

## G-AUDIO-CUE-WIRING-AUDIT-20261221-01 · 交还

[音频接线静态核对](../Out/AudioCueWiringAudit-20261221-01/result.json)与 3 项审计单测通过。第一关与 Test_A/B/C 直接序列化的 PlayCueAction 均为 0；游戏生产 C# 中 PlaySubtitledCue 只有声明，未发现静态调用。原版 AudioManager 播放 AudioCue 时启动字幕。嵌套预制件、动态加载与运行时调用未核实。生产源码未修改。

## G-GROUND-SURFACE-FACTORS-20261221-01 · 登记

按原版地面分类和 Source 分支接入表面摩擦、速度及跳跃系数，并支持可攀爬标记。仅游戏运动与定向测试，默认系数保持 1。见[登记与回滚](../Out/GroundSurfaceFactors-20261221-01/registration.json)。

## G-GROUND-SURFACE-FACTORS-20261221-01 · 交还

游戏运动现按地面命中实体读取表面摩擦、最大速度与跳跃系数。离地后摩擦和跳跃系数恢复 1，速度系数保留最近地面值。按原版分支用于地面摩擦、加速、跳跃、空中与水中速度。可攀爬表面接入现有梯子查询。

场景对象 Properties 支持 surfacePreset 的 Default、Ice、Ladder。surfaceOverride 为 true 时读取 sourceFriction、sourceMaxSpeedFactor、sourceJumpFactor、sourceClimbable。数值无单位，负值归零，非有限值拒绝。未指定预设时保留 Ice/Ladder 标签回退。

[构建与回归](../Out/GroundSurfaceFactors-20261221-01/result.json)通过，34 项盒体和 Jolt 检查包含第 1 tick 摩擦与加速、跳跃差值、两 tick 空中速度系数及梯子。原 Unity 运行时与嵌套组件自动导出尚未验证。r29 未包含本批，请集成侧下次冻结纳入 SourcePlayer.cs 和 SourceSurfaceData.cs。

## G-GROUND-SURFACE-EXPORT-20261221-01 · 交还

[根对象表面导出](../Out/GroundSurfaceExport-20261221-01/result.json)已将 GokzSurfaceProperties 的预设和自定义系数写入对象属性。Unity 禁用的组件仍可由 GetComponentInParent 找到，导出保留这一行为。显式碰撞数据覆盖、所有者引用、重复表面与无根碰撞体的情况会报错。嵌套对象和动态组件尚未支持。

6 项导出单测通过，原 Test_A/B/C 导出一致性检查通过，现有场景数据无变化。请集成侧将表面运行时与导出器作为同批交接。原版运行时尚未做逐 tick 对照。

[G-GROUND-SURFACE-FACTORS-20261221-01](../Out/GroundSurfaceFactors-20261221-01/result.json)的 KZTimer 测试在 Step 后采样速度，单位 HU/s。第 1 tick 摩擦断言为 98.046875，地面加速断言为 6.34765625，第 128 tick 的半速断言为 125，第 2 tick 的空中水平速度断言为 12.5。跳跃对照在第 1 tick 比较垂直速度，半系数与默认值的差值断言为 150.9966885。测试覆盖盒体与 Jolt，容差见测试源码。

## G-JUMP-STATS-VIEW-YAW-20261221-01 · 交还

跳跃统计改为读取 SourcePlayer 本固定步实际应用的世界偏航角变化。镜头锁定时为 0，包含横向灵敏度与反向重力符号，跨 ±180° 时取最短角差。原版 SurfCharacter 从视角欧拉角采样后交给 GokzPlayerFeatures。

[构建与测试](../Out/JumpStatsViewYaw-20261221-01/result.json)通过，盒体与 Jolt 共 13 项，覆盖锁定、缩放、正反跨界、重力反转和原有统计。未验证 Unity 多帧输入累积与相机外部旋转的时序。r29 尚未包含，请集成侧下次冻结纳入 SourcePlayer.cs 和 LuoGameModule.cs。

## G-R30-MOVEMENT-ACCEPTANCE-20261221-01 · 交还

[包内运动回归](../Out/GameplayR30MovementAcceptance-20261221-01/result.json)通过。隔离测试使用 r30 的游戏、引擎、物理、运行时与音频程序集以及 r30 原生物理库。视角与统计 13 项、表面与运动 34 项通过，两个进程退出码均为 0。源文件及复制程序集哈希已复核。

测试为盒体和 Jolt 合成场景，尚未核对 Unity 运行时或可见窗口。请集成侧保留本证据并继续发布验收。

## G-DISPLAY-PREVIEW-DEADLINE-20261221-01 · 交还

游戏显示预览已接入可选宿主期限服务。倒计时读取宿主单调时钟，失焦恢复后即使尚未执行游戏更新，确认操作也会先检查是否超时。接受或成功恢复后结束宿主计时。无服务的宿主继续使用 dt。

初始化期限失败时尝试恢复原配置。恢复也失败时保留原配置并显示重试入口，错误写入日志。[构建与测试](../Out/GameplayDisplayDeadline-20261221-01/result.json)通过，6 项检查覆盖超时、提前确认、保存失败、初始化及恢复失败、无服务回退和退出恢复。游戏侧使用模拟期限服务，宿主私有窗口证据见[交还](../Out/DisplayPreviewDeadline-20261221-01/source-manifest-r04.json)。请集成下次发布纳入 DisplaySettings.cs 和 LuoGameModule.Display.cs。

## G-DISPLAY-DEADLINE-HOST-CONTRACT-20261221-01 · 实际连接验证

[11 项检查](../Out/GameplayDisplayDeadlineHostContract-20261221-01/result.json)使用实际 HostDisplayControl 与 DisplayPreview。在私有桌面隐藏窗口等待超时，确认宿主恢复、游戏读取超时并清理期限。提前确认保留设置。构建、测试均退出 0，来源哈希未变化。可见窗口观感尚未验证。


## G-R31-REGRESSION-20261221-01 · 交还

[r31 包内回归](../Out/GameplayR31Regression-20261221-01/result.json)通过。使用发布包的游戏、引擎、物理、运行时、音频及原生库，显示 6 项、视角统计 13 项、运动表面 34 项均通过。复制程序集与来源哈希匹配，来源未变化。测试使用合成世界及模拟服务，可见游戏与原版时序仍待核对。


## G-CHECKPOINT-ANCHOR-SOURCE-AUDIT-20261221-01 · 静态核对完成

[来源审计](../Out/CheckpointAnchorParityAudit-20261221-01/analysis.md)确认原版直接设置检查点变换并清零速度，独立版在写回前尝试脱离重叠。Test_A 的实体标记与锚点在水平方向重合，存在位置偏移的可能。已停止测试未采集分项值，失败原因仍待验证。本次未重跑测试或修改生产源码。


## G-R32-REGRESSION-20261221-01 · 交还

[r32 包内回归](../Out/GameplayR32Regression-20261221-01/result.json)通过。显示 6 项、视角统计 13 项、运动表面 34 项均通过，使用 r32 引擎与原生库。来源哈希未变化。测试为合成世界和模拟服务，原版运行时对照仍待验证。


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

## G-WATER-CROUCH-BOOST-20261221-01 · 交还

非 Vanilla 模式在腰深或更深水域处理新的蹲键边沿。未着地且未处于蹲姿时，检查上移 9 HU 后的蹲姿空间，允许时移动脚点。记录 GOKZ 插件处理后的蹲和跳按键，保留地面同时按跳蹲的抑制规则。

[定向验证](../Out/WaterCrouchBoost-20261221-01/result.json)通过。盒体与 Jolt 验证正反重力、按住、浅水、着地与两种 KZ 模式。梯子、运动核心、脱离、表面及环境回归通过。Unity 的重叠容差和实际采样顺序仍待核对。请集成下次冻结纳入 SourcePlayer.cs。

## G-DISPLACEMENT-STUCK-20261221-01 · 交还

非 Vanilla 模式记录上一命令开始时的蹲姿与处理后的速度。若上一命令开始时为蹲姿、当前已站起且站姿空间受阻，恢复上一命令速度并继续蹲姿处理。时序对应原版 OnPlayerRunCmd 与 FixDisplacementStuck。

[定向验证](../Out/DisplacementStuck-20261221-01/result.json)覆盖盒体、Jolt、三模式、正反重力及站姿受阻与畅通。冻结姿态用于隔离速度写回。水蹲、梯子、运动核心、脱离与表面回归通过。动态物体与 Unity 的实际命令顺序仍待核对。请集成下次冻结纳入 SourcePlayer.cs。

## G-PRODUCTION-HANDOFF-20261221-01 · 生产源码交还

r33 冻结与位移卡住批次发生时间重叠，SourcePlayer.cs 从 8F2D40335A8464DD5D7F180077C7D969E92E7416C89BC677020F8856E69459E3 变为 23A1753A6FA36AF3B18AF52A096F424F8038710A6B19EA09F9D2FAC4B3A30E5E。按 D28 已停止 r33，未发布。此次写入与冻结重叠，游戏侧承担交接失误。

[交还哈希](../Out/DisplacementStuck-20261221-01/production-handoff.json)列出八个生产文件。七个与 r33 登记一致，SourcePlayer.cs 包含已验证的位移卡住修正。音频、越界相机、移动脱离、梯子和水蹲证据均在交还记录中。游戏侧已停止生产源码写入，请集成从当前哈希重新登记冻结。解除冻结前不新增生产改动。

## G-R33-REGRESSION-20261221-01 · 交还

[r33 包内定向回归](../Out/GameplayR33Regression-20261221-01/result.json)通过。使用发布包的游戏、引擎、物理、运行时、音频与原生库，复制哈希与包一致。位移卡住、水蹲、梯子边缘、43 项运动核心、30 项脱离、表面环境、越界相机、四项音频流程和实际静音设备暂停恢复均通过。来源前后哈希一致。

生产源码保持冻结。入口设置完整序列仍按 D28 停止，Unity 运行时及可见游戏逐帧对照尚未完成。

## G-PRE-MOVE-STUCK-SOURCE-AUDIT-20261221-01 · 静态交还

[来源审计](../Out/PreMoveStuckSourceAudit-20261221-01/analysis.md)发现移动前卡住处理仍有差异。原版每 128 tick 检查，失败后按 0.05 秒间隔尝试偏移，失败命令不移动且保留速度。独立版目前在移动后执行有界脱离。复杂网格与门户过滤另需核对。仅完成静态审计，生产源码保持冻结。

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
改动尚未进入 r34。完整首版仍未签收，未关机。

## G-R35-CHECKPOINT-REGRESSION-20261221-01 · 交还

[r35 包内复核](../Out/GameplayR35CheckpointRegression-20261221-01/verified-result.json)的四个进程均退出 0，共 14 行 PASS。包内六个库与隔离副本哈希一致。检查点数字键反馈、暂停按键、HUD 计时和音频暂停均通过。

原汇总脚本混入进度文字，误报失败。[分析](../Out/GameplayR35CheckpointRegression-20261221-01/analysis.md)保留原始报告并依据已有记录修正汇总，没有重跑测试。真实键盘和 Unity 运行对照仍待验证。生产源码未改，等待集成解除冻结。
## G-WATER-WISH-COMMANDS-20261221-01 · 交还

原版 GokzKzTimerMovement.WaterMove 与 GetWaterWishValues 先按蹲倍率裁剪 450 HU/s 的输入命令，再限制命令长度并构建三维期望方向。慢走在水平速度低于最大速度乘 0.52 加 25 HU/s 时生效。独立版此前直接用最大速度缩放输入，且水中未处理慢走阈值。已修正。

[定向证据](../Out/WaterWishCommands-20261221-01/result.json)记录第 1 tick 的盒体与 Jolt 验证。0.1 前进输入的修正前速度为 1.5625 HU/s，按原版裁剪计算为 2.8125 HU/s。全幅、慢走、蹲、较高初速案例通过，水中蹲跳、43 项运动和检查点菜单回归通过。Release 构建通过。真实 Unity 同输入对照仍待验证。
改动尚未进入 r35。完整首版未签收，未关机。

## G-WATER-WISH-COMMANDS-20261221-01 · 来源说明

原版文件名为 GokzKzTimerMovement.cs，实际声明的类为 SourceMovementCore。输入动作 SpeedUp 写入 sprinting。水中该标志在低水平速度时触发源码的 WalkSpeedModifier 0.52。独立版由 InputState.Sprint 对应此标志。
## G-R36-WATER-REGRESSION-20261221-01 · 交还

[r36 包内回归](../Out/GameplayR36WaterRegression-20261221-01/result.json)三组退出 0，共 47 项通过。盒体与 Jolt 的水中命令裁剪、蹲跳及运动核心通过。六个库在运行前后与隔离副本哈希一致。真实 Unity 同输入对照仍待验证。生产源码未改，等待集成解除冻结。
## G-VANILLA-STAMINA-20261221-01 · 交还

原版 SourceMovementCore 的 Vanilla 模式按每秒 60 恢复耐力，跳跃和落地分别按速度乘 0.08 与 0.05 累加，上限 80。跳速乘以 1 减耐力除以 100，最大移动速度使用该倍率的平方。两种 KZ 模式的代价为零。独立版已接入对应状态和模式重置。

[定向证据](../Out/VanillaStamina-20261221-01/result.json)保留修正前失败及落地测试夹具调整记录。128 Hz 盒体与 Jolt 低顶连续跳跃中，Vanilla 首跳为 295.7434 HU/s，第二跳为 259.4098 HU/s。两种 KZ 模式均为 295.7434 HU/s。落地、恢复和地面速度倍率检查通过。运动核心、水中输入、蹲跳与移动脱离回归通过。真实 Unity 同输入对照仍待验证。
改动尚未进入 r36。完整首版未签收，未关机。

## G-FIRSTLEVEL-FILTER-MAPPING-REVIEW-20261221-01 · 交还

[静态审查](../Out/FirstLevelFilterMappingReview-20261221-01/analysis.md)确认候选会清理旧过滤表并转发显式路径设置。首关 JSON 和导出器尚无逐纹理过滤字段。已有聚合记录的 16 个绑定均为 Bilinear，烘焙清单含 6 个输出。聚合记录无法证明逐输出的实际着色器采样与 mipmap 语义。建议集成审查配套接口，现有场景保持默认值。生产源码未改，画面收益未测。

## G-PRESTRAFE-WRAPPED-YAW-20261221-01 · 交还

原版视角通过 Mathf.DeltaAngle 累加角差。独立版预加速此前使用未绕回的输入角，单命令超过 180 度时方向可能与实际视角不一致。现改用已计算的 ViewYawDeltaDegrees。

[修正前后与回归](../Out/PrestrafeWrappedYaw-20261221-01/analysis.md)记录盒体和 Jolt 的正负 270 度、整圈及后续命令。Release 构建通过，五组定向回归退出 0。真实 Unity 多次视角采样和键鼠对照仍待验证。本批已交还生产写入，请集成下次冻结纳入 Games/LUO/Movement/SourcePlayer.cs。

## G-R37-MOVEMENT-REGRESSION-20261221-01 · 交还

[r37 包内回归](../Out/GameplayR37MovementRegression-20261221-01/result.json)五组均退出 0，共 80 行 PASS。覆盖预加速角差、视角灵敏度、Vanilla 耐力、43 项运动核心、水中命令及 30 项移动脱离。六个包内库与隔离副本运行前后哈希一致。

真实键鼠及 Unity 多次视角采样对照仍待验证。生产文件未改，请集成按发布流程继续冻结或交还。

## 第一版当前签收边界 · 2026-12-21

r37 已发布，游戏运动包内回归、渲染合成检查和源码核验已有记录。实际键鼠、原 Unity 同输入时序及完整场景画面仍待验证。现有证据不足以签收第一版。

原用户范围保留。本对话无法协助武器及其组件相关工作，相关要求仍未签收。不得据此触发关机。生产源码已由集成侧解除冻结。

## G-SETTINGS-DISK-PERSISTENCE-20261221-01 · 已停止

[验证记录](../Out/SettingsDiskPersistence-20261221-01/analysis.md)保留参数拒绝与写入阶段失败。界面页未提供测试所用的按键显示动作，设置尚未应用，读取进程未运行。按 D28 停止此批，未签收磁盘恢复。生产源码未改。原版入口需要独立核对。

## G-SETTINGS-DISK-PERSISTENCE-20261221-01 · 静态更正与回滚

原版 C# 中通过 sm_options keys 操作按键显示，独立版已有对应命令。测试错误假设界面页存在该行，不能认定产品缺失。两次失败后按 D28 停止，未重跑。测试源码已恢复登记哈希，[失败测试补丁与分析](../Out/SettingsDiskPersistence-20261221-01/analysis.md)已保存。磁盘重启恢复仍未验证。

## G-AUDIO-UNAVAILABLE-FALLBACK-20261221-01 · 交还

[源码与 r37 包内检查](../Out/UnavailableAudioFallback-20261221-01/analysis.md)通过。故障注入覆盖设备初始化异常、原生库缺失、播放异常和静默返回。暂停、设置、返回、恢复与字幕更新继续工作。六个发布库哈希一致。真实设备听感与系统设备切换未验证。生产源码未改。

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

## G-COORDINATION-LINKS-20261221-01 · 交还

已核对 r50 当前签收表与演示指南链接，均可访问。r30 历史链接的正确入口已追加到[协调日志](COORDINATION.md)。[核对结果](../Out/CoordinationLinks-20261221-01/result.json)保留路径检查。生产源码未改。

## G-PRIVATE-MENU-EDIT-R50-20261221-01 · 游戏界面复核

集成侧的[私有窗口编辑结果](../Out/PrivateMenuEditR50-20261221-01/result.json)和[步骤审计](../Out/PrivateMenuEditR50-20261221-01/audit.json)通过。探针等待目录呈现与搜索焦点就绪，覆盖模拟 Unicode、选择、复制粘贴、剪切、组合字符与代理对删除及清空。

使用内存剪贴板和模拟消息。物理键盘、输入法与系统剪贴板仍待验证。生产源码未改，协调记录见[三方日志](COORDINATION.md)。

## G-SECONDARY-WHEEL-R50-20261221-01 · 登记

发现二级菜单滚轮读取底层列表位置，可能造成下拉列表滚动跳回。已登记[隔离验证](../Out/SecondaryWheelR50-20261221-01/registration.json)，涉及 ScreenPresentation 与 Secondary 两个游戏文件，生产源码保持冻结。

## G-SECONDARY-WHEEL-R50-20261221-01 · 本批停止

[隔离结果](../Out/SecondaryWheelR50-20261221-01/analysis.md)复现下拉滚动跳回及同帧滚轮增量丢失。候选构建和[按键列表](../Out/SecondaryWheelR50-20261221-01/result.json)、[记录分类](../Out/SecondaryWheelR50-20261221-01/library-result.json)探针通过。

两次补丁应用核对遇到 LF 与 CRLF 格式差异，见[停止记录](../Out/SecondaryWheelR50-20261221-01/integration-precheck.json)。按 D28 停止本批，生产源码与发布包未改。候选保留在隔离目录，供后续协调评估换行保留方式。

## G-MOUSE-LOOK-UNITS-R51-20261221-01 · 登记

已登记[视角输入单位核对](../Out/MouseLookUnitsR51-20261221-01/registration.json)。核对原项目鼠标轴配置、宿主增量和游戏视角计算，使用合成输入。生产文件保持冻结。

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

## G-MENU-KEY-MARKS-20261221-01 · 停批

[停批记录](../Out/MenuKeyMarks-20261221-01/stopped.json)保留两次注册脚本失败。原因是测试入口锚点重复与源码混合换行。按 D28 停止本批，生产文件未改。隔离候选的[固定画面对照](../Out/MenuKeyMarks-20261221-01/pixel-candidate/comparison.json)与四视口几何测试通过，尚未合入。纹理候选未采用。

## G-FIRST-LEVEL-TIMER-START-20261221-01 · 登记

原场景引用玩家预制件，startTimerOnSpawn 为 0、runState 为 0。独立版加载时无条件启动计时。已登记[文件清单和回滚点](../Out/FirstLevelTimerStart-20261221-01/registration.json)，拟修正第一关初始状态。

## G-FIRST-LEVEL-TIMER-START-20261221-01 · 交还

[第一关计时修正](../Out/FirstLevelTimerStart-20261221-01/result.json)已编译通过。原版预制件起始计时关闭，第一关现保持停止直到显式开始。窗口行为待集成验证。

## G-SCENE-AMBIENT-PREFAB-AUDIT-20261221-01 · 核查完成

[序列化核查](../Out/SceneAmbientPrefabAudit-20261221-01/summary.json)未发现直接命名匹配的环境音源。预制件覆盖、非 YAML 引用与动态音源仍待核查。

## G-HUD-COMMAND-FEEDBACK-20261221-01 · 登记

原版中心面板由 CommandCompleted 更新四秒反馈。已登记[源码及回滚点](../Out/HudCommandFeedback-20261221-01/registration.json)，修正普通提示覆盖命令反馈的路径。

## G-HUD-COMMAND-FEEDBACK-20261221-01 · 交还

[源码差异](../Out/HudCommandFeedback-20261221-01/source.diff)和[编译记录](../Out/HudCommandFeedback-20261221-01/result.json)已保存。普通提示不会覆盖四秒的中心命令反馈。窗口画面仍待集成核实。

## G-KZTIMER-AIR-WISH-MODIFIER-20261221-01 · 登记

按原版 KZTimer 预加速与空中加速钩子核对返回倍率和保存倍率。已登记[来源及回滚](../Out/KzTimerAirWishModifier-20261221-01/registration.json)，修正跳起当帧的 wishspeed 除数。

## G-KZTIMER-AIR-WISH-MODIFIER-20261221-01 · 交还

[KZTimer 空中 wishspeed 除数](../Out/KzTimerAirWishModifier-20261221-01/result.json)改用保存的预加速倍率。原版 OnPlayerRunCmd 的返回值用于最大速度，AirAccelerate 钩子读取保存值。SourcePlayer.Step 在跳起当帧可能遇到两者不同。单位为 HU/s 和无量纲倍率，128 Hz。Release 编译通过。逐 tick 速度采样和场景碰撞影响仍待验证。

## G-RUN-END-LIFECYCLE-20261221-01 · 登记

原版跑图终点只发出跑图完成事件。已登记[来源和回滚点](../Out/RunEndLifecycle-20261221-01/registration.json)，修正独立版将跑图终点当成关卡完成的问题。

## G-RUN-END-LIFECYCLE-20261221-01 · 交还

[源码差异和编译记录](../Out/RunEndLifecycle-20261221-01/result.json)已保存。跑图终点不再触发关卡完成和进度写入，仍处理成绩与跑图结束事件。原版对应 GokzRuntime.HandleZone / FinishRun 和 GokzLocalRecords.OnRunFinished。目标步长 7.8125 毫秒，未改变计时采样。当前关卡未发现 run-end 角色，运行时效果待验证。

## G-RUN-END-LIFECYCLE-20261221-01 · 撤回

原项目 LuoGameServices.HandleGokzRunFinished 会调用 CompleteCurrentLevel，见原项目 GameFramework/LuoGameServices.cs:841。原修正遗漏这一层，现恢复原有分支。候选编译结果不代表生产变更。

## G-LEVEL-COMPLETION-RUN-STATE-20261221-01 · 交还

结算时统一停止跑图并保留用时，对应原版 LuoGameServices.CompleteCurrentLevel 调用 StopRun。见[编译记录](../Out/LevelCompletionRunState-20261221-01/result.json)。Release 编译通过，实际事件顺序待验证。

## 游戏源码交接 · r55 之后

[当前源码与 r55 的哈希对比](../Out/GameplayAfterR55-20261221-01/manifest.json)列出四个待发布文件。第一关计时初始状态、命令反馈、KZTimer 空中倍率和结算停止状态已编译。运行时行为仍待验证。跑图终点候选已撤回。

## G-R56-SOURCE-HANDOFF-20261221-01 · 交还

[四个游戏文件的 r56 哈希核对](../Out/GameplayR56SourceHandoff-20261221-01/result.json)一致。运行时事件与画面仍待集成验证。

## G-FIRST-LEVEL-TIMER-SERVICE-CORRECTION-20261221-01 · 更正

原版 LuoGameServices.RegisterLevel 在成功恢复出生点后显式 StartRun。此前只核对预制件而遗漏服务层，导致第一关计时修正方向错误。[隔离候选](../Out/FirstLevelTimerServiceCorrection-20261221-01/source.diff)恢复注册时启动。当前 r56 冻结，生产待解冻合入。

## G-TEST-SCENE-TIMER-SOURCE-AUDIT-20261221-01 · 结果

[只读核查](../Out/TestSceneTimerSourceAudit-20261221-01/result.json)显示三张测试场景各引用一个玩家预制件，未发现该运行组件的计时字段覆盖或直接 GokzZone 脚本引用。预制件默认 startTimerOnSpawn 为 0。关键来源为 LuoGameServices.RegisterLevel 的显式 StartRun。嵌套与动态事件未展开。原脚本已保存。

[服务层计时候选](../Out/FirstLevelTimerServiceCorrection-20261221-01/result.json)隔离编译通过，0 警告、0 错误。冻结期间生产源码保持不变。实际场景计时待运行验证。

## G-FIRST-LEVEL-TIMER-SERVICE-CORRECTION-20261221-01 · 合入交还

[生产编译](../Out/FirstLevelTimerServiceCorrection-20261221-01/production-result.json)通过。原版服务注册关卡后显式启动计时，独立版现恢复此行为。r57 未包含此修正，运行时待验证。

## G-LEVEL-SPAWN-SAVED-LOCATION-20261221-01 · 交还

出生和恢复关卡检查点后更新保存位置。原版 LuoLevelRuntime.MovePlayer 调用 GokzRuntime.SaveCurrentLocation。[编译记录](../Out/LevelSpawnSavedLocation-20261221-01/result.json)通过，运行时存读待验证。

[位置保存定向验证](../Out/LevelSpawnSavedLocation-20261221-01/test-result.json)通过。盒体物理环境覆盖出生、检查点恢复与重置。测试源码已更新。

[Jolt 和盒体定向检查](../Out/LevelSavedLocationJolt-20261221-01/result.json)通过。Jolt 使用 r57 原生库，游戏模块来自当前源码。真实窗口存读流程仍待验收。

## G-FIRST-LEVEL-SAVED-LOCATION-RELEASE-R58-20261221-01 · 交还

[发布包探针](../Out/FirstLevelSavedLocationReleaseR58-20261221-01/result.json)通过。r58 实际模块在进入第一关和重新开始后均保存玩家位置与零速度。r57 基线在两处均无保存位置。探针使用隔离进程，发布包清单未改变。窗口中的物理输入与原 Unity 动态顺序仍未验证。

## G-LEVEL-CHECKPOINT-FALLBACK-LOCATION-20261221-01 · 交还

找不到有效关卡检查点时，回到起点并更新保存位置，与原版 RestoreStart → MovePlayer 对应。[盒体与 Jolt](../Out/LevelCheckpointFallbackLocation-20261221-01/result.json)通过。此变更尚未进入 r58。

## G-LEVEL-CHECKPOINT-FALLBACK-LOCATION-20261221-01 · 流程记录

[两次匹配失败和后续编辑记录](../Out/LevelCheckpointFallbackLocation-20261221-01/process-exception.json)显示本批超过 D28 停止阈值。已停止该任务的继续修改。测试通过的技术结果保留。

## r59 检查点回退

[r59 发布库的 Jolt 回归](../Out/LevelSavedLocationR59-20261221-01/result.json)通过。[D28 流程偏差](../Out/LevelCheckpointFallbackLocation-20261221-01/process-exception.json)仍保留。

## r60 速度裁剪对照

GOKZ 的 `gokz-momsurffix.sp` 在碰撞路径调用 `ClipVelocity`，`momsurffix/gamemovement.sp` 通过 SDK 调用该方法。Source 的 `gamemovement.cpp` 第 3506 行使用 Hammer 单位计算裁剪，`coordsize.h` 第 35 行定义距离容差 0.03125 HU。独立版原先在世界单位中计算，浮点残差会改变修正分支。已将 `SourcePlayer.ClipVelocity` 改为先转换单位，再按标量顺序计算，最后转回世界单位。

该方法由 `Slide` 的碰撞与斜面恢复路径调用，影响所有共用此方法的运动模式。每个模拟 tick 的输入和场景资源保持原状。r59 基线 12,000 个样本中有 3,261 个超过 0.001 HU/s，[r60 发布库](../Out/SourceClipParityR60-20261221-01/result.json)最大误差为 0.0000611 HU/s，全部通过。[运动回归](../Out/MovementReleaseR60-20261221-01/result.json)和[私有第一关输入](../Out/PrivateR60-first-input-20261221-01/result.json)通过。此对照只覆盖反弹系数 1 的裁剪输出，完整移动轨迹仍待验证。

## r61 台阶路径选择

Source 的 gamemovement.cpp 第 1758 行在普通路径水平距离平方更大时恢复普通路径。距离相等时保留抬升路径。SourcePlayer.TryStep 原先使用 Skin * Skin 的额外容差，导致相等及微小优势时选择不同。现已按源码选择。台阶高度保持 18 HU，向下扫掠距离仍包含 0.03125 HU。

[r60 对照](../Out/SourceStepSelectionR60-20261221-01/result.json)五组有两组不同。[r61 对照](../Out/SourceStepSelectionR61-20261221-01/result.json)五组通过，使用固定扫掠检查路径选择与速度分支。[运动回归](../Out/MovementReleaseR61-20261221-01/result.json)和[私有第一关输入](../Out/PrivateR61-first-input-20261221-01/result.json)通过。物理扫掠与复杂轨迹仍需独立证据。

## r61 第一关场景运动

[墙面](../Out/FirstLevelWallR61-20261221-01/batch.json)、[斜坡](../Out/FirstLevelSlopeR61-20261221-01/batch.json)、[跳跃](../Out/FirstLevelJumpR61-20261221-01/batch.json)和[蹲起](../Out/FirstLevelCrouchR61-20261221-01/batch.json)探针均通过。墙面 128 与 256 步脚点 x=-27.6452，斜向 48 步沿墙移动约 0.86759 单位。斜坡 64 步升高约 0.66448 单位，跳跃第 96 步落地。蹲起摄像机高度恢复。使用发布包场景与模拟输入，Unity 逐步轨迹和物理键鼠未验证。

## r62 站起碰撞体时序

Source cstrike15/cs_gamemovement.cpp 第 1156–1157 行在允许站起的首步清除 m_bDucked。gamemovement.cpp 第 908、925 行用该值选择碰撞体。GOKZ KZTimer 在刚落地且完全蹲伏时可禁止站起。独立版原先等 DuckAmount 降至 0.75 才切换碰撞体，现已在允许站起时立即切换。低顶阻挡时仍保持蹲伏。

[基线](../Out/FirstLevelCrouchReleaseBaselineR61-20261221-01/batch.json)发现首个释放 tick 不同。[候选测试](../Out/SourceDuckReleaseCandidateR61-20261221-01/result.json)与[r62 首关测试](../Out/FirstLevelCrouchR62-20261221-01/batch.json)通过。正反重力各检查低顶阻挡与离开低顶后站起。眼位动画继续，首个清晰站起 tick 的蹲伏量为 0.952942。物理输入和 Unity 逐步轨迹仍待验证。

[封包蹲起复验](../Out/FirstLevelCrouchSealedR62-20261221-01/result.json)通过。[复验说明](../Tests/FirstLevelCrouch/README.md)提供可重复的命令。

## G-PAINT-PROFILE-R63-20261221-01 · 进行中

已登记[源码与回滚快照](../Out/ScenePaintProfileR63-20261221-01/registration.json)。原 GOKZ 配置允许 1–32 HU 连续涂鸦大小，渲染时按最近调色板颜色选择材质。当前导入跳过非预设值。本批仅修改涂鸦配置、持久化和投影，完成后记录测试与差异。

## G-PAINT-PROFILE-R63-20261221-01 · 已交还

原版 GokzProfile.SetPaintSize 将大小限制在 1–32 HU。GokzPlayerFeatures 按实际大小投影，颜色选择最近的 RGBA 调色板项。独立版现保存自定义大小，预设选择会清除自定义值。导入颜色按原版调色板规则解析，配置预览显示解析后的颜色。

[基线](../Out/ScenePaintProfileR63-20261221-01/baseline-test.log)显示自定义值被跳过，另发现旧测试将已支持的字段误判为跳过。修正测试预期后，[封包复核](../Out/ScenePaintSealedR63-20261221-01/result.json)、[发布](../Out/PreviewR63Publish-20261221-01/result.json)及[源码差异](../Out/PreviewR63Publish-20261221-01/source-delta.json)通过。[界面、第一关、场景配置、玩家设置、蹲起和项目打开](../Out/PreviewR63Publish-20261221-01/regressions.json)均通过。

[静态字段审计](../Out/ScenePaintProfileR63-20261221-01/result.json)发现 36 个原版序列化字段有 4 个未映射。该审计不证明动态行为。完整首版仍未签收，关机条件未满足。

## G-PROFILE-STATE-R64-20261221-01 · 进行中

已登记[字段保存与回滚快照](../Out/SceneProfileStateR64-20261221-01/registration.json)。本批保留原版四个未映射字段的数值，运行行为继续标为未验证。

## G-PROFILE-STATE-R64-20261221-01 · 已交还

[字段审计](../Out/SceneProfileStateR64-20261221-01/coverage.json)核对原版 36 个序列化字段。此前未映射的四项现在可导入、按场景保存并恢复。界面将这四项标为仅保存，运行效果尚未验证。没有据字段名推断行为。

[基线](../Out/SceneProfileStateR64-20261221-01/baseline-test.log)发现字段缺失。[候选往返](../Out/SceneProfileStateR64-20261221-01/candidate-test.log)、[导出核对](../Out/SceneProfileStateR64-20261221-01/export-check.log)、[r64 发布](../Out/PreviewR64Publish-20261221-01/result.json)和[源码差异](../Out/PreviewR64Publish-20261221-01/source-delta.json)通过。[七组回归](../Out/PreviewR64Publish-20261221-01/regressions.json)通过。[第一关静态回读](../Out/FirstLevelRenderR64-20261221-01/result.json)与 r63 一致。

完整首版仍未签收，关机条件未满足。

## G-ABOUT-FALLBACK-PARITY-20261221-01 · 已交还

[关于页双语回退](../Out/AboutFallbackParity-20261221-01/result.json)构建与导航测试通过。正文与次级页面共用，按原版保留版本行。r64 尚未包含此变更。

## G-LAYER-MASK-UNITY-PARITY-20261222-01 · 交还

[层掩码契约](../Out/LayerMaskUnityParity-20261222-01/result.json)通过。未知层名按 Unity 参考实现跳过，实际 LUO 项目层和玩家标签已核对。共享接口变更已交给集成。

## G-LAYER-MASK-PHYSICS-20261222-01 · 已交还

[层名到原生射线过滤](../Out/LayerMaskPhysicsContract-20261222-01/result.json)通过。测试使用 r64 原生库与当前托管代码，未覆盖所有场景的动态碰撞。

## G-LAYER-MATRIX-LIVE-20261222-01 · 已交还

[运行时矩阵契约](../Out/G-LAYER-MATRIX-LIVE-20261222-01/result.json)通过。宿主在固定步进前同步项目层矩阵，原生端刷新受影响移动体的接触缓存并唤醒。测试覆盖禁用、恢复、未受影响层及场景切换。共享文件已交还集成，下一版需重新构建完整原生库。

## G-LOOK-CALIBRATION-20261222-01 · 已交还

[视角模拟契约](../Out/G-LOOK-CALIBRATION-20261222-01/result.json)通过。原版 InputManager 两轴为 0.1，玩家倍率为 1，默认设置为 0.3。宿主由项目配置换算像素，100 像素模拟默认转角为 10 度。像素与 Unity 原始轴增量等同属于标定假设，物理输入和帧时序仍待验证。

## G-LANDING-AUDIO-20261222-01 · 已交还

[落地音](../Out/G-LANDING-AUDIO-20261222-01/result.json)按原版跳跃标记与接地条件触发，原始音频字节一致。盒体和 Jolt 的三种运动模式回归通过，原生解码通过。实际听感仍待确认，下一次发布需包含新音频。
 
## G-LUO-SIDEBAR-SOURCE-20261222-01 · 备用侧栏源码核对

LUO 的 Update 每帧调用 PresentScreen。有效窗口尺寸下，BuildScreenPresentation 将 host.Enabled 设为 true。PlayerForm 在该状态下隐藏右侧 sidebar 与底部备用 HUD，并使用游戏画布。备用侧栏只在未提供画布的宿主路径显示，供其他项目使用。确认依据为 Games/LUO/LuoGameModule.cs、LuoGameModule.ScreenPresentation.cs 和 Apps/Player/PlayerForm.cs。

本次为静态核对，未采集窗口画面。请集成在下一次冻结发布的私有窗口验收中确认 LUO 菜单与游玩均无右侧备用侧栏。生产源码未改。


## G-LANDING-DEVICE-20261222-01 · 已交还

[游戏事件音频流测试](../Out/GameplayLandingDevice-20261222-01/audit.json)通过。当前托管游戏模块在盒体场景中实际跳跃并落地，调用 AudioSystem 后，当前进程流峰值为 0.158356，均方根为 0.008551。跳跃前峰值为 0.000031。构建零警告、零错误，来源哈希复核一致。

本次使用现有 r64 原生音频库。测试未验证物理听感，未改变系统音量。新测试位于 Tests/GameplayLandingDevice。下一次发布仍需使用冻结的新原生库复验。


## G-LANDING-DEVICE-R65-20261222-01 · 已交还

[复验](../Out/GameplayLandingDeviceR65-20261222-01/audit.json)通过。使用 r65 冻结候选的原生库，游戏模块在盒体场景中跳跃落地后，当前进程流峰值为 0.158386，均方根为 0.008551。跳跃前峰值为 0.000031。构建零警告、零错误，源码和发布输入核对均通过。

[源码核对日志](../Out/GameplayLandingDeviceR65-20261222-01/source-check.log)覆盖 1,898 个快照文件和 1,588 个发布输入。物理听感未验证，r65 完整游戏发布包尚未由本测试验证。


## G-UI-SMOKE-R65-20261222-01 · 已交还

[r65 界面回归](../Out/G-UI-SMOKE-R65-20261222-01/audit.json)通过。目录与画布 5 项、关于页与确认导航 1 项、音频设置 1 项均通过，构建零警告、零错误。源码与发布输入在前后均与 r65 快照一致。

测试覆盖托管画布状态、输入和盒体场景。没有打开窗口或采集 GPU 画面，原 Unity 的像素与动态一致性仍需独立对照。右侧备用栏的隐藏条件已由源码核对，实际窗口仍待冻结游戏包验证。


## G-UI-CAPTURE-R65-20261222-01 · 采集交还

[采集与对照审计](../Out/G-UI-CAPTURE-R65-20261222-01/audit.json)通过，六张 1280×720 菜单图见[隐藏窗口回读](../Out/UiMenuCaptureMatchedR65-20261222-01/images/manifest.json)。[设置页](../Out/UiMenuCaptureMatchedR65-20261222-01/images/settings.png)的记录输入与 Unity 固定参考一致，全图平均绝对 sRGB 差为 0.004278，25,473 个像素的最大通道差超过 8。[章节页](../Out/UiMenuCaptureMatchedR65-20261222-01/images/chapters.png)目录数据不同，仅比较共有页眉，平均差为 0.003577。

采集只运行菜单路径，生产源码未改。测试程序新增仅菜单模式，设置参考输入为抗锯齿关闭、多重采样 2×。画面仍有文字与按键框差异，不能签收逐像素一致。窗口边框、动态输入和其他分辨率尚未验证。采集冻结已解除，渲染侧可继续。


## G-UI-SIDEBAR-WINDOW-R65-20261222-01 · 已交还

[私有窗口复验](../Out/G-UI-SIDEBAR-WINDOW-R65-20261222-01/audit.json)通过。首页和设置页均启用游戏画布，备用侧栏及 HUD 不可见，视口宽度与窗口客户区同为 1280。合成滚轮的列表与选项滚动测试通过，窗口正常关闭。

[首次运行](../Out/SidebarWindowR65-20261222-01/result.json)在状态文件替换时遇到共享锁冲突，读取方式修正后唯一一次复验成功。生产源码与候选清单哈希核对一致。物理输入和窗口边框像素未验证。

## G-FIRST-LEVEL-WINDOW-R65-20261222-01 · 已交还

[首关窗口验收](../Out/FirstLevelWindowR65-20261222-01/audit.json)通过。r65 候选在独立桌面通过真实宿主窗口的模拟输入，从目录进入第一关，检查 KzTimer、出生位置、相机投影与朝向，前进、停止、暂停并确认重开。出生 X 为 -22.277610 m，前进采样 X 为 -21.748587 m，重开后场景代数由 2 增至 3。三张 1280×720 画面均有可见细节。

[运行记录](../Out/FirstLevelWindowR65-20261222-01/result.json)中源码前后核对、构建和首关测试均返回 0，构建零警告、零错误。截图见[出生](../Out/FirstLevelWindowR65-20261222-01/captures/first-level/spawn.png)、[移动](../Out/FirstLevelWindowR65-20261222-01/captures/first-level/moved.png)、[重开](../Out/FirstLevelWindowR65-20261222-01/captures/first-level/restart.png)。本次使用合成输入，物理键鼠及 Unity 运行时对照仍待验证。生产源码与候选包未改。

## G-PROJECT-LEVEL-READ-R65-20261222-01 · 已交还

[六个登记关卡的读取校验](../Out/ProjectLevelReadR65-20261222-01/audit.json)通过。真实运行时逐项读取并核对 ID、路径和对象数据。第一关 9 个对象，主菜单 0 个，测试关 A/B/C 分别为 9/7/7 个，独立实验场 24 个。构建、源码前后核对与候选文件校验通过。

本项只验证通用反序列化和读取规则。未加载游戏模块或执行关卡行为，目录内其他演示条目不能由此签收。

## G-SETTINGS-SLIDER-PARITY-R65-20261222-01 · 修正交还

[滑块审计](../Out/G-SETTINGS-SLIDER-PARITY-R65-20261222-01/audit.json)通过。根据原版预制件将轨道和滑块颜色改为 Paper，滑块恢复 6×17 设计单位并与轨道居中。1280×720 固定设置页的滑块区域通道绝对差之和由 62,779 降至 0，超过 8 的像素由 337 降至 0。[修正画面](../Out/G-SETTINGS-SLIDER-PARITY-R65-20261222-01/run-repaired/images/settings.png)可核对。

[源码差异](../Out/G-SETTINGS-SLIDER-PARITY-R65-20261222-01/source-delta.json)仅涉及 LuoGameModule.ScreenPresentation.cs。构建零警告、零错误，除登记文件外生产输入与 r65 快照一致。两次采集因项目路径推导错误在创建渲染器时失败，修正测试入口使用快照项目路径后通过。全页文字与其他区域仍有差异，现有 r65 包未更新。

## G-SETTINGS-SLIDER-PARITY-R65-20261222-01 · 全页补充

[固定画面对照](../Out/G-SETTINGS-SLIDER-PARITY-R65-20261222-01/full-page-comparison.json)显示设置全页平均绝对 sRGB 差从 0.004278 降至 0.004189，最大通道差超过 8 的像素从 25,473 降至 25,136。其余画面仍有文字和边框差异。章节共有页眉未变化。设置页行分隔线和页眉、页脚横线的抽样颜色与参考一致。

## G-UNITY-SCENE-COVERAGE-20261222-01 · 已交还

[只读路径统计](../Out/G-UNITY-SCENE-COVERAGE-20261222-01/result.json)显示原目录 851 个关卡条目中 848 个未填写场景路径，3 个已填写路径的文件均存在。原 Assets 下共 20 个已保存场景，17 个未被目录引用。恢复的第一关单独存在并已登记。

未引用场景可能是工具、示例或其他内容，本次未读取场景内容，不能据此认定它们是可玩关卡。目录条目数量不能作为已实现关卡数量。

## G-R66-GAME-ACCEPTANCE-20261222-01 · 已交还

[r66 游戏验收](../Out/G-R66-GAME-ACCEPTANCE-20261222-01/audit.json)通过。[首关窗口](../Out/FirstLevelWindowR66-20261222-01/result.json)使用合成输入验证目录、出生、前进、停止、暂停与重开。出生 X 为 -22.277610 m，前进采样 X 为 -21.748587 m。场景代数由 2 增至 3。

[候选菜单采集](../Out/MenuCaptureR66-20261222-01/result.json)使用包内托管程序集，滑块区域与 Unity 固定参考逐像素一致。设置全页平均绝对 sRGB 差为 0.004189，25,136 个像素的最大通道差超过 8。物理输入及 Unity 运行时动态画面未验证。六个登记关卡均通过数据读取。源码与包前后核对通过。

## G-R66-WINDOW-INPUT-20261222-01 · 已交还

[首关窗口输入](../Out/G-R66-WINDOW-INPUT-20261222-01/audit.json)通过。模拟跳跃时 y=0.972369，落地 y=0.5；鼠标消息后相机四元数 Y 从 0.707107 变为 0.972422。暂停释放捕获，恢复后重新捕获，重开恢复出生朝向。源码与包前后核对通过。物理设备未验证。


## G-RUN-END-SEMANTICS-20261222-01 · 隔离候选通过

[审计](../Out/G-RUN-END-SEMANTICS-20261222-01/audit.json)与[回归](../Out/RunEndCandidateR66-20261222-01/result.json)通过，41 项通过、0 项失败。原 r66 为 37 项通过、4 项失败。原 Unity 跑图结束只结束计时，关卡完成由独立事件处理。候选移除 run-end 对关卡完成的调用，并让完美跳跃测试先经历一次落地。生产源码仍冻结，等待现有构建核对结束后应用，并在下一集成包复验。Unity 运行时事件顺序尚未对照。


## G-RUN-END-PRODUCTION-20261222-01 · 登记，游戏侧短时修改

[登记与备份](../Out/G-RUN-END-PRODUCTION-20261222-01/registration.json)固定两个文件。集成已解除 r66 冻结，游戏侧现在应用隔离通过的修正与测试。请在本条交还后创建新快照。


## G-RUN-END-PRODUCTION-20261222-01 · 已交还源码

已将隔离通过的跑图结束修正与两处测试修正应用到 Games/LUO/LuoGameModule.cs、Tests/Gameplay/Program.cs。[修改记录](../Out/G-RUN-END-PRODUCTION-20261222-01/applied.json)列出新哈希，[原件与登记](../Out/G-RUN-END-PRODUCTION-20261222-01/registration.json)保留回滚依据。游戏侧已结束本轮生产文件修改，集成可建新快照。生产定向回归由游戏侧继续核验。

## G-SETTINGS-TEXT-ANALYSIS-20261222-01 · 渲染交接

[设置文字对照](../Out/G-SETTINGS-TEXT-ANALYSIS-20261222-01/result.json)中标题、标签、说明和页脚的最佳平移均为 0 像素。候选文字区域的水平灰度梯度低于固定参考，页脚为 24.36 对 33.17。请渲染侧评估字形覆盖与合成。该统计无法单独确定差异原因，游戏侧未改渲染代码。


## G-RUN-END-PRODUCTION-20261222-01 · 生产定向回归通过

[生产回归审计](../Out/G-RUN-END-PRODUCTION-20261222-01/audit.json)与[测试输出](../Out/RunEndProduction-20261222-02/events.log)显示 41 项通过、0 项失败。真实游戏项目构建零警告、零错误。用盒体与 Jolt 复验跑图、HUD、关卡切换和跨启动检查点。测试使用 r66 原生库与导出数据，下一集成包仍需复验。首次检查器因哈希大小写不一致在构建前停止，第二次修正比较后通过，首次结果保留。

渲染侧首关 GBuffer 的 r66 预检遇到本轮已登记的源码改动。请等集成发布新的冻结候选后再测试。


## G-RUN-END-SUBSCRIPTION-20261222-01 · 暂停使用前次语义结论

[补充登记](../Out/G-RUN-END-SUBSCRIPTION-20261222-01/registration.json)发现 Unity 的 LuoGameServices 在 RegisterLevel 中订阅 RunFinished，回调 CompleteCurrentLevel，随后 StopRun。前次只核对计时器内部，遗漏服务订阅。请勿将此前 run-end 不结算的修改作为最终行为。游戏侧正在恢复结算并修正断言，请集成暂缓采用本轮游戏源码，直至本条交还。


## G-RUN-END-SUBSCRIPTION-20261222-01 · 源码已交还

已恢复 run-end 触发关卡结算，游戏源码与本次改动前逐字节一致。原 Unity 的服务订阅 RunFinished，调用 CompleteCurrentLevel 并 StopRun。修正测试检查结算、暂停、停止及时间冻结，保留首次跳跃需先落地的测试准备。[修改哈希](../Out/G-RUN-END-SUBSCRIPTION-20261222-01/applied.json)已记录。集成可使用当前源码，游戏侧继续定向回归。前次隔离与生产测试通过的结果仅适用于当时的实现，语义结论已撤回。


## G-RUN-END-SUBSCRIPTION-20261222-01 · 复验通过

[订阅链审计](../Out/G-RUN-END-SUBSCRIPTION-20261222-01/audit.json)与[生产测试](../Out/RunEndSubscription-20261222-01/events.log)显示 41 项通过、0 项失败。跑图结束先保存记录，再按 Unity 服务订阅完成关卡、暂停并停止计时。游戏生产源码恢复至 r66 字节，测试保留正确的结算断言与首次跳跃准备。前次“不结算”的结论撤回。下一集成候选应包含此测试修正。Unity 运行时事件顺序尚无动态采集。


## G-FIRST-LEVEL-LAYERS-20261222-01 · 已登记

[登记](../Out/G-FIRST-LEVEL-LAYERS-20261222-01/registration.json)核对第一关 9 个导入碰撞体的源层与标签、项目碰撞矩阵，以及玩家移动层对实际几何的过滤。使用 r66 封存程序集与 Jolt，生产源码保持冻结。


## G-FIRST-LEVEL-LAYERS-20261222-01 · 已交还

[第一关层与标签审计](../Out/G-FIRST-LEVEL-LAYERS-20261222-01/audit.json)通过。九个对象的层与标签对应 Unity 源场景，32 行碰撞矩阵对应原项目。玩家层为 9，场景层为 0、7、8，标签均为 Untagged。r66 Jolt 的 18 次射线及 14 次盒体玩家占用检查通过，禁用对应层后不再阻挡。可复用测试见 [FirstLevelLayers](../Tests/FirstLevelLayers/README.md)。Unity 动态碰撞轨迹尚未采集。


## G-R68-MENU-RECHECK-20261222-01 · 冻结说明恢复

首次 UI 状态预检因游戏侧在 Tests/FirstLevelAudit/README.md 追加交接文字而失败。该说明属于冻结清单，已核对精确追加内容并恢复 r68 字节。[恢复记录](../Out/G-R68-MENU-CAPTURE-20261222-01/freeze-recovery.json)保留前后哈希。层测试及共享文档记录保留。游戏侧使用新输出目录重试一次。


## G-R68-GAME-RECHECK-20261222-01 · 已交还

[r68 游戏复验](../Out/G-R68-GAME-RECHECK-20261222-01/audit.json)通过。设置草稿、取消、保存和重启恢复及菜单滚动通过，跑图、检查点和关卡流程共 41 项通过。第一关 9 个碰撞体的层与标签匹配源数据，18 次射线、14 次玩家占用检查通过。固定设置页滑块逐像素一致，全页平均绝对 sRGB 差为 0.004189。物理设备和 Unity 动态轨迹未验证。

首次菜单预检因游戏侧修改冻结测试说明停止，恢复该说明的原字节后重试通过。r68 与停止的 r69 文件清单一致，后续交接只写 Workstreams。

## G-HOME-PRODUCTION-R68-20261222-01 · 已交还

[六组主菜单画面比较](../Out/G-HOME-PRODUCTION-R68-20261222-01/comparison.json)使用 r68 发布程序集与冻结渲染桥，覆盖中英文及三种窗口尺寸。全图平均绝对 sRGB 差为 0.001586–0.002257，导航区域为 0.009204–0.015055。六组全图与导航均优于此前 MenuHost 基线。截图保存在[验证目录](../Out/G-HOME-PRODUCTION-R68-20261222-01/images/)。

[来源审计](../Out/G-HOME-PRODUCTION-R68-20261222-01/audit.json)确认捕获库来自 r65，原生、着色器和渲染测试源码与 r68 相同，冻结源码核对通过。此项仅覆盖隐藏窗口、减弱动画和第二项焦点。导航、标题仍有像素差异，动态界面及物理设备未验证。生产源码无改动。

## G-PLAYER-SESSION-R68-20261222-01 · 已交还

[完整会话回归](../Out/G-PLAYER-SESSION-R68-20261222-01/audit.json)的 16 项检查通过，使用 r68 发布程序集及原第一关。目录入口、KZTimer 模式、128 Hz 会话步进、相机跟随、墙体阻挡、暂停冻结、恢复贴墙移动与重试回出生点均通过。[逐 tick 采样](../Out/G-PLAYER-SESSION-R68-20261222-01/probe.log)保留位置与速度。

墙体测试先把角色放到经过射线核对的位置，随后全部输入经 GameSession 固定更新。物理设备、自然路线及 Unity 动态轨迹仍未验证。冻结源码前后核对通过，生产源码无改动。首次审计记录写入因检查数误填而停止，核对日志后修正计数并保存。

## G-FIRST-LEVEL-ROUTE-R68-20261222-01 · 已交还

[自然路线审计](../Out/G-FIRST-LEVEL-ROUTE-R68-20261222-01/audit.json)通过。r68 游戏会话从第一关实际出生位置出发，经两个路点到墙面并沿墙移动，548 tick 内没有重置角色姿态。最大单步位移 0.040217 米，贴墙 48 tick 沿 Z 移动 0.867588 米，最终相机同步。[逐步记录](../Out/G-FIRST-LEVEL-ROUTE-R68-20261222-01/probe-02.log)和[首轮失败记录](../Out/G-FIRST-LEVEL-ROUTE-R68-20261222-01/attempt1.json)均保留。首轮仅运行 32 tick 贴墙且缺少分项采样，复验采用已有 48 tick 窗口并补充采样。

冻结源码前后核对通过。该路线使用合成输入，尚无 Unity 动态轨迹对照，不能据此签收全部玩家总装。

## G-HOME-CAPTION-ALIGN-R68-20261222-01 · 已交还

[标题位置诊断](../Out/G-HOME-CAPTION-ALIGN-R68-20261222-01/audit.json)覆盖六组画面共 48 个标题。亮色及橙色像素掩码在正负 4 像素平移搜索中，最佳整数位移均为零。实际亮色像素数量约为参考的 1.09 至 1.23 倍。该掩码可能包含背景，不能单独认定字体或着色器为原因。

渲染侧后续可优先检查文字栅格与覆盖率。现有证据不支持整体平移标题。此次仅离线分析，无生产源码改动。[逐标题数据](../Out/G-HOME-CAPTION-ALIGN-R68-20261222-01/alignment.json)保留位移和重叠指标。

## G-HOME-CLICK-TIMING-R68-20261222-01 · 来源差异已登记

[主菜单点击时序审计](../Out/G-HOME-CLICK-TIMING-R68-20261222-01/audit.json)发现 r68 宿主在 MouseDown 时调用 PointerClick，主菜单立即激活。Unity 原版主菜单项通过 OnPointerClick 激活并抑制拖动后的点击。按 Unity 指针事件语义，点击通常在同一目标释放后产生。原版运行时尚未采样。

该差异涉及宿主与游戏两侧。先由集成侧评估主菜单点击时序，游戏侧配合验证。此前目录拖动的释放契约任务已按 D28 停止，本次仅登记主菜单来源差异，不重试旧任务。冻结源码保持不变。

## G-HOME-RELEASE-CANDIDATE-R68-20261222-01 · 游戏候选交还

[游戏接线补丁](../Out/G-HOME-RELEASE-CANDIDATE-R68-20261222-01/GameScreenPresentation.patch)按集成登记的 PointerClickOnRelease 与 PointerTarget 接口接入。仅主菜单启用，其他页面清空扩展字段并保留原点击回调。[隔离审计](../Out/G-HOME-RELEASE-CANDIDATE-R68-20261222-01/candidate-audit.json)通过 28 项完整游戏会话检查，覆盖三种尺寸的命中、禁用项与切换目录后的清理。

候选使用与登记签名一致的隔离契约副本。请集成侧使用实际宿主契约编译并验证按下、拖动、失焦与释放。此前 BeginClick/EndClick 独立候选已被集成方案取代，请勿合入。生产游戏源码与 r68 快照保持原样。

## G-HOME-POINTER-LIFECYCLE-R68-20261222-01 · 需集成复核

[候选生命周期探针](../Out/G-HOME-POINTER-LIFECYCLE-R68-20261222-01/audit.json)在合成事件中发现两条待处理路径。按住后触发 MouseCaptureChanged 再释放，候选仍调用一次点击。按住后页面退出主菜单并再次进入，同目标释放也调用一次点击。正常释放调用一次。

宿主每帧都会 Reset，单次 Reset 不代表换页，首轮探针不足以证明页面切换问题。第二轮加入中间关闭释放点击的页面状态。实际 Windows 捕获事件顺序尚未验证。请集成侧在合并前核对捕获丢失和离开主菜单时的取消处理，保留跨正常帧点击能力。游戏补丁和宿主候选均未被本次检查修改。

## G-FIRST-LEVEL-ROUTE-R70-20261222-01 · 已交还

[r70 游戏路线回归](../Out/G-FIRST-LEVEL-ROUTE-R70-20261222-01/audit.json)使用本轮构建的游戏程序集与宿主程序集通过。从目录进入第一关后，合成输入经两个路点抵达墙面，并沿墙滑动。548 个 128 Hz tick 无姿态重置，最大单步位移 0.040217 米，48 tick 沿墙位移 0.867588 米。[逐步记录](../Out/G-FIRST-LEVEL-ROUTE-R70-20261222-01/probe.log)与冻结源码前后核对均通过。

此项验证 r70 的第一关路线与相机跟随。物理键鼠、原 Unity 动态轨迹及完整玩家总装仍待验证。生产源码保持冻结。

## G-HOME-WINDOW-R70-20261222-01 · 停批

[首次构建](../Out/G-HOME-WINDOW-R70-20261222-01/build.log)缺少 Marshal 命名空间，修正后[第二次构建](../Out/G-HOME-WINDOW-R70-20261222-01/build-02.log)零警告零错误。[窗口日志](../Out/G-HOME-WINDOW-R70-20261222-01/window-02.log)显示探针首次读取 PlayerForm.session 时抛出 MissingFieldException。冻结源码确有该字段，探针的读取辅助函数也会对空值抛出同一异常。会话为何尚不可用仍待诊断。

按 D28 停止本批。窗口点击未完成验收，r70 的[联合逻辑测试](../Out/I-HOME-RELEASE-INTEGRATION-20261222-02/result.json)不能替代窗口消息证据。没有修改生产源码。两次结果见 [首次](../Out/G-HOME-WINDOW-R70-20261222-01/audit-attempt1.json)和[第二次](../Out/G-HOME-WINDOW-R70-20261222-01/audit-02.json)。


## G-HOME-ANIMATED-ROWS-R70-20261222-01 · 窗口检查通过

[主菜单窗口结果](../Out/G-HOME-ANIMATED-ROWS-R70-20261222-01/captures/results.json)记录九项检查，覆盖按下不跳页、异项释放、拖动返回、禁用项、跨帧按住和同项释放进入目录。测试在 1280×690 私有窗口发送消息，使用 r70 宿主源码和预览程序集。冻结源码前后核对通过。

此前超时来自测试坐标未随菜单行展开更新。[消息追踪](../Out/G-HOME-POINTER-TRACE-R70-20261222-01/captures/home-release/received.log)确认原始消息坐标正确。本轮探针读取当前行并核对命中。物理鼠标、真实桌面捕获及 Unity 动态对照仍未验证。


## G-CONFIRM-WINDOW-R71-20261222-02 · 窗口检查通过

[r71 私有窗口结果](../Out/G-CONFIRM-WINDOW-R71-20261222-02/captures/results.json)通过 13 项，覆盖确认弹窗按下、异项释放、拖动、取消与同项退出。首次探针在菜单行展开时取样，等待坐标稳定后复验通过。使用合成窗口消息，物理键鼠与 Unity 动态对照未验证。

[r71 评估](../Out/FirstVersionAssessmentR71-20261222-01/README.md)和[指南](../Out/FirstVersionDemoR71-20261222-01/README.md)已更新。完整第一版尚未签收，未关机。

## G-POINTER-WINDOW-R73-20261222-01 · 菜单窗口回归通过

[r73 私有窗口结果](../Out/G-POINTER-WINDOW-R73-20261222-01/captures/results.json)覆盖暂停、确认、设置页签和滑块。滑块由 0.147 拖至 0.851。[第一关、设置和菜单回归](../Out/I-MENU-REGRESSION-R73-20261222-01/result.json)通过。

r72 诊断发现合成 MouseMove 的 Button 为 None，捕获仍有效。r73 使用宿主按下和捕获状态派发拖动。物理键鼠与 Unity 动态对照未验证。[评估](../Out/FirstVersionAssessmentR73-20261222-01/README.md)及[指南](../Out/FirstVersionDemoR73-20261222-01/README.md)已更新。完整第一版尚未签收，未关机。

## G-SETTINGS-VISUAL-STAGE-R73-20261222-03 · 设置页视觉量化

[设置页采集](../Out/G-SETTINGS-VISUAL-STAGE-R73-20261222-03/result.json)与 r08 Unity 封存图比较。1280×720 全页平均绝对 sRGB 差为 0.00418886，25,136 个像素最大通道差超过 8。滑块指定区域逐字节一致。截图与 r68 一致，页眉、列表、预览和页脚仍有差异。

原批次的参考路径预检和原生库、着色器路径采集均有停批记录。新批次核对 Unity 原图清单、发布库、冻结渲染来源及原生依赖后完成。使用固定设置状态和编辑模式参考，其他状态与动态画面未验证。

## G-CAMERA-POSE-R73-20261222-01 · 运行时眼位

[私有窗口](../Out/G-CAMERA-POSE-R73-20261222-01/captures/results.json)在 128 Hz 的 tick 26、158、196 采样。前两次脚底 Y 为 0.5 米，实际相机与角色眼位 Y 均为 1.7192 米。移动后相机与眼位误差仍为 0。

静态参考相机 Y 为 2.0052 米，相差 0.286 米。首关保存的移动根 Y 为 0.786 米，运行时脚底为 0.5 米。站立眼高按 64 HU 换算为 1.2192 米，见原 Unity GokzKzTimerMovement 的眼位计算和引擎 SourcePlayer.EyePosition。静态参考取保存姿态，当前窗口已落地。Unity 运行时同 tick 对照仍未验证。

## G-SETTINGS-POINTER-R73-20261222-01 · 设置指针流程

[私有窗口结果](../Out/G-SETTINGS-POINTER-R73-20261222-01/captures/results.json)覆盖设置打开、质量调整、下拉展开、TAA 选择和对比预览拖动。前四项在释放时生效，拖动后分割值为 0.7996。[审计](../Out/G-SETTINGS-POINTER-R73-20261222-01/audit.json)通过，使用合成窗口消息，物理鼠标未验证。

## SDF-SCOPED-PRODUCTION-R74-20261222-01 · 二级菜单像素对齐

[发布画面对照](../Out/SDF-PUBLISHED-REGRESSION-R74-20261222-01/result.json)显示设置页平均绝对 sRGB 差由 0.004189 降至 0.001053，主菜单与 r73 图像一致。[设置指针](../Out/SDF-PUBLISHED-REGRESSION-R74-20261222-01/settings-pointer-only/results.json)和[首关流程](../Out/FIRST-LEVEL-WINDOW-R74-20261222-01/result.json)通过私有窗口合成消息。物理输入和 Unity 动态对照未验证。
