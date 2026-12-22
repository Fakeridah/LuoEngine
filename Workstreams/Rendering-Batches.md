# 渲染批次日志

以下记录按 D28 补记于 2026-12-20 21:05（Asia/Shanghai）。时间为交接登记时间，来源哈希来自各次验证时冻结的输入。此前未逐批预登记的接口和文件范围在此补齐。

## R-SPRITE-20261220-01 · 屏幕切片和 mip 采样

范围包括屏幕精灵公共契约、宿主转发及原生采样。`SceneScreenSprite.Mipmapped` 默认关闭，显式开启时经宿主传入新增的原生导出。切片和裁剪由调用方持有，提交时传给渲染器。已交还渲染生产文件。

- 来源 SHA-256 `4859BC5A5BDE0B18420A48B3E9AF56562856305CF3220F65A95F8F28DEFDE033`，对应[冻结源码清单](../Tests/Rendering/SpriteSliceHost/Evidence-2026-12-20-r07/sources.json)。原预制件 SHA-256 `1F3C5FA9ACB2D57F94FFD8CB4D6EEE515ED8C062F3B7161E9AE29829603339B4`。
- 改动涉及 `Engine/Managed/Luo.Engine/RenderContracts.cs`、`Engine/Managed/Luo.Rendering/Native.cs`、`Renderer.cs`、`ScreenSpriteLayout.cs`、`Apps/Player/RendererBridge.cs`、`Engine/Native/include/luo_api.h`、`Engine/Native/src/renderer.cpp`、`Engine/Shaders/Sprite.hlsl`、`Games/LUO/Content/UI/UnityBackground.png` 和 `Tests/Rendering/SpriteSliceHost/` 下的测试、探针及说明。
- 构建与测试 `& Tests/Rendering/SpriteSliceHost/RunSpriteSlice.ps1 -OutputRoot Out/SpriteSliceVerified-20261220-r07` 退出码 0。脚本覆盖生产原生库、捕获库、Player、测试宿主构建、导出检查和三种视口 GPU 回读。[归档日志及图像](../Tests/Rendering/SpriteSliceHost/Evidence-2026-12-20-r07/manifest.json)。
- `python -B Tests/Rendering/SpriteSliceHost/VerifySpriteSlice.py --check-current` 退出码 0，722 项来源一致。
- 几何探针曾发现小尺寸边距浮点误差，修正后验证通过。较早来源核对发现宿主文件被其他工作流修改，该轮结果仅对应原快照，后续来源见 r07。
- 已知差异为完整动态场景尚未对照。Unity 内置图像的独立发行权限待确认。游戏侧已按 D27 保留旧自述原型的默认关闭设置。后续若恢复该原型，可透传并开启 `Mipmapped`。集成侧按当前状态冻结复验。回滚仅限所列渲染文件，使用先前[渲染候选快照](../Out/RenderingFinalCandidate-20261220-r01-stage)，保留其他工作流修改。

## R-CANVAS-20261220-01 · Unity 静态背景对照

- 来源 SHA-256 `A9377F3F078F3DD1D4F083EFDB5497D9FE6575C13A2F75C1EE39CC3118AB606F`，对应[冻结源码清单](../Tests/Rendering/UnityCanvasReference/Evidence-2026-12-20-r01/sources.json)。原生捕获库 SHA-256 `BE128CF04AE22A2C4341C3693FFDBA9BCA1F31796779E756009FB4B3B7918790`。
- 改动范围为 `Tests/Rendering/UnityCanvasReference/` 的隔离 Unity 探针、原生对照宿主、比较和来源核对脚本及说明。原生接口变更记录在上一批。
- Unity 隔离采集 `& Tests/Rendering/UnityCanvasReference/RunUnityCanvasReference.ps1 -UnityExe 'D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe' -OutputRoot Out/UnityCanvasReference-20261220-r04` 退出码 0。
- `& Tests/Rendering/UnityCanvasReference/RunComparison.ps1 -UnityResults Out/UnityCanvasReference-20261220-r04/result -CaptureDll Out/SpriteSliceVerified-20261220-r07/native/Release/LuoCaptureNative.dll -OutputRoot Out/UnityCanvasComparison-20261220-r04` 退出码 0。[归档图像、差异和日志](../Tests/Rendering/UnityCanvasReference/Evidence-2026-12-20-r01/manifest.json)。
- `python -B Tests/Rendering/UnityCanvasReference/VerifyUnityCanvasReference.py --check-current --recompute` 退出码 0，85 项来源一致。
- 固定 mip 0 的初始对照在 960 × 540 自述背景中有 780 像素误差超过 8，已登记并通过显式三线性采样修正。最终三种视口的最大 RGB 通道误差为 2、3、2，六组关闭切片的对照均被检测。仅覆盖静态背景。下一责任方为游戏侧接线和集成侧复验。探针文件可单独回滚。

## R-LIT-20261220-01 · 第一关通用材质基础色

- 来源 SHA-256 `579DF4C1C6EDA75E91CAF67B8257E258512E29EB512254BF04025F580E22D1EF`，对应[来源审计](../Tests/Rendering/FirstLevelLitMaterial/SourceAudit.json)。原场景 SHA-256 `7D9E5A3A39D12C4FFCB6A79621494FBB80C556F86292334D68C92F836B5E187E`，材质 SHA-256 `A79F6EE52F6C31FC482ABF73B04F915EA3DFF0CBFE8EE7351E4F5A57AA94E8F1`。
- 改动限于 `Tests/Rendering/FirstLevelLitMaterial/` 的来源记录、验证、Unity 探针、着色器和说明。未修改渲染生产接口。
- `& Tests/Rendering/FirstLevelLitMaterial/RunUnityLitProbe.ps1 -UnityExe 'D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe' -OutputRoot Out/UnityLitProbe-20261220-r02` 退出码 0。[GPU 读取及日志](../Tests/Rendering/FirstLevelLitMaterial/Evidence-2026-12-20-r01/manifest.json)。
- `python -B Tests/Rendering/FirstLevelLitMaterial/VerifySource.py --source-root D:/Unity/LUO` 和 `python -B Tests/Rendering/FirstLevelLitMaterial/VerifyRuntime.py --check-current` 均退出码 0。
- 初次探针因 `PackageInfo` 类型歧义编译失败，明确类型后通过。CPU 基础色 0.5 在 Unity 线性项目的 GPU 读回为 0.21404114。完整 URP 场景外观仍待核验。下一责任方为游戏侧材质映射和集成侧冻结复验。探针文件可单独回滚。

## R-F5-20261220-01 · r11 渲染证据对照（21:22，Asia/Shanghai）

只读核对 [r11 审计](../Out/ReleaseAudit-20261220-preview-r11/checks.json)与其图像、日志。生产文件未改，回滚点为 r11 冻结快照。来源清单 SHA-256 `277F00154CC1D9DB8886AB28B2C944FEC07A857AB25FB8EC0B8FFD0963D06111`，审计记录 SHA-256 `54D5C8976D65A3B78448A78590557A3CF1134D3C2F3683FDF0703607D7ECA97C`。

- Deferred 宿主构建、验证与六张固定机位图通过。六张相对既有宿主基线的最大通道误差均为 1，见[回读指标](../Out/ReleaseAudit-20261220-preview-r11/host-parity.json)。该基线与 Unity 原版对照分开记录。
- Test_A/B/C 的六个 Unity 固定机位比较中，归一化 sRGB 平均绝对误差约 0.00365–0.00470，超过阈值的像素占 0.37%–0.52%，见[指标与差异图](../Out/ReleaseAudit-20261220-preview-r11/unity-comparison)。
- Test1 的 Unity 对照整体误差约 0.00238，光照区域约 0.00783，光向量核对通过，见[日志](../Out/ReleaseAudit-20261220-preview-r11/test1-unity.log)。这项对照不替代第一关。
- 第一关的九个网格和出生点来源核对通过，见[来源日志](../Out/ReleaseAudit-20261220-preview-r11/first-level-source.log)和[窗口截图](../Out/ReleaseAudit-20261220-preview-r11/window-input/captures/first-level/spawn.png)。一项 Lit 来源已映射，另三项仍为中性回退。完整原版场景外观与动态画面尚未对照。
- 高精度 GBuffer 和抗锯齿已有各自的定向证据，r11 审计通过不代表每项设置均已逐像素对照。F5 继续保留差异记录。后续由游戏侧交付材质来源，集成侧在下一次冻结时复验。

本次执行只读清单解析与哈希读取，退出码均为 0。上述构建和测试退出码以审计记录为准。

## R-HUD-20261220-01 · 2026-12-20 21:34 登记

按 F4 补充 HUD 计时、速度和暂停状态的离屏 GPU 转换检查。仅修改 `Tests/Rendering/HudHost/Program.cs`、`VerifyHudHost.py` 和 `README.md`，不改生产接口或游戏逻辑。回滚点为[测试文件备份](../Out/HudTransition-20261220-r01-stage/sources.json)，清单 SHA-256 `FCF1DE4AEB745B301745051BF601541DD333A4BBC03E723C40AB81FA4A50BEFB`。测试使用现有 HUD 构建和渲染路径，生成独立输出。构建前后核对所用来源，发生变化时记录并结束本轮。测试不能证明真实设备输入。

### R-HUD-20261220-01 · 21:38 完成

[批次记录](../Out/HudTransition-20261220-r01/batch.json)记录构建、GPU 回读和独立核对命令，三项退出码均为 0。185 项来源在各步骤前后无变化，来源清单 SHA-256 为 `FE7AFBB4414008D483A9594A918DFF769C64D1BBEC2A5F9A1EDEC99045235953`。[图像与指标](../Out/HudTransition-20261220-r01/capture/manifest.json)清单 SHA-256 为 `C6FA16CDBACB3172157723856A3CF72924E77B944496A0DF6A089396F81D9909`。

三种视口的计时变化各有 353 个像素超过 8，速度变化各有 563 个。暂停和隐藏变化分别为 3,615 和 3,130 个。变化区域外均为 0，显示时间尚未变化时的画面差异为 0。核对器独立重算 12 组转换的像素数量和范围。原生捕获库与 r07 来源一致。

仅修改 HUD 测试和说明，生产源码未改。测试使用构造状态，真实设备输入与完整窗口交互仍由集成侧验证。下一责任方为集成，后续冻结可纳入本批测试文件。

## R-HUD-RUNTIME-20261220-01 · 21:40 登记

为 F4 验证实际 GameSession、HUD 生成、宿主桥接与 GPU 回读。新增范围仅限 `Tests/Rendering/HudRuntimeHost/`，生产文件只读。新目录可独立撤回，既有测试与生产文件保持不变。测试使用第一关、内存存储和模拟移动输入，窗口隐藏。来源 SHA-256 如下

- `Engine/Managed/Luo.Runtime/GameSession.cs` · `B145F45F330DF0691F781885E0122FEAF3DA1019CABBE94346CB9C79254B449E`
- `Apps/Player/RendererBridge.cs` · `D1A2D619B91AC7A3C2CB3519577BFC5D0984A05F0F1E799A579333E7D1CFF675`
- `Games/LUO/LuoGameModule.HudScreen.cs` · `510A2620EDF738908F7C8A0F30D62330F461C6E8D64BD7C4461F476275884B05`
- `Games/LUO/LuoGameModule.ScreenPresentation.cs` · `39D3A8B3FAD9CDF5EA6D9D3E5B7320A3A20077AE885A93C141B7EED414586B51`
- `Games/LUO/Gameplay/HudScreenPresentation.cs` · `FA4A76B34D26E5E3FA8924E815AB3FE57FA604A3078AF4247872B9FA039C2990`
- `Tests/Rendering/HudHost/Program.cs` · `3D1B995546AF51F7D1BD2AA2AC0060FA8E72D83FA5646434827F454AF77AEEAB`

冻结所用源码并核对构建与运行前后哈希。来源变化或测试失败时登记结果，按 D28 处理。

### R-HUD-RUNTIME-20261220-01 · 21:45 完成

[批次记录](../Out/HudRuntime-20261220-r01/batch.json)记录构建、运行和独立核对命令，均退出 0，运行前后来源无变化。来源 SHA-256 为 `32967DFB67105F4585684ACD1427784F04697B1A1D4522DB2D0BE454AAB1CDC3`。图像清单 SHA-256 为 `0C163524845EE2FB60B782B08664E5492D128D1C69C7B1D7855B749D19DD825D`。

通过实际 GameSession、HUD 生成及 RendererBridge，在第一关隐藏窗口模拟 32 个 128 Hz 移动 tick。计时由 00:00.00 变为 00:00.25，速度由 0 变为 231 u/s。[运行结果](../Out/HudRuntime-20261220-r01/capture/results.json)记录初始、移动和旧文字对照的变化像素，三组均无文字区域外变化。重复固定帧误差超过 1 的像素为 0。独立脚本从 PNG 重算指标。

[移动画面](../Out/HudRuntime-20261220-r01/capture/moving.png)和[无文字对照](../Out/HudRuntime-20261220-r01/capture/moving-no-text.png)保留。仅新增 `Tests/Rendering/HudRuntimeHost/`，生产文件未改。测试使用模拟输入、内存存储和固定渲染设置，真实设备焦点与完整原版画面仍待核验。下一责任方为集成。

## R-F4-GRAPHICS-20261220-01 · 21:48 登记

只读检查 F4 图形设置到原生渲染的接线。生产文件不改，既有源文件哈希如下

- `Games/LUO/LuoGameModule.cs` · `125B1DF5DFAA76031D276A64A8A361FF838709950603AE7CE0B7F694A1DC5E6C`
- `Games/LUO/LuoGameModule.SettingsMenu.cs` · `F73A7B939234A3D4A592CC9C9FDECEDCC65D371F434BB54C401C2432627E0B6D`
- `Games/LUO/Gameplay/SceneGraphicsSettings.cs` · `92093DB4B6924A81615D347F8DECA596DBC68373084039744CEE8C5FD353FD89`
- `Games/LUO/Model.cs` · `B5C0FD39E5C9404496682D7892B8BBB993027521391AF9A7BD31E118589D3C6D`
- `Engine/Managed/Luo.Engine/RenderContracts.cs` · `8A8F1ABC3ACA68FAA752D7BC13229C8293114E7BD4AD7947E03ADBF725D405FE`
- `Engine/Managed/Luo.Rendering/Renderer.cs` · `A146EC1B32F65617A091B6C5CA41986508770572990598FDE4B85B253ABDEAD5`
- `Engine/Native/src/renderer.cpp` · `0229509D2E09435BFD3928786234082C18A54EE451956CF928635AED6523CA16`
- `Workstreams/FIRST_VERSION_SCOPE.md` · `2549917761DF5F92E3DF4F4F4F141888261167EDBF0384EB82FFC42B12C74FF9`

发现游戏设置只接受自动与 FSR，公共契约另有 Temporal。F4 的“Temporal 选择”与后续排除的 TSR/STP 需区分。按 D28 停止跨模块修改，仅复核既有渲染证据并登记差异。回滚点为本批开始时的生产来源。

### R-F4-GRAPHICS-20261220-01 · 21:49 暂停登记

[核对记录](../Out/GraphicsAudit-20261220-r01/batch.json)中，`python -B Tests/Rendering/TemporalUpscaleHost/VerifyTemporalUpscale.py --check-current` 退出 1。归档图像指标核对后，当前来源检查发现 6 项哈希变化。详见[错误日志](../Out/GraphicsAudit-20261220-r01/verify.log)与[差异清单](../Out/GraphicsAudit-20261220-r01/source-drift.json)。六项当前哈希均与 SpriteSlice r07 源码清单一致。旧时域证据不能直接作为当前源码的通过证明。

F4 列出 Temporal 选择。公共 `SceneUpscalingMode.Temporal` 和原生重建路径存在，游戏的设置读取、菜单和 `SceneGraphicsSettings.Apply` 目前仅映射自动与 FSR。TAA 是独立的抗锯齿选项。Unity STP 与 TSR 类时域超分按首版排除项单独处理。按 D28 登记跨模块差异，本批停止修改与重试。游戏侧负责核对 F4 的 Temporal 选项和持久化接线，集成侧负责冻结后验收，渲染侧负责对应版本的 GPU 证据。

## R-TEMPORAL-CURRENT-20261220-01 · 21:52 登记

旧归档当前来源不匹配，前批已停止。单独建立当前渲染源码快照，构建捕获库并用既有桥接探针验证 Temporal 升频。范围仅为渲染测试脚本及文档，生产源码和游戏设置不改，不重跑旧归档核对。新增脚本可独立撤回，回滚点为本批前的测试目录状态。关键来源

- `Engine/Native/src/renderer.cpp` · `0229509D2E09435BFD3928786234082C18A54EE451956CF928635AED6523CA16`
- `Engine/Shaders/Lit.hlsl` · `81A9CFF623B7FC40BFF7DA71AE930D9DB20504A56FCD13A5DDA4E3C02DB9BA65`
- `Engine/Managed/Luo.Rendering/Renderer.cs` · `A146EC1B32F65617A091B6C5CA41986508770572990598FDE4B85B253ABDEAD5`
- `Engine/Managed/Luo.Engine/RenderContracts.cs` · `8A8F1ABC3ACA68FAA752D7BC13229C8293114E7BD4AD7947E03ADBF725D405FE`
- `Apps/Player/RendererBridge.cs` · `D1A2D619B91AC7A3C2CB3519577BFC5D0984A05F0F1E799A579333E7D1CFF675`
- `Tests/Rendering/TemporalUpscaleHost/BridgeProbe.cs.template` · `104503DAA941CFC814ABE2BB2FBCC845FDB13DA8E0DA65443A1667E49AC32B2D`

输出使用新目录，冻结副本与原来源前后核对。若来源变化或构建失败则登记并停止。

### R-TEMPORAL-CURRENT-20261220-01 · 完成

[批次记录](../Out/TemporalCurrent-20261220-r01/batch.json)使用当前来源隔离构建原生捕获库与生产桥接探针。82 项来源清单 SHA-256 为 `4F3E8275D1AF953190FEC04E3432A195253F5D4AF86E9EE6DCD364756603DCF4`。配置、原生构建、托管构建和 GPU 探针均退出 0，每步来源变化均为 0。结束后核对当前文件与冻结副本均无差异，原生库、探针和三张图像哈希匹配。

合成场景的 8 帧累积图与首帧有 2,638 个像素的最大 RGB 通道差值超过 8，和线性升频相比有 3,181 个。独立 PNG 重算匹配，显式清理历史、切换升频模式和清除渲染计划检查通过。图像见[稳定帧](../Out/TemporalCurrent-20261220-r01/host/temporal-stable.png)、[首帧](../Out/TemporalCurrent-20261220-r01/host/temporal-first.png)与[线性对照](../Out/TemporalCurrent-20261220-r01/host/linear.png)。

本批仅新增 `Tests/Rendering/TemporalUpscaleHost/RunCurrentBridge.py` 和交接记录，未修改生产源码。结果覆盖原生渲染与生产桥接的合成场景，游戏设置入口、持久化、真实动态场景画质与多设备表现仍待验收。旧 r02 当前来源核对失败记录保留。游戏侧核对 F4 设置接线，集成侧按新冻结版本复核。

## R-TEMPORAL-ARCHIVE-20261220-01 · 登记

为当前 Temporal 批次补充只读归档核验工具，检查来源清单、冻结文件、构建产物、图像哈希与像素指标。可选核对当前来源。仅新增独立脚本和使用说明，不修改已冻结文件或重跑 GPU。回滚点为新增脚本前的测试目录状态。

### R-TEMPORAL-ARCHIVE-20261220-01 · 完成

新增 `Tests/Rendering/TemporalUpscaleHost/VerifyCurrentBridge.py`，SHA-256 为 `6ECD5BAD98A36D14BC62549DF8E579346281B24610A4957A6F207C78184EB246`，并更新该目录 README。使用 `python -B Tests/Rendering/TemporalUpscaleHost/VerifyCurrentBridge.py --batch Out/TemporalCurrent-20261220-r01 --check-current`，退出 0。[核验日志](../Out/TemporalCurrent-20261220-r01/archive-verify.log)保存结果。

归档的来源清单、82 项冻结文件、当前来源集合、原生库、探针、三张图像与日志指标均核对通过。核验重算像素差并核对探针报告的重置结果。生产文件与原有构建产物未修改，未再次运行 GPU。后续集成可用同一命令检查当前来源。

## R-FIRST-LEVEL-REFERENCE-20261220-01 · 登记

为 F5 建立首关同机位编辑模式参考。仅新增渲染探针与验证脚本，使用已有隔离 Unity 副本和生产游戏会话相机姿态。原工程只读，不进入 Play Mode，不控制桌面，不改游戏与共享生产文件。隔离副本将新增专用 Editor 探针及其 Unity 元数据，原有输出保持不变。若来源漂移、原版依赖不匹配或构建失败，登记后停止。

关键来源 SHA-256

- `Games/LUO/Content/first-level-camera.json` · `46F4803B3891E7BD23EA7090C95B2A2F16B3AE062AF7CEBA42FFBCEFE2721DD4`
- `Games/LUO/Levels/FirstLevel.json` · `F2241657D61AE067F6A12DFBEBDC167790F418D2375209D4029393D70A93EAB1`
- `Apps/Player/RendererBridge.cs` · `D1A2D619B91AC7A3C2CB3519577BFC5D0984A05F0F1E799A579333E7D1CFF675`
- `Tests/Rendering/UnityReference/Editor/LuoReferenceCapture.cs` · `F3E006A65CE4476377C3A40C1E1718ADA68CE61FD9E23CFE0AA772B74A71E53A`
- 原场景 `Assets/_Recovery/0.unity` · `7D9E5A3A39D12C4FFCB6A79621494FBB80C556F86292334D68C92F836B5E187E`

原生捕获库与物理库核对 SpriteSlice r07 来源及产物。冻结托管与游戏来源，记录命令、退出码、图片及依赖核对。参考使用同一姿态和投影，编辑模式缺少游戏运行时脚本更新。像素差异只作描述，首版画面仍需人工审阅。

### R-FIRST-LEVEL-REFERENCE-20261220-01 · 失败并停止

[批次](../Out/FirstLevelReference-20261220-r01/batch.json)中托管构建和原生采集退出 0，Unity 退出 1，来源变化均为 0。Unity 编译报 CS0103，探针缺少 UnityEngine.Rendering 命名空间，见[错误日志](../Out/FirstLevelReference-20261220-r01/unity-editor.log)与[失败记录](../Out/FirstLevelReference-20261220-r01/failure.json)。[相机姿态](../Out/FirstLevelReference-20261220-r01/pose.json)和[独立版画面](../Out/FirstLevelReference-20261220-r01/native.png)已生成，尚无原版参考，不计算对照结论。

## R-FIRST-LEVEL-REFERENCE-20261220-02 · 登记

r01 的编译失败已登记。仅修复渲染探针缺少的 UnityEngine.Rendering 引用，保留 r01 冻结副本与错误日志。已核对隔离副本中本批自建探针 SHA-256 为 `627A6A135EECB12BD125E1EB1F5085899BB03209E283BBA45BF37A45196E8555`，只更新这一文件，保留其元数据。运行脚本的批次编号同步为 02。重新使用全新输出目录和源清单，仍按 D28 停止处理来源漂移或失败。

### R-FIRST-LEVEL-REFERENCE-20261220-02 · 采集完成，画面差异待查

[批次](../Out/FirstLevelReference-20261220-r02/batch.json)的托管构建、原生采集与隔离 Unity 编辑模式采集均退出 0，884 项来源无变化，清单 SHA-256 为 `A8F78005A9369F61C973E6CD32D77674538C75401BD41742BDF832158D400D9A`。194 项 Assets 依赖及对应元数据与原项目一致，另有 46 项包或内置依赖未逐文件核对。场景及项目设置的来源哈希已记录。

[独立版](../Out/FirstLevelReference-20261220-r02/native.png)和[Unity 参考](../Out/FirstLevelReference-20261220-r02/unity.png)使用同一位置、旋转和投影，640 × 360。固定画面 RGB 平均绝对差为 7.60 / 33.42 / 52.47，111,717 像素的最大通道差超过 8。天空接近，画面下半部颜色差明显。采集成功未证明首关画面一致。Unity 编辑模式未执行运行时脚本。下一步隔离场景几何与后处理对差异的影响。

## R-FIRST-LEVEL-ISOLATION-20261220-01 · 登记

r02 同机位参考显示下半幅差异。新增独立 Unity 编辑模式探针，在 r02 固定姿态下分别采集正常、关闭后处理、关闭场景 Renderer 与两者都关闭的画面。使用同一场景与相机模板，检验色差来自几何、后处理或天空。只改新探针和文档，原项目与既有批次保持不变。隔离副本仅新增此探针与元数据。若来源或依赖发生变化则记录并停止。

基准[批次](../Out/FirstLevelReference-20261220-r02/batch.json) SHA-256 为 `417151DE03EC7BF622868C872A2C0C8F798FB5B7397F2EE0300A48024F0044F4`。基准相机与[Unity 依赖清单](../Out/FirstLevelReference-20261220-r02/unity-info.json)固定。核对原项目与隔离副本的资源和元数据，结果只说明该编辑模式画面。

### R-FIRST-LEVEL-ISOLATION-20261220-01 · 完成

[隔离批次](../Out/FirstLevelIsolation-20261220-r01/batch.json)退出 0，来源无变化。正常画面与 r02 参考逐像素一致。关闭后处理有 217 个像素最大通道差超过 8，关闭场景 Renderer 有 111,717 个。无后处理时关闭 Renderer 的差异为 111,672 个。见[无几何](../Out/FirstLevelIsolation-20261220-r01/no-geometry.png)与[无后处理](../Out/FirstLevelIsolation-20261220-r01/no-post.png)。

画面差异与场景几何有关。下一批读取该视点地面实际材质、光照和探针状态，判断原版资源与独立版输入之间的差异。

## R-FIRST-LEVEL-GROUND-20261220-01 · 登记

使用隔离 Unity 编辑模式，在 r02 固定姿态向下采样地面，仅读取命中地面的材质、光照与探针状态。对照已冻结的游戏地面输入与原版参考，判断差异归属。新增独立探针和运行脚本，原工程与生产文件只读。若地面未命中、来源变化或编译失败则登记停止。

### R-FIRST-LEVEL-GROUND-20261220-01 · 失败并停止

[批次](../Out/FirstLevelGround-20261220-r01/batch.json)的 Unity 退出 1，来源无变化。编辑模式射线未命中 y=0 的地面碰撞体，见[日志](../Out/FirstLevelGround-20261220-r01/unity-editor.log)与[失败记录](../Out/FirstLevelGround-20261220-r01/failure.json)。此结果无法证明地面没有 Renderer。下一批直接检查覆盖视点的平面 Renderer 边界，读取材质。

## R-FIRST-LEVEL-GROUND-20261220-02 · 登记

r01 的射线未命中碰撞体。新批按地面 Renderer 的世界边界筛选覆盖视点、接近 y=0 且面积足够大的平面，读取其材质。仅更新自建探针与运行脚本，隔离副本中原探针哈希已核对为 `D89F3FF81DB625B70DB7C958FACBAE7581F8EB6E9FC986FF7FD686DC2E3A4513`，保留元数据并更新。r01 的冻结来源和失败日志保留。若边界筛选仍失败则停止登记。

### R-FIRST-LEVEL-GROUND-20261220-02 · 失败并停止

[批次](../Out/FirstLevelGround-20261220-r02/batch.json)的 Unity 退出 1，来源无变化。边界筛选未找到符合条件的 Renderer，见[日志](../Out/FirstLevelGround-20261220-r02/unity-editor.log)与[失败记录](../Out/FirstLevelGround-20261220-r02/failure.json)。原场景 YAML 已确认地面对象名为 Plane，根变换位置为 (3.30417, 0, 3.65273)，缩放为 (100, 1, 100)。下一批按该场景对象和变换核对后读取材质。

## R-FIRST-LEVEL-GROUND-20261220-03 · 登记

按原场景 YAML 中明确的 Plane 根对象与变换校验读取其 Renderer 材质。前两批的物理与世界边界筛选均失败，保留日志。仅更新自建探针和运行脚本，先核对隔离副本探针与 r02 一致，再替换。原项目保持只读。

### R-FIRST-LEVEL-GROUND-20261220-03 · 失败并停止

[批次](../Out/FirstLevelGround-20261220-r03/batch.json)的 Unity 退出 1，来源无变化。重新核对 YAML 后，(3.30417, 0, 3.65273) 和缩放 (100, 1, 100) 的根对象名为 Cube。Plane 属于另一对象。地面为有厚度的立方体，顶面 y=0.5，解释了前两批筛选失败。保留[失败日志](../Out/FirstLevelGround-20261220-r03/unity-editor.log)与[记录](../Out/FirstLevelGround-20261220-r03/failure.json)。
 
## R-FIRST-LEVEL-GROUND-20261220-04 · 登记

下一批按根对象名称、位置和缩放共同核验地面。仅调整自建探针和批次号，核对隔离副本旧探针哈希后更新。

### R-FIRST-LEVEL-GROUND-20261220-04 · 完成

[地面采样](../Out/FirstLevelGround-20261220-r04/ground.json)与[批次](../Out/FirstLevelGround-20261220-r04/batch.json)退出 0，来源无变化。场景地面根对象的 URP/Lit 基础色为 sRGB (0.8, 0.4043, 0.0079, 1)，线性 RGB 为 (0.6038274, 0.1359019, 0.00061146)，没有基础色贴图或属性块。冻结游戏输入的地面基础色为 (0.5, 0.5, 0.5, 1)。这是首关颜色差异的已确认来源之一。

原版方向光线性 RGB (1, 0.9046614, 0.6724432)，强度 1，方向与游戏输入接近。地面无烘焙光照贴图。游戏导出需解析该地面的实际材质引用，按线性颜色契约写入；渲染侧不改全局色彩变换。下一批补查地面材质的金属度与光滑度。

## R-FIRST-LEVEL-GROUND-20261220-05 · 登记

补查同一地面 URP/Lit 的金属度、光滑度、表面与剔除设置，供游戏侧按实际材质导出。r04 已交接基础色。仅扩展自建探针，保留 r04 的来源与结果。隔离副本中的探针须与 r04 来源一致。

### R-FIRST-LEVEL-GROUND-20261220-05 · 完成

[完整地面材质采样](../Out/FirstLevelGround-20261220-r05/ground.json)与[批次](../Out/FirstLevelGround-20261220-r05/batch.json)退出 0，来源无变化。URP/Lit 金属度 0、光滑度 0.5、不透明、背面剔除、接收阴影，无基础色贴图。基础色线性 RGB (0.6038274, 0.1359019, 0.00061146)，alpha 1。来源清单 SHA-256 为 `AF5C2A7F50A1ED561C42CE036A6A4EFBD9758E042C7230222CDA1AB674E6219F`。

游戏侧按实际地面材质引用修正导出后，渲染侧可用同机位重建画面对照。原 r02 的画面差异与前三次探针失败记录保留。原项目及生产源码未改。

## R-FIRST-LEVEL-VERIFY-20261220-01 · 登记

为首关同机位对照补充独立归档核验，并让后续采集使用明确的新批次编号。核验读取冻结来源、图像哈希、相机姿态和像素指标。历史 r02 仍作为固定基准，工具更新会使其当前来源检查出现预期差异。仅修改渲染测试工具与文档，游戏生产文件保持只读。

### R-FIRST-LEVEL-VERIFY-20261220-01 · 完成

新增 `Tests/Rendering/FirstLevelReferenceHost/Verify.py` 与使用说明。采集脚本要求显式指定新批次编号，后续输出保存原生库副本，失败步骤记录状态。归档核验覆盖冻结来源、原生库、图像、相机和重新计算的像素指标。

[归档核验](../Out/FirstLevelReference-20261220-r02/verify-tool-v2.log)退出 0，884 项来源与参考指标匹配。[旧批次当前来源检查](../Out/FirstLevelReference-20261220-r02/verify-current.log)退出 1，采集工具与游戏工作流来源已变化。旧画面保留为历史基准，画面一致性未签收。

## R-FIRST-LEVEL-COLOR-PARITY-20261220-01 · 登记

在 r02 冻结游戏和固定机位中进行隔离颜色试验。只在探针内将地面基础色替换为 [r05 Unity 采样](../Out/FirstLevelGround-20261220-r05/ground.json)的线性值，比较替换前后与同一 Unity 参考图的差异。使用 r02 的冻结生产桥接与原生库，不改游戏源码和场景文件。若基准来源或构建产物不匹配则停止。结果用于区分导出颜色与剩余渲染误差。

### R-FIRST-LEVEL-COLOR-PARITY-20261220-01 · 完成

[隔离试验](../Out/FirstLevelGroundParity-20261220-r01/batch.json)构建与 GPU 回读均退出 0。原生基线与 r02 像素逐一一致，恢复颜色后也逐一一致。仅替换地面基础色后，和 Unity 参考的 RGB 平均绝对差由 7.60 / 33.42 / 52.47 降至 0.88 / 1.00 / 1.57，最大通道差超过 8 的像素由 111,717 降至 85。见[替换后画面](../Out/FirstLevelGroundParity-20261220-r01/native-corrected.png)和[Unity 参考](../Out/FirstLevelReference-20261220-r02/unity.png)。

此结果使用 r02 的固定旧机位与冻结场景，在探针内临时替换颜色。游戏生产导出尚需完成与当前出生配置的联合验证。渲染生产代码未改。

## R-FIRST-LEVEL-COLOR-VERIFY-20261220-01 · 登记

为地面颜色隔离试验补充只读归档核验。核对输入哈希、冻结来源、图像与像素指标，验证后写入交接。仅新增测试工具与说明。

### R-FIRST-LEVEL-COLOR-VERIFY-20261220-01 · 完成

新增 [归档核验工具](../Tests/Rendering/FirstLevelGroundParityHost/README.md)。`python -B Tests/Rendering/FirstLevelGroundParityHost/Verify.py --batch Out/FirstLevelGroundParity-20261220-r01` 退出 0。[核验日志](../Out/FirstLevelGroundParity-20261220-r01/archive-verify.log)记录重算指标。输入与冻结来源哈希、三张图像及恢复对照均通过。生产文件未改。

## R-FIRST-LEVEL-REFERENCE-20261220-03 · 登记

游戏侧 [地面颜色交还](../Tests/Gameplay/Evidence/FirstLevelGroundColor-2026-12-20-r01/manifest.json)后，以当前生产场景与桥接重新采集同机位参考。当前 FirstLevel.json SHA-256 为 `3D1844DD0CF4CDE14DE0A805C99FEBC6C82E2EF6619E7798394D560E5D6EA244`，地面颜色配置为 `D560BF0EB29860165F86DBE362787285B0D00B87536E37A7C8D50483C432F44A`。

使用 `python -B Tests/Rendering/FirstLevelReferenceHost/Run.py --output Out/FirstLevelReference-20261220-r03 --task R-FIRST-LEVEL-REFERENCE-20261220-03`，新输出保留原生库副本。游戏侧出生点另有来源待核，本批只验证当前生产导出和画面差异。来源变化或失败即登记停止。

### R-FIRST-LEVEL-REFERENCE-20261220-03 · 来源变化，停止

[批次](../Out/FirstLevelReference-20261220-r03/batch.json)的构建、原生与 Unity 进程均退出 0。Unity 结束时发现游戏侧新增 3 个出生配置与导出文件，来源复核失败，脚本按 D28 停止，退出 1。见[差异清单](../Out/FirstLevelReference-20261220-r03/source-drift.json)。冻结来源清单 SHA-256 为 `ED69468B3EA240C68A154089DA62E162E09382EDF23CE85A2639BCAC32A61558`。

图像保留为未签收的冻结产物。等待游戏侧完成出生配置交还后，使用新批次复采并核对当前来源。生产文件未改。

## R-SPAWN-REFERENCE-BOUNDARY-20261220-01 · 机位边界核对

按 [G-SPAWN-MAP 交接](COORDINATION.md)复核机位含义。`Tests/FirstLevelHost/Program.cs` 使用场景根坐标进行碰撞射线检查，没有相机采集。游戏地面颜色证据使用归档的固定诊断机位。`Tests/Rendering/FirstLevelReferenceHost/Program.cs` 从生产 GameSession 的 Camera 读取位置、旋转和投影，没有覆写相机。其 r02、r03 分别对应当时冻结的游戏来源。

游戏侧完成出生映射回归后，新的同机位采集将随生产会话使用嵌套移动位置。r03 来源漂移记录保留，实际新姿态尚未验收。

## R-FIRST-LEVEL-REFERENCE-20261220-04 · 登记

游戏侧已[交还出生映射](../Tests/Gameplay/Evidence/FirstLevelSpawnMapping-2026-12-20-r01/manifest.json)。重新冻结当前游戏与渲染桥接，以 GameSession 实际相机采集首关，Unity 编辑模式使用相同姿态。核对当前来源、原生库和参考依赖。集成侧仅更新窗口探针，渲染侧保持生产文件只读。

关键来源 SHA-256

- `Games/LUO/Content/first-level-player-spawn.json` · `6D0C3F9900B170EA37F5717999CC0DEF31DEF8480D73774FB92901EA00744CC2`
- `Games/LUO/Levels/FirstLevel.json` · `3D1844DD0CF4CDE14DE0A805C99FEBC6C82E2EF6619E7798394D560E5D6EA244`
- `Games/LUO/Content/first-level-ground-color.json` · `D560BF0EB29860165F86DBE362787285B0D00B87536E37A7C8D50483C432F44A`

运行 `python -B Tests/Rendering/FirstLevelReferenceHost/Run.py --output Out/FirstLevelReference-20261220-r04 --task R-FIRST-LEVEL-REFERENCE-20261220-04`。若来源变化或命令失败，停止并登记。

### R-FIRST-LEVEL-REFERENCE-20261220-04 · 采集通过，画面差异待查

[批次](../Out/FirstLevelReference-20261220-r04/batch.json)与[当前来源核验](../Out/FirstLevelReference-20261220-r04/archive-current-verify.log)退出 0。891 项来源无变化，清单 SHA-256 为 `8CCE43C198CDF5290B889A02CF6A4CB62AFCA55D258A05013954B3FA3E513DB6`。构建、原生采集、隔离 Unity 采集均退出 0。

[生产画面](../Out/FirstLevelReference-20261220-r04/native.png)与[Unity 参考](../Out/FirstLevelReference-20261220-r04/unity.png)使用实际 GameSession 相机姿态 (-22.27761, 2.0052, 7.17311)，前向 +X，视野 73.73979°。地面颜色接近。RGB 平均绝对差为 13.43 / 11.94 / 9.03，47,651 像素最大通道差超过 8。可见结构的表面纹理和颜色仍明显不同。Unity 参考为编辑模式，运行时脚本未执行。

下一批核对原场景静态结构的材质与贴图引用，交给游戏侧处理导出。首关画面保持未签收。

## R-FIRST-LEVEL-MATERIAL-AUDIT-20261220-01 · 登记

r04 同机位对照显示地面颜色接近，可见静态结构的纹理与颜色仍不同。新增隔离 Unity 编辑模式探针，逐项读取首关九个静态场景对象的实际材质、贴图与平铺偏移。核对资源与元数据在原工程和隔离副本中的哈希。仅新增渲染审计工具与文档，不修改资源或生产代码。未能解析的资源单独记录。

### R-FIRST-LEVEL-MATERIAL-AUDIT-20261220-01 · 结果与范围

编辑模式采样和来源核对退出 0。九个静态对象中部分表面使用嵌入资源，当前生产场景缺少相应纹理，画面一致性尚未签收。受限资源的具体身份和引用映射不交付，停止对这些资源的追踪与导入。通用材质路径可用独立合成纹理验证。

为避免保留不必要的资源身份，渲染侧对本次生成的采样结果进行匿名化，保留原始产物哈希、核对计数与匿名化记录。后续工具仅输出材质参数和资源存在性。既有生产文件与原工程保持不变。

## R-FIRST-LEVEL-MATERIAL-AUDIT-20261220-02 · 登记

将后续审计收窄为通用材质参数与贴图存在性，不保留资源身份或路径。r01 产物已匿名化，原产物和工具哈希见[匿名化记录](../Out/FirstLevelMaterialAudit-20261220-r01/redaction.json)。原始身份追踪工具副本已移除。重新运行的探针不读取资源路径、GUID 或本地资源编号。

### R-FIRST-LEVEL-MATERIAL-AUDIT-20261220-02 · 失败并停止

[匿名参数探针](../Out/FirstLevelMaterialAudit-20261220-r02/batch.json)的 Unity 退出 1，来源无变化。编译缺少 UnityEditor 命名空间，见[失败记录](../Out/FirstLevelMaterialAudit-20261220-r02/failure.json)。仅修正自建探针导入，下一批重新冻结。

## R-FIRST-LEVEL-MATERIAL-AUDIT-20261220-03 · 登记

修复自建匿名探针缺少的 UnityEditor 引用。保留 r02 编译失败记录。隔离副本仅替换已核对哈希的自建探针，采集仍限于通用表面参数。

### R-FIRST-LEVEL-MATERIAL-AUDIT-20261220-03 · 通用参数通过

[匿名参数批次](../Out/FirstLevelMaterialAudit-20261220-r03/batch.json)退出 0，19 项场景、设置与探针来源核对无变化。九个静态对象中，3 个使用 URP Lit，6 个使用其他标准材质族。6 个表面有法线贴图，2 个表面有基础色贴图。见[通用参数](../Out/FirstLevelMaterialAudit-20261220-r03/materials.json)。

此审计仅记录材质参数与贴图存在性，资源身份及路径未交付。部分资源超出可处理范围，相关导入保持未完成。r04 画面差异仍开放。通用材质与合成纹理回归可独立验证，后续画面验收须明确素材来源与范围。r01 已匿名化，r02 编译失败记录保留。

## D28 执行复盘 · 地面探针停止阈值

地面探针 r01、r02 连续失败后，本应按 D28 停下并回到场景来源核实。我继续执行了 r03，仍因对象名判断错误失败。此处记录执行偏差。r04 依据场景 YAML 的根对象、变换与组件重新核对后通过，r05 补充标量。各批次失败日志与来源记录均保留。后续同一任务连续失败两次时先停止，登记并核实来源后再另行安排。

## R-FIRST-LEVEL-REFERENCE-20261220-05 · 登记

游戏侧已交还[静态表面标量](../Tests/Gameplay/Evidence/FirstLevelMaterialScalars-2026-12-20-r01/manifest.json)。以当前生产会话重新采集同机位，核对已写入的标量与参考图。贴图来源仍开放，本批不处理受限资源。

关键来源 SHA-256

- `Games/LUO/Levels/FirstLevel.json` · `EB23B7B49A3B7F16AC9B36F07494AD22D195C21777CB97BEEB009414A8F322E3`
- `Games/LUO/Content/first-level-material-scalars.json` · `105E3C287557BC1CA953181A7858D2524EE5F4D3EDEA73507BB439D5D417A38A`
- `Tests/Rendering/FirstLevelReferenceHost/Run.py` · `691B6DB1A18294F3D788BF6D7B693AFE32678B22990F1F6FD1A19A1F1B89196F`

运行 `python -B Tests/Rendering/FirstLevelReferenceHost/Run.py --output Out/FirstLevelReference-20261220-r05 --task R-FIRST-LEVEL-REFERENCE-20261220-05`。来源变化或命令失败即停止登记，结果不作为完整画面签收。

### R-FIRST-LEVEL-REFERENCE-20261220-05 · 当前生产画面复采

[批次](../Out/FirstLevelReference-20261220-r05/batch.json)的构建、原生与 Unity 编辑模式采集均退出 0，892 项来源无变化。清单 SHA-256 为 `1CB1EFA317F711FB0AD89109D8141E6F298B3047D4D694242C267C68FD04ADBB`。[独立归档及当前来源核验](../Out/FirstLevelReference-20261220-r05/archive-current-verify.log)退出 0。

[生产画面](../Out/FirstLevelReference-20261220-r05/native.png)与[Unity 参考](../Out/FirstLevelReference-20261220-r05/unity.png)采用相同的实际会话相机。RGB 平均绝对差为 10.40 / 9.23 / 6.54，47,593 像素最大通道差超过 8。与 r04 相比，标量映射改善颜色，表面纹理差异仍明显。采集通过，F5 画面一致性仍未签收。

本批未改生产文件。Unity 参考为编辑模式，未执行运行时脚本。受限资源的身份与导入不处理。集成侧可使用当前冻结来源验证其余已授权项，发布包仍需独立签收。

## R-FIRST-LEVEL-UNIFORM-20261220-01 · 登记

以同一首关机位做统一不透明灰材质的隔离对照，区分几何、照明差异与原表面材质差异。仅在隔离副本和新增渲染探针中替换静态场景几何材质，不改生产来源或原工程。使用 r05 冻结快照、其原生库与现有 Unity 编辑模式副本。回滚为停止使用新增探针，生产文件无变更。

冻结基线 `Out/FirstLevelReference-20261220-r05/sources.json` SHA-256 `1CB1EFA317F711FB0AD89109D8141E6F298B3047D4D694242C267C68FD04ADBB`。参考 `Tests/Rendering/FirstLevelReferenceHost/Program.cs` SHA-256 `99BF39E2E2D5D7F4E4D9D256D11B07EF327642555D7ED6454D30D891279113F9`，Unity 模板 SHA-256 `0C32D57E71FE22C594DDED40CA0422006CCC83A6755AAA4501C7A9D1484FE4BB`。新探针将记录全部来源、命令和退出码。失败或来源漂移即停止登记。仅比较普通静态场景表面。

### R-FIRST-LEVEL-UNIFORM-20261220-01 · r01 停止

[批次](../Out/FirstLevelUniform-20261220-r01/batch.json)构建退出 0，原生探针退出 1，来源无变化。日志显示探针输出目录缺少 LuoNative.dll。尚未运行 Unity。下一批仅在探针输出目录复制已核验的冻结原生库，再重新核验；不改生产文件。

### R-FIRST-LEVEL-UNIFORM-20261220-01 · r02 验证完成

[统一材质批次](../Out/FirstLevelUniform-20261220-r02/batch.json)构建、原生采集、Unity 编辑模式采集均退出 0。冻结来源无变化，原材质基线与 r05 逐像素一致。原生重复采集与恢复后最大通道差超过 8 的像素均为 0。独立 `Verify.py --check-current` 退出 0。

统一灰材质的 Unity GPU 线性 RGB 为 0.21404114。原材质的 47,593 个显著差异像素降至 671，RGB 平均绝对差为 0.887 / 0.922 / 0.918。[残差分析](../Out/FirstLevelUniform-20261220-r02/residual.json)记录 61 个八邻域连通区域。统一材质试验同时改变纹理、着色器与参数，不能单独归因于贴图。F5 原材质画面仍未签收。

r01 构建退出 0，原生探针因未复制冻结原生库而退出 1。r02 仅修正探针输出目录的库复制。两轮均无来源漂移，未修改生产文件。复跑与核验见[工具说明](../Tests/Rendering/FirstLevelUniformHost/README.md)。

## R-SYNTHETIC-GLTF-MATERIAL-20261220-01 · 登记

统一材质试验已将主要差异定位到表面材质。以纯合成平面、颜色与贴图，在隔离 Unity 编辑模式比较通用 GLTF 标准金属着色器和 URP Lit 的行为，核实现有金属度、光滑度与法线通道约定。仅新增渲染探针，不读取或导出实际资源内容，不改原工程和生产文件。来源为已核实的隔离副本设置及通用着色器。失败两次或来源变化即停止登记。回滚为停止使用新增探针。

### R-SYNTHETIC-GLTF-MATERIAL-20261220-01 · r01 停止

[批次](../Out/SyntheticGltfMaterial-20261220-r01/batch.json)来源未变化，Unity 退出 1。通用着色器存在，但探针假设的 URP 属性集合不完整。失败日志与[探针快照](../Out/SyntheticGltfMaterial-20261220-r01/probe.cs.template)保留。下一轮仅调整自建探针以枚举通用着色器属性并按实际存在的属性设置合成输入。

### R-SYNTHETIC-GLTF-MATERIAL-20261220-01 · r02 结果

[合成采样](../Out/SyntheticGltfMaterial-20261220-r02/samples.json)成功，来源未变化。通用 GLTF 着色器声明 `_Roughness`，没有 `_Smoothness`。其图中金属度读取贴图 B，粗糙度读取 G，光滑度为 1 减粗糙度乘积，遮蔽读取 R。原生 Lit 约定为金属 R、光滑 A、遮蔽 G。需转换或等价求值。r02 首次采样可能受着色器预热影响，下一轮固定预热并核对本地包的着色器源码哈希。

## R-SYNTHETIC-GLTF-MATERIAL-20261220-01 · r03 登记

对合成材质采样增加固定预热，设置 GLTF 的粗糙度参数并核对本地包着色器图来源。r02 的首次采样可能受着色器编译影响。仅修改自建探针，失败即停止登记。着色器图来源为项目锁定的本地通用材质包。

### R-SYNTHETIC-GLTF-MATERIAL-20261220-01 · r03 结果

[合成批次](../Out/SyntheticGltfMaterial-20261220-r03/batch.json)退出 0，来源无变化。通用图的 SHA-256 为 `B731C0F69BD3147998E85686AAD06F2CF58E63F21CB6C94132024F7C0BB25B8F`，原工程与隔离副本一致。[图节点核对](../Tests/Rendering/SyntheticGltfMaterialHost/GraphAudit.py)确认金属为 B × `_Metallic`，光滑为 1 − G × `_Roughness`，遮蔽为 R。原生材质采样金属 R、光滑 A、遮蔽 G。游戏导出应按实际属性核对，旧标量将缺失的 `_Smoothness` 读成 0。

下一批用合成纹理验证转换后两种着色器的响应。转换时将金属因子预乘到 R，将 `1 − G × 粗糙度因子` 写入 A，并将目标光滑度设为 1。遮蔽的 R 复制到目标 G。只验证通用转换，不处理实际资源。

## R-SYNTHETIC-GLTF-MATERIAL-20261220-01 · r04 登记

验证合成通道转换与 Unity URP Lit 的响应。只修改自建探针与纯像素转换测试，不修改生产源码或实际资源。沿用已冻结的通用着色器图来源，失败即停止登记。

### R-SYNTHETIC-GLTF-MATERIAL-20261220-01 · r04 验证完成

[批次](../Out/SyntheticGltfMaterial-20261220-r04/batch.json)Unity 退出 0，来源无变化，18 项合成采样通过。[独立核验](../Out/SyntheticGltfMaterial-20261220-r04/verification.log)退出 0，4 项像素转换单测通过。固定光照下，混合贴图的线性红通道响应差由 0.06235 降至 0.00107。结果仅覆盖合成材质。

[参考转换](../Tests/Rendering/SyntheticGltfMaterialHost/PackMaps.py)将 B × 金属因子写入 R，将 1 − G × 粗糙度因子写入 A，目标 Smoothness 设为 1。遮蔽 R 复制到 G。GLTF 的 `_Roughness` 需要实际读取，旧审计将不存在的 `_Smoothness` 读成 0。未读取或导出真实纹理内容，法线编码和顶点色仍待核对。未改生产文件。

## R-FIRST-LEVEL-SURFACE-FACTORS-20261220-01 · 登记

通用图核对发现 GLTF 使用 `_Roughness`。为游戏侧提供首关九个普通静态场景表面的实际材质因子，限定读取标量、贴图存在性和缩放，不读取贴图内容或身份。沿用原场景与隔离副本，核对源文件哈希。仅新增渲染审计工具，不修改生产源码。失败即停止登记。

### R-FIRST-LEVEL-SURFACE-FACTORS-20261220-01 · 验证完成

[静态表面因子](../Out/FirstLevelSurfaceFactors-20261220-r01/materials.json)与[批次](../Out/FirstLevelSurfaceFactors-20261220-r01/batch.json)通过，Unity 和独立来源核验均退出 0。原场景、依赖与本地通用着色器图核对无变化。六个 GLTF 标准表面的 `_Metallic=1`、`_Roughness=1`，均无 `_Smoothness`。三个 URP Lit 表面的 `_Smoothness=0.5`。

旧标量中的 0 恰好等于 GLTF 无贴图时的 `1 − roughness`，不能代表贴图采样后的光滑度。实际表面需按图节点计算。现有因子无需单独改值。未读取纹理内容，F5 画面仍待签收。

## R-FIRST-LEVEL-STATIC-SURFACES-20261220-01 · 登记

仅对首关明确命名的七个立方体和两个平面，在隔离编辑模式中验证普通静态表面贴图转换。要求网格顶点和索引数量符合 Unity 内置立方体或平面，材质族符合已核对的通用着色器。输出只使用静态场景物体名称，不读取资源路径或标识。所有生成贴图仅放在新 Out 批次中，原工程和生产文件保持只读。

沿用 r05 冻结生产来源、原生库、相机及 [r01 表面因子](../Out/FirstLevelSurfaceFactors-20261220-r01/materials.json)。对照转换前后画面与恢复基线。源文件或依赖变化、网格检查失败或命令失败即停止登记。回滚为停用新批次与自建探针。

### R-FIRST-LEVEL-STATIC-SURFACES-20261220-01 · r01 停止

[批次](../Out/FirstLevelStaticSurface-20261220-r01/batch.json)构建退出 1，来源无变化。自建 C# 探针的自动属性声明语法错误，尚未运行 Unity。下一批拆分属性声明，继续使用隔离来源。

### R-FIRST-LEVEL-STATIC-SURFACES-20261220-01 · r02 通过

[隔离批次](../Out/FirstLevelStaticSurface-20261220-r02/batch.json)构建、Unity 静态表面转换与原生回读均退出 0，来源无变化。九个网格均满足内置立方体或平面计数检查。转换后 RGB 平均绝对差由 10.40 / 9.23 / 6.54 降至 2.10 / 2.17 / 2.44，超过 8 的像素从 47,593 降至 15,810。重复采集与恢复均通过。

[生成贴图](../Out/FirstLevelStaticSurface-20261220-r02/maps/maps.json)仅来自已验证的普通静态表面，未记录源贴图身份。生产文件未修改。剩余误差需分离法线、金属、基础色和遮蔽贡献。

## R-FIRST-LEVEL-STATIC-SURFACES-20261220-01 · r03 登记

在相同冻结来源下增加通道消融与法线 Y 方向对照，定位转换后剩余差异。只改自建探针及测试输出。若命令失败或来源变化即停止登记。

### R-FIRST-LEVEL-STATIC-SURFACES-20261220-01 · r03 通道对照

[通道批次](../Out/FirstLevelStaticSurface-20261220-r03/batch.json)各命令退出 0，来源无变化。完整转换为 15,810 个显著差异像素，移除法线为 9,873，翻转法线 Y 为 7,441。翻转 Y 的平均绝对差略高，方向与强度仍需分析。移除金属贴图后回到 47,643，移除基础色为 23,693，移除遮蔽为 17,788。

下一批比较法线 X/Y 方向与强度。仅使用已限定的静态几何和新生成的测试输出。

### R-FIRST-LEVEL-STATIC-SURFACES-20261220-01 · r04 法线方向对照

[结果](../Out/FirstLevelStaticSurface-20261220-r04/batch.json)全部退出 0。翻转 Y 的显著差异为 7,441，原方向为 15,810。翻转 X 为 32,574，翻转 XY 为 13,300。减弱法线改变平均误差，尚不能仅据像素阈值确定正确方向。

## R-FIRST-LEVEL-TANGENT-20261220-01 · 登记

在隔离副本读取已通过内置拓扑检查的静态立方体和平面切线、法线与 UV，比较 Unity 切线基与原生导数切线基。只输出点积统计，不读取资源身份。验证法线方向后再交还游戏侧。生产文件保持不变，失败即停止登记。

### R-FIRST-LEVEL-TANGENT-20261220-01 · 验证完成

[静态表面 r05](../Out/FirstLevelStaticSurface-20261220-r05/batch.json)和[独立核验](../Out/FirstLevelStaticSurface-20261220-r05/verification.log)均退出 0。九个内置网格的原生切线与 Unity 切线点积为 1，副切线为 −1，转换保留据此翻转的法线 Y。原始画面转换后平均 RGB 绝对差为 2.10 / 2.17 / 2.44，显著差异像素为 15,810。

[误差分布](../Out/FirstLevelStaticSurface-20261220-r05/normal-analysis.json)显示再翻转 Y 可将超过 8 的像素降至 7,441，但超过 32 的像素由 283 升至 1,826，平均误差也上升。减半法线的平均误差略低，超过 32 的像素增至 577。未据单一阈值调整源方向。生成贴图与生产文件保持分离，剩余差异仍需核对。

## R-FIRST-LEVEL-SHADOW-ISOLATION-20261220-01 · 登记

使用静态表面 r05 转换数据，在隔离 Unity 编辑模式与冻结原生画面中关闭方向光阴影，比较阴影对剩余误差的影响。仅测试普通静态场景。恢复后核对原基线，不修改生产文件。运行失败或来源变化即停止登记。

### R-FIRST-LEVEL-SHADOW-ISOLATION-20261220-01 · r01 停止

[批次](../Out/FirstLevelShadowIsolation-20261220-r01/batch.json)构建退出 0，原生退出 1，来源无变化。自建探针的恢复断言误将原材质与转换材质画面比较。下一批将断言修正为转换材质恢复前后的比较。尚未运行 Unity。

### R-FIRST-LEVEL-SHADOW-ISOLATION-20261220-01 · D28 停止

r01 构建退出 0、原生退出 1，恢复断言误比较了不同材质。r02 构建、原生、Unity 均退出 0，来源无变化，归档因 Unity 恢复画面未逐像素相同而停止。[失败诊断](../Out/FirstLevelShadowIsolation-20261220-r02/failure-diagnostic.json)确认原生与 Unity 初始画面分别与各自基线一致，Unity 恢复平均 RGB 差约 0.47，超过 8 的像素为 0。原因未确认。

两次失败后按 D28 停止该任务，不再更换探针重试。阴影开关画面的诊断数据仅供定位，不能作为通过证据。静态表面 r05 的独立核验仍有效，F5 保持未签收。
