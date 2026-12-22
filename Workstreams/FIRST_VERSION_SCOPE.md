# 第一版执行清单（Codex 交付用）

> 版本：v1.3 · 2026-12-22 14:45（Asia/Shanghai）  
> 状态：**用户已确认第一版范围**。本文件是 Codex 本轮执行清单。  
> 目标架构以 [`FINAL_ENGINE_PLAN.md`](../FINAL_ENGINE_PLAN.md) v1.13 为准；当前实现状态以 [`PROJECT_PLAN.md`](../PROJECT_PLAN.md) 和 [`COORDINATION.md`](COORDINATION.md) 为准。

---

## 0. 总原则

第一版是**一个用户能打开、能看、能操作、能看出这是 LUO 的独立引擎雏形**，不是全功能终版。

- **原项目已有功能默认保留在最终范围**；第一版只是收窄“先交付什么给用户看”，不等于删除任何原项目功能。主菜单按 D23 属于第一版硬门槛，不能因为它是共用回归夹具而省略。
- 完成后**停下来交给用户看**，不要继续扩展非首版功能。
- 第一版必须证明：独立运行、角色移动碰撞、传送门、基本画面、基本菜单/输入、独立发布。
- 每个 P0 项必须有可追溯证据：源码快照、构建日志、测试日志、截图或回读、发布包路径。
- 不要把目标系统塞进第一版：Forward+、TSR、DDGI、材质实例、GPU-driven、CSM、硬件 RT、D3D12/Vulkan 都不是首版门槛。
- 首版通过不等于 A–F 全量完成，也不等于三方签收。

### 0.1 最安全执行与日志规范（D28）

用户 20:57 要求“按照最安全的方式去规划，有日志会更好”。所有 Codex 工作流必须按以下规则执行：

1. **只读来源优先级**：原 Unity 项目（行为/资源/数值事实） > Source 源码（碰撞/运动语义） > 已冻结决策文档 > 当前 LuoEngine 代码。冲突时回到来源核对，不猜默认值，不凭聊天上下文覆盖文档。
2. **最小改动**：每项任务只改一个明确责任范围；先写任务编号、接口/文件清单和回滚点，再改代码。共享 ABI/宿主文件必须先登记调用方、字段/签名、生命周期和交还条件。
3. **源码冻结**：全量构建、GPU 回读、发布审计、首版签收前冻结生产源码。冻结期间不得写生产源码；发现任何变化立即以当前快照结束该轮并记录变化文件，不能把旧快照结果说成当前源码结果。
4. **逐批日志**：每批交接至少记录：本地时间、任务编号、来源 SHA-256、改动文件清单、构建命令与退出码、测试命令与退出码、截图/回读/日志路径、已知差异、下一责任方。无日志的“已完成”不作为证据。
5. **签收条件**：功能项必须“已实现 + 有证据”；数值项（128Hz、速度、hull、FOV、近平面、门放置射线等）必须“数值一致”；画面项写明差异等级。口头说明、定向测试通过、阶段预览都不能关闭首版门。
6. **失败处理**：同一任务失败两次或跨模块结论不一致时停下登记，不静默重试、不扩大范围、不把受限或未验证项改写成已通过。

---

## 1. P0 必须完成

### F0 独立启动与项目打开

- [ ] 独立启动器能启动，不需要 Unity Editor / Unity Player / Unity 运行库。
- [ ] 启动器能打开 LuoEngine 内的 LUO 项目。
- [ ] 运行路径不回退到 `D:\Unity\LUO`。
- [ ] 项目缺失、路径错误、初始化失败时不崩溃，有可读错误提示和返回入口。
- [ ] 关闭启动器和游戏时不残留阻塞进程。

验收：

- 从 `Out/release/LuoEngine` 启动。
- 复制到含空格/中文路径后仍能启动。
- 提供 `window.log` 或同等窗口日志。

### F1 一个可玩的演示路径

必须存在一条明确路径：

```text
Launcher → LUO 项目 → 主菜单 → 章节/关卡 → 进入场景 → 角色可操作 → 暂停/重试/返回
```

- [ ] **第一关固定为 `Assets/_Recovery/0.unity`**，必须从菜单进入并游玩这张图，不能用 Test_A/B/C 或 PortalLab 替代。
- [ ] 第一关必须保留原场景对象与布局：Plane / Plane (1)、Cube / Cube (1)～Cube (6)、Directional Light，以及 `Assets/Ridah/RidahPlayer/Prefabs/Player.prefab` 实例。
- [ ] Player 实例出生点按原场景约 `(-4.23061, 0, 0.48611)`，玩家名 `Player`，`mode=2`；重试必须回到该出生点。
- [ ] 场景里的静态几何碰撞必须存在：地面可站立，Cube 墙体/平台能阻挡，不穿墙不掉地。
- [ ] 传送门演示仍按 F3 执行：可在第一关内加固定门对，或另走 PortalLab；但第一关本身按原图加载，不能被测试场景替换。
- [ ] 能从菜单进入、暂停、恢复、重试、返回。
- [ ] 场景加载失败可恢复，不挂死。

验收：

- `0.unity` 必须作为“关卡 1 / 第一关”出现在章节/关卡目录；进入后场景标题或 HUD 标明这是第一关。
- 截图/录屏能看出第一关的原图模型和 Player 出生点，角色在其中移动碰撞。
- 托管流程测试通过。
- 真实窗口能走完整条路径。
- 记录当时的源码快照与发布包哈希。

### F2 角色移动与碰撞（用户明确要求，首版必须有）

> “引擎自己的方式”的准确定义见 `FINAL_ENGINE_PLAN.md` §14.4：不复制 Unity 组件对象模型；每项落到引擎数据字段（SceneObject.Properties / GameSettings / level JSON）或游戏层专用 C# 系统（SourcePlayer / PortalViews / PlayerHud / PlayerControlBindings 等）或原生 ABI。

- [ ] **Player 预制件按“玩家总装”处理，不能简化成单一胶囊；首版要求全部实现，不能用“核心子集”降格**。预制件里的组件与脚本设置必须全部用引擎自己的方式实现。
- [ ] 碰撞必须走原来源码方式：Source/GOKZ 128Hz，hull + ClipVelocity + TryPlayerMove + StepMove + 原版 trace；不是“差不多能挡住”的通用胶囊。
- [x] **【D33 硬门槛】静态世界碰撞 Source 原生 BSP/brush + plane/hull trace**——已实现：`SourceBrushWorld.cs` 移植 `CM_ClipBoxToBrush`，静态 Box/Triangle 生成凸 brush，`SourcePlayer.Trace()` 已切换；Jolt 静态命中被过滤。单元 12 项 + 第一关 E2E（站立/移动/撞墙）通过。
- [x] **【D33】逐 tick 对照证据**：已完成，见 `Out/D33-StaticTrace-Differential-20261222-01/`（静态）与 `Out/D33-Collision-Differential-20261223-01/`（全碰撞范围，`differential.json` + README）。以 CS:GO `CM_ClipBoxToBrush<false>`（`cmodel.cpp:1511`）与 `CM_TestBoxInBrush`（`:1698`，均固定 SHA）为权威 oracle，与 `SourceBrushWorld` 在**同一批 brush 平面**上对照：静态角落/薄墙/斜面/台阶、不规则 Mesh/Sphere/Capsule、Dynamic Box/Kinematic 平台共 9 场景，sweep fraction 误差 0、法线点积 1.0、overlap 失败 0；真实 `SourcePlayer` 逐 tick 记录位置/速度/grounded/hit normal/ground body；Jolt 碰撞查询计数 0（`GetPose` 仅动态/运动学物体）。Unity 编辑器未安装，逐 tick 的 Unity 运行对照以该 C++ 权威算法 oracle 替代；运动数学的 Unity 源码对照由 `compare_*.py` 系列覆盖。静态查询已不经过 Jolt ShapeCast。
- [x] **【D33】Jolt 职责严格限定在动态物体/碎块**；静态 trace/Overlap 已不交给 Jolt。SourceBrushWorld 现覆盖静态/动态/运动学与 Box/Mesh/Sphere/Capsule 不规则形状，动态 brush 每步从 Jolt 上一 tick 位姿刷新；SourcePlayer 全部 solid Trace/Overlap 与门户 hull 查询（`IHullQuery`）走 brush；动态 Mesh 由 Jolt 刚体求解（`LuoPhysicsAddMeshEx`）。动态物体与玩家的阻挡关系由 brush 实现。
- [ ] 传送门沿用原项目现行 **RT 递归门视图**，基本不重写：deepest-first RT、门面采样下一层、近平面裁剪按原项目；碰撞/穿越仍用 CSGO 源码语义。
- [ ] 相机按运行时设置实现：CSGO 垂直 FOV 73.73979、far 1000、默认近平面 0.01、门激活时 0.01905、灵敏度与 aimpunch 等脚本设置按原项目值。
- [ ] 必须产出 `PlayerPrefabInventory`：共 37 个 MonoBehaviour、17 个嵌套 PrefabInstance，逐项标“已实现/待实现”，**首版必须全部“已实现”**；不能静默丢弃任何组件或设置。
- [ ] 可见窗口里角色能通过键鼠移动。
- [ ] 保留 GOKZ/Source 128Hz 运动：地面移动、空中控制、跳跃、摩擦、预加速、蹲/站切换。
- [ ] 角色与静态世界碰撞：墙、地面、台阶、坡面不能穿。
- [ ] 角色与 Jolt 动态物体至少能形成基本阻挡；复杂推箱/移动平台可后续。
- [ ] 相机跟随、视角旋转、出生点、重试位置正确；第一关按 `0.unity` 的 Player 出生点 `(-4.23061, 0, 0.48611)` 复位。
- [ ] 不出现掉地、卡墙、瞬移、翻滚失控。

验收：

- 现有 SourcePlayer 单测与 128Hz 对照继续通过。
- **【D33】静态世界 Source brush trace 的逐 tick 对照证据**：已交付 `Out/D33-StaticTrace-Differential-20261222-01/`（静态）与 `Out/D33-Collision-Differential-20261223-01/`（静态/动态/运动学/不规则 + Overlap）—— CS:GO `CM_ClipBoxToBrush` / `CM_TestBoxInBrush` oracle vs `SourceBrushWorld`，9 场景 sweep fraction 误差 0、法线点积 1.0、overlap 失败 0；真实 `SourcePlayer` 逐 tick 记录位置/速度/grounded/法线/ground body；Jolt 碰撞查询 0、`GetPose` 仅动态/运动学物体。证据方法/边界见各目录 README。
- 真实窗口键鼠输入探针通过：按住移动、松开停止、跳跃、视角旋转、 Escape/暂停。
- 至少一段截图或录屏能看出角色真的在场景里移动和碰撞。
- 交付 `PlayerPrefabInventory`：列出 Player 预制件全部脚本/嵌套预制件及组件/脚本设置，逐项标“已实现/待实现”；首版必须为全部“已实现”，证明没有把预制件当成单胶囊，也没有遗漏设置。
- 一致性按三层验收（见 FINAL_ENGINE_PLAN.md §14.8）：行为/功能语义=逐项有证据；数值/手感（128Hz、速度、近平面、FOV、hull）=数值一致；逐像素画面=首版不承诺但写明差异。清单要标每项的“引擎实现位置 / 一致性等级 / 证据路径”。

### F3 传送门（用户明确要求，首版必须有）

第一版必须实现**武器本体和用户的换武器系统**，玩家必须能自己放门并穿越；固定门对不能替代这一条。未挂/未导出的额外武器继续按完整范围补齐，但“武器不进第一版”已被 D26 明确废弃。

> **D24/D25 更新（2026-12-20 20:24）**：D24 原写“固定门对即可、武器放置不进首版”，用户明确纠正：**武器要放置，我要自己放置传送门才行**。因此固定门对 `luo.portal-lab` 只保留为辅助夹具，不再作为首版唯一验收。首版硬门槛是玩家用鼠标左/右键自行放置两个门并穿越。最小链路按原 `PortalPlacement.cs` / `Portal.cs` / `PortalPair.cs`：250 UU 视线射线、PlacementMask、准星状态、朝向/贴墙、overhang/intersect/overlap/back-clearance、旧门重放、成对后才开洞、RT 门面与穿越。现有 `Out/WindowCaptureRun-20261220-r01/captures/portal/` 只证明固定门对穿越，不能替代玩家放门验收。**D26 修正：武器本体和换武器系统也属于第一版硬门槛，不得再写“武器不进第一版”；未挂/未导出的额外武器继续按完整范围补齐。**

- [ ] 玩家必须能用鼠标左/右键自行放置两个传送门并穿越；固定门对实验场只作辅助回归，不能替代此项。
- [ ] 换武器系统必须可用：径向 `RingMenu` 8 段扇形、鼠标角度选中、子环、点击触发 `RingElement.events`；`PickupAction` 的 `PutIntoMenu / CleanAll / AddElement / SetActive / DropItem / SetTrigger` 全部按原项目语义实现。
- [ ] 至少原 Player 预制件已挂武器链可用：PortalGun / PortalPlacement、MagnetGun / Magnetor、LaserWeapon / Glow / LaserSpark；能实际切换、手持、开火/放门，并有可见窗口证据。
- [ ] 门洞画面能正确渲染：stencil/裁剪/斜裁剪/视口比例正确，不黑屏、不严重错位。
- [ ] 玩家能穿越门：位姿和速度变换正确，穿越后不卡墙、不掉出世界。
- [ ] 远端角色碰撞可用：门后角色能被看到并能被碰撞查询识别。
- [ ] 递归视图至少 1 层稳定；2 层若有明显问题可关闭。
- [ ] 主视图和门洞视图传递同一投影/阴影集合，`NonShadowCasters` 不丢失。

验收：

- PortalHost / PortalViews 严格回读通过。
- 真实窗口里能看到门、穿过门、穿越后继续移动。
- 证据写明门对来源、视图数量、递归层数和已知差异。

### F4 菜单、HUD、设置

> **D23 追加（2026-12-20 20:16）**：主菜单不是可选项，用户明确“我项目有的都该有”。用户确认独立版菜单 UI 目前与原项目一致。生产窗口 `Out/WindowCaptureRun-20261220-r01/captures/menu/main.png` 与原版 `Tests/Gameplay/Evidence/OriginalMenuParity-2026-12-20-r01/home.png` 均为 1280×720，布局与素材一致；RGB MAE 为 `2.00061 / 1.52045 / 1.17565`，差异集中在左侧文字抗锯齿区域，属于**视觉一致而非逐字节相同**。章节 `/catalog.png`、设置 `/settings.png`、暂停 `/pause.png` 也已有生产窗口截图；页面状态不同会导致像素差，不能据此判 UI 不一致。F4 仍需完成真实输入、设置持久化和返回路径签收。

主菜单逐项清单（D23，防漏）：

| 原项目功能 | 引擎实现位置 | 证据 | 当前状态 |
| --- | --- | --- | --- |
| 主菜单壳、七项导航、原版中文标签 | `LuoGameModule.ShowMain`、`HomeMenuPresentation`、`MenuArtwork`、`ScreenPresentation`、`Levels/MainMenu.json` | `Out/WindowCaptureRun-20261220-r01/captures/menu/main.png` | 视觉一致；真实输入待签 |
| 章节目录、分类、搜索、分页、进入设置 | `CatalogBrowser`、`LuoGameModule.CatalogBrowser` | `captures/menu/catalog.png` | 画面已出；输入/状态待签 |
| 设置页与草稿应用/取消 | `LuoGameModule.ShowSettings`、`SettingsMenu`、`GameSettings` | `captures/menu/settings.png` | 画面已出；持久化待签 |
| 关于页 | `LuoGameModule.ShowAbout` | `AboutMenu-2026-12-20-r01` | 已实现；逐像素待签 |
| 暂停、恢复、重试、返回确认 | `ConfirmAction`、`CheckpointMenu`、`LuoGameModule.Secondary` | `captures/menu/pause.png` | 画面已出；流程待签 |
| 退出确认与进度保存 | `LuoGameModule.ConfirmAction` | 游戏测试 | 已测；可见窗口待签 |
| 原版设置/进度/图鉴/按键导入 | `UnitySettingsImport`、`UnityProgressImport`、`UnityAtlasImport`、`UnityInputBindingsImport` | `Games/LUO/README.md` | 入口已实现；文件/UI 待签 |
| 字体、图标、设计区域与高亮 | `MenuArtwork`、`Tools/audit_menu.py`、`HomeMenuPresentation` | `OriginalMenuParity-2026-12-20-r01` | 已导出；动态文字待签 |

- [ ] 主菜单、章节目录、设置页、关于页能显示并操作。
- [ ] 设置项能保存/恢复：分辨率或渲染比例、阴影分辨率、SMAA/FXAA/TAA/Temporal 选择、音量。
- [ ] 游戏内 HUD 至少显示速度/计时/准星或等效信息。
- [ ] 暂停、恢复、返回章节有确认流程。
- [ ] 语言切换不崩溃。

验收：

- 菜单/设置/目录/关于页定向测试通过。
- 真实窗口点击或键盘选择能进入和返回。
- 设置重启后保持。

### F5 Deferred 画面与固定机位对照

- [ ] 当前 Deferred 主路径为默认，不切回旧 Forward 主路径。
- [ ] 第一关 `0.unity` 能用 Deferred 主路径出图，保留原图模型/方向光/Player 出生点。
- [ ] Test_A/B/C 固定机位仍作为 parity 证据出图，但不替代第一关。
- [ ] 材质、天空、IBL、SSAO、阴影按当前 parity 配置，差异逐项记录。
- [ ] 高精度 GBuffer 的 FXAA/SMAA 修复纳入当前快照。
- [ ] 不追求新增 TSR/DDGI/CSM；这些不是首版。

验收：

- `DeferredHost` / `DeferredSceneHost` 最新证据通过。
- 固定机位截图和 manifest 可追溯。
- 旧宿主逐像素基线若仍失败，必须在演示说明中明确写出差异范围，不能假装通过。

### F6 输入、焦点与恢复

- [ ] 真实窗口键盘输入可用。
- [ ] 鼠标视角旋转可用。
- [ ] 菜单点击、拖动、焦点切换不串输入。
- [ ] 暂停/恢复时输入状态正确释放。
- [ ] 加载失败、初始化失败、重试不挂死。

验收：

- `WindowInputProbe` 或同类探针通过。
- 记录真实窗口操作清单和结果。

### F7 音频与发布

- [ ] 游戏启动和菜单操作不因音频初始化失败崩溃。
- [ ] 至少测试音或当前已接线音频能从 Windows 音频流检测到。
- [ ] 生成自包含 Windows x64 发布包。
- [ ] 从独立目录运行，不依赖 Unity 和原工程路径。
- [ ] 发布前后源码快照一致；若审计期间源码变化，必须重跑。

验收：

- 发布日志、音频流日志、异目录复验日志齐全。
- 当前 `Out/release/LuoEngine` 必须是包含本轮修复的最终包。

### F8 演示说明页

完成后生成一个简短说明，放在 `Out/FirstVersionDemo-20261220/` 或同等目录：

```text
已看到什么
明确没看到什么
下一版补什么
怎么启动
按什么键操作
已知问题
证据路径
```

这一页是给用户看的，不只是给工作流看。

---

## 2. P0 完成信号

只有同时满足以下条件，才算第一版演示门完成：

1. F0–F8 全部勾选。
2. 根构建通过，0 error；warning 需记录原因。
3. 游戏测试、渲染 GPU 测试、托管桥接测试通过。
4. 独立发布包从 `Out/release/LuoEngine` 启动成功。
5. 真实窗口输入探针通过。
6. 角色移动/碰撞/传送门有可见证据。
7. 源码冻结快照与证据对应。
8. 在 `COORDINATION.md` 写明“第一版演示门完成”，并停止继续扩展功能，等用户查看。

---

## 3. 明确不作为第一版阻塞

以下项保留在完整范围，但不在本轮完成：

- **D26 修正：武器本体和换武器系统不再列为非阻塞项**。未挂/未导出的额外武器与完整玩法矩阵继续按完整范围补齐；但 Player 预制件已挂的 PortalGun / PortalPlacement、MagnetGun / Magnetor、LaserWeapon / Glow / LaserSpark 与 RingMenu / RingElement / PickupAction 换武器链属于 F3 硬门槛，不豁免。
- Player 预制件里已挂的 RingMenu / RingElement、PickupAction、ScreenshotCompanion、GameplayIngredients 事件动作、UGUI Text/Image 等嵌套内容与设置，首版必须全部实现，不阻塞豁免不适用于这些已挂在 Player 上的内容。**D27 单独豁免 Dialogue UI / SpeakSelfUI / DialogueTrigger / DialogSpeakSelf：当前简化自述对话不计入首版硬门槛，后续重做新对话功能。**
- Test1、完整粒子系统、完整材质矩阵、动态原版逐像素一致。
- 完整 Layer/Tag 运行时对象与 Prefab 层级覆盖。
- C++/C# 生命周期与错误恢复全量验收。
- 设备扬声器主观听感、完整声画同步。
- Forward+ 可选路径。
- TSR 类时域超分、STP。
- DDGI / 动态全局光照。
- 材质模板/实例、程序化材质。
- GPU-driven、indirect draw、bindless、HZB、逐视图 portal visibility graph。
- CSM、接触阴影、阴影图集、PCSS、硬件 RT 阴影。
- D3D12 / Vulkan。
- 三方最终签收。

---

## 4. 当前最需要补的缺口

基于 18:53 状态，当前离第一版最近的问题是：

1. 真实窗口键鼠/焦点/剪贴板仍未闭合，Codex 正在做 `WindowInputProbe`。
2. 旧宿主逐像素基线仍失败，需要明确差异或修复。
3. r05b 审计期间源码变化，需最终冻结后重跑。
4. 加载恢复生产合并仍需确认。
5. 门户当前多是隐藏窗口/回读证据，需要一条真实窗口可玩路径。
6. 还没有给用户看的“第一版演示说明页”。
7. 第一关尚未固定为 `Assets/_Recovery/0.unity`：需把该图、原图模型/碰撞、Player 预制件和出生点接入关卡目录与可玩路径。

---

## 5. 给 Codex 的执行顺序

执行前先按 §0.1 建立逐批日志和冻结快照；建议按这个顺序收口，不要跳到新功能：

```text
1. 真实窗口输入探针通过
2. 加载恢复与确认框生产合并
3. Deferred 最新精度修复纳入发布
4. 第一关 `Assets/_Recovery/0.unity` 接入关卡目录，原图模型/碰撞/Player 预制件/出生点可用
5. PortalLab 或固定门对的可见窗口演示路径打通
6. 冻结源码快照
7. 根构建 + 游戏测试 + GPU 测试 + 发布审计
8. 生成 Out/FirstVersionDemo-20261220 说明页
9. 在 COORDINATION.md 记录第一版演示门完成并停下
```

> 完成后请等用户看，不要因为还有后续功能就继续自动扩展。

## 2026-12-20 19:47 · 第一关阶段结果

游戏工作流已交还 `luo.first-level` 的目录入口、九个原场景网格及碰撞、出生点和模式接线。[证据](../Tests/Gameplay/Evidence/FirstLevelFromMenu-2026-12-20-r01/manifest.json)记录独立来源核验、Jolt 与宿主流程以及隐藏 GPU 回读。四个原材质引用暂未解析，现保留 GUID 并使用中性材质。完整 Player 功能清单、原版动态画面对照、真实窗口与最终发布审计仍待完成，首版门保持未签收。请按 [COORDINATION.md](COORDINATION.md) 的分工继续。
## 第一关与界面验证进展

第一关的九个静态对象、出生点、运动模式和菜单进入已有来源核对与自动测试。关卡名随场景显示在宿主窗口标题，图形 HUD 保留原版面板并移除额外常驻状态行。窗口标题探针已通过，真实窗口输入与发布包仍由集成复核。

第一关的天空和环境探针使用 Test_A 近似资源，四个材质引用未解析。原有的简化自述对话原型按 D27 不计入首版验收，后续需要新对话系统，不再继续打磨该原型。内置精灵的独立发行权限尚未确认。

[本轮证据](../Tests/Gameplay/Evidence/DialogueSliceAndFirstLevel-2026-12-20-r02/manifest.json)记录源码、构建、回归和隐藏画面。F1、F2 与完整 Player 仍保持未签收。

## 2026-12-20 · 游戏阶段复核

[玩家显隐](../Tests/Gameplay/Evidence/PlayerVisibility-2026-12-20-r02/manifest.json)已完成场景角色渲染、碰撞、配置保存与 GPU 回读验证。此项不代表完整 Player 或首版验收通过。后续工作按 [三方协调入口](COORDINATION.md)继续。

## 2026-12-20 · G-MAT-20261220-01

第一关一项材质已按 URP 来源完成导出与静态检查。GPU 对照探针未通过编译，本批按 D28 暂停并恢复探针。见 [批次日志](Gameplay-Batches.md)。首版材质画面门保持未签收。
