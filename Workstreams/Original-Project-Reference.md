# 原项目共同参考与 UI 一致性任务

## 共同来源

用户已打开原项目 `D:\Unity\LUO`。三个对话都以该项目当前保存的场景、Prefab、资源、脚本和 ProjectSettings 为来源。独立项目位于 `D:\Unity\LuoEngine`。原项目保持只读。已有代码、历史截图和独立引擎的截图各自证明不同事实。

2026-12-20 12:44 的 `D:\Unity\LUO\Logs\Editor.log` 记录加载 `Assets/Ridah/GameFramework/Scenes/MainMenu.unity`。`Library/LastSceneManagerSetup.txt` 在 12:43:55 也将该场景标为已加载和活动。EditorInstance 记录 Unity 6000.6.8f1，进程当时存在。CLI 的 Pipeline 查询未找到可连接服务器，因此未取得实时 Hierarchy、未保存的 Inspector 值或运行画面。以上场景记录属于日志和最近保存的编辑器状态。后续变化需要重新核对。无需改动项目设置、重启编辑器或进入 Play Mode。

`luo_project` 查询确认 `LuoApprovedMenuView.prefab` 被 `LuoMenuShell.prefab` 引用。后者由 `LuoGameUI.cs` 的 Resources.Load 路径加载。静态 GUID 查询不会发现动态加载。其他动态创建和未保存状态也需单独验证。

## UI 原始依据

| 页面或能力 | 原项目来源 | 验收重点 |
| --- | --- | --- |
| 主菜单 | `Assets/Ridah/GameFramework/UI/Menu/Prefabs/LuoApprovedMenuView.prefab`、`UI/Menu/Scripts/LuoApprovedMenuView.cs`、`LuoApprovedMenuItem.cs`、`UI/Menu/Art/Approved/` | 画面素材、品牌、字体、七个入口、焦点动画、鼠标与键盘、可用状态 |
| 关卡与预览 | `LuoGameUI.Approved.cs` 的 ApprovedChapters、菜单 Prefab、`Resources/LuoGameCatalog.asset` | 分类、搜索、列表、状态、预览占位或真实图、页码、收藏、进入和返回 |
| 设置与其他页面 | `LuoGameUI.Approved.cs` 的 ApprovedSettings、ApprovedAtlas、ApprovedRecords 及对应 Prefab | 标题、标签、行、滑块、下拉、说明、按键、应用与取消，状态与实际功能一致 |
| 游戏 HUD | `Assets/Ridah/RidahPlayer/Movement/GokzHud.cs`、玩家 Prefab 和 HUD 实例 | 显隐、字体、位置、计时、速度、输入、检查点、缩放与焦点 |
| 输入与设置 | `Docs/UI_AND_SETTINGS.md`、`Docs/CONSOLE.md`、输入动作资源 | 绑定、冲突、重绑定、持久化、暂停和控制台焦点 |

布局来源优先采用保存的 Prefab 和运行时覆盖逻辑。批准菜单使用 1672 × 941 设计区域，检查等比适配、裁切、宽屏、窄屏和中英文。字体、混合、光标和动画需要同机位原版画面复核。原版页面的每项控制均需对应真实行为。

## 三方工作

- 游戏工作流负责原菜单状态、场景目录、HUD、输入、设置、存档与事件的游戏侧映射。逐页对照原版行顺序、默认值、可用性和动作。标记独立版缺失的设置和功能。维护 `Games/LUO`、定向测试与游戏记录。
- 渲染工作流负责原素材、字体、透明度、色彩、纹理、材质、灯光、粒子、屏幕合成与多分辨率画面。使用生产路径回读，保存固定场景和机位的证据。对比原版需有来源与采样条件。
- 集成工作流负责对象、组件、Layer、Tag、物理过滤、场景和资源生命周期、宿主输入与构建。核对原场景和 Prefab 的实际覆盖值与引用，验证接口到运行的传递。临时接手文件的归属以协调日志为准。
- 三方每批工作在协调日志登记文件、来源、测试、证据、差异和下一责任方。跨工作流接口先登记，再按哈希合并。原范围保留，涉及受限功能的工作未完成时整体保持未签收。

## 当前 UI 事实

生产界面已接入屏幕绘制，修正了次级页面的原版黑底、品牌、标题栏、分类与搜索、列表行、预览占位、页脚和设置行控件。布局引用来源和测试见 `Tests/Gameplay/OriginalUiParity/VerifyOriginalMenuLayout.py`。GPU 回读证据见 `Tests/Gameplay/Evidence/OriginalMenuParity-2026-12-20-r01/`。

当前定向宿主测试 7 项通过，生产菜单黑屏探针通过，隐藏窗口采集了主页、关卡、设置和场景 HUD。画面回读证明生产绘制路径可见。原版实时像素、字体和动画对照未完成。独立版图形设置目前只有多重采样，原版的画质预设、渲染比例、相机抗锯齿、纹理过滤、阴影、环境光遮蔽、泛光及升频等条目需要逐项核对并接通实际能力。其他页面、控件、资源和所有场景继续按清单核对。整体 UI 一致性仍待验证。

## 核对与签收

运行 `python Tests/Gameplay/OriginalUiParity/VerifyOriginalMenuLayout.py --unity-root D:\Unity\LUO` 检查选定的 Prefab 基础矩形和独立版源码。测试不覆盖运行时覆盖和像素一致性。记录来源哈希、场景和实际输出。

每页记录原版和独立版的场景、资源、分辨率、语言、状态、截图、输入及预期差异。对比完成后验证动态布局、控制行为、持久化和返回路径。只有原版实际画面与功能证据齐全，才可将该页标为一致。需要实时 Editor 状态时先确认已有 Pipeline 能读取，无法连接时记为待验证。


## 2026-12-20 设置来源补充

原版批准设置见 D:/Unity/LUO/Assets/Ridah/GameFramework/LuoGameUI.Approved.cs。图形页包括质量预设、50–100% 渲染比例、关闭/FXAA/SMAA/TAA、各向异性、阴影、AO、泛光、MSAA 和升频。原版阴影低、中、高由 LuoRuntimeGraphicsOverrides.cs 映射至 1024、2048、4096 像素。ProjectSettings/QualitySettings.asset 默认索引为 2，其 High Fidelity 管线的主光阴影图为 4096。

原版升频显示 Auto、FSR、STP。LuoProgressAndSettings.cs 的 legacy 值 3 映射 FSR，值 2 映射 STP。当前独立渲染器有线性采样与 FSR1，STP 尚未实现。原版质量预设涉及完整管线配置，需逐项对照后再启用。

操作页中的旧版键盘布局、自动连跳、滚轮跳跃在原版批准菜单中带有旧版说明。原动作资源的 FirstRoom/Chose 默认 Tab，FirstRoom/Interact 默认 F。当前独立版交互默认 E，支持重绑定。原版音频页使用专用音量项，独立版目前使用通用效果音量。


## 2026-12-20 14:10 · 设置来源与实现校正

原版 Interact 默认 F 已映射到独立版，Choose 为 Tab。原版升频选项 Auto、FSR、STP 中，独立版 FSR1 已经经共享契约和宿主接线，Auto 使用线性回退，STP 暂禁用。旧记录中的 E 默认值与 FSR 待接线状态已被本批更新取代。

[固定帧对照 r06](../Tests/Gameplay/Evidence/OriginalSecondaryMenuParity-2026-12-20-r06/)使用原版批准预制体、生产派生输入及隔离编辑模式渲染，记录了资源和输入哈希。章节和图形设置的平均 sRGB 误差为 0.017777 和 0.017788。原版运行时的焦点、动画及多分辨率尚未对照。
