# 用户实机反馈执行请求（r64 · 2026-12-22）

> 来源：用户实际运行 `Out/FirstVersionDemo-20261221-preview-r64` 的 exe 后反馈。
> 适用规则：D28 —— 来源优先级 `原 Unity 项目 > Source 源码 > 已冻结文档 > 当前 LuoEngine 代码`；最小改动、单一责任、源码冻结、逐项证据、可回滚。
> 执行前提：先确认当前 Codex 批次已交还并解除冻结（`COORDINATION.md` 末尾）。本批只做下列三项，不扩展范围。

---

## UF-1 · 视角灵敏度与 Unity 不一致

**现象**：用户实机反馈"镜头灵敏度和我 Unity 里的完全不一样"。

**现状链路（只读核对，未改）**：
1. `Apps/Player/PlayerForm.cs:28-34` —— `mouseCapture.Read` 返回 `鼠标像素位移 × 0.0022f`。
2. `Apps/Player/PlayerForm.cs:281` —— `Look = menuInputActive ? Vector2.Zero : mouseLook`。
3. `Games/LUO/LuoGameModule.cs:294-295` —— `lookScale = LookSensitivity.Scale(settings.Sensitivity)`，默认 `Sensitivity=0.3` → `0.3×3+0.1 = 1.0`。
4. `Games/LUO/Movement/SourcePlayer.cs:394-400` —— `yaw += Look.X × lookScale × CameraSettings.HorizontalSensitivity`，pitch 同理。

**根因判断**：这不是写错一个数字，而是整条"像素 → 角度"链路尚未按 Unity 标定。`PlayerPrefabInventory.md` 已记"原项目 Mouse X/Y 轴配置灵敏度均为 0.1，全局默认灵敏度 0.3；物理鼠标单位与 Unity 帧时序仍待采样"。原版走 Unity Input 系统，单位体系与帧时序不同，不能直接套系数。

**请求（交给游戏侧 + 集成侧）**：
1. 先取来源事实：从原 Unity 项目读 `PlayerAiming` 的 Mouse X/Y、项目 Input Manager 轴设置、默认 sensitivity，记录文件与哈希。不要凭字段名猜行为。
2. 建立可复现标定：在独立版用固定鼠标像素增量（如 100 px）驱动，记录 yaw/pitch 变化（度），产出"像素 → 角度"对照表；与原版可测得的手感口径对齐。物理鼠标单位暂无法直接采 Unity 时，明确写出采用的替代口径与误差边界。
3. 只修改倍率链路（宿主 `PlayerForm.cs` 的系数、`LookSensitivity.cs` 的映射、`PlayerCameraSettings` 的横纵倍率中确需改动者），不动运动物理与碰撞。
4. 证据：标定对照表、改前/改后同输入角度回读、构建 0 error、相关回归通过。写明与原版一致的等级（行为语义 / 数值手感 / 逐像素）。

**验收**：同一固定输入序列下，独立版转角与标定目标在写明容差内一致；滑条 0.01–2 全程可复现；无物理键鼠环境须标注"模拟输入"边界。

---

## UF-2 · 角色落地没有声音

**现象**：用户实机反馈"角色落地没有声音，而之前项目里是有声音的"。

**现状（只读核对，未改）**：
- `Games/LUO/Movement/SourcePlayer.cs:809` 的 `Land()` 只处理 Vanilla 体力、GOKZ 斜坡修正、`lastLanding` / `landingVelocity` / `landingPre`，**没有任何播放音频调用**。
- `Games/LUO/Audio/` 只有 `notification.wav`、`ui.wav`；引擎全部 `PlayCue` 调用都是 UI 与通知音。
- 原 Unity 项目有 `Assets/Ridah/RidahAudio/Player/GrounTile.wav`，但静态 grep 未找到直接脚本引用，可能由 `AudioManager` 按资源名/配置触发。
- F7 的"音频通过"仅指音频流回读测试（注入测试音验证输出管道），**不等于游戏事件音效已接**。

**请求（交给游戏侧）**：
1. 先核对原版落地音的真实来源与触发条件：哪个组件/脚本、什么条件触发（每次落地 / 按落地速度阈值 / 区分地面材质）、音量与总线、是否也有脚步音。来源优先级同上，记录文件与哈希；不要假设 `GrounTile.wav` 就是落地音。
2. 将确认的音效资源接入引擎资源目录，在 `Land()` 或游戏侧落地事件处调用 `PlayCue`，走正确 AudioBus（Effects 或对应总线），音量按原值。
3. 加定向测试：落地事件触发一次、非落地不误触发、音量/总线参数正确；保留构建 0 error 与相关回归。
4. 证据：来源核对记录、资源哈希、事件测试输出、音频流回读（如可测）；实际听感标注"待人工确认"。

**验收**：实机能听到落地音且与原版触发条件一致；不引入 UI 音误触发。

---

## UF-3 · UI 具体问题（登记，暂不执行）

用户表示 UI 还有问题，但明确说"等我后面再去说要修改哪里"。**本批只登记，等用户提供具体清单后再开任务**。在此之前不要自行改动 UI，避免与用户预期不符。

---

## 明确不在本批

**编辑器界面不是第一版内容，不执行。** 依据：
- D21：文本数据可读写 + 可验证优先于 GUI 拖拽；GUI 编辑器只作可选前端（`FINAL_ENGINE_PLAN.md` §14.7，`工具/编辑器` 列为 P2）。
- D19：通用组件容器延后到首版之后。
- D31：编辑器属后续 P2 大方向。

当前只有游戏 exe、没有编辑器界面是**预期状态**，不是漏做。视角参数目前只能读代码/配置，属 D21 的既定取舍。若用户后续要把 GUI 编辑器提前，需单独开决策，不并入本批。

---

## 交接

- 游戏侧：UF-1 的第 1–4 项（运动/设置侧）、UF-2 全部、UF-3 登记。
- 集成侧：UF-1 的宿主鼠标单位部分（`PlayerForm.cs`），并在下次快照纳入经核对的改动文件；确认冻结快照与证据对应。
- 渲染侧：本批无任务。
- 三项都按 D28 逐项登记、逐项交还；任一未完成不得据此宣称首版签收。

## UF-1 执行记录

[来源、模拟结果与构建](../Out/G-LOOK-CALIBRATION-20261222-01/result.json)已完成。原版两轴为 0.1，默认设置下模拟 100 像素转动 10 度，旧宿主约为 12.605 度。换算已写入项目配置并由导出器读取。一个桌面像素等于一个 Unity 原始轴增量是模拟假设。实际设备、系统加速与帧时序的差异仍待测量。

## UF-2 执行记录

[原版来源与回归](../Out/G-LANDING-AUDIO-20261222-01/result.json)确认跳跃后接地播放原版音频。普通跌落和初始站地无声，盒体和 Jolt 测试通过。原生解码通过，实际听感待确认。


## G-LANDING-DEVICE-20261222-01 · 已交还

[游戏事件音频流测试](../Out/GameplayLandingDevice-20261222-01/audit.json)通过。当前托管游戏模块在盒体场景中实际跳跃并落地，调用 AudioSystem 后，当前进程流峰值为 0.158356，均方根为 0.008551。跳跃前峰值为 0.000031。构建零警告、零错误，来源哈希复核一致。

本次使用现有 r64 原生音频库。测试未验证物理听感，未改变系统音量。新测试位于 Tests/GameplayLandingDevice。下一次发布仍需使用冻结的新原生库复验。


## G-LANDING-DEVICE-R65-20261222-01 · 已交还

[复验](../Out/GameplayLandingDeviceR65-20261222-01/audit.json)通过。使用 r65 冻结候选的原生库，游戏模块在盒体场景中跳跃落地后，当前进程流峰值为 0.158386，均方根为 0.008551。跳跃前峰值为 0.000031。构建零警告、零错误，源码和发布输入核对均通过。

[源码核对日志](../Out/GameplayLandingDeviceR65-20261222-01/source-check.log)覆盖 1,898 个快照文件和 1,588 个发布输入。物理听感未验证，r65 完整游戏发布包尚未由本测试验证。

## UF-1 实测修正 · 2026-12-22 20:05（推翻 0.1°/count 假设）

在 Unity 6000.6.8f1 新建最小探针工程（InputManager Mouse X/Y 与原项目逐字段一致：sensitivity 0.1、type 1、axis 0；Cursor.lockState=Locked 与 PlayerAiming.Start 一致），对同一进程注入 `mouse_event` 原始计数并读 `Input.GetAxisRaw("Mouse X")` 累计值：

- 25×40 counts（共 1000）→ GetAxisRaw 累计 50.00（每发 40 counts = 2.000）
- 5×5 counts → 每次 0.250；2×200 counts → 每次 10.000；总计 425 counts → 21.25
- 结论：Unity 原版 `GetAxisRaw` 每原始计数恒为 **0.05**（=轴灵敏度 0.1 × 内部 0.5）。无加速曲线。
- 原版 `PlayerAiming.Update`：`xMovement(度) = GetAxisRaw × hSens(1.0) × (3s+0.1)`，默认 s=0.3 → **0.05°/count**。
- LuoEngine 此前 `mouseRadiansPerPixel=0.0017453` rad（0.1°/count）× `(3s+0.1)` → **2 倍过快**，与用户手感一致。

修正：`mouseRadiansPerPixel` 改为 0.0008726646259971648 rad（0.05°/count），涉及 `Games/LUO/LUO.luoproject`、`PortalLab.luoproject`、`Test1.luoproject` 及 D33 预览包副本。滑条 0.01–2 的线性映射 `(3s+0.1)` 两边一致。
