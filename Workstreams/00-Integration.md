# 集成与平台工作流

<!-- LUO-DECISIONS-20261220 -->
## 三方已确认决定

用户已保留完整原项目范围，武器功能必须有，相关受限工作保留未完成且整体不签收。用户已授权游戏对话接手本轮共享接口、宿主合并和仅限 LuoEngine 窗口的验收。请勿重复询问这两项。最新分工、文件归属与交接见 [三方协调入口](COORDINATION.md)。旧记录中的等待授权状态已被上述决定取代。

## 分工

集成工作流维护公共 C ABI、C# 引擎契约、宿主、启动器、构建、Jolt 物理、跨模块验收和总状态。渲染工作流维护 `01-Rendering.md` 与渲染实现。游戏工作流维护 `02-Gameplay.md` 与 LUO 内容。三方职责和全局验收以 `../PROJECT_PLAN.md` 为准，跨对话记录写入 `COORDINATION.md`。

## 边界与约定

- 自定义引擎和 LUO 项目位于 `D:\Unity\LuoEngine`。原 Unity 项目 `D:\Unity\LUO` 只读。
- 原生公共 ABI 位于 `Engine/Native/include/luo_api.h`。托管场景和引擎契约位于 `Engine/Managed/Luo.Engine`。
- 公共接口由集成工作流维护。其他工作流先在其 Requests 文档写明调用方、签名、生命周期及验证方法。
- 每个模块可独立构建。最终合并后运行根目录验收命令。
- 运行 LUO 不依赖 Unity。互转和 Unity 编辑器对接属于未来阶段。

## 宿主契约

- 渲染器为 `Luo.Rendering.Renderer`，使用宿主创建的 HWND、窗口尺寸和 HLSL 路径。默认着色器位于 `Out/player/Shaders/Lit.hlsl`，也可由 `LUO_SHADER_PATH` 覆盖。
- `GameContext.Rendering` 提供渲染目标和视图列表，先画离屏视图，最后画主相机。计划级 MSAA、环境遮蔽、局部光、天空贴图和图像环境光应用于本计划所有视图。
- 图像环境光默认与场景 Ambient 相加。通过 `SceneImageBasedLighting.PreserveSceneAmbient` 可明确保留或抑制场景 Ambient。
- Escape 由宿主交给 `Command(context, "pause")`。其他按键由 `InputState.Pressed` 传入固定步。
- `IPhysicsWorld.SweepBoxAll` 按命中次序返回每体最近命中。`OverlapBox` 返回每体最深重叠。
- `GameContext.Audio` 从项目根相对路径载入声音，解码依赖 Windows Media Foundation。

## 当前 ABI 状态

`luo_api.h` 已集中定义渲染、物理及扩展接口。渲染接口包括 MSAA、SSAO、局部点光与聚光、天空贴图、HDR 纹理上传和基于图像的环境光。`renderer_extensions.h` 仅包含公共头文件。现有 API 版本保持 1，布局和函数均为附加能力。

`SceneRenderPlan` 与 `RendererBridge` 已连接这些全局渲染选项。HDR 环境默认叠加场景 Ambient，游戏可以显式覆盖该行为。每关设置值仍需由游戏工作流按实际功能清单填入。

## 验证记录

2026-12-20 执行 `Build.ps1 -RunGpuTests -RequireGame -RequireRenderer`。MSVC Release、托管宿主、游戏模块构建成功。物理、Runtime、Audio、Jolt 集成游戏和渲染 GPU 回读测试通过。当前命令报告游戏测试 48 项通过，项目 `--verify` 检查了菜单和三张测试关卡，隐藏窗口宿主检查及三张关卡的实际渲染调用检查通过。渲染 GPU 测试在 RTX 4070 Ti SUPER 上运行。

完整终端输出已保存在 `Out/reports/Integration-2026-12-20.log`。该自动化结果不代替启动器可见窗口操作、游戏行为与 Unity 源逐步对照、音频设备实际输出和固定机位画面对照。

独立副本 `Out/standalone-validation-2026-12-20` 仅包含 player 输出和 `Games/LUO`。从该副本加载菜单及三个测试关卡并通过三关隐藏窗口渲染检查。结果另见副本中的 `standalone-validation.log`。运行时源码静态搜索未发现 D:\Unity\LUO 绝对路径。

## 尚未完成的集成工作

- 完成 LUO 源实现与资源清单，并核实所有项目内运行路径不指向原 Unity 目录。
- 启动可见项目窗口进行键鼠、窗口尺寸、暂停、菜单、启动关卡和退出检查。
- 为音频设备实际输出留存记录。
- 配合游戏与渲染工作流完成功能差异矩阵和完整场景验收。
- 取得三方签收后完成总验收。总体关机条件只看 `PROJECT_PLAN.md`，当前不能提前执行。 
## 2026-12-20 · 接手共享契约与宿主

用户授权本对话接手共享接口、宿主合并及仅限 LuoEngine 的窗口验收。原范围保留，暂不整体签收。正在逐项核对隔离补丁与生产文件，渲染实现仍由渲染工作流负责。合并与窗口实测结果将在此记录，阶段 F 未完成时不关机。

## 2026-12-20 12:13 · 当前生产验收状态更正

上文 48 项游戏测试和 GPU 构建记录对应较早的生产快照，不代表当前源码完整验收。共享宿主合并对话在 12:01:54 完成构建日志，在 12:02:23 完成当前游戏测试日志。该日志可见物理、Runtime、Audio 和 5 项显示相关测试通过，测试编译有 `DisplaySettingsSuite.cs(61,19)` 的 CS8602 警告，但没有完整根命令退出码或全套测试汇总。12:12:20 时 LuoPlayer 已退出，dotnet 仍存活，CPU 与日志均无变化。不要把这次未结束的进程视为成功验收。

同一时段只读运行 `python -B Tests/Rendering/CombinedParity/AuditProduction.py check`，相对隔离验收结果为 44 个匹配、5 个未合并、2 个不同。未合并项为 Test1 两个场景 JSON、`PortalViews.cs`、`UnityTestEnvironment.cs`、`export_test1.py`。不同项为 `Tests/Gameplay/DisplaySettingsSuite.cs` 和 `Tests/Gameplay/Program.cs`。目前仍需游戏工作流说明来源并完成生产合并审查，渲染工作流随后对稳定生产树复测。

## 2026-12-20 12:14 · 当前导出和路径检查

运行 `python -B Games/LUO/Tools/export_unity.py --unity-root D:\Unity\LUO --check` 返回成功。报告目录条目 1735、三个关卡；Test_A 的根层有 7 个渲染器、6 个实体盒、1 个实体胶囊和 2 个传感盒；Test_B、Test_C 各有 6 个渲染器、6 个实体盒和 1 个传感盒。该检查确认导出数据一致，不等同于完整清单和动态行为验收。

只读扫描 `Engine/Managed`、`Apps`、`Games/LUO` 下的 C#、C++、头文件及项目数据，未发现 `D:\Unity\LUO` 字面路径。包含 `Tests` 的扩展扫描命中只位于 `Tests/Rendering/UnityReference/Editor` 及其保存快照中，均为 Unity 参考采集脚本，不属于 LuoEngine 运行时或发布目录。

## 2026-12-20 12:18 · 测试程序集落后于当前源码

进程退出后核对文件时间发现，`Out/tests/SharedHost-Gameplay/Luo.Gameplay.Tests.dll` 最后写入为 12:02:23，而生产 `Tests/Gameplay/DisplaySettingsSuite.cs` 写入为 12:02:38。该测试程序集早于显示测试源码最后一次修改 15 秒。即使其五项用例曾运行通过，也不能证明当前显示测试源码已编译执行。应在宿主和 UI 修改稳定后从当前源码重建，记录完整根命令退出码、游戏测试汇总及警告。此前 48 项结果仍只作为旧快照基线。

## 2026-12-20 12:24 · Layer、Tag 与组件契约静态审计

### 原项目事实

- `D:\Unity\LUO\ProjectSettings\TagManager.asset` 定义 15 个自定义标签，分别为 `Ladder`、`Laser`、`Portal`、`Booster`、`Bouncer`、`Collider`、`reflector`、`Clicker`、`Water`、`Reflector`、`Ice`、`Item`、`Slope`、`Enemy`、`LoseWeight`。大小写不同的 `reflector` 与 `Reflector` 均保留。
- 非空层编号为 0 Default、1 TransparentFX、2 Ignore Raycast、3 PortalDoor、4 Water、5 UI、6 Gameplay、7 Item、8 Wall、9 Player、10 Stencil1、11 Stencil2、12 PortalWall、13 Invisable、14 ViewModel。保留源名称和编号，包括 `Invisable` 原拼写。
- `ProjectSettings/DynamicsManager.asset` 的 `m_LayerCollisionMatrix` 是 256 个十六进制 `f` 字符，当前配置允许所有层组合的碰撞。建模不能把其它项目常见的默认层规则当成 LUO 来源事实。
- 启用构建场景直接定义 Bootstrap、MainMenu、Test_A/B/C、Test1、MenuBackground。静态 YAML 扫描中 Test_A/B/C 的本地 GameObject 全在 Default 层。Test1 有 UI 层对象和 `MainCamera` 标签。此扫描未展开全部 Prefab 实例。
- `Player.prefab` 有 18 个本地 GameObject，层编号计数为 0 九个、14 四个、6 两个、5 两个、9 一个，标签含 Player 两个。`RidahFPS.prefab` 本地对象还含 Layer 2 和 `MainCamera`/`Player` 标签。嵌套 Prefab 与场景覆盖仍需游戏工作流判定可达状态。

### 独立引擎现状

- `Engine/Managed/Luo.Engine/Contracts.cs` 的 `SceneObject` 没有通用 Layer 或 Tag。`ColliderSpec.Layer` 仅在碰撞体配置中存在，`SceneObject.Properties` 是字符串字典，当前没有 Tag 注册表或 Tag 查询 API。
- `Games/LUO/Tools/export_unity.py` 只将 GameObject `m_Layer` 写入导出的 ColliderSpec，没有把 `m_TagString` 写入对象。导出范围为保存场景中的已支持根对象，Player Prefab 内部由游戏模块表示。
- `NativePhysicsWorld` 将数字层传给 Jolt。射线、扫掠和重叠查询可按 32 位层掩码过滤。`physics.cpp` 中 Jolt 对象层只分静态和运动对象，碰撞对过滤没有使用 Unity 层矩阵。由于来源矩阵全允许，现有简单碰撞并非已证实的行为差异，但使用 `LayerMask` 的项目脚本仍需要正确的层编号和查询过滤。
- 在 `Games/LUO` 和 `Engine/Managed` 的当前源代码中没有找到通用 Tag 查询 API 或 `CompareTag` 等调用。该阴性结果只覆盖这些独立引擎源目录，不能证明原 Unity 项目所有运行脚本未使用 Tag。

### 交接与待办

集成负责设计并测试保留 Unity 层编号、名称、Tag 注册表、标签查询及 LayerMask 语义的托管/原生契约。游戏先把原场景、Prefab、脚本中的实际 Layer/Tag 使用和调用点列入功能清单，确认哪些输入、碰撞、传送门、武器和抓取行为可达。渲染核查 UI、ViewModel、Stencil 与 PortalWall 等实际渲染用途。当前仅为静态核对，没有修改生产源码或执行构建。

## 2026-12-20 12:28 · 原 Unity Layer/Tag API 使用点扫描

对 `D:\Unity\LUO\Assets\Ridah` 下 315 个 C# 文件做只读 token 搜索，得到 54 行 Tag 相关调用候选，分布 24 个文件；LayerMask、对象层与 Physics 查询候选 69 行，分布 20 个文件。命中包括 GameFramework、RidahPlayer、RidahGameplay、RidahWeapons，也包括测试和第三方目录。该结果只证明脚本中存在候选代码，不证明它们附着于本期可达对象。需要按已启用场景、Prefab 覆盖和运行时入口过滤，特别是 `CompareTag`、LayerMask 和射线/重叠查询所在脚本。当前 LuaEngine 源码目录没有对应通用 Tag API。

## 2026-12-20 12:32 · MCP 项目与 Prefab 引用补充

LUO 项目 MCP 的只读 `project_overview` 确认 Unity 版本 6000.6.8f1，并索引 788 个 C# 文件，其中 Assets/Ridah 下各模块合计 315 个。`find_asset_references` 确认 `Player.prefab` 被启用的 `Test_A.unity`、`Test_B.unity`、`Test_C.unity` 与 `Resources/LuoGameCatalog.asset` 引用。ParticleWeapon 和 ParticleBullet 脚本由 `RidahFPS.prefab` 引用。PortalPlacement、LaserWeapon、MagnetGun 脚本由 Player Prefab 链引用。MCP 返回 Player prefab 还被非构建/恢复场景引用，需按构建设置区分。本次读到的武器脚本组件序列化 `m_Enabled` 为 1，部分对象激活状态仍需解析嵌套 Prefab 与实例覆盖。引用链提高了它们属于候选本期功能的可信度，但不是运行时输入与效果已测证据。

## 2026-12-20 12:36 · 屏幕 UI 接线代码待复测

只读检查到 `LuoGameModule.ScreenPresentation.cs` 新增生产绘制路径。`LuoGameModule.Update` 调用 `PresentScreen`，通过 `GameContext.Presentation` 取得窗口宽高、文本测量和指针/按键/文本回调，写入 `context.Rendering.Main.ScreenSprites/ScreenTexts`。`PlayerForm` 与 `RenderCheck` 在 12:34:49 同批更新中设置该 Presentation。`RendererBridge` 已把这两类画面数据传入 `RenderOptions`。因此旧黑屏探针 r01 是此前阶段的失败基线，不是该新接线的复测结果。

截至 12:36 只看到源码更新和活动的 dotnet 进程，没有发现新根验收日志或 ProductionMenuProbe 新证据。本对话没有并发构建。游戏工作流需完成当前构建并记录退出码，渲染随后重跑探针，集成最终核对真实窗口。

渲染工作流的 [通用粒子请求](Rendering-Requests.md)要求在 `SceneRenderFeatures` 添加批次列表和清理逻辑，并在 `RendererBridge.Options` 映射到 `RenderOptions.ParticleBatches`。当前 `RenderContracts.cs` 与 `RendererBridge.cs` 尚未出现该粒子映射。建议先验证正在接线的 UI，再由当前共享接口负责人处理粒子契约。真实场景粒子资源、发射和生命周期仍需按项目使用清单接线。

## 2026-12-20 12:39 · UI 接线后的生产差异审计

在 12:34:49 UI 源码批次后运行只读 `python -B Tests/Rendering/CombinedParity/AuditProduction.py check`。相对最初 51 个隔离文件，当前为 38 matches、5 unmerged、8 different。不同文件是 `Apps/Player/PlayerForm.cs`、`Apps/Player/RendererBridge.cs`、`CMakeLists.txt`、`Engine/Managed/Luo.Engine/Contracts.cs`、`Games/LUO/LuoGameModule.cs`、`Tests/Gameplay/DisplaySettingsSuite.cs`、`Tests/Gameplay/Luo.Gameplay.Tests.csproj` 和 `Tests/Gameplay/Program.cs`。新增 `Games/LUO/LuoGameModule.ScreenPresentation.cs` 不在原 51 文件预期清单中，应加入最终来源清单。差异反映新接线和后续增量，需游戏确认意图及完整重建证据，本检查不表示失败。

## 2026-12-20 · 运行时控制台动态加载核查

`Docs/CONSOLE.md` 描述的启动调用链由 `ExternalPackages/net.peeweek.console/Console/ConsoleUtility.cs` 证实。其 `RuntimeInitializeOnLoadMethod` 根据 `ENABLE_INPUT_SYSTEM` / `ENABLE_LEGACY_INPUT_MANAGER` 选择 prefab 名，`Resources.Load` 失败时尝试 `Default_` 前缀，随后实例化并设为 `DontDestroyOnLoad`。默认控制台 prefab 虽未由构建场景直接引用，仍会由这段全局启动代码动态加载。MCP `find_console_commands` 统计到 15 个主命令类，包含项目的 GOKZ 与调试命令以及包内时间、屏幕、物理、场景、截图和退出命令。原 `Docs/CONSOLE.md` 说明代码调用链，但明确没有 Play Mode 逐命令执行记录。应在游戏功能清单保留 I03，并按依赖和实际测试拆分验收；宿主文本输入、命令焦点及控制台显示仍需真实窗口验证。

## 2026-12-20 · 当前生产源码快照根验收记录

渲染工作流的 `Out/ProductionAcceptance-r02` 从当前生产树复制 1,608 个文件，没有应用补丁。集成核对其 `LuoGameModule.ScreenPresentation.cs` SHA256 为 `2AAF9BBE33FE7E3A7270B9B9BEEE2CBFEC3262044C7C8495B3F72AFA1932FAB2`，与当前生产源码一致。RunProduction.ps1 在 Build 命令返回零后继续进入 Visual 阶段，因此 `Build.ps1 -RunGpuTests -RequireGame -RequireRenderer` 退出码为 0。证据报告 244 个游戏测试全通过、GPU CTest 1/1、十项粒子 GPU 检查通过、托管渲染检查通过、场景渲染检查通过。嵌入根 Build 的 ProductionMenuProbe 对 home、chapters、home-return、settings 和 gameplay-hud 回读均无失败且检测到文字及精灵像素贡献。

额外 `RunVisual.ps1` 固定机位步骤失败，退出码 3。其 Test_A/B/C 配置检查均为 false。真实生产源码快照的一般根构建与菜单回读已通过，严格 Unity 场景视觉验收仍未通过。外层运行器在此处中止，所以独立菜单图片、音视频探针和最终来源核对尚未运行。需渲染修复或解释配置差异后重测。

### 2026-12-20 · 严格 Unity 环境配置失败定位

`RunVisual.ps1` 的严格断言要求每个 Test_A/B/C 配置九项 ambient probe、FXAA、Dithering、天空盒和 IBL。生产快照诊断确认天空盒与 IBL 已设置，但 `AmbientProbe` 数量为 0 且 `PostProcess` 为 null。`LuoGameModule.Initialize` 调用 `SceneLighting.Apply`，但当前 `UnityTestEnvironment.Apply` 仅写入 Skybox 与 ImageBasedLighting。源工程导出的 `UnityAmbientProbe.json` 和 `UnityTestEnvironment.CreateProbe()` 已存在，测试诊断模块使用过该系数资源，正常游戏场景尚未见接线。游戏需按 Unity 参考确认并接入三关环境系数、FXAA 与 dithering，渲染再检查固定机位。若参考的关卡范围或判定有误，先以源项目配置证明并修正基准。

## 2026-12-20 13:00 · 三关环境和画面批次复核

12:45 的严格配置失败属于历史生产快照。生产环境修复在 12:50:29 合并，当前 UnityTestEnvironment.cs 哈希与修复清单一致。Out/SceneVisualStage-r01 与 Out/SceneVisualRun-r01 的隔离 Game 和 HostCapture 构建成功，零警告、零错误。隐藏窗口 GameSession/RendererBridge 固定机位捕获 Test_A/B/C 共六张画面，配置检查为 True，九项环境探针、FXAA 和 dithering 均已接线。六项对照画面都在报告定义的 meanAbsSrgb 与超过像素比例阈值内。

Stage 与当前生产树中的 ScreenPresentation、RendererBridge、PlayerForm、UnityTestEnvironment 等关键产品源码哈希匹配。该目录是场景回读用的独立 staging，缺少完整 Tests/Gameplay/ScreenCapture 输入，因此不是完整生产根快照。hud-metrics-merge 中的六张主菜单、章节、设置和 HUD 画面构建成功，覆盖 12:55 产品源码。ScreenCapture 测试程序在 12:58:57 又变化，后续要验证该测试代码时须重新构建。

新的隐藏窗口结果解决环境配置项，但没有完成可见窗口、菜单逐项操作、完整玩法运行时覆盖、设备音频和根构建验收。最新完整根日志仍是 12:45 的旧快照。等游戏工作流确认源码稳定并记录根构建后，集成复核完整日志和当前源码哈希。Layer/Tag、武器与传送门的运行可达性、粒子实际生命周期、847/848 目录差异及三方签收继续保持未完成。

## 2026-12-20 13:19 · 当前菜单与 Player 定向验收

ScreenPresentation 在 13:16 又有修改，先前 13:03 的 UI 回读不覆盖它。隔离采图 [manifest](../Out/ScreenCaptureCurrent-20261220-r02/manifest.json) 记录以当前源码编译的六张 1280×720 GPU 回读，主菜单、章节、图形设置和三个关卡均成功。构建与采图退出码为 0，零警告、零错误，源码哈希在采集期间保持不变。静态截图显示暂不支持的图形设置有明确禁用状态。它们还需要后端评估和完整行为验收。

[PlayerAcceptance r03](../Out/PlayerAcceptance-20261220-r03/manifest.json) 用当前 LUO.Game 模块与未变更的 PlayerForm、RendererBridge 进行项目载入和隐藏窗口 RenderCheck。项目内四个关卡 --verify 全通过，主菜单及三个测试关卡的 RenderCheck 全通过。Player 项目单独构建缺少 LUO.Game.dll，根 Build.ps1 会把该模块复制到播放器目录。定向输出显式加入游戏模块后通过。本次不是完整根验收。

可见 Player 窗口操作受桌面自动化接口拒绝，工具返回“Computer Use was not approved to use luoplayer”。没有尝试通过另一种桌面工具绕过，窗口输入验收仍未通过。

13:14 的工作流记录显示 Game 已合并 Test1 灯光导出修复，导出四项测试通过，图形设置八项定向测试通过。Render 请求 Game 合并 PortalViews 主视口比例补丁。ScreenPresentation 当前仍有持续改动。集成等待工作流共享代码稳定后执行根目录 Build.ps1 -RunGpuTests -RequireGame -RequireRenderer，同时审查功能清单、Layer/Tag、武器可达性和无 Unity 路径发布包。

## 2026-12-20 13:24 · 当前游戏测试与视口修复复核

当前 Tests/Gameplay/Program.cs 的 13:22 修改已重新编译，Jolt 游戏测试 246/0，零警告、零错误。来源与日志在 [GameplayCurrent-r01](../Out/GameplayCurrent-20261220-r01/manifest.json)。这次是隔离托管/物理测试，未覆盖完整根目录 GPU、视觉、视频、音频和发布门。

生产 PortalViews.cs 已含 MatchMainViewportAspect=true。它、Test1 exporter 和 Test1 level 与 ProductionFixedVisual-r03 使用的 Test1LightStage-r01 三份文件逐字节相同。因此 13:10 固定视觉回归在这几个范围仍可复用。该 staging 的 ScreenPresentation 早于 13:16 菜单更新，不能用来签收当前 UI。

图形设置和 Test1 导出各自的旧 8 项与 4 项结果已由当前 246 项 suite 重新覆盖部分游戏行为，但 Test1 的 Unity 原图比较和 PortalViews 多尺寸生产复测仍以渲染工作流的专用视觉证据为准。窗口自动化被拒绝的状态未变。完整生产根 Build.ps1 仍未在本次源批次之后执行。待工作流修改稳定后再运行总验收。

## 2026-12-20 13:33 · 最新隔离复验状态

r04 的根构建在进入 GPU 测试之前因 3 项绑定/设置菜单用例失败而中止（243 passed，3 failed）。之后又有 `Games/LUO/Gameplay/PlayerControlBindings.cs` 与 `Tests/Gameplay/Program.cs` 更新，来源核验确认快照已过期。该快照独立执行的 host、Unity 严格对照、PortalHost、视频桥接和 Test1 检查均通过，ProductionMenuProbe 与隐藏 MediaClockHost 也通过。它们提供了菜单渲染、固定场景和隐藏媒体回读证据，不能替代真实窗口、音频设备和当前最新源码的根构建。

PortalHost 项目已排除归档快照源码，解决其默认通配编译造成的重复定义。总验收仍未闭环。等绑定和玩法测试源码稳定后，重新生成全新快照执行 Build.ps1、视觉、菜单、媒体、来源一致性和发布检查。

## 2026-12-20 13:43 · r05 完整隔离验收结果

RunProduction 的 r05 快照捕获 1745 个文件。Release 根构建通过，Gameplay 247/0，GPU CTest 1/1，嵌入渲染、项目入口和四个隐藏场景回读均通过。严格 RunVisual、ProductionMenuProbe、MediaClockHost 也通过。证据汇总见 `Out/ProductionAcceptance-r05/manifest.json`。

最后的 `PrepareProduction.py verify --check-current` 发现验收期间 17 个生产源码变化，文件明细见 snapshot-verify.log。生产差异审计因而未运行，r05 不能签收当前工作树。紧接着协调日志 13:40 有游戏提交的各向异性桥接合并及定向测试。请先读取该批交接，再发出冻结记录并重跑当前源码完整验收。冻结期间其他工作流只做隔离测试和文档，避免工作树变化使证据过期。

以前 r04 的 243/3 失败已由后续源快照 247/0 取代。窗口输入、实际设备音频、完整场景/Prefab 功能覆盖和独立发布路径仍未签收。

## 2026-12-20 13:46 · Layer/Tag 来源审计更正

更正 12:24 静态审计中 `LayerCollisionMatrix` 的单位。TagManager 含 15 个自定义 Tag 与非空 Layer 0–14。DynamicsManager 值含 256 个十六进制 `f`，对应 1024 个二进制 layer-pair 关系位，全部允许碰撞。

原工程 Assets C# 静态扫描命中 35 个文件、156 行，涉及 LayerMask、Tag 比较、场景层读写及层过滤。当前 LuoEngine 的 SceneObject 没有 Layer/Tag 通用字段，ColliderSpec.Layer 仍是单独数字字段，原生 Jolt PairFilter 尚未使用 Unity 碰撞矩阵。此处是仍然开放的项目功能缺口。引用和激活链需继续由游戏工作流按 Prefab、场景与动态入口分类，集成侧负责引擎契约及实际过滤实现。

## 2026-12-20 13:57 · 桥接证据与三工作流测试边界

集成桥接证据已归档到 Out/RenderScaleBridge-20261220-r01/manifest.json。阴影质量与主视图比例经 RendererBridge 设置后分别产生 109、3793 个超过 8 的 GPU 像素差异，清理恢复与计划重置通过。隔离来源 1752 文件，托管探针构建零警告零错误，RenderContracts.cs 和 RendererBridge.cs 与当时生产源哈希一致。完整当前来源核验退出码 1，因六个游戏设置/测试文件在隔离快照后变化。第一次探针加载到陈旧 CaptureNative DLL 失败，精确 stage 重建后复测通过。详见 manifest。

主菜单和 Test_A/B/C 作为共同回归夹具供三个专业流复用。游戏实现行为和关卡，渲染负责图像/材质/GPU 结果，集成负责载入/窗口/发布。共享测试通过不等于功能全完成。Layer/Tag 碰撞语义、实际可达玩法范围、设备音频、可见窗口、C++/C# 生命周期、最新源码总验收与独立包仍开放。

## 2026-12-20 14:04 · SceneParticles 编译状态校正

13:57 的并发编译提示已由后续源码状态解决。集成在 1757 文件隔离快照完成 Luo.Engine Release 编译，0 警告、0 错误；ParticleSimulation 定向回归 8/0；测试前后当前源核验退出码 0。见 Out/ParticleCompile-20261220-r02/manifest.json。此结果不覆盖根 Build.ps1、实际场景粒子/GPU 画面或发布验收。FSR1 宿主公共契约仍待合并。

## 2026-12-20 14:10 · FSR 接线读取与当前粒子契约

当前公共 RenderContracts、RendererBridge、LUO 游戏设置映射已有 FSR1 源码接线。1757 文件隔离快照的 LuoPlayer Release 构建零警告零错误，构建后来源核验退出 0。见 Out/RenderContractCompile-20261220-r01/manifest.json。关闭 FSR 公共文件临时交接。GPU 回读尚未在同一快照重跑，整体根验收未冻结。

渲染 14:08 已完成合成发射器的粒子渲染证据并提出共享 SceneRenderFeatures/RendererBridge 契约建议。当前公共文件搜索仍未看到粒子批次属性与宿主传递。集成下一步负责该共享契约与根测试接线；游戏负责真实项目粒子资产和场景发射配置。菜单与 Test_A/B/C 仍只是共用回归夹具。

## 2026-12-20 14:16 · 粒子共享接口合并与隔离根验收

已集成场景粒子批次共享契约、RendererBridge 转换与 Build.ps1 模拟测试登记。1757 文件隔离快照的 Build.ps1 -RunGpuTests -RequireGame -RequireRenderer 退出 0，Gameplay 248/0，ParticleSimulation 8/0，GPU CTest 1/1，四个游戏场景 verify 通过，ProductionMenuProbe 无失败。粒子 GPU bridge 与 ParticleHost、anisotropy GPU 测试通过。完整日志和来源变化见 Out/ParticleBridge-20261220-r01/manifest.json 与 root-build.log。

构建期间后续生产渲染源码改变六个文件，来源核验退出 1。因此不是当前树整体验收。主菜单回读通过只覆盖该探针。设备音频、可见窗口、严格视觉、完整源功能、Layer/Tag、发布包和冻结签收仍开放。渲染继续其当前原生/HLSL调整，游戏接入 LUO 的实际粒子资源，集成等源码稳定后重跑。

## 2026-12-20 14:20 · SMAA GPU 渲染门阻塞

完整隔离根 Build 最新 r06 在 RenderingReadback 失败，已用 r07 GPU CTest 复现。SMAA 差异像素 27648，超过局部范围上限 5000；中心与边缘 gamma 采样相同，edge/weights buffers 全零。当前渲染文件与失败 r07 快照一致，唯一后续来源变化是 Gameplay/Program.cs。详见 Out/SmaaReadback-20261220-r01/manifest.json。Rendering 负责修复，集成保持根构建只做快照证据，直到该测试通过再进行完整验收。r06 C++ 构建另有 luo_api.h C4335 Mac 文件格式警告。

## 2026-12-20 15:03 · Layer/Tag 契约、Jolt 碰撞矩阵与 CPU 回归

集成新增 Engine/Managed/Luo.Engine/LayerTagSettings.cs，并修改 Contracts.cs、Luo.Physics/Native.cs、NativePhysicsWorld.cs、Luo.Runtime/ProjectFile.cs、GameSession.cs、Engine/Native/include/luo_api.h、Engine/Native/src/physics.cpp、Tests/Physics/Program.cs、Tests/Runtime/Program.cs。项目配置包含 32 个层索引、名称查找、Tag 注册、Unity LayerMask 位转换及 32 行对称物理碰撞矩阵。旧 JSON 未定义 LayerTags 时保留默认 Unity 标签与全开矩阵；旧场景对象无单独 Layer 时继承 ColliderSpec.Layer 或 Default。

Jolt 原对象层已从 static/moving 两个枚举值扩展为层号×运动类别编码，碰撞矩阵只影响真实物理对。射线、扫掠、重叠继续读取刚体保存的 Unity 层号和 uint32 查询掩码。Tests/Physics/Program.cs 验证层对禁用后动态盒穿过静态地面、层对启用后正常停留，同时确认物理查询仍单独按 mask 命中。Tests/Runtime/Program.cs 验证项目层名、Tag 和场景刚体过滤。

来源快照、完整 CPU 根构建和复核见 LayerTag r01。命令退出 0，1766 个来源文件的 --check-current 退出 0，Gameplay 250/0，Physics/Runtime/Audio 通过、ParticleSimulation 8/0、LUO 主菜单与 Test_A/B/C 对应四个项目入口 verify 通过。GPU CTest、严格 RunVisual、可见窗口和设备音频未运行。

当前仍未完成实际 LUO 导入。请游戏工作流继续从 D:\Unity\LUO\ProjectSettings\TagManager.asset 导出非空层 0–14、15 项项目 Tag 加 Unity 内置 Tag，并从 DynamicsManager.asset 输出 32 行矩阵；export_unity.py 需给每个导出对象写 Layer/Tag，Prefab/嵌套引用和动态实例继续由功能清单确认。渲染负责核查 UI、ViewModel、Stencil、PortalWall 等层的实际绘制用途。新接口仅完成基础能力，真实 LUO 兼容需后续证据。

SMAA 状态已随新记录更新：14:20 r06/r07 GPU 失败是较旧批次，14:40 渲染专用 GPU/桥接证据通过，14:55 游戏合并 SMAA 契约。集成仍需重新运行当前源码完整 GPU 根验收。独立发布、真实窗口、设备声音与三方签收未完成。

## 2026-12-20 18:36 · 独立发布、窗口与音频流

已实现自包含 Windows x64 发布及哈希核验。自包含环境暴露了系统程序集重复加载问题，ModuleLoader 现将宿主与框架程序集交给默认加载上下文。发布与异目录复验通过。当前包为 r03，源快照和构建证据见 [发布记录](../Out/PublishEvidence-a280cc5a27e14520a9a0150d7474460b/summary.json)。

[窗口检查](../Out/PublishEvidence-a280cc5a27e14520a9a0150d7474460b/window.log)使用未切换为输入桌面的独立桌面，覆盖启动器路径、错误提示、游戏启动、窗口缩放和进程退出。[音频流检查](../Out/AudioDeviceCheck-20261220-r03/run.log)捕获仅当前测试进程的音频流并计算峰值与均方根。真实键鼠焦点、剪贴板及扬声器听感仍待验收。

[审计脚本](../Tools/RunReleaseAudit.ps1)对发布快照执行根 GPU 构建、来源证明、视觉、媒体和菜单测试。r03 的根构建与 Unity 六帧比较通过，旧宿主逐像素基线失败。r03c 审计在视频夹具目标缺失处中止，脚本已补建该目标。r04 发布遇到游戏代码接线期间的编译错误，等待游戏工作流交还后重新打包。

公共时域升频枚举已合并，宿主通过已有整数映射传递到渲染器。时域算法与 Unity STP 的一致性尚未建立。

## 2026-12-20 18:46 · r05 发布与恢复测试

r05 已提升至 Out/release/LuoEngine，r03 保留归档。[发布摘要](../Out/PublishEvidence-14af3f4ff1f6477492b7f861cc430e59/summary.json)关联源快照、窗口、音频与审计日志。r05 包含时域升频公共枚举和确认弹窗。运行时恢复接口与渲染精度修复在后续源码批次。

[r05b 审计](../Out/ReleaseAudit-20261220-r05b/checks.json)根构建、GPU、时域、Unity 六帧、门户、视频、菜单与媒体检查通过。旧宿主逐像素基线失败，审计期间来源变化，整体未签收。渲染对话已定位 FXAA 放大的边缘差异，正在交还精度修复。

[恢复定向测试](../Out/RuntimeRecovery-f49c821f78de4d139de1b998b254734c/run.log)覆盖未加载、初始化失败清理、回调异常和重新排队。发布脚本新增游戏编译预检与提升后失败回退。提升脚本的同路径拒绝检查通过，下一版将验证实际提升。
 
## 2026-12-20 19:57 · 第一关与画面采集

第一关的窗口路径、原场景几何和 Jolt 碰撞已分别通过检查。窗口证据见 [FirstLevelWindow r02](../Out/FirstLevelWindow-20261220-r02/results.json)，数据核对见 [FirstLevelAudit](../Tests/FirstLevelAudit/README.md)。原材质使用中性 Lit，原版外观仍待核对。

通用采集在主画面绘制完成、交换链提交之前读取 RGBA8，`GameContext.FrameCaptures` 提供请求和回调，`FrameImage.WritePng` 输出 PNG。[GPU 测试](../Tests/FrameCaptureHost/Program.cs)已覆盖画面方向、尺寸调整、PNG 解码和队列异常。渲染生产文件已交还，等待游戏交接后运行完整发布审计。

## 2026-12-20 20:03 · r07 预览

[独立预览](../Out/FirstVersionPreview-20261220-r07/README.md)已通过包哈希、项目与关卡启动检查。[运行审计](../Out/ReleaseAudit-20261220-preview-r07/checks.json)中的运行检查均通过。审计期间游戏界面源码更新，当前来源一致性检查失败。r07 保留为快照预览，尚未提升为最终版本。

## 2026-12-20 20:09 · r08 独立预览

[r08 预览](../Out/FirstVersionPreview-20261220-r08/README.md)包含较新的游戏界面与不透明 PNG 输出。窗口测试的 166 项源码输入与发布快照一致，生产采集已与同帧 GPU 回读核对。全量审计见 [r08 检查](../Out/ReleaseAudit-20261220-preview-r08/checks.json)。

## 2026-12-20 20:14 · 第一关配置

[窗口探针](../Out/WindowProfileRun-20261220-r01/manifest.json)验证第一关 HUD 默认配置在进入和重开后加载正确，全部窗口场景通过。测试使用独立桌面和合成输入，物理键鼠焦点仍待验证。

## 2026-12-20 · 快照审计模式

`RunReleaseAudit.ps1 -SnapshotOnly` 校验冻结快照的构建与运行，并在 `sourceObservations` 保留当前源码是否变化的结果。默认模式仍要求当前源码一致。[r08 快照复验](../Out/ReleaseAudit-20261220-preview-r08-snapshot/checks.json)的所有快照检查通过，当前源码一致性观察值为失败。快照复验不代表完整首版签收。

根构建、窗口、碰撞、GPU 和媒体等运行检查通过。审计期间第一关配置源码继续更新，当前来源一致性检查失败。复制到中文和空格路径后，[包校验与所有关卡启动](../Out/PublishEvidence-1b89b16986264ba0877c0838336a3132)通过。r08 尚未作为最终版本提升。

## 2026-12-20 · 切片根构建

`Build.ps1 -RunGpuTests` 已加入切片测试，发布快照包含对应程序和元数据。[定向 GPU 检查](../Out/SpriteSliceIntegration-20261220-r01/images)通过。内置背景图的独立发行权限仍待确认。

## 2026-12-20 20:42 · r10 严格审计

[r10 预览](../Out/FirstVersionPreview-20261220-r10/README.md)的[严格审计](../Out/ReleaseAudit-20261220-preview-r10/checks.json)全部通过，包含当前源码一致性、根 GPU 构建、第一关碰撞与窗口输入。复制到中文空格路径后，[包与全部关卡启动](../Out/PublishEvidence-7eab8ecf189d47c7a0f3233887efaf30)通过。完整 Player 验收未完成，r10 保留预览路径，正式目录未替换。

## 2026-12-20 · Unicode 剪贴板宿主与搜索集成

提取 Player 的 `DesktopClipboard` 实现，窗口探针同步引用。新增 [ClipboardHost](../Tests/ClipboardHost/README.md)，在独立窗口站与桌面中使用生产剪贴板代码，验证 Unicode 换行、替换、空写入和错误线程单元。通过生产 `PlayerForm` 的键盘处理与剪贴板接线，游戏目录搜索的复制、剪切、粘贴、换行过滤与失败保留也已通过。Player 和两个窗口探针均编译通过。

发布审计已加入该测试。创建命名窗口站需要相应 Windows 权限，隔离失败时测试停止，不访问用户剪贴板。物理键鼠焦点仍待验证。

2026-12-20 20:59 的 `I-CLIP-20261220-01` 批次见 [日志](../Out/ClipboardBatch-f38e488979a840b3a90033f945a60ba7/batch.json)。1,827 项来源快照与当时当前来源一致，构建及 20 项测试通过。早期两次进程内切换桌面返回 Win32 170，停止该方案，改用启动时指定独立桌面的子进程。回滚来源为 r10 快照。物理键鼠焦点仍待核验，下一步由集成在各工作流交还并冻结后执行发布审计。

## 2026-12-20 21:13 · I-FREEZE-20261220-01

来源 1,827 项，SHA-256 `277F00154CC1D9DB8886AB28B2C944FEC07A857AB25FB8EC0B8FFD0963D06111`。本轮冻结期间生产源码无改动。`Publish.ps1 -OutputDirectory Out/release/LuoEngine-preview-20261220-r11`、`Tools/RunReleaseAudit.ps1` 和异目录 `Publish.ps1 -VerifyOnly` 均退出 0。

[r11 预览指南](../Out/FirstVersionPreview-20261220-r11/README.md)、[严格审计](../Out/ReleaseAudit-20261220-preview-r11/checks.json)和[迁移证据](../Out/PublishEvidence-e5374290ff464665bd671e40b20b8d3a)已保存。39 项检查通过。冻结结束，生产文件交还各责任方。完整首版未签收，正式目录未替换。剩余限制见预览指南。

## 2026-12-20 21:19 · I-LAUNCH-20261220-02

[启动器恢复测试](../Out/LauncherBatch-f9ea846ddc8b4ecf94cb875c5cdf2126/batch.json)使用 r11 包，覆盖存在但无效的项目文件、错误提示、返回启动器和有效项目启动。构建与复验退出 0。首次测试因未持有子进程句柄读取退出码失败，见[失败日志](../Out/LauncherBatch-0cc0abd5b8c14439a7c52a1f1c5c3832/batch.json)。

本批仅修改 `Tests/WindowHost`，生产包保持 r11。测试使用独立桌面和定向消息，物理输入与焦点仍待验证。

2026-12-20 21:20 的 `I-AUDIO-20261220-01` 在 r11 包上验证 Windows 进程音频流，退出 0，峰值 0.010040，均方根 0.005287。见[批次](../Out/AudioDeviceCheck-20261220-r11/batch.json)与[运行日志](../Out/AudioDeviceCheck-20261220-r11/run.log)。实际听感仍待确认。

2026-12-20 21:28 的 `I-FOCUS-20261220-01` 在[冻结批次](../Out/FocusBatch-790fe9ddc5364c8e9e16765656466018/batch.json)通过四项失焦处理检查。首次因反射方法名错误失败，修正后复验通过。测试不切换用户桌面，物理设备焦点仍未验证。窗口探针脚本已加入该检查。

2026-12-20 21:33 的 `I-CAMERA-20261220-01` 在[第一关窗口结果](../Out/CameraBatch-02fefdb502e643c19fab9db0292f9643/window/results.json)核对 KzTimer 出生 tick 12、移动 tick 70、重试 tick 1 的相机。垂直视角 73.73979 度、近平面 0.01 米、远平面 1000 米均通过。构建、窗口和快照检查退出 0，[批次日志](../Out/CameraBatch-02fefdb502e643c19fab9db0292f9643/batch.json)包含来源哈希。

首次来源检查因 README 同步变更退出 1，修正比较范围后复验通过。生产运行时代码与 r11 原生库来源一致。物理设备焦点未验证。

## I-LANGUAGE-20261220-01 · 语言设置窗口检查

按 F4 补充设置语言草稿、取消、应用与重启恢复的窗口证据。仅改 Tests/WindowInputProbe 的状态采样、菜单测试、入口与说明。使用私有桌面及独立存档，不接触用户设置。回滚点为 D:\Unity\LuoEngine\Out\LanguageBaseline-0fbcf12463da449393e4d41a07440691，来源清单 SHA-256 8121DB71825EAD0DC6524C455E996412493269770B85A80521617554416CCBC0。计划构建探针并在冻结快照上运行语言专用窗口路径，前后核对来源。生产文件不改。


I-LANGUAGE-20261220-01 首次准备退出 1，默认捕获库路径不存在，尚未构建或运行。失败记录见 [setup-failure.log](../Out/LanguageBatch-7733ee65607142b9ba0b7d45a39bcf8d/setup-failure.log)。已定位 r11 捕获库，核对哈希后复验一次。再次失败则停止登记。


## I-LANGUAGE-20261220-01 · 两次失败后停止

[批次记录](../Out/LanguageBatch-7733ee65607142b9ba0b7d45a39bcf8d/batch.json)保留来源、构建与失败信息。首次准备因捕获库路径不存在退出 1。第二次构建退出 0，窗口检查退出 1，重开设置后仍停留在界面页，探针却等待图形页。取消草稿已观察到，应用与重启恢复未执行。来源复核也退出 1，期间第一关相机导出工具与审计数据发生变化。

按 D28 停止本任务，已将四个测试文件恢复到[备份清单](../Out/LanguageBaseline-0fbcf12463da449393e4d41a07440691/sources.json)并核对哈希。生产文件未改。日志保留在批次目录，F4 语言应用与重启仍待验证。未重新执行本任务。


## I-DEMO-GUIDE-20261220-01 · 首版预览说明

按 F8 完善 r11 用户预览说明，补充启动、菜单操作、证据边界和已知问题。仅修改预览 README，回滚备份为 D:\Unity\LuoEngine\Out\DemoGuideBaseline-63a315cb0c3a4fb188547e589a190d1e，原文件 SHA-256 B304E9E8C60B82A6E427193CCDEF4194B4F3360A1D43F6FE4ECC9AB327ECFE87。通过本地链接与哈希核对验证。正式首版仍未签收。


## I-DEMO-GUIDE-20261220-01 · 预览说明完成

[r11 用户预览说明](../Out/FirstVersionPreview-20261220-r11/README.md)现包含启动和菜单操作、按键、可见内容、验证边界、资源权限和已知差异。七个本地链接检查均通过，见[核对记录](../Out/DemoGuideEvidence-5d376e284a314daf96b9eb66b251da60/batch.json)。未改发布包及生产源码。正式首版保持未签收。


## I-CAMERA-INTEGRATION-20261220-01 · 相机交接复验

游戏侧已交还 G-CAMERA 的生产文件。仅在新冻结快照上构建窗口探针，运行第一关出生、移动、重试和相机投影检查。原生与着色器来源先和 r11 比对，随后核对当前来源。使用独立桌面，不改生产文件或窗口测试源码。回滚点为 r11 发布快照。F4 时域选项按渲染交接保持未签收。


## I-CAMERA-INTEGRATION-20261220-01 · 21:51 完成

[冻结批次](../Out/CameraIntegration-454abc15e2ce4baebe2035132cd1d501/batch.json)的快照、原生来源对比、探针构建、第一关窗口与当前来源复核均退出 0。来源清单 SHA-256 见批次记录。原生与着色器来源和 r11 相同，使用 r11 原生库及捕获库。

[第一关运行结果](../Out/CameraIntegration-454abc15e2ce4baebe2035132cd1d501/window/results.json)记录 KzTimer 出生 tick 14、移动 tick 76、松键 tick 149、重试 tick 3。各点视野 73.73979°，近平面 0.01 米，远平面 1000 米，玩家配置匹配。窗口路径使用私有桌面和合成输入，物理鼠标标定与 Unity 帧时序仍待验证。

本批包含游戏侧相机变更，未改生产源码。测试覆盖默认投影，未据此签收完整玩家功能。r11 发布包仍是旧版本。


## I-PREVIEW-20261220-r12 · 新版独立预览

根据游戏相机交接与集成窗口复验，使用 Publish.ps1 构建新的 r12 预览。发布脚本冻结源码并核对包哈希，目标目录须不存在。正式 LuoEngine 目录保持原样。生产文件在冻结期间只读，若来源漂移则按 D28 记录并停止。回滚点为 r11 包及其源码快照。此批仅验证独立打包与启动，不签收完整首版。


## I-PREVIEW-RELOCATE-20261220-01 · 独立路径与启动器

r12 发布与内置包验证已通过。使用含中文和空格的新目录复制 r12，运行 VerifyOnly 和私有桌面启动器探针，验证实际发布程序及错误恢复。构建探针使用 r12 发布源码快照，完成后复核来源。正式目录保持不动。回滚点为 r11 与 r12 发布包。


## I-PREVIEW-20261220-r12 · 发布与迁移通过

[r12 发布日志](../Out/IntegrationPreview-20261220-r12-publish.log)与[发布证据](../Out/PublishEvidence-78a46659b3e0467f87b2ab4c6beb3d09)记录构建、包校验和场景启动。来源共 1,834 项，SHA-256 `68725E2E2413008695DBD18AB716A8FA8700B87F2DEB62E06E8F93BB2F7A0941`，与相机集成批次逐项一致。包清单 SHA-256 `1DF50187E364A930751E1C3784FD0E132E9BF8C82B5299D68BB973D5A37DD480`。

[中文空格路径复验](../Out/PreviewRelocation-16bda0bed3444e7b90c96f41c5850fe2/batch.json)复制、包校验、探针构建、实际启动器窗口与当前来源复核均退出 0。独立桌面检查覆盖错误恢复、游戏启动、缩放、菜单和退出。物理键鼠未验证。

r12 作为预览交还。r11 的 39 项严格审计不代表 r12 完整签收。正式目录保持原样，F4 时域选项、完整玩家功能及其余未验证项仍开放。

## I-DEMO-GUIDE-20261220-r12 · 预览说明

为 r12 编写独立启动和已知问题说明，保留旧版指南及发布包不变。核对本地链接和清单哈希后归档。


## I-DEMO-GUIDE-20261220-r12 · 完成

[r12 用户预览说明](../Out/FirstVersionPreview-20261220-r12/README.md)及[链接与哈希核对](../Out/FirstVersionPreview-20261220-r12/verification.json)已保存。七个本地链接存在，发布包保持原样。r12 预览可启动，完整首版仍未签收。


## I-FIRSTVIEW-20261220-01 · 第一关初始朝向窗口检查

按游戏侧相机交接，调整第一关探针的前进方向并检查出生与重试朝向。仅修改 Tests/WindowInputProbe 的第一关场景探针和说明。备份 D:\Unity\LuoEngine\Out\FirstViewBaseline-aef9087c71d2428b8e89f199a99255d1，清单 SHA-256 41CFDCB2DC10C5909C479AC97CD33542025F8607A96EA30BD41340428EBE686D。待游戏侧交还生产源码后冻结构建，使用私有桌面和合成输入。验证失败按 D28 记录。


## I-FIRSTVIEW-20261220-01 · 22:06 完成

[冻结批次](../Out/FirstViewIntegration-033042e59255490d93ae56007e1fe3f8/batch.json)的快照、原生来源核对、构建、第一关窗口与当前来源复核均退出 0。来源清单 SHA-256 `D6041854EAA102AD90F4A484E53DD41734FD09032D65B3CC245ED7982569FB3D`。

[窗口结果](../Out/FirstViewIntegration-033042e59255490d93ae56007e1fe3f8/window/results.json)在出生 tick 15、移动 tick 75、重试 tick 1 验证视角前向为世界 +X，上方向为 +Y。移动时 X 从约 -4.23 米增至 -3.70 米，Z 保持约 0.49 米。视野 73.73979°，近平面 0.01 米，远平面 1000 米。测试使用私有桌面与合成输入，原 Unity 首帧与物理输入仍待验证。

只改第一关窗口探针与说明。r12 预览对应此前源码，尚未包含本次游戏侧朝向变更。完整首版继续未签收。


## 2026-12-20 22:06 · 首关窗口交接

集成已完成 G-CAMERA-POSE 的出生、前进、重试与投影窗口复验，证据见 [I-FIRSTVIEW](../Out/FirstViewIntegration-033042e59255490d93ae56007e1fe3f8/batch.json)。游戏侧可复用该结果，原 Unity 首帧与物理输入仍需各自的来源证据。r12 预览未包含朝向变更，待首版生产变更稳定后再打包。F4 时域设置接线由游戏侧继续核对，渲染侧保留现有桥接证据。


## I-PREVIEW-20261220-r13 · 更新第一关朝向

r12 未包含已通过窗口验证的初始朝向变更。使用 Publish.ps1 在新目录生成 r13 预览，保留 r11、r12 和正式目录。冻结中只读生产文件，来源漂移则停止并记录。回滚点为 r12 发布包和源码清单。


## I-PREVIEW-20261220-r13 · 发布通过

[r13 发布证据](../Out/PublishEvidence-4350b504d7e54db08cdff19259c2a844)与[日志](../Out/IntegrationPreview-20261220-r13-publish.log)记录构建、包校验和启动通过。1,834 项源码清单 SHA-256 `D6041854EAA102AD90F4A484E53DD41734FD09032D65B3CC245ED7982569FB3D`，与 I-FIRSTVIEW 窗口快照逐项一致。包清单 SHA-256 `0A3CAAD7172F37DCDD58E297C3BCE2A3BC014F62CE90BC80B59A96C6823F4511`。

## I-RELOCATE-20261220-r13 · 发布包路径复验

将 r13 复制到新的中文空格目录，执行包校验与私有桌面启动器探针，核对当前来源。保持正式目录及旧版不变。


## I-RELOCATE-20261220-r13 与预览说明完成

[异目录批次](../Out/PreviewRelocation-c7f788cdaf7b44a3a93047b074cd4963/batch.json)的复制、包校验、探针构建、实际启动器窗口及当前来源复核均退出 0。物理设备仍未验证。

[r13 用户指南](../Out/FirstVersionPreview-20261220-r13/README.md)和[链接核对](../Out/FirstVersionPreview-20261220-r13/verification.json)已保存，七个链接存在。r13 包含通过 I-FIRSTVIEW 的初始朝向变更。完整首版未签收，正式目录未替换。


## I-AUDIO-20261220-r13 · 发布包音频流复验

r13 使用新构建的原生库。通过现有进程回环探针验证该包的短测试音进入 Windows 音频流。仅运行独立探针，记录包和来源哈希，物理听感保持待验证。生产文件不改。


## I-AUDIO-20261220-r13 · 通过

[音频批次](../Out/AudioDeviceCheck-20261220-r13/batch.json)记录 r13 原生库的 Windows 进程回环结果。112,896 个样本，峰值 0.010040，均方根 0.005307。构建、运行与当前来源复核均退出 0，测试使用的原生库哈希与发布包一致。实际听感仍未确认。指南已补充该证据，八个链接核对通过。


## 2026-12-20 22:22 · F1 出生点来源冲突登记

F1 已确认的场景 Player 外层根为 (-4.23061, 0, 0.48611)。[层级审计](../Tests/Gameplay/Evidence/FirstLevelSpawnHierarchy-2026-12-20-r01/report.json)给出的嵌套运动 Transform 世界坐标为 (-22.27761, 0.786, 7.17311)。原 SurfCharacter.Awake 调用 TransformInit，后者保存 transform.position 为 _startPosition，重置分支使用该值。场景根与运动组件应分别记录，原版首帧回调顺序仍待运行验证。

按 D28 暂停出生点一致性签收。保留 F1 的场景根坐标及 r13 证据，新增嵌套映射时需说明场景根、运动位置和重试位置各自的来源与结果。不能把当前外层坐标窗口测试当作原版运行一致性证据。游戏侧继续核对，集成侧在来源交还后复验，渲染侧旧机位证据保留原标识。


## I-AUDIO-FAILURE-20261220-01 · 音频故障恢复

按 F7 新增独立故障注入探针，使用冻结的 r13 游戏源码和原生库，在菜单应用与返回时模拟音频加载或播放失败。验证菜单仍可操作、失败不反复触发、日志记录一次。仅新增 Tests/AudioFailureHost，使用隔离存档。r13 发布包与生产文件保持原样。若失败按 D28 登记停止。


## I-AUDIO-FAILURE-20261220-01 · 通过

[故障注入批次](../Out/AudioFailureBatch-a59c5223bbe846b1ab797523d3e1d6d9/batch.json)在 r13 冻结源码上验证音频加载与播放异常。两种情况下菜单设置打开、应用、返回和再次打开均成功。每种失败只尝试一次，日志记录一次。构建、运行、快照前后核对和探针源码核对均退出 0。

新增 Tests/AudioFailureHost，未改生产代码。该测试模拟设备故障，实际 Windows 音频流见 [r13 回环](../Out/AudioDeviceCheck-20261220-r13/batch.json)。发布审计尚未纳入新探针。


## I-GROUND-INTEGRATION-20261220-01 · 首关材质交接复验

游戏侧已交还基础色修复。冻结当前源码，在私有桌面运行第一关出生、前进、重试与投影检查，使用 r13 原生库并核对原生来源。渲染侧负责同机位像素对照。仅生成测试输出，不修改生产文件。回滚点为 r13 发布快照。


## I-GROUND-INTEGRATION-20261220-01 · 停止登记

[批次](../Out/GroundIntegration-dfb78efb590645449cd244f785cf9961/batch.json)的快照、原生核对和构建退出 0，窗口与当前来源检查退出 1。窗口探针仍断言外层根，采样位置 X=-22.27761、Z=7.17311，符合正在写入的嵌套移动根，见[测试日志](../Out/GroundIntegration-dfb78efb590645449cd244f785cf9961/test.log)。来源核对发现三个出生配置文件在测试期间变化，见[来源日志](../Out/GroundIntegration-dfb78efb590645449cd244f785cf9961/snapshot-final.log)。

本批不能签收，按 D28 停止。游戏侧交还出生映射后，另行核对外层场景根、移动根、首次进入与重试各自的契约。已采集的地面测试只对应冻结来源。


## I-SPAWN-INTEGRATION-20261220-01 · 窗口出生契约交接

在游戏侧 G-SPAWN-MAP 交还后，更新 Tests/WindowInputProbe/FirstLevelScenario.cs 与 README.md，分别验证场景根、嵌套移动根、首次进入和整关重载。仅改窗口探针，使用原生库来源核对后冻结构建和私有桌面回读。回滚清单 [Out/FirstSpawnProbeBaseline-f0e859d44a2949f6af27fa74d793f598](../Out/FirstSpawnProbeBaseline-f0e859d44a2949f6af27fa74d793f598/manifest.json)。渲染侧可在本批源文件写入结束后冻结来源。原版 Unity 首帧仍待核验。

I-SPAWN-INTEGRATION-20261220-01 首次批次在准备阶段停止。[记录](../Out/FirstSpawnIntegration-c892b102edba412994712197b2bea8a3/exception.log)显示本机 Python 不支持 hashlib.file_digest。快照和原生来源比较完成，构建及窗口尚未运行。修正批次脚本的哈希计算后执行一次复验。

## I-SPAWN-INTEGRATION-20261220-01 · 窗口验证通过

[批次](../Out/FirstSpawnIntegration-ca774110c9f64e3a8cbe4672b4d5356b/batch.json)的快照、原生来源核对、构建、私有桌面窗口与结束时来源核对均退出 0。源清单 SHA-256 为 400EDDB475409D0218698124402CEFB2A6F9F27D5FACD2E73DCD56F7446D90B8。首次落地 tick 30 为 (-22.27761, 0.5, 7.17311) 米，前进 tick 102 的 X=-21.39805，Z 不变。整关重载 tick 5 回到 X=-22.27761、Z=7.17311，FOV 为 73.73979 度。截图与轨迹见[窗口输出](../Out/FirstSpawnIntegration-ca774110c9f64e3a8cbe4672b4d5356b/window/first-level/)。

本批使用合成输入。原 Unity 首帧、真实设备输入与发布包仍待独立验证。首次准备阶段的 Python 兼容错误已保留，修正后仅复验一次。窗口探针源文件已交还，渲染侧可按当前来源继续。

## I-AUDIO-AUDIT-20261220-01 · 音频故障检查入库

将已通过的音频故障探针纳入快照和未来发布审计。仅修改 Tests/Rendering/CombinedParity/Prepare.py 与 Tools/RunReleaseAudit.ps1。验证只构建并运行音频故障探针，解析审计脚本，不执行全量审计。回滚清单 [备份](../Out/AudioAuditBaseline-72fa054ba204477b9df95ae35552a6b8/manifest.json)。验证期间生产源码与验证工具冻结，交还后可继续采集。

## I-AUDIO-AUDIT-20261220-01 · 音频故障探针已纳入

[批次](../Out/AudioAuditIntegration-9fe965ffea454db2b32f7718877b342c/batch.json)的脚本解析、快照、原生来源核对、构建、音频故障探针及结束来源核对均退出 0。快照包含 Tests/AudioFailureHost，发布审计脚本在构建后复制原生库并运行此探针。加载和播放失败各验证一次菜单恢复与日志。源码清单 SHA-256 为 B826D06B17A937CC9B60965CCA4ADB82CB4B77A673752705760A6947E7D4DF65。

仅运行音频故障专项和脚本解析。全量发布审计与真实设备仍有独立签收条件。已交还验证工具。

## 首版收敛与交接顺序 · 2026-12-20

现阶段先完成已登记的材质标量和 HUD 输入修正，各自记录来源、回归与交还点。游戏侧随后完成 G-SETTINGS-TEMPORAL-20261220-01。集成侧负责设置窗口与新预览包验证。渲染侧在材质交还后复采实际出生机位，保留纹理差异和来源限制。各侧将剩余首版差异列为待验证项，避免继续扩展到首版范围之外。

## I-TEMPORAL-WINDOW-20261220-01 · 设置窗口验证登记

游戏侧 Temporal 设置已交还。集成侧仅修改窗口探针 Child.cs、Program.cs、README.md，新增 TemporalSettingsScenario.cs。验证选择取消、选择应用、独立 TAA 状态及重新启动恢复。回滚清单 [备份](../Out/TemporalProbeBaseline-2ce2153065944a079418d5e915de2845/manifest.json)。完成探针写入后冻结生产来源并执行私有桌面回读。请其他工作流在冻结期间只读生产文件。

## I-TEMPORAL-WINDOW-20261220-01 · 窗口验证通过

[批次](../Out/TemporalWindowIntegration-35e5c8373a2943de9066d8ecaed605cf/batch.json)中快照、原生来源、构建、私有桌面窗口与当前来源核对均退出 0。源清单 SHA-256 为 42DC7E283269F439DC07AF2D75906011BF03B8F9BDA422C0F536FBB384E184F7。窗口选择 Temporal 后取消，保存和渲染值保持 1；应用 Temporal 与 TAA 后，保存和渲染值分别为 2 和 3，重启恢复一致。详见 [结果](../Out/TemporalWindowIntegration-35e5c8373a2943de9066d8ecaed605cf/window/results.json)。探针源文件已交还。使用合成输入，物理设备仍待验证。

## I-PREVIEW-20261220-r14 · 预览发布登记

冻结已通过窗口验证的生产来源，生成新目录 Out/release/LuoEngine-preview-20261220-r14。发布脚本核对源码、独立包与场景启动，保留现有正式目录。发布期间各侧只读生产来源。完成后核对异目录启动与退出，记录包哈希和已知差异。

I-PREVIEW-20261220-r14 发布退出 0，包清单 SHA-256 为 B0109B40A129073C6E67358CEF5EC06A9DFCCCAA041481BCD3B6F428DB6D71BB，源清单为 42DC7E283269F439DC07AF2D75906011BF03B8F9BDA422C0F536FBB384E184F7。[发布证据](../Out/PublishEvidence-282f5914883345838a73a32c931a812f)。正在复制到中文空格路径，核验包和启动器错误恢复、运行与退出。仅生成测试输出，正式目录保持原样。

I-RELOCATE-20261220-r14 首轮复制、启动器窗口和来源核对通过，包校验脚本退出 1。[批次](../Out/PreviewR14Relocation-8183f91f07d74836b47bb2054e16f10a/batch.json)与[日志](../Out/PreviewR14Relocation-8183f91f07d74836b47bb2054e16f10a/package-verify.log)显示子进程 Windows PowerShell 未加载 Get-FileHash。改用当前 PowerShell 7 执行一次包校验，复用已通过的复制与窗口证据。

## I-RELOCATE-20261220-r14 · 异目录验证通过

[复验](../Out/PreviewR14RelocationRetry-bd140c32460f48b38054344cd20d2f9c/batch.json)确认中文空格临时目录的包校验、来源核对均退出 0。首轮[窗口日志](../Out/PreviewR14Relocation-8183f91f07d74836b47bb2054e16f10a/window.log)验证启动器默认项目、缺失与无效项目恢复、游戏启动、窗口缩放、菜单操作和进程退出。窗口使用私有桌面及合成输入，PATH 仅含 Windows 系统目录。首次包校验因子进程 PowerShell 模块加载失败，已保留记录并用 PowerShell 7 复验通过。

r14 是阶段预览。正式目录未替换，首版未签收，关机条件未满足。发布冻结已交还。

I-AUDIO-20261220-r14 的[音频流检查](../Out/AudioR14Evidence-891a9675f7b74abb900b6ee68950cb4e/batch.json)通过。使用 r14 包内引擎库和原生库，Windows 进程回环采集 113,778 个样本，峰值 0.010040，均方根 0.005287。音频探针与包输入未变化，源码结束核对退出 0。扬声器实际听感仍待人工确认。

## I-FIRSTLEVEL-PACKAGE-r14 · 发布资源窗口复验登记

使用 r14 发布包内的 LUO 项目、着色器与原生库，在同源冻结快照构建窗口探针。只验证第一关目录、出生、移动和整关重载。运行前后核对发布源清单和原生库来源，不修改生产文件。

I-FIRSTLEVEL-PACKAGE-r14 的[发布资源窗口](../Out/FirstLevelR14Evidence-d13658777dab42ce9e191ca056008db8/batch.json)通过。探针使用包内项目、着色器和原生库，目录、出生、移动与重载检查退出 0，来源前后核对通过。[首版签收状态](FIRST_VERSION_STATUS.md)汇总各范围的证据与待验证项。关机条件仍未满足。

## I-FOCUS-PACKAGE-r14 · 输入失焦契约

复用 [r14 同源窗口探针](../Out/FirstLevelR14Evidence-d13658777dab42ce9e191ca056008db8/batch.json)，只运行未显示窗口的焦点契约，验证失焦释放、清空输入和重新激活。使用包内项目与原生库，记录来源与退出码。物理设备焦点仍待验证。

## I-FOCUS-PACKAGE-r14 · 冻结来源变化

[焦点契约](../Out/FocusR14Evidence-adcb6b8716984c35abec56782741f104/batch.json)四项断言通过，结束来源核对退出 1。变化涉及游戏截图与对应测试，详见[来源日志](../Out/FocusR14Evidence-adcb6b8716984c35abec56782741f104/source.log)。按 D28 结束本批。焦点结果仅对应 r14 冻结探针，不能签收当前生产源码。集成侧不重跑本批，等待游戏与渲染交还稳定来源。

## I-PREVIEW-20261220-r15 · 阶段发布登记

游戏侧已交还普通静态表面与截图源码。冻结当前来源，生成新目录 Out/release/LuoEngine-preview-20261220-r15，仅执行通用构建、包校验和场景启动。截图、语言与材质诊断的 D28 停止记录保留，相关功能不作完整签收。正式目录保持原样。发布期间生产源码只读。

I-PREVIEW-r15 发布退出 0，包清单 SHA-256 为 7E0797925392F278536516F1260329B697713D24F264BB545AD0ED2CA9EE56A0，源清单为 68C92A4EA65B3EF1BC0E9379095C71B6135563C320D75AC687D9ACB71E8CF361。[发布证据](../Out/PublishEvidence-39d6e422e7eb4ee89c6761f28ade0ee1)。[异目录验证](../Out/PreviewR15Relocation-7b5e7ec319f343139c3caa62e0b4d5fc/batch.json)通过包校验、启动器窗口和来源核对。接下来仅执行包内第一关通用窗口与音频流检查，请各侧暂时保持生产文件只读。

## I-PREVIEW-r15 · 交接完成

[发布](../Out/PublishEvidence-39d6e422e7eb4ee89c6761f28ade0ee1)、[异目录](../Out/PreviewR15Relocation-7b5e7ec319f343139c3caa62e0b4d5fc/batch.json)、[第一关窗口](../Out/FirstLevelR15Evidence-fb256348588a492daa5df0748ca452a9/batch.json)、[焦点契约](../Out/FocusR15Evidence-914d62c80e814800bbe171c4817dda1a/batch.json)和[音频流](../Out/AudioR15Evidence-6aa39dae4c364bbfb6ec93c82ddb1183/batch.json)均通过各自检查。焦点检查在发布后补记，使用同源探针的构造事件。

[最新指南](../Out/FirstVersionDemo-20261221-preview-r15/README.md)及[签收状态](FIRST_VERSION_STATUS.md)保留语言、截图和静态表面诊断的 D28 限制。r15 仅为阶段预览，正式目录未替换。涉及武器的功能无法由本工作流协助实现或核验，完整第一版不能签收。关机条件未满足，未执行关机。

r15 发布与包内验证已结束，生产源码冻结已交还。游戏侧已登记的玩家碰撞层工作可独立继续。集成侧将在交还后核对该项来源与普通移动回归。首版完整签收仍受已登记的范围与验证限制，关机条件尚未触发。

I 对 G-PLAYER-COLLISION-LAYERS 的[证据清单](../Tests/Gameplay/Evidence/PlayerCollisionLayers-2026-12-21-r01/manifest.json)执行独立哈希核对，并核对冻结来源与当前来源，均退出 0。51 项运动回归通过。r15 不含该改动，下一次发布需使用新来源。r15 固定机位比较与首关动态验证的边界保持原记录。

## I-PREVIEW-20261221-r16 · 碰撞层预览登记

游戏侧已交还玩家碰撞层，三个测试场景的层覆盖静态核对无差异。集成侧冻结 1,856 项来源，生成 Out/release/LuoEngine-preview-20261221-r16。执行通用发布与包校验、异目录启动和第一关移动检查。保留 D28 停止项和正式目录。

## I-PREVIEW-20261221-r16 · 发布与验证交接

[发布](../Out/PublishEvidence-c6a28e32b40b4d34b0fd72ddd4da74f8)、[异目录](../Out/PreviewR16Relocation-a7f818e1440247ccb6848e65b6bc82f5/batch.json)、[第一关窗口](../Out/FirstLevelR16Evidence-2cec76bbfea24a1bac91ba4acbcfd528/batch.json)、[焦点与音频](../Out/R16Supplement-9ff7fe9077dd4cab93c35bb976c6b95b/batch.json)检查通过。r16 源清单 F455530FEDDD7FA0FA31FD2AEB9333338EE78E082A8275BF593EADB8B52F64AE 与玩家碰撞层回归清单一致。包清单为 46C5941C125ACE90C820D86B60BC033D098AEBC3457D12178B5ABDCF1932E2C8。

[预览指南](../Out/FirstVersionDemo-20261221-preview-r16/README.md)和[首版状态](FIRST_VERSION_STATUS.md)已更新。r16 保留 D28 停止项和画面、物理设备等验证限制。完整第一版未签收，涉及无法协助核验的功能，关机条件未触发，未执行关机。

## I-SCENE-RECOVERY-WINDOW-20261221-01 · 场景加载恢复窗口检查

登记范围为 Tests/WindowInputProbe/Program.cs、Tests/WindowInputProbe/SceneLoadRecoveryScenario.cs 和探针 README。仅在私有桌面运行独立复制的 LUO 项目，破坏副本第一关 JSON，检查错误页、恢复文件、重试进入关卡以及返回主菜单。生产源码和发布包只读。回滚点为 Out/SceneRecoveryBaseline-6aca0785a4b549dbbb6fe92e66035114，新增场景文件可单独移除。构建前后核对冻结源码与原生库来源，记录命令、退出码和限制。
为核对错误页可读原因，探针 Child.cs 同时登记为范围内文件。原文件及哈希已加入上述回滚点。

本轮冻结时发现 `I-MENU-INPUT-ISOLATION-20261221-01` 同时修改 `Tests/WindowInputProbe/Program.cs` 并新增 `MenuInputScenario.cs`。[批次记录](../Out/SceneRecoveryEvidence-99fb090b9ef341868c05d7985e272908/batch.json)及[快照日志](../Out/SceneRecoveryEvidence-99fb090b9ef341868c05d7985e272908/snapshot.log)记录了停止原因。按 D28 本轮停止，未构建或运行。等待宿主输入批次交还后，才能重新登记来源并执行窗口检查。两项探针分支均保留。
宿主 r02 构建发现本探针缺少 LUO.Game 命名空间。已补充 using，仅修改测试文件。等待宿主交还后再冻结。

场景恢复批次来源预检停止一次。随后宿主 r02 构建发现本探针缺少命名空间并失败，修正已保留。按 D28 记录停止，场景恢复不再重跑，窗口结果仍待验证。宿主 r01 与 r02 的失败亦已登记。失败日志见[宿主 r02](../Out/HostMenuInputIsolation-20261221-r02/batch.json)。

## I-PREVIEW-20261221-r17 · 发布登记

r16 后宿主输入源码已交还，场景恢复与输入验收按 D28 停止。冻结当前源码，使用 Publish.ps1 生成新预览 Out/release/LuoEngine-preview-20261221-r17，记录到 Out/PreviewR17Publish-4e68a65107db4d0fa96e90906e5534f2。仅执行通用构建、包完整性及场景加载检查，不执行已停止的输入或场景恢复验收。正式目录保持原样。发布期间生产源码只读，完成后核对来源。


r17 通用发布退出 0，来源与包校验通过。[发布日志](../Out/PreviewR17Publish-4e68a65107db4d0fa96e90906e5534f2/publish.log)记录实际来源。登记异目录复制、包校验和启动器窗口复验到 Out/PreviewR17Relocation-264a7047510c461bbc7aeea8e86527cd，仅检查通用启动与错误路径。


[r17 异目录首轮](../Out/PreviewR17Relocation-264a7047510c461bbc7aeea8e86527cd/batch.json)的窗口与来源检查通过，包校验因调用 Windows PowerShell 时缺少 Get-FileHash 退出 1。发布包原地校验已通过。修正调用为 PowerShell 7，使用已复制目录，仅复验包校验和来源，保留首轮日志。

## I-PREVIEW-20261221-r17 · 发布与交还

[r17 发布](../Out/PublishEvidence-5c8964c84d6648299dbf646f33ad5c47/source-verify.log)通用构建与包校验通过。[异目录窗口](../Out/PreviewR17Relocation-264a7047510c461bbc7aeea8e86527cd/window.log)通过启动、错误恢复和关闭。[包校验复验](../Out/PreviewR17RelocationRetry-1a2dc540ad4c483bab771d92b3722120/batch.json)在改用 PowerShell 7 后通过，来源前后核对退出 0。

r17 源清单 SHA-256 为 5F61E209031E8D89133476C3729758A13906DF84114550A2B0EB35F9EE4AB445，包清单为 9B2A144D36D79FA027F1ADAC4813CE7CBE5C248E8ED07CECEA8AEF6CC7B9BF02。与 r16 相比，生产变更只有宿主输入文件。输入与场景恢复验收保留 D28 停止状态。见[预览指南](../Out/FirstVersionDemo-20261221-preview-r17/README.md)及[首版状态](FIRST_VERSION_STATUS.md)。正式目录保持原样，完整首版未签收，未关机。生产源码冻结已解除。

## I-PREVIEW-20261221-r18 · 发布登记

冻结游戏侧已交还的运动控制和场景动作源码，使用 Publish.ps1 生成 Out/release/LuoEngine-preview-20261221-r18，记录到 Out/PreviewR18Publish-3978e5548eae4fff912274558f3e5ba9。仅执行通用构建、包完整性与场景加载。默认抗锯齿改动尚未签收，输入与场景恢复窗口验收保持 D28 停止。正式目录保持原样。


## I-PREVIEW-20261221-r18 · 发布与交还

[r18 发布](../Out/PublishEvidence-cdc1b7cd93534569831de1d7365bd104/source-verify.log)和[异目录复验](../Out/PreviewR18Relocation-787c9e405ad84517b0799da9b65a4012/batch.json)通过通用构建、包校验、场景加载、启动器窗口及来源核对。源码清单 SHA-256 为 3226E17F0A8214F11A9830E9AD7752B6020B8E6FFD6B1A757E3E0820811CE114，包清单为 199F8734C050E4F56F8D86ADBF6950C71ECDF842C9917EF50D4F84686913953E。

场景控制动作的两个生产文件哈希与[定向盒体测试](../Tests/Gameplay/Evidence/PlayerControlActions-2026-12-21-r01/manifest.json)一致。默认抗锯齿改动已进入 r18，专用测试仍按 D28 停止。输入及场景恢复窗口检查仍未验证。r17 渲染证据只覆盖当时的发布产物。

[预览指南](../Out/FirstVersionDemo-20261221-preview-r18/README.md)和[首版状态](FIRST_VERSION_STATUS.md)已更新。生产源码冻结已解除，正式目录未替换。完整首版尚未签收，未关机。

## I-F5-R18 · 画面复核记录

[r18 固定机位](../Out/DeferredR18Scene-20261221-r01/run.json)的 B/C 旧宿主基线比较失败。[Unity 参考逐机位报告](../Out/UnityParityR18-20261221-r01/release-delta.json)中 B/C 的误差降低，A 不变。B/C 采样从 2 变为 1，其他游戏改动的独立影响尚未隔离。保留原失败阈值和日志。首关动态画面及默认设置专用验收仍未签收。

## I-PLAYER-CONTROL-NESTED-20261221-01 · 嵌套场景引用审计

在 Tests/Gameplay/PlayerControlReferences 新增只读 Unity 序列化引用审计与合成测试，输出到 Out/PlayerControlNestedAudit-fa3bee6080874571af5ceb7c38a9d1d7。以首关、Player 预制件及 Test_A/B/C 为根，跟踪嵌套预制件及变体中 PlayerAction 的序列化引用，记录未解析引用和覆盖信息。只报告静态可达性，不推断运行时行为。原 Unity 文件和生产源码只读，回滚范围为新增测试与输出。

嵌套审计首轮合成测试发现 propertyPath 行格式未计数。已修正列表前缀匹配，保留首轮日志，按 D28 使用新目录复验一次。

## I-PLAYER-CONTROL-TRACE-20261221-01 · 控制动作引用追踪

上一轮在五个根资源均发现同一嵌套资源的四个 PlayerAction 序列化组件。新增 Trace.py 和 test_trace.py，读取仅与跳跃锁、冻结有关的字段、目标覆盖和移除记录。其他动作统一记为其他。输出到 Out/PlayerControlTrace-8c47da99c339485c8cf25acce7ef9d12。原资源和生产源码只读。无法解析的覆盖、父对象启用状态和运行时创建保持待验证。


## I-PLAYER-CONTROL-TRACE-20261221-01 · 嵌套追踪结果

[嵌套审计](../Out/PlayerControlNestedAudit-r02-8c9d13127da04db9b3cfefa474828f75/batch.json)通过三项合成测试及五个根资源扫描。五个根均到达同一资源中的四个 PlayerAction 组件。首轮合成测试发现 propertyPath 列表前缀未计数，修正后通过，保留首轮日志。

[字段与覆盖追踪](../Out/PlayerControlTrace-8c47da99c339485c8cf25acce7ef9d12/batch.json)通过六项合成测试及源资源扫描。四个基础组件的动作均为其他类型，未发现直接指向这些组件或所属对象的跳跃锁、冻结、启用状态覆盖或移除。全局有七个预制件引用无法解析，每个根各有六个，且存在缺失来源字段。父对象启用、间接覆盖与运行时创建仍未确定。审计仅证明已解析范围的序列化候选关系。

生产源码及原 Unity 资源未改。复现命令为 `python -B Tests/Gameplay/PlayerControlReferences/Trace.py D:/Unity/LUO`。后续涉及控制动作的场景导出需核实未解析来源与父对象状态。

## I-PLAYER-CONTROL-RESOLVE-20261221-01 · 未解析来源分类

上一批有七个未解析的预制件来源。新增 Resolve.py 和 test_resolve.py，只按 GUID 核对 Assets、Packages 和本机包缓存中的元数据类型，不输出无关资源名称。区分导入资源、缺失来源和空引用。输出 Out/PlayerControlResolve-ac423e680edf41d39ea3a29d5947b7fa。原 Unity 项目和生产源码保持只读。


分类批次与追踪批次的数量不一致。诊断发现一处 Unity 流式映射跨行，Audit.py 的单行匹配漏掉该来源；Trace.py 仍读到了 GUID。按 D28 停止分类批次并保留原始结果，不将六项分类视为七项完整分类。记录解析修正及独立合成回归，实际资源重跑暂不执行。
解析修正范围为 Audit.py、Trace.py 和新增多行合成回归，修改前副本位于 Out/PlayerControlParserBaseline-1741c7c1abe3493b9e1905e43cc19f8c。停止原资源全量分类，仅验证解析器的独立合成案例。

## I-PREVIEW-20261221-r19 · 发布登记

游戏侧已交还首关玩家功能设置和跳跃统计命令。冻结当前生产源码，使用 Publish.ps1 生成 Out/release/LuoEngine-preview-20261221-r19，日志位于 Out/PreviewR19Publish-42ed924e95cf407cb667ee32cd92d12a。仅执行通用构建、包校验与场景加载，不重跑已停止的专项验收。r18 和正式目录保持原样。


r19 通用发布与异目录窗口复验通过。继续在发布冻结期间执行 r19 音频流专项检查，证据目录 Out/AudioR19Evidence-d900db84447f450989d231430d86da9c。复制音频探针源码并核对哈希，不修改生产文件。


## I-PLAYER-CONTROL-RESOLVE · 解析修正与限制

[分类首轮](../Out/PlayerControlResolve-ac423e680edf41d39ea3a29d5947b7fa/batch.json)只发现六个来源，和追踪的七个不一致。原因是一处跨行 m_SourcePrefab 被旧解析器漏读。六个已分类来源均为模型导入资源。修正后的 [两项合成回归](../Out/PlayerControlParserRegression-ae699a36f55446c7b52e394661b88eef/batch.json)通过。按 D28 未重跑真实资源分类，第七个来源分类与修正后的完整结果仍待验证。

## I-PREVIEW-20261221-r19 · 发布与交还

[r19 发布](../Out/PublishEvidence-ba4be4a135144bd8984b86d4ea759936/source-verify.log)、[异目录复验](../Out/PreviewR19Relocation-da92a113c26e4806afec10905196ea57/batch.json)和[音频流](../Out/AudioR19Evidence-d900db84447f450989d231430d86da9c/batch.json)通过。音频流检测到 113,778 个样本，实际听感待确认。源码与包清单 SHA-256 分别为 3787A5970A72ED27DFB2582A69681CBA1AB9379EDE3313505A8ABF1862D975CD、428139C989CAFEA0470CCFC5106F6D69BD700796B40E9A732D2A13CCCCD972E6。

r19 纳入[玩家功能设置](../Out/GameplayPlayerFeatures-20261221-r01/batch.json)和[跳跃统计命令](../Out/GameplayJumpstatsCommand-20261221-r02/test.log)，相关生产文件与定向证据哈希一致。r18 来源已在游戏侧变更，先前来源预检停止，未运行 r18 音频检查。r19 的窗口表现、动态画面及已停止的专项验收仍待验证。

[预览指南](../Out/FirstVersionDemo-20261221-preview-r19/README.md)及[首版状态](FIRST_VERSION_STATUS.md)已更新。冻结已解除，正式目录未替换。完整首版未签收，未关机。

## I-AUDIO-FAILURE-R19-20261221-01 · 故障恢复检查登记

使用 r19 发布程序集与原生库，复用 AudioFailureHost 的菜单故障场景。仅在输出目录生成探针项目和存档，核对程序集、探针源码与冻结来源。输出 Out/AudioFailureR19Evidence-9d6b53232027483c97f07b496de02c69，不改生产文件。


## I-SETTINGS-R19-20261221-01 · 登记

以冻结的 r19 发布包验证图形与音频设置草稿取消、应用和跨实例恢复。只新增 Tests/SettingsReleaseProbe 下的探针与运行脚本，不修改生产文件。探针输出和文档回滚快照位于 Out/SettingsReleaseR19-20261221-01。显示设备、语言、截图和已停止的专项测试不在本批范围内。

[I-SETTINGS-R19 首轮](../Out/SettingsReleaseR19-20261221-01/run-01/batch.json)构建及包校验通过，探针在尝试设置 SettingsUi 时失败。音频页只显示主音量、音乐和效果，探针误把内部处理项当成可见滑块。保留失败源码及日志，修正探针后仅复验可见项。

## I-SETTINGS-R19-20261221-01 · 交还

[第二轮](../Out/SettingsReleaseR19-20261221-01/run-02/batch.json)与[设置日志](../Out/SettingsReleaseR19-20261221-01/run-02/settings.log)通过。使用 r19 发布程序集，验证渲染比例、升频、阴影、抗锯齿与主音量、音乐、效果音量的草稿取消、应用、存储、重新打开和新实例读取。发布包 580 个文件前后校验通过。首轮误选不可见的界面音量控件，[失败日志](../Out/SettingsReleaseR19-20261221-01/run-01/settings.log)已保留。此探针不验证窗口操作、实际渲染或声音听感，界面音量未作为可见滑块测试。生产文件未改。

## I-PORTABILITY-R19-20261221-01 · 登记

核对 r19 包内是否包含指向原 Unity 项目的绝对路径。只读扫描发布清单中的文件，区分静态字符串与实际运行时访问。新增 Tests/PackagePortability/Scan.py，生产文件不变。来源与文档回滚快照位于 Out/PackagePortabilityR19-20261221-01。

## I-PORTABILITY-R19-20261221-01 · 交还

[r19 路径扫描](../Out/PackagePortabilityR19-20261221-01/result.json)校验 580 个发布文件，UTF-8 与 UTF-16LE 中均未发现原项目绝对路径。[14 项合成检查](../Out/PackagePortabilityR19-20261221-01/synthetic.log)验证大小写、斜杠形式与路径边界。静态扫描无法排除运行时拼接路径。另见已有[异目录窗口验证](../Out/PreviewR19Relocation-da92a113c26e4806afec10905196ea57/batch.json)，其窗口子进程使用受限 PATH。生产文件未改。

## I-PREVIEW-R20-20261221-01 · 待交还

下一份预览拟纳入已交还的玩家提示批次。游戏侧正在处理 G-SAVELOCATION-VIEW，生产文件交还前不冻结、不发布。渲染侧的 r19 验证使用冻结副本。交还后核对提示与位置保存改动来源，发布到新的 r20 目录，执行通用包校验和异目录验证。既有停止项保持原状态。

## I-PREVIEW-R20-20261221-01 · 冻结开始

游戏侧已交还玩家提示与位置保存。冻结生产源码，核对两批来源后发布新的 r20 目录。预检见[来源清单](../Out/PreviewR20Publish-20261221-01/preflight.json)。发布结束前保持生产源码只读。渲染侧现有验证使用 r19 冻结输入。

## I-PREVIEW-R20-20261221-01 · 发布完成，继续冻结

r20 通用发布退出 0。[发布日志](../Out/PreviewR20Publish-20261221-01/publish.log)与[冻结来源核对](../Out/PublishEvidence-2eb0608ec77a40e08feb4b64876392fa/source-verify.log)记录 1,869 项来源、1,572 项发布输入。[游戏来源](../Out/PreviewR20Publish-20261221-01/staged-game-sources.json)与交还批次一致。继续执行异目录验证后解除冻结。

## I-PREVIEW-R20-20261221-01 · 交还

[r20 发布](../Out/PublishEvidence-2eb0608ec77a40e08feb4b64876392fa/source-verify.log)、[异目录窗口](../Out/PreviewR20Relocation-20261221-01/window.log)和[包校验补验](../Out/PreviewR20PackageVerify-20261221-02/batch.json)通过。首轮包校验因使用不支持 Get-FileHash 的 PowerShell 环境失败，保留[原日志](../Out/PreviewR20Relocation-20261221-01/package-verify.log)。[来源差异](../Out/PreviewR20Publish-20261221-01/source-delta.json)确认八项游戏文件变化均属已交还批次，宿主与引擎源码未变。

[预览指南](../Out/FirstVersionDemo-20261221-preview-r20/README.md)已更新。源码与包清单 SHA-256 分别为 D55FC69DA7FB72679AF4929CC4FA68DE5EB7C3B25C4C8E9B77FE96ED472D56FB、1BC2D07A45F029E0DD4548AEC981C80AB2709477E09FE7414190375A1E10CD9E。冻结解除，正式目录未替换，完整首版未签收，未关机。

## I-GAMEPLAY-R20-BINARY-20261221-01 · 登记

将已交还的提示与位置保存探针编译到独立输出，引用 r20 发布程序集。来源取自冻结的 r20 快照，生产源码可继续开发。核对快照与包哈希，记录实际运行结果。证据及回滚快照位于 Out/GameplayReleaseR20-20261221-01。

I-GAMEPLAY-R20-BINARY 首轮包和快照校验通过，测试目录不在发布快照中，运行未开始。保留[失败记录](../Out/GameplayReleaseR20-20261221-01/batch.json)。第二轮使用交接清单固定哈希的测试源码，测试辅助世界仍来自冻结快照。

## I-GAMEPLAY-R20-BINARY-20261221-01 · 交还

[r20 发布程序集探针](../Out/GameplayReleaseR20-20261221-02/batch.json)全部退出 0。10 项提示断言与 4 项位置保存断言通过。使用交接清单固定哈希的探针源码、冻结快照中的盒体测试世界和 r20 发布程序集。首轮因测试目录未纳入发布快照失败，[原记录](../Out/GameplayReleaseR20-20261221-01/batch.json)保留。真实原生碰撞、可见窗口与 Unity 运行时顺序仍待核验。

## I-PLAYER-DYNAMIC-R20-20261221-01 · 登记

核对 F2 的角色与 Jolt 动态物体基本阻挡。以 r20 发布程序集及原生库运行独立的静态箱体和动态箱体对照，再移除障碍检查继续移动。只新增探针和输出脚本，不改生产文件。来源与回滚见 Out/PlayerDynamicBlockingR20-20261221-01。

## I-PLAYER-DYNAMIC-R20-20261221-01 · 交还

[r20 原生物理探针](../Out/PlayerDynamicBlockingR20-20261221-01/batch.json)构建与运行均通过。[采样日志](../Out/PlayerDynamicBlockingR20-20261221-01/test.log)中，KZTimer 在 128Hz 下对静态与动态箱体均于 tick 256 停在 z=2.195200，速度为 0。移除箱体后 tick 384 的 z=6.4234，前向速度 4.7625 单位/秒。场景无重力，动态箱体初始静止。此结果覆盖阻挡与移除后的继续移动，推动、运动障碍及真实关卡仍待验证。生产文件未改。

## I-RELEASE-DELTA-R19-R20-20261221-01 · 登记

只读比较 r19 与 r20 发布包的文件哈希，核对核心运行库是否一致。用于区分可沿用的模块证据与仍需独立验证的游戏行为。输出和文档回滚快照位于 Out/ReleaseDeltaR19R20-20261221-01。生产文件不变。

## I-RELEASE-DELTA-R19-R20-20261221-01 · 交还

[发布包比较](../Out/ReleaseDeltaR19R20-20261221-01/result.json)校验 r19 的 580 项与 r20 的 582 项。577 项相同，5 项变化。宿主、物理包装、音频、运行时、渲染托管库和着色器哈希相同。Luo.Engine.dll、LUO.Game.dll 和 LuoNative.dll 哈希不同，新增两份提示数据。原生库 [.text 等分节比较](../Out/ReleaseDeltaR19R20-20261221-01/pe-sections.json)显示 .text 相同，.rdata 与 .data 不同。具体差异成因未确认。

二进制相同可支持模块来源追溯。游戏程序集和原生库的运行行为仍以各自 r20 证据为准。生产文件未改。

## I-PAUSE-R20-20261221-01 · 登记

核对 r20 第一关的暂停、恢复及返回章节确认流程。使用发布程序集和包内第一关，记录请求与取消。仅检查游戏菜单状态，不模拟物理键鼠或已停止的窗口恢复专项。新增探针与独立输出脚本，生产文件不变。

I-PAUSE-R20 首轮菜单请求与取消通过。第二轮增加 GameSession 实际切换，核对章节目录在新模块载入后打开。首轮源码与[日志](../Out/PauseReleaseR20-20261221-01/test.log)保留。

## I-PAUSE-R20-20261221-01 · 交还

[r20 实际模块探针](../Out/PauseReleaseR20-20261221-02/batch.json)通过暂停、恢复、重开前取消、章节返回确认和实际 GameSession 切换。新模块载入后显示章节选择。首轮[菜单状态日志](../Out/PauseReleaseR20-20261221-01/test.log)保留。未模拟物理键鼠或窗口焦点，生产文件未改。

I-PAUSE-R20 第二轮已验证章节实际切换。第三轮补充验证确认重开后的新会话，前两轮源码与结果保留。

I-PAUSE-R20 第三轮[实际会话](../Out/PauseReleaseR20-20261221-03/batch.json)通过重开确认、新关卡实例载入与章节返回。

## I-FIRSTLEVEL-SESSION-R20-20261221-01 · 登记

使用 r20 发布程序集和原生库核对默认主菜单、章节选择、第一关载入及 64 个固定步移动。通过真实 GameSession 切换，输入为测试生成。只新增探针和输出脚本，不改生产文件。

## I-FIRSTLEVEL-SESSION-R20-20261221-01 · 交还

[r20 GameSession 探针](../Out/FirstLevelSessionR20-20261221-01/batch.json)通过默认主菜单、章节选择和首关加载。模拟前进输入 64 个 128Hz 固定步，摄像机位移 1.191485 单位。[日志](../Out/FirstLevelSessionR20-20261221-01/test.log)记录关卡切换与采样。此项无可见窗口，物理键鼠与画面表现仍待验证。生产文件未改。

## I-PREVIEW-R21-20261221-01 · 冻结开始

游戏侧已交还视角修正、竞速名单和 HUD 计时。平台探针只读取 r20，不改生产文件。冻结生产源码以发布 r21。[预检](../Out/PreviewR21Publish-20261221-01/preflight.json)核对当前来源，两项较早文件变化通过后续 HUD 回滚快照追溯。发布期间保持生产源码只读。

## I-PREVIEW-R21-20261221-01 · 发布完成，继续冻结

[r21 发布日志](../Out/PreviewR21Publish-20261221-01/publish.log)退出 0。[来源差异](../Out/PreviewR21Publish-20261221-01/source-delta.json)核对生产改动。继续异目录验证，完成后解除冻结。

## I-GAMEPLAY-R21-BINARY-20261221-01 · 登记

r21 发布和[异目录验证](../Out/PreviewR21Relocation-20261221-01/batch.json)通过。保持生产冻结，使用发布程序集验证已交还的视角、竞速名单和 HUD 计时探针。探针源码按交接清单固定哈希，结果写入独立目录。

## I-PREVIEW-R21-20261221-01 · 交还

[r21 发布](../Out/PublishEvidence-de170f115f584de8bae928fcf656f533/source-verify.log)、[异目录验证](../Out/PreviewR21Relocation-20261221-01/batch.json)和[发布程序集探针](../Out/GameplayReleaseR21-20261221-01/batch.json)全部退出 0。[来源差异](../Out/PreviewR21Publish-20261221-01/source-delta.json)确认 16 项游戏文件变化均属已交还批次，宿主与引擎源码未变。

[预览指南](../Out/FirstVersionDemo-20261221-preview-r21/README.md)已更新。源码与包清单 SHA-256 分别为 946338129C10AE916BBDE3EB84D695B528DDB53DE4EDA4FE4A769C030BD8B085、57F2C25FF1CC36884198A7EE806D01F388D8D3B1C1370C7703381F300ED9B7AE。冻结解除，正式目录未替换，完整首版未签收，未关机。

## I-FIRSTLEVEL-R21-SESSION-20261221-01 · 登记

对不可变 r21 发布包复用已归档的首关会话、暂停切换和动态箱体阻挡探针。探针来源按先前批次哈希核对。仅检查发布包，不读取当前生产源码，不影响游戏侧继续开发。

## I-FIRSTLEVEL-R21-SESSION-20261221-01 · 交还

[r21 会话与物理探针](../Out/FirstLevelRuntimeR21-20261221-01/batch.json)全部退出 0。默认菜单进入首关，64 个 128Hz 固定步后摄像机位移 1.191485 单位。重开和返回章节完成实际模块切换。静态与初始静止动态箱体均在 tick 256 阻挡角色，移除后继续移动。使用模拟输入，无可见窗口，动态箱体无重力。

## I-AUDIO-R21-20261221-01 · 交还

[r21 音频流验证](../Out/AudioR21Evidence-20261221-01/batch.json)全部退出 0。复用已归档的六个探针文件并核对哈希，发布包 584 个文件在前后校验一致。Windows 进程回读得到 112896 个样本，峰值 0.010040，RMS 0.005307。[回读日志](../Out/AudioR21Evidence-20261221-01/audio/run.log)与[命令](../Out/AudioR21Evidence-20261221-01/command.json)已归档。使用生成的测试音，不代表实际听感已确认。生产文件未改。

## I-AUDIO-FAILURE-R21-20261221-01 · 交还

[r21 音频失败探针](../Out/AudioFailureR21-20261221-01/batch.json)的构建、运行和发布包前后校验均退出 0。分别模拟加载失败和播放失败，菜单可打开设置、应用并返回，错误只记录一次。[运行日志](../Out/AudioFailureR21-20261221-01/audio-failure.log)已归档。故障由音频接口注入，未模拟物理设备故障。生产文件未改。

## I-PHYSICS-R21-20261221-01 · 交还

[r21 通用物理回归](../Out/PhysicsReleaseR21-20261221-01/batch.json)全部退出 0。使用包内 C++ 原生库和 C# 程序集，覆盖查询、碰撞层、形状、刚体与释放。探针源码和 584 个发布文件前后哈希一致。[物理日志](../Out/PhysicsReleaseR21-20261221-01/physics.log)保留采样值。此项不代表完整玩家行为或 Unity 逐步一致。

## I-PREVIEW-R22-20261221-01 · 生产冻结开始

集成侧准备发布 r22，纳入已交还的竞速自动结算改动。发布与来源复核期间请游戏、渲染两侧保持生产源码只读，独立测试输出可继续。若发现生产来源变化则停止本轮并登记。[登记与回滚](../Out/PreviewR22Publish-20261221-01/registration.json)。r21 和正式目录保持不变。

## I-PREVIEW-R22-20261221-01 · 交还并解除冻结

[r22 发布](../Out/PublishEvidence-9b73d528722f449e94118a1b7a0db881/source-verify.log)与[异目录验收](../Out/PreviewR22Acceptance-20261221-01/batch.json)均退出 0。[来源差异](../Out/PreviewR22Acceptance-20261221-01/source-delta.json)确认 5 个游戏文件均为已交还的竞速自动结算批次。引擎与宿主源码未变。

[窗口日志](../Out/PreviewR22Acceptance-20261221-01/window.log)通过缺失和无效项目提示、启动器恢复、菜单及退出，使用私有桌面和模拟输入。[竞速探针](../Out/PreviewR22Acceptance-20261221-01/race.log)通过自动结算开关、事件顺序与手动结束。来源与包清单 SHA-256 分别为 A552D7752B02EA0DA6ECDC9F21176C8D228E79AFCFC743CE91473EF447B3F339、32430114A9102F4D203979DF67B4D78B41821C999915F50EFA0AA1C1AA15AD26。冻结解除，正式目录保持原样，完整首版未签收。

## I-PROJECT-CONTRACTS-R22-20261221-01 · 交还

新增 [ProjectContracts 测试](../Tests/ProjectContracts/Program.cs)，对 r22 发布程序集执行 18 项检查并通过。覆盖项目缺失、损坏、版本与路径，场景对象校验、存档隔离、覆盖及失败后保留旧值。[运行记录](../Out/ProjectContractsR22-20261221-01/batch.json)和[断言日志](../Out/ProjectContractsR22-20261221-01/contracts.log)已归档。测试在独立目录创建数据，生产源码未改。未覆盖窗口提示或磁盘权限故障。

## I-PREVIEW-R23-20261221-01 · 生产冻结开始

集成侧准备发布 r23，纳入已交还的章节目录键盘导航修正。发布和来源复核期间生产源码保持只读，独立测试输出可继续。发现生产来源变化时停止本轮并登记。[登记与回滚](../Out/PreviewR23Publish-20261221-01/registration.json)。旧发布目录保持原样。

## I-PREVIEW-R23-20261221-01 · 交还并解除冻结

[r23 发布](../Out/PublishEvidence-795c73c8e6034b619dec928b165820e1/source-verify.log)和[异目录验收](../Out/PreviewR23Acceptance-20261221-01/batch.json)全部退出 0。发布输入变化仅为已交还的目录键盘分发文件。[目录探针](../Out/PreviewR23Acceptance-20261221-01/catalog.log)验证方向键切换分类、Tab 切换区域及其他区域保持焦点。窗口测试使用私有桌面和模拟输入。

源码与包清单 SHA-256 分别为 CBCADA81F9B1E08ED6C75CD446198A66F8385EEAC81348B28CB6BE0073FCAFFB、37425E231054693F773A9BEDE9F53E155815F9FEF63B3D9039D7BB7DC2EA0686。独立测试文件在冻结期间有调整，生产发布输入的前后核对通过。冻结解除，完整首版未签收。

## I-CAMERA-HISTORY-20261221-01 · 共享契约登记

在 CameraState 增加 TemporalHistoryRevision 与 RequestTemporalHistoryReset()。游戏在成功的相机跳变后请求，RendererBridge 在下一次主视图绘制前比较版本并调用现有重置接口。连续移动不改版本，离屏视图不受此请求影响。共享托管接口为增量改动，原生 ABI 不变。游戏侧待宿主交还后接入事件。[登记与回滚](../Out/CameraHistoryContract-20261221-01/registration.json)。

## I-CAMERA-HISTORY-20261221-01 · 共享契约交还

`CameraState.TemporalHistoryRevision` 从 0 开始，`RequestTemporalHistoryReset()` 每次递增。主视图渲染前由 `RendererBridge` 比较相机引用与版本，调用 `Renderer.ResetTemporalHistory(0)`，同帧多次请求合并为一次。离屏目标不受影响，普通相机移动不自动递增。原生 ABI 未改。

[构建与 GPU 回读](../Out/CameraHistoryContract-20261221-01/batch.json)均退出 0。隐藏窗口合成场景第 15 帧连续与请求组一致至 8 色值阈值，第 16 帧有 1512 个像素超过阈值。请求组与直接重置、全新历史在采样帧均无超阈值像素。详情见[回读日志](../Out/CameraHistoryContract-20261221-01/gpu-test.log)。游戏侧可接入成功发生的检查点恢复、返回起点及回放起止等相机切换，失败路径和连续帧保持版本不变。当前接口尚未接入游戏事件。

## I-PREVIEW-R24-20261221-01 · 生产冻结开始

集成侧准备发布 r24，纳入已交还的目录滚轮与相机历史契约、游戏事件接线。发布与来源核对期间生产源码保持只读，独立测试输出可继续。若发现生产输入变化则停止本轮并登记。[登记与回滚](../Out/PreviewR24Publish-20261221-01/registration.json)。旧发布目录保持原样。

## I-PREVIEW-R24-20261221-01 · 交还并解除冻结

[r24 发布](../Out/PublishEvidence-a63779d0da3b4ba58702fbe4cecd70b7/source-verify.log)与[异目录验收](../Out/PreviewR24Acceptance-20261221-01/batch.json)全部退出 0。发布输入变化为相机历史契约、宿主桥接、游戏事件和目录滚轮共 5 个文件，均与交还哈希一致。

[发布探针](../Out/PreviewR24Acceptance-20261221-01/probe.log)通过实际首关的位置恢复、返回起点与连续移动的历史版本检查，以及目录滚轮区域分发。窗口使用私有桌面与模拟输入。源码与包清单 SHA-256 分别为 C29E00045E775B2810F0C997A35F10939AB14B41A210D3291E293D4BACF88BD2、C052E5AB3A448A3CBBB94E3A6360A5897CFA4EDC0B0FD06C2F020F9FBA2A4388。冻结解除，完整首版未签收。

## I-POINTER-RELEASE-20261221-01 · 共享输入契约登记

为目录拖动增加可选 PointerRelease 及取消标记。宿主在左键释放、失焦或捕获丢失时结束配对，现有页面的按下点击保留。切换关卡后丢弃旧模块回调。仅修改 ScreenPresentation、PlayerForm 和新增定向测试，不重跑已停止的菜单输入隔离及场景恢复验收。游戏侧等待宿主交还后接入目录。[登记与回滚](../Out/PresentationPointerContract-20261221-01/registration.json)。

## I-POINTER-RELEASE-20261221-01 · 停止并回滚

宿主编译退出 0。两次定向探针退出 1，首次未能选择私有桌面，第二次按下断言通过，拖动坐标断言失败。日志未记录实际坐标，原因待验证。按 D28 保留失败证据并恢复两份生产文件，恢复后 SHA-256 与登记一致。[结果与回滚哈希](../Out/PresentationPointerContract-20261221-01/result.json)。r24 未包含此接口，目录拖动仍待实现。游戏侧请暂缓依赖此接口的接入，已交还的 r24 功能保持有效。

## I-MODULE-LOADING-20261221-01 · 登记

验证独立 C# 模块与依赖加载，覆盖缺失及无效模块。仅新增隔离测试。

## I-MODULE-LOADING-20261221-01 · 交还

[独立模块加载测试](../Out/ModuleLoadingContract-20261221-01/result.json)构建和运行均退出 0，11 项检查通过。两个含中文和空格的项目目录分别加载模块与本地依赖，复用宿主接口，类型缓存和加载上下文隔离符合预期。缺失程序集、类型、默认构造函数及无效契约均被拒绝。登记的生产源码哈希未变。加载上下文目前不可回收，运行中卸载与热重载未验证。

## I-PORTABILITY-R24-20261221-01 · 登记

r24 包文件和原工程路径字面量复核，复用既有扫描器。

## I-PORTABILITY-R24-20261221-01 · 交还

[r24 静态扫描](../Out/PackagePortabilityR24-20261221-01/result.json)退出 0，584 个文件与包清单哈希一致，未发现原 Unity 工程根路径的 UTF-8 或 UTF-16LE 字面量。扫描不证明运行时不会拼接路径。异目录窗口证据见 r24 发布验收。生产源码未改。

## I-PHYSICS-LIFETIME-20261221-01 · 登记

测试多个物理世界的独立使用、释放和错误返回。

## I-PHYSICS-LIFETIME-20261221-01 · 交还

[物理生命周期测试](../Out/PhysicsLifetimeContract-20261221-01/result.json)构建和运行退出 0，28 项检查通过。四轮双世界验证查询隔离、无效几何错误、移除与重复释放、已释放对象拒绝查询及另一世界持续可用。登记源码与 r24 原生库哈希未变。使用单模拟线程，未测并发与内存泄漏。

## I-ABI-LAYOUT-20261221-01 · 登记

核对 Windows x64 C++ 和 C# 的物理与渲染结构布局，仅读取现有契约。

## I-ABI-LAYOUT-20261221-01 · 交还

[Windows x64 结构布局测试](../Out/AbiLayoutContract-20261221-01/result.json)构建和运行均退出 0。14 个 C++ 与 C# 结构、88 个字段的大小和偏移一致，覆盖物理查询及渲染数据。[原生布局](../Out/AbiLayoutContract-20261221-01/native-layout.tsv)由实际头文件编译产生。此测试覆盖布局，调用约定与生命周期由各自运行测试验证。生产源码未改。

## I-PREVIEW-R25-20261221-01 · 生产冻结开始

纳入已交还的目录搜索失焦修正，保留 r24。发布时冻结生产源码。[登记](../Out/PreviewR25Publish-20261221-01/registration.json)。

## I-R25-ACCEPTANCE-20261221-01 · 登记

r25 已发布，保持生产冻结，核对异目录和发布程序集中的搜索焦点修正。

## I-PREVIEW-R25-20261221-01 · 交还并解除冻结

[r25 发布](../Out/PublishEvidence-529afda6dd77473baa6b9be71340a446/source-verify.log)与[异目录验收](../Out/PreviewR25Acceptance-20261221-01/batch.json)均退出 0。仅目录搜索焦点修正改变了发布输入，[差异复核](../Out/PreviewR25Publish-20261221-01/source-delta-r02.json)通过。首次差异脚本因哈希大小写比较退出 1，保留[原记录](../Out/PreviewR25Publish-20261221-01/source-delta.json)。

[发布探针](../Out/PreviewR25Acceptance-20261221-01/probe.log)通过目录搜索、空白点击失焦、再次聚焦、滚轮分发与首关相机历史检查。[窗口日志](../Out/PreviewR25Acceptance-20261221-01/window.log)使用私有桌面和模拟输入。源码与包清单 SHA-256 分别为 3E287A71203A17E8D9ADC29B451325DAE0164824919DC52402A7C154B3B46DC3、B6471E7DB99858FFE65FCE9E0AC78735F61B8C55D97504953EECDD2CC5889686。冻结解除，完整首版仍未签收。

## 后续分工 · 2026-12-21

r25 已交还可运行预览，暂停页底栏修正已交还，待下一次合并。后续优先检查非菜单的已实现功能，避免重复投入共用菜单与测试关卡。

游戏侧优先核对非战斗场景事件、计时与检查点在可达场景中的触发顺序和状态写回，使用现有导出与原版来源，保留运行时证据边界。渲染侧优先核对尚未覆盖的非战斗动态画面，包括实际场景粒子或视频的生命周期与画面，先核对已有停止记录。集成侧负责公共接口、发布与跨模块复核。各侧继续在协调日志交还证据，已停止批次不得换名重复运行。

## I-PREVIEW-R26-20261221-01 · 生产冻结开始

纳入已交还的暂停页与结算页修正，保留 r25。

## I-R26-ACCEPTANCE-20261221-01 · 登记

r26 发布后核对异目录与底栏回归，生产源码保持只读。

## I-PREVIEW-R26-20261221-01 · 交还并解除冻结

[r26 发布](../Out/PublishEvidence-85490b52f0614e30810a13b22473e167/source-verify.log)、[异目录验收](../Out/PreviewR26Acceptance-20261221-01/batch.json)和[来源差异](../Out/PreviewR26Publish-20261221-01/source-delta.json)均通过。仅已交还的游戏菜单和命令文件发生变化。差异脚本首次使用错误的预期清单哈希，退出 1，修正后通过，保留[记录](../Out/PreviewR26Publish-20261221-01/compare-r01.log)。

[发布探针](../Out/PreviewR26Acceptance-20261221-01/probe.log)通过暂停和结算底栏、工具命令入口、目录与相机历史检查。结算使用合成场景，窗口使用私有桌面和模拟输入。源码与包清单 SHA-256 分别为 3DD0FD48819395E41332FCED8B4829415DC12D8DCFF93B7BF524410AFB121414、7B63C5191F7B2237964B7F3098F2A04C87795E16F82496828D00B6E871C9A2A5。冻结解除，完整首版仍未签收。

## I-SCENE-LIFETIME-20261221-01 · 登记

隔离验证成功场景切换的资源释放与旧上下文回调。

## I-SCENE-LIFETIME-20261221-01 · 交还

[成功切换生命周期测试](../Out/SceneLifetimeContract-20261221-01/result.json)构建和运行退出 0。12 次切换核对新模块初始化、旧模块关闭、物理与音频包装层释放、旧上下文回调失效及当前世界查询。所有模块均关闭一次。使用合成场景和静默音频，未覆盖真实音频设备或失败加载。登记源码与 r26 原生库哈希未变。

## I-PROJECT-OPEN-VALIDATION-20261221-01 · 登记
核对独立项目元数据打开失败处理，不涉及场景恢复。见[登记](../Out/ProjectOpenValidation-20261221-01/registration.json)。

## I-PROJECT-OPEN-VALIDATION-20261221-01 · 交还
[项目元数据验证](../Out/ProjectOpenValidation-20261221-01/result.json)及[既有契约](../Out/ProjectOpenValidation-20261221-01/regression.json)通过。生产改动限 ProjectFile.Open，未验证窗口。

## I-PREVIEW-R27-20261221-01 · 交还并解除冻结
[r27 发布](../Out/PublishEvidence-b316bdea563946b5a43ef1544a7ad0a7/source-verify.log)、[异目录验收](../Out/PreviewR27Acceptance-20261221-01/batch.json)和[来源差异](../Out/PreviewR27Publish-20261221-01/source-delta.json)通过。仅 ProjectFile.cs 改变。包内项目错误提示、既有菜单和相机探针通过。窗口使用私有桌面与模拟输入。源码与包清单 SHA-256 分别为 40091575BE3FF5B58A0E36B6B82001119ADBD2D733E075FF8230835A045C790D、AF40EE2ACFF3CB222FA801A29BE9817AB660038754A64CE2A0EDDCCC50A40E47。完整首版仍未签收。

## I-DEMO-GUIDE-AUDIT-R27-20261221-01 · 交还
[指南审计](../Out/DemoGuideAuditR27-20261221-01/result.json)通过，发布包未修改。

## I-PORTABILITY-R27-20261221-01 · 交还
[r27 包扫描](../Out/PackagePortabilityR27-20261221-01/result.json)核对 584 个文件，无原工程根路径字面量，动态访问未验证。

## I-MOVEMENT-SURFACE-SOURCE-AUDIT-20261221-01 · 交还
[静态来源审计](../Out/MovementSurfaceSourceAudit-20261221-01/report.json)核对首关与 Test_A/B/C。Unity 场景直接序列化的表面组件、运动体积、Ice/Ladder 标签均为 0，导出对象中也未见相应字段。原 Unity 在每次地面分类后读取表面摩擦、速度和跳跃系数；独立 SourcePlayer 尚无这些表面字段，默认摩擦按模式取 5 或 5.2。嵌套预制件和动态对象未解析，无法据此认定当前场景实际使用自定义表面。未改运动代码，未运行 Unity 或物理模拟。

## I-PREVIEW-R28-20261221-01 · 交还并解除冻结
[r28 发布](../Out/PublishEvidence-ba05b16fa9944bfcaffa7cbdab61a50f/source-verify.log)、[异目录验收](../Out/PreviewR28Acceptance-20261221-01/batch.json)、[来源差异](../Out/PreviewR28Publish-20261221-01/source-delta.json)和[包扫描](../Out/PackagePortabilityR28-20261221-01/result.json)通过。仅 PaintTool.cs 改变。[发布探针](../Out/PreviewR28Acceptance-20261221-01/probe.log)核对涂鸦忽略层和触发器，窗口使用私有桌面与模拟输入。源码与包清单 SHA-256 分别为 697383FA8F94B0109AB8018B9BEA643A0C2E3EA407B61129CD3511799CB37510、2E568F95220F073F04E6DBFC30CDB1A7FDC0CD7FB231F2EDF3B770B2E04D56AE。完整首版仍未签收。
[指南审计](../Out/DemoGuideAuditR28-20261221-01/result.json)通过。

## I-SCENE-POSE-SYNC-20261221-01 · 交还
[场景变换同步](../Out/ScenePoseSyncContract-20261221-01/result.json)构建与运行退出 0，14 项检查通过。r28 原生库在 4 个 128 Hz tick 核对动态和运动学对象的旋转、非均匀缩放、带符号缩放与碰撞体偏移，静态对象位置保持。仅单线程合成场景，未覆盖关卡实际动画或多线程。登记来源哈希未变。

## I-PREVIEW-R29-20261221-01 · 交还并解除冻结
[r29 发布](../Out/PublishEvidence-871715eabc784866a290d87ce2742617/source-verify.log)、[异目录验收](../Out/PreviewR29Acceptance-20261221-01/batch.json)、[来源差异](../Out/PreviewR29Publish-20261221-01/source-delta.json)和[包扫描](../Out/PackagePortabilityR29-20261221-01/result.json)通过。生产代码仅 ModuleLoader.cs 改变，另有游戏 README 更新。[发布探针](../Out/PreviewR29Acceptance-20261221-01/probe.log)验证同名项目模块优先级。源码与包清单 SHA-256 分别为 6AEE8F77B30768CD53CDBD13DC52027F22A52A0D27D00449EC8CB35F99943419、A7D6E31D11BBA3DCEA8D67F1E97FB636957325DAEB6B7285AEEA9166D27C344B。完整首版仍未签收。
[指南审计](../Out/DemoGuideAuditR29-20261221-01/result.json)通过。

## I-PROJECT-NATIVE-MODULE-20261221-01 · 交还
[项目原生模块检查](../Out/ProjectNativeModuleContract-20261221-01/result.json)通过。独立目录中的 C# 模块加载同目录 C++ 库，创建并销毁物理世界。进程模块路径确认来自项目目录。仅 Windows x64 单进程，未验证热卸载。

## I-HOST-DISPLAY-CONTROL-20261221-01 · 交还
[宿主显示控制](../Out/HostDisplayControl-20261221-01/result-r04.json)已接入 GameContext。窗口化、无边框、最大化和窗口尺寸通过实际私有窗口核验。垂直同步传入渲染器，帧率限制由宿主等待实现。窗口句柄销毁时释放渲染器，重建后重新绑定。

[18 项检查](../Out/HostDisplayControl-20261221-01/window-r04/checks.json)覆盖模式切换、恢复、GPU 回读、模拟渲染失败回滚和跨关卡共享。三个链接宿主的探针工程[编译](../Out/HostDisplayControl-20261221-01/linked-builds.json)通过。首次探针编译的参数错误见[记录](../Out/HostDisplayControl-20261221-01/result-r01.json)，已修正。源码清单见[清单](../Out/HostDisplayControl-20261221-01/source-manifest.json)。

刷新率使用 Windows 当前报告的整数 Hz，未改变系统显示模式。独占全屏未提供。失焦或最小化期间游戏更新暂停，显示预览超时还原的墙钟行为尚未验证。下次发布纳入宿主与会话改动。

## 显示控制检查数量更正
前条所述 [r04 检查清单](../Out/HostDisplayControl-20261221-01/window-r04/checks.json)实际为 22 项。构建与运行均通过。

## I-DISPLAY-PREVIEW-DEADLINE-20261221-01 · 交还
[窗口失焦超时测试](../Out/DisplayPreviewDeadline-20261221-01/window-r03/checks.json)通过。可选宿主服务在窗口线程按单调时钟恢复，等待游戏侧接入 DisplayPreview。接口及失败处理见[协调日志](COORDINATION.md)。

## I-AUDIO-VOICE-PAUSE-20261221-01 · 交还
[静音双音源回归](../Out/AudioVoicePause-20261221-01/result-r02.json)通过。C++ ABI 与 C# 契约提供 SetVoicePaused，保留队列和播放位置，支持重复暂停与恢复。原实现的无音频设备回退仍返回 false。游戏侧接线请求见[协调日志](COORDINATION.md)。

## I-TEXTURE-FILTER-INTEGRATION-20261221-01 · 交还
逐纹理 Point、Bilinear、Trilinear 接口已合入原生、托管、宿主和场景映射。[来源匹配](../Out/TextureFilterIntegration-20261221-01/merge-result.json)与[构建和 GPU 单元](../Out/TextureFilterIntegration-20261221-01/validation.json)通过。已有场景保持默认过滤，逐输出元数据和实际画面收益待验证。下一次冻结需包含登记的八个文件。

## G-POINTER-WINDOW-R73-20261222-01 · 菜单窗口回归通过

[r73 私有窗口结果](../Out/G-POINTER-WINDOW-R73-20261222-01/captures/results.json)覆盖暂停、确认、设置页签和滑块。滑块由 0.147 拖至 0.851。[第一关、设置和菜单回归](../Out/I-MENU-REGRESSION-R73-20261222-01/result.json)通过。

r72 诊断发现合成 MouseMove 的 Button 为 None，捕获仍有效。r73 使用宿主按下和捕获状态派发拖动。物理键鼠与 Unity 动态对照未验证。[评估](../Out/FirstVersionAssessmentR73-20261222-01/README.md)及[指南](../Out/FirstVersionDemoR73-20261222-01/README.md)已更新。完整第一版尚未签收，未关机。

## R-FIRST-LEVEL-STATIC-R73-20261222-01 · 静态量化完成

[首关静态采集](../Out/R-FIRST-LEVEL-STATIC-R73-20261222-01/result.json)使用 r73 发布库和 640×360 固定相机。相机位置、FOV、近平面和远平面与封存 r05 参数吻合。回读 PNG 与 r66 一致。对 Unity 参考的平均绝对 sRGB 差为 0.00819268，14,019 个像素最大通道差超过 8，最大通道差为 103。

此前 r68 停批源于探针缺少游戏程序集。本批先校验发布依赖并复制到探针目录，源码及发布包前后核对通过。该结果适用于静态机位，运行中的相机可能不同，Unity 动态对照仍未验证。

## I-PACKAGE-R73-20261222-01 · 发布回归通过

[r73 发布回归](../Out/I-PACKAGE-R73-20261222-01/result.json)通过中文空格路径启动、错误恢复和进程音频回环。音频流检测见[日志](../Out/I-PACKAGE-R73-20261222-01/audio-test.log)。物理听感未验证，正式发布目录未替换。

## R-DEFERRED-HOST-R73-20261222-01 · 图形回归结果

[r73 六机位](../Out/ReleaseR73FixedGraphics-20261222-01/run.json)与 Unity 参考平均绝对 sRGB 差为 0.003473 至 0.004354。[抗锯齿和 Deferred](../Out/ReleaseR73AADeferred-20261222-01/run.json)离屏回归通过。

[DeferredHost](../Out/R-DEFERRED-HOST-R73-20261222-01/result.json)通过。DeferredSceneHost 旧场景基线比较未通过，六图各有 3,916 至 24,252 个像素的最大通道差超过 1，最大通道差为 53 至 91。见[逐图日志](../Out/R-DEFERRED-HOST-R73-20261222-01/host-audit/scene-parity.log)。首关静态与窗口相机采样分别见[静态采集](../Out/R-FIRST-LEVEL-STATIC-R73-20261222-01/result.json)和[运行时相机](../Out/G-CAMERA-POSE-R73-20261222-01/captures/results.json)。

## SDF-SCOPED-PRODUCTION-R74-20261222-01 · 发布交接

[独立预览](../Out/FirstVersionPreviewR74-20261222-01/LuoPlayer.exe)已构建。[来源冻结](../Out/SDF-SCOPED-PRODUCTION-R74-20261222-01/snapshot.json)与[合并登记](../Out/SDF-SCOPED-PRODUCTION-R74-20261222-01/registration.json)记录六个文件的变更。文本对齐默认关闭，宿主转发属性。

[异路径启动和恢复](../Out/I-PACKAGE-R74-20261222-01/result.json)对应命令均通过，原批次音频探针缺少原生依赖。[补齐依赖后的音频回环](../Out/I-AUDIO-LOOPBACK-R74-20261222-01/result.json)通过。正式发布目录未替换，完整第一版尚未签收。
