# Player 预制件迁移清单

## 2026-12-20 阶段核对

来源为 `D:\Unity\LUO\Assets\Ridah\RidahPlayer\Prefabs\Player.prefab`，SHA-256 为 `1e37714480649b4fb3005cd51e6d499e0288d7093ddbb87d5f47ef40a8baa6e9`。场景 `Assets/_Recovery/0.unity` 使用该预制件，实例把运动模式覆盖为 2。原预制件的模式为 1。

本页仅列已经逐项核对的部分。完整预制件含 37 个 MonoBehaviour 和 17 个嵌套 PrefabInstance。尚未完成全部组件与设置的核验，第一版 F2 保持未通过。代码存在和自动测试通过均不代表原版运行行为完全一致。

## 已核对的直接脚本

下表来源文件位于原项目 `Assets/Ridah/RidahPlayer/Movement/`。已用各脚本的 .meta GUID 核对 Player.prefab 中的直接引用。

| 原脚本 | 参考设置和行为 | 独立实现及当前证据 | 状态 |
| --- | --- | --- | --- |
| GokzRuntime | 预制件 mode=1，autoStartOnStartZone=1，startTimerOnSpawn=0。场景 0 的实例 mode=2。场景注册时原框架调用 StartRun | RunClock、LuoGameModule 的关卡初始化和区域处理。第一关测试核对场景模式、移动及重开，GOKZ 命令与检查点另有测试 | 部分实现，全部事件顺序待原版运行对照 |
| SurfCharacter | LZM 按 Process、Move、Finish 更新运动。目标步长 1/128 秒，站立与蹲伏高度 72/54 HU，视点 64/46 HU | SourcePlayer.Step 及碰撞查询，Jolt 与盒体运动测试、坡面和台阶测试。速度采样见测试日志 | 部分实现，原版全分支与动态对照待核验 |
| GokzPlayerFeatures | 跑图记录、检查点、回放、测量、提示、涂鸦和诊断等设置 | RunRecordBook、ReplayValidation、MeasureTool、TipScheduler、PaintTool、MovementDiagnostics 及对应命令测试 | 部分实现，序列化设置与所有调用分支尚未逐项对齐 |
| GokzHud | 中央面板、检查点菜单、速度和跳跃统计。预制件 showCenterPanel=1，showKeys=0，旧速度与计时引用为空 | HudScreenPresentation、CheckpointMenu、JumpHudReport、LuoGameModule.HudScreen。HUD、菜单及隐藏 GPU 回读有测试 | 部分实现，原版动态画面和全部字体布局待核验 |
| GokzProfile | 按场景保存显隐与声音等选项。预制件 timerText=1、speedText=1、showKeys=1 | ScenePlayerProfile、UnityGokzProfileImport、LuoGameModule.Profile；场景设置和导入流程测试 | 部分实现，全部字段与原版持久化行为待核验 |

## 脚本来源哈希

| 文件 | SHA-256 |
| --- | --- |
| GokzRuntime.cs | `a53964732cc4a6966a557c78fa9c1772f956023bbe7baa9c7c2a2795de4607b0` |
| SurfCharacter.cs | `461869ae622711c747d5fcf164803e11dedf0e601562e90fc7eeed79c77fcb4e` |
| GokzPlayerFeatures.cs | `87034201423b503209d52dd50efb59e8be5985ac62a9f236cb91b422b7fbc575` |
| GokzHud.cs | `abfeffb0212a83c5de5f6b214b9415102d7851aadf452f2be76dda8072899b9a` |
| GokzProfile.cs | `45996b7df1f4b854be66a49298b980d030cc2489b78e74a183fcd68d2f9e0e54` |

## 已核对的嵌套界面行为（D27 排除首版）

自述对话的原始脚本、预制件和字体来源哈希见 [source-audit.json](../Tests/Gameplay/Evidence/SelfDialogue-2026-12-20-r02/source-audit.json)。引擎已接入传感区触发、逐字显示、翻句冷却、语音切换及退出。使用原版 Liberation Sans 字体文件，CJK 使用引擎现有字体。参考画布按视口等比适配。原版切片背景、TMP 渲染、场景内容及事件绑定仍待核验。[回归与画面](../Tests/Gameplay/Evidence/SelfDialogue-2026-12-20-r02/manifest.json)使用示例文本。

**D27（2026-12-20 20:42）**：用户明确当前自述对话“暂时不需要，后面对话功能需要做新的，这个太简陋了”。以上只是按 Player 预制件中 `Dialogue UI / SpeakSelfUI / DialogueTrigger / DialogSpeakSelf` 做的简化原型记录，不属于第一版硬门槛，也不继续在原原型上打磨。对话功能保留在完整范围，后续重做新系统；D18/D22 的“Player 预制件全部实现”对这四个对话相关项单独豁免。

相机投影的 0.01 米默认近平面、0.01905 米门激活近平面、73.73979 度垂直视野和 1000 米远平面已有[独立 GPU 检查](../Tests/Rendering/CameraProjectionHost/Evidence-2026-12-20-r01/manifest.json)。该检查覆盖投影与门洞裁剪，完整相机脚本参数和事件仍需继续核对。

## 后续交接

游戏工作流继续核对非武器相关的 Player 设置、场景引用和事件。集成工作流复核窗口输入、发布包与快照。渲染工作流复核画面及字体和背景的实际差异。完整清单和首版门仍未完成。详见 [协调记录](COORDINATION.md)与 [第一版范围](FIRST_VERSION_SCOPE.md)。
## 第一关配置与界面进展

原场景模式为 KZTimer。已从 Player.prefab 与 GokzProfile 脚本读取 14 项默认设置并接入场景专用保存，22 项序列化字段仍待处理。详见 [配置审计](../Games/LUO/Content/first-level-player-profile-audit.json)。

自述对话使用原版背景切片和 Expand 缩放，文本按预制件边距布局。界面字形与动态效果仍待原版运行对照。[验证证据](../Tests/Gameplay/Evidence/DialogueSliceAndFirstLevel-2026-12-20-r02/manifest.json)包含源码快照及截图。完整 Player 组件清单继续保持未签收。

## 2026-12-20 · GokzProfile 显隐

GokzProfile.showPlayers 已接入场景保存、配置导入和 sm_hide。隐藏只改变场景简化角色的渲染，物理仍启用。原 Unity 本地玩家保持独立。见[玩家显隐证据](../Tests/Gameplay/Evidence/PlayerVisibility-2026-12-20-r02/manifest.json)。完整预制件核验仍未完成。

## G-CAMERA-20261220-01 · PlayerAiming

[相机来源与回归](../Tests/Gameplay/Evidence/PlayerCameraSettings-2026-12-20-r02/manifest.json)核对第一关 Player 嵌套 RidahFPS 的 PlayerAiming 和 Camera。有效视野为 73.73979°，近平面为 0.01 米，门激活时为 0.01905 米，远平面为 1000 米。横纵灵敏度均为 1，视角限制为 -90° 至 90°，锁定状态关闭。Camera 序列化视野为 65°，运行时由脚本覆盖。

游戏从嵌入配置读取投影参数。角色应用横纵灵敏度和锁定状态，按世界视角处理非对称上下限及反向重力。预加速使用实际横向视角倍率。原版滚轮缩放调用处于注释状态。原项目 Mouse X/Y 轴配置灵敏度均为 0.1，全局默认灵敏度为 0.3。物理鼠标单位与 Unity 帧时序仍待采样。

冻结快照共 1,834 项。导出核对、构建及测试通过，盒体与 Jolt 合计 268 项通过，构建 0 警告、0 错误。当前来源核对退出 1，原因是集成对话在验证期间更新了 4 个窗口探针文件。游戏源码与快照一致。差异见 [source-drift.json](../Tests/Gameplay/Evidence/PlayerCameraSettings-2026-12-20-r02/source-drift.json)。本批按冻结快照结束，后续发布需使用各工作流最新文件重新冻结。

PlayerAiming 的视角锁定与横纵倍率、上下限和投影已映射。完整 Player 清单与物理输入仍未签收。

## G-CAMERA-POSE-20261220-01 · 初始视角

[相机批次](../Tests/Gameplay/Evidence/PlayerCameraPose-2026-12-20-r01/manifest.json)映射 PlayerAiming.realRotation 的 (0°, 90°, 0°)。独立版测试确认第一关出生与前进方向。原 Unity 首帧仍待采样，完整 Player 清单继续开放。

## 第一关视角画面验证

[静态层级审计及回读](../Tests/Gameplay/Evidence/FirstLevelVisibility-2026-12-20-r01/manifest.json)确认 PlayerAiming 身体引用与移动组件共享 Transform，MainCamera 在移动初始化时重新挂接。独立版出生与转身画面已回读，Unity 运行时顺序和画面仍待验证。

## G-SPAWN-MAP-20261220-01 · 首关出生映射验证

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelSpawnMapping-2026-12-20-r01/manifest.json)记录场景根与嵌套移动根的来源、回滚清单、来源快照和回归日志。首关初始视角为世界 +X，64 个 128Hz tick 后相机 X 从 -22.27761 移至 -21.12096 米。跑图重开与返回起点使用嵌套根旋转，整关重载重新应用初始视角。

268 项测试通过，构建零警告零错误，1,840 项生产来源核对无变化。隐藏画面已回读。原 Unity 首帧、实际键鼠与发布包仍待独立核验。集成与渲染交接见 [协调记录](COORDINATION.md)。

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

## GOKZ 场景配置保存补充 · r54

[17 项字段](../Out/SceneProfileFieldsLive-20261221-01/analysis.md)已支持导入、场景保存与恢复。[发布库测试](../Out/SceneProfileFieldsR54-20261221-01/result.json)通过。安静模式的场景音源静音行为仍待实现。

## r63 场景配置字段核对

[静态审计](../Out/ScenePaintProfileR63-20261221-01/result.json)核对了 GokzProfile 的 36 个序列化字段，导入器映射 32 个。其余 4 个的独立版行为尚未验证，字段名及原预制件值保存在审计结果。此统计不代表所有已映射字段的运行时语义一致。

[涂鸦封包测试](../Out/ScenePaintSealedR63-20261221-01/result.json)验证 3.25 HU 大小的保存、恢复和投影，以及最近调色板选择。旧版配置仍可读取。

## r64 场景配置保存

[静态审计](../Out/SceneProfileStateR64-20261221-01/coverage.json)确认 36 个原字段均有数据映射。4 个旧字段只保存数值，运行效果尚未验证。[发布库往返](../Out/SceneProfileFieldsR64-20261221-01/result.json)通过。完整玩家总装仍未签收。

## 2026-12-22 · 玩家落地音与视角

[落地音来源及测试](../Out/G-LANDING-AUDIO-20261222-01/result.json)核对 SurfCharacter 的跳跃后接地条件、预制件音频和原生解码。三种运动模式通过，实际听感待确认。[视角模拟](../Out/G-LOOK-CALIBRATION-20261222-01/result.json)按原版轴配置换算，物理鼠标单位仍待对照。
