# 游戏批次日志

## G-MAT-20261220-01 · 2026-12-20 21:01（Asia/Shanghai）

范围为第一关一项 URP Lit 材质。渲染工作流已提供锁定包来源，游戏侧负责导出与验证。来源见 [SourceAudit](../Tests/Rendering/FirstLevelLitMaterial/SourceAudit.json)。

原场景 SHA-256 `7d9e5a3a39d12c4ffcb6a79621494fbb80c556f86292334d68c92f836b5e187e`，材质 SHA-256 `a79f6ee52f6c31fc482abf73b04f915ea3dff0cbfe8ee7351e4f5a57aa94e8f1`，来源记录规范化 SHA-256 `1fe95b8ebadd5c9d740ad87e7cc9ab4544407d50e81c76892b5e410d736ff411`。

登记时导出映射和独立验证已写入。当前改动涉及 `Games/LUO/Tools/export_first_level.py`、`Games/LUO/Content/first-level-urp-lit-source.json`、`Games/LUO/Content/first-level-export.json`、`Games/LUO/Levels/FirstLevel.json`、`Tests/FirstLevelAudit/Verify.py`、`Tests/FirstLevelAudit/TestVerify.py`。计划仅补充材质画面探针与批次证据。

回滚点为 [玩家显隐冻结快照](../Out/PlayerVisibilityCapture-20261220-r02-stage)，仅恢复本批所列文件并保留其他工作流修改。原 Unity 项目只读。

已执行的来源检查与结果

- `python -B Games/LUO/Tools/export_first_level.py --unity-root D:/Unity/LUO --check` 退出码 0
- `python -B Tests/Rendering/FirstLevelLitMaterial/VerifySource.py --source-root D:/Unity/LUO` 退出码 0
- `python -B -m unittest discover -s Tests/FirstLevelAudit -p TestVerify.py` 退出码 0，4 项通过
- `python -B Tests/FirstLevelAudit/Verify.py --level Games/LUO/Levels/FirstLevel.json --check-source D:/Unity/LUO` 退出码 0

一次诊断读取因 Windows 默认编码退出码 1，指定 UTF-8 后读取成功。上一批归档后发现剪贴板工作流持续修改其测试文件，已按快照记录来源差异。该变更未纳入上一批证据。

本批下一步冻结源码，验证材质画面、构建与测试。冻结期间发现变化时记录文件并按该快照结束验证。

### 21:04 · G-MAT-20261220-01 暂停登记

[批次证据](../Tests/Gameplay/Evidence/FirstLevelMaterial-2026-12-20-r01/manifest.json)记录命令、退出码、来源哈希、失败探针和日志。冻结共 1,827 项来源，登记时生产来源与快照无差异。原生捕获库构建通过，游戏程序集编译通过，探针编译因 CS0136 失败。后续修正脚本因唯一文本断言失败，退出码 1，未写入文件。

按 D28 停止本批重试。已将本批新增的两个捕获探针文件恢复为上一批已验证版本，恢复后哈希一致。第一关材质映射与独立来源测试保留，GPU 材质对照尚未执行。线性颜色按项目现有 sRGB 解码规则导出，原版运行时颜色解释仍待验证。

下一责任方为游戏工作流。先审阅失败探针的局部变量作用域和修正脚本的匹配条件，另建有回滚点的批次。集成在后续冻结时使用最新源码。三项其他材质来源仍未解析。

## G-HANDOFF-20261220-01 · 2026-12-20 21:06（Asia/Shanghai）

范围为核对既有第一关材质映射和 mip 接线状态，交还游戏侧生产文件给集成冻结。只读检查生产源码，写入批次日志与协调文档。回滚点为本批开始时的生产源码，生产文件不作改动。

来源为 [Unity 基础色探针](../Tests/Rendering/FirstLevelLitMaterial/Evidence-2026-12-20-r01/manifest.json)，材质 SHA-256 `a79f6ee52f6c31fc482abf73b04f915ea3dff0cbfe8ee7351e4f5a57aa94e8f1`。执行导出核对、独立场景测试和 Unity 探针证据核对，记录退出码。按 D27 保留自述原型现有切片，mip 尚未透传。该原型不再作为首版验收项。

### G-HANDOFF-20261220-01 完成交还

[核对日志](../Tests/Gameplay/Evidence/GameHandoff-2026-12-20-r01/manifest.json)记录 5 项命令、退出码和 7 个生产文件 SHA-256。来源、Unity 基础色探针、导出、4 项场景测试和原场景核对均返回 0，检查期间上述文件未变化。

渲染侧的 Unity 探针确认线性项目中 Color 属性的 GPU 值为 0.21404114。游戏导出值与其相符。完整 URP 场景画面仍未对照，另 3 项材质尚未解析。

切片参数已透传。自述背景的 mip 参数尚未透传，现走默认关闭。按 D27 停止旧对话原型打磨。游戏生产文件已交还集成冻结，本批未修改生产文件。回滚参考 [材质快照](../Out/FirstLevelMaterialCapture-20261220-r01-stage)。

## G-MAT-GPU-20261220-02 · 2026-12-20 21:16（Asia/Shanghai）

r11 审计已结束，生产文件已交还。该批仅验证现有第一关材质在 LuoEngine 的 GPU 输出。原版 Color 转换由 Unity 探针核验。来源和回滚点为 r11 冻结快照及下列文件哈希。只修改游戏屏幕采集探针及其图像清单，不改生产逻辑或原工程。

- `Games/LUO/Levels/FirstLevel.json` SHA-256 `f2241657d61ae067f6a12dfbebdc167790f418d2375209d4029393d70a93eab1`
- `Games/LUO/Content/first-level-urp-lit-source.json` SHA-256 `579df4c1c6eda75e91caf67b8257e258512e29eb512254bf04025f580e22d1ef`
- `Tests/Gameplay/ScreenCapture/Program.cs` SHA-256 `284c6c773af15e761f5c77f1e8ad88bf50acba60c84f657bcba14e8286e1912f`
- `Tests/Gameplay/ScreenCapture/RunTaaPreviewCapture.ps1` SHA-256 `af130f982ba773e2cd4f465821a797dce9835e0696ce3861bec49f03820e3545`

计划运行隐藏窗口的固定视角材质对照。导入色与中性回退画面应有差异，恢复后画面应一致。记录命令、退出码和来源变化。若再遇两次任务失败，按 D28 登记。

首次探针编辑脚本退出码 1，原因是插值变量出现两次，唯一匹配断言未通过。脚本未写入任何文件。已核对失败块的变量作用域，下一次仅修正匹配条件。

### G-MAT-GPU-20261220-02 · 21:19 完成

[固定视角材质证据](../Tests/Gameplay/Evidence/FirstLevelMaterial-2026-12-20-r02/manifest.json)保存三张 GPU 图、探针、来源清单、构建与采集日志。冻结来源 1,827 项，采集前后核对一致。原生物理库与冻结源码的 Native、Jolt 和 CMake 来源差异为 0。

`Tests/Gameplay/ScreenCapture/RunTaaPreviewCapture.ps1 -OutputRoot Out/FirstLevelMaterialCapture-20261220-r02 -PhysicsNativeDirectory Out/PlayerVisibilityValidation-20261220-r02/native/Release` 退出码 0。导入色与中性回退有 36,365 个 RGB 像素变化，边界为 (544,264) 至 (735,455)，恢复后整帧一致。

`python -B Tests/Gameplay/Evidence/FirstLevelMaterial-2026-12-20-r02/Verify.py --check-current-probe` 退出码 0。首次脚本编辑断言失败且未写文件，匹配条件修正后执行成功。探针与脚本 SHA-256 见证据清单。

本次证明独立渲染器接收并使用导入色。原版完整 URP 场景画面仍待对照，其他 3 项材质仍未解析。游戏生产文件交还。集成后续冻结应纳入探针版本。

## G-GOKZZONE-20261220-01 · 2026-12-20 21:22

本批处理 GokzZone 序列化导出。仅修改游戏导出器及独立测试，运行时沿用现有区域角色。回滚副本与来源 SHA-256 见 [批次清单](../Out/GameplayZoneRollback-20261220-01/manifest.json)。原 Unity 工程只读。

计划验证全部区域枚举、目标引用、课程、检查点、传送参数与原 Player 的自动启动配置。真实已保存场景目前未发现 GokzZone 引用，合成测试不能证明动态区域顺序。导出前后核对既有场景。按 D28 记录失败与退出码。

### G-GOKZZONE-20261220-01 · 2026-12-20 21:27 完成

[区域导出证据](../Tests/Gameplay/Evidence/GokzZoneExport-2026-12-20-r01/manifest.json)记录 13 种区域类型、4 种传送类型和 Player 自动启动配置的来源。导出器支持根级目标 Transform，保留未激活目标的位置。区域碰撞按原版 Awake 强制为触发器。冲突脚本、嵌套目标和未映射的自动启动覆盖会明确报错。

Python 编译检查、3 项区域导出测试、原版枚举对照、既有三关导出核对及 2 项材质测试均通过。保存的原场景未发现该组件引用。动态创建、边界和事件顺序仍待原版运行采样。reorientPlayer 仅保留数据，原 HandleZone 未读取该字段。

改动 Games/LUO/Tools/export_unity.py 和 Tests/Gameplay/test_export_gokz_zones.py。回滚副本在 [批次目录](../Out/GameplayZoneRollback-20261220-01/manifest.json)。未改生产运行时和原 Unity 项目。下一责任方为游戏工作流，按场景实际引用继续核对。

## G-CAMERA-20261220-01 · 2026-12-20 21:38

本批核对第一关嵌套 RidahFPS 相机与 PlayerAiming 设置。回滚副本和来源 SHA-256 见 [批次目录](../Out/GameplayCameraRollback-20261220-01/manifest.json)。仅修改游戏相机配置、角色视角输入、第一关配置导出与测试。共享宿主和原 Unity 工程保持不变。

计划从嵌套预制件与场景覆盖读取视野、裁剪、横纵灵敏度、视角限制和锁定状态。将实际设置用于角色视角和预加速采样，使用盒体与 Jolt 回归验证。物理鼠标单位与 Unity 轴的设备差异仍需独立窗口采样。按 D28 记录失败和退出码。

### G-CAMERA-20261220-01 · 2026-12-20 21:47 冻结验证结束

[相机来源与回归](../Tests/Gameplay/Evidence/PlayerCameraSettings-2026-12-20-r02/manifest.json)核对第一关 Player 嵌套 RidahFPS 的 PlayerAiming 和 Camera。有效视野为 73.73979°，近平面为 0.01 米，门激活时为 0.01905 米，远平面为 1000 米。横纵灵敏度均为 1，视角限制为 -90° 至 90°，锁定状态关闭。Camera 序列化视野为 65°，运行时由脚本覆盖。

游戏从嵌入配置读取投影参数。角色应用横纵灵敏度和锁定状态，按世界视角处理非对称上下限及反向重力。预加速使用实际横向视角倍率。原版滚轮缩放调用处于注释状态。原项目 Mouse X/Y 轴配置灵敏度均为 0.1，全局默认灵敏度为 0.3。物理鼠标单位与 Unity 帧时序仍待采样。

冻结快照共 1,834 项。导出核对、构建及测试通过，盒体与 Jolt 合计 268 项通过，构建 0 警告、0 错误。当前来源核对退出 1，原因是集成对话在验证期间更新了 4 个窗口探针文件。游戏源码与快照一致。差异见 [source-drift.json](../Tests/Gameplay/Evidence/PlayerCameraSettings-2026-12-20-r02/source-drift.json)。本批按冻结快照结束，后续发布需使用各工作流最新文件重新冻结。

改动游戏相机配置、角色视角、投影接线、导出器及测试。回滚副本见 [批次目录](../Out/GameplayCameraRollback-20261220-01/manifest.json)。命令与退出码见 [run.json](../Tests/Gameplay/Evidence/PlayerCameraSettings-2026-12-20-r02/run.json)。

## G-CAMERA-POSE-20261220-01 · 2026-12-20 21:54

第一关嵌套 PlayerAiming 的序列化 realRotation 为 (0, 90, 0)，当前独立版仅采用场景根变换旋转。核对原版脚本的赋值路径和预制件覆盖后，映射首次进入时的相机视角。原场景运行首帧仍待采样。来源哈希和回滚副本见 [批次目录](../Out/GameplayCameraPoseRollback-20261220-01/manifest.json)。

仅改游戏相机配置与第一关初始化及游戏测试。集成负责的窗口探针若假定前进方向为 +Z，需要在本批交还后按相机前向调整测试。按 D28 记录验证。

## G-CAMERA-POSE-20261220-01 · 初始视角验证完成

[冻结证据](../Tests/Gameplay/Evidence/PlayerCameraPose-2026-12-20-r01/manifest.json)记录来源快照、回滚清单、8 个源码副本和命令日志。源码核对、第一关导出核对、构建、测试及快照前后核对均退出 0。268 项测试通过，构建无警告或错误，验证结束时生产来源无漂移。

第一关初始前向为 +X。此结论来自序列化数据与脚本赋值路径，原 Unity 首帧及物理鼠标输入仍待采样。

## G-SCENE-VISIBILITY-20261220-01 · 画面回读

冻结快照前后核对、托管构建和隐藏窗口 GPU 回读均退出 0。出生相机前向为 +X，64 个 128Hz tick 后 X 从 -4.23061 到 -2.38367。转身 180° 后场景结构出现在画面中。见[三张回读图与日志](../Tests/Gameplay/Evidence/FirstLevelVisibility-2026-12-20-r01/manifest.json)。

[层级审计](../Tests/Gameplay/Evidence/FirstLevelVisibility-2026-12-20-r01/hierarchy.json)核对原版 MainCamera 的重新挂接和身体引用。原 Unity 首帧尚未采样。出生截图尚不能证明 F1 的完整视觉验收，HUD 样式与原版仍需对照。生产源码未改。

## G-PLAYER-SPAWN-HIERARCHY-20261220-01 · 静态审计

[审计脚本与来源记录](../Tests/Gameplay/Evidence/FirstLevelSpawnHierarchy-2026-12-20-r01/report.json)核对场景实例、嵌套预制件及 LZM 的 Transform 引用。场景外层根为 (-4.23061, 0, 0.48611)，移动根的序列化世界位置为 (-22.27761, 0.786, 7.17311)。当前独立版使用外层位置，旧 GPU 截图对应独立版旧机位。原版首帧和场景回调仍待采样。生产文件尚未修改。

## G-GROUND-COLOR-20261220-01 · 基础色验证完成

渲染侧 r04 的 Unity 编辑器采样绑定场景 SHA 与材质引用。导出器将线性颜色用于两个共享该引用的物体，并保留其他材质参数待验证状态。详见[源数据](../Games/LUO/Content/first-level-ground-color.json)及[回滚清单](../Out/GameplayGroundColorRollback-20261220-01/manifest.json)。

[冻结证据](../Tests/Gameplay/Evidence/FirstLevelGroundColor-2026-12-20-r01/manifest.json)包含 1,836 项来源、8 项导出与 GPU 检查、4 项回归检查、3 张 GPU 回读和 Unity 参考图。构建 0 警告、0 错误，268 项测试通过，来源无漂移。固定机位地面 54,000 像素平均 RGB 绝对误差为 1.204，旧中性灰为 67.427。恢复帧逐字节一致。

金属度、光滑度、其他贴图和运行时画面尚未验证。截图采用固定诊断机位，不能代表原版玩家首次进入时的画面。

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

## G-PLAYER-COLLISION-LAYERS-20261221-01 · 已交还

[玩家碰撞层证据](../Tests/Gameplay/Evidence/PlayerCollisionLayers-2026-12-21-r01/manifest.json)通过 51 项定向回归。第 2 层排除、矩阵开关、水体全层查询和传送门远端占位均有覆盖。出生导出与 1,856 项来源核对通过，Release 构建零警告。原 Unity 运行时逐帧对照及其他场景层覆盖仍待验证。r15 发布包未包含本批。

## G-TEST-SCENE-PLAYER-LAYERS-20261221-01 · 静态核对完成

三个已导出测试场景均使用 Player 第 9 层，无场景覆盖。[来源与项目配置审计](../Tests/Gameplay/Evidence/TestScenePlayerLayers-2026-12-21-r01/manifest.json)及重复检查通过。无生产源码变更。

## I-MENU-INPUT-ISOLATION-20261221-01 · 停止登记

[宿主输入批次](../Tests/WindowInputProbe/Evidence/MenuInputIsolation-2026-12-21-r01/manifest.json)在来源预检和构建阶段分别退出 1。集成侧修正了场景恢复探针的命名空间引用。按 D28 停止运行，宿主变更仍待验证，r16 未包含本批改动。
