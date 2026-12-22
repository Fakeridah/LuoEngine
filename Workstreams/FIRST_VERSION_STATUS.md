# 第一版签收状态
 
## r74 当前候选

[独立预览](../Out/FirstVersionDemoR74-20261222-01/README.md)和[评估](../Out/FirstVersionAssessmentR74-20261222-01/README.md)已更新。完整第一版尚未签收，未关机。

| 范围 | r74 状态 |
| --- | --- |
| F0 启动 | [启动日志](../Out/I-PACKAGE-R74-20261222-01/launcher.log)和[恢复日志](../Out/I-PACKAGE-R74-20261222-01/recovery-test.log)通过。 |
| F1 第一关 | [私有窗口首关流程](../Out/FIRST-LEVEL-WINDOW-R74-20261222-01/result.json)通过。 |
| F2 运动 | 首关移动与重启通过。历史连续路线见 r70 记录，完整玩家总装与 Unity 动态轨迹未签收。 |
| F3 | 完整范围含本助手无法协助实现或核验的武器相关内容，未签收。 |
| F4 界面 | [发布回归](../Out/SDF-PUBLISHED-REGRESSION-R74-20261222-01/result.json)通过。设置页平均绝对 sRGB 差为 0.001053，主菜单与 r73 一致。 |
| F5 渲染 | [首关、固定机位、AA 和 Deferred](../Out/ReleaseR74Rendering-20261222-01/run.json)通过。旧场景严格基线仍有差异，动态对照未验证。 |
| F6 输入 | 合成窗口消息通过，物理键鼠未验证。 |
| F7 音频与发布 | [进程回环](../Out/I-AUDIO-LOOPBACK-R74-20261222-01/result.json)通过，设备听感和正式发布未签收。 |
| F8 说明 | [r74 指南](../Out/FirstVersionDemoR74-20261222-01/README.md)已生成。 |

## r73 历史状态

<!-- r73-current -->
> 当前候选为 [r73 独立预览](../Out/FirstVersionDemoR73-20261222-01/README.md)。[评估](../Out/FirstVersionAssessmentR73-20261222-01/README.md)列出证据与未签收项。完整第一版尚未签收，未执行关机。

| 范围 | r73 状态 |
| --- | --- |
| F0 启动 | [r73 异路径启动和错误恢复](../Out/I-PACKAGE-R73-20261222-01/result.json)通过。 |
| F1 第一关 | [私有窗口流程](../Out/I-MENU-REGRESSION-R73-20261222-01/result.json)通过。 |
| F2 运动 | [r70 连续路线](../Out/G-FIRST-LEVEL-ROUTE-R70-20261222-01/audit.json)和[r73 相机眼位](../Out/G-CAMERA-POSE-R73-20261222-01/captures/results.json)通过。完整玩家总装与 Unity 动态轨迹未签收。 |
| F3 | 完整范围含本助手无法协助实现或核验的武器相关内容，未签收。 |
| F4 界面 | [菜单窗口检查](../Out/G-POINTER-WINDOW-R73-20261222-01/captures/results.json)通过。[设置页](../Out/G-SETTINGS-VISUAL-STAGE-R73-20261222-03/result.json)平均绝对 sRGB 差为 0.004189。 |
| F5 渲染 | [首关静态对照](../Out/R-FIRST-LEVEL-STATIC-R73-20261222-01/result.json)、[固定机位](../Out/ReleaseR73FixedGraphics-20261222-01/run.json)及[AA/Deferred](../Out/ReleaseR73AADeferred-20261222-01/run.json)通过。[旧场景基线](../Out/R-DEFERRED-HOST-R73-20261222-01/result.json)未通过，动态对照未验证。 |
| F6 输入 | 合成窗口消息通过，物理键鼠未验证。 |
| F7 音频与发布 | [r73 独立包与进程回环](../Out/I-PACKAGE-R73-20261222-01/result.json)通过，设备听感和正式发布未签收。 |
| F8 说明 | [r73 指南](../Out/FirstVersionDemoR73-20261222-01/README.md)已生成。 |


## r71 历史状态

<!-- r71-historical -->
> 当时的候选为 [r71 独立预览](../Out/FirstVersionDemoR71-20261222-01/README.md)。[评估](../Out/FirstVersionAssessmentR71-20261222-01/README.md)列出证据与未签收项。完整第一版尚未签收，未执行关机。

| 范围 | r71 状态 |
| --- | --- |
| F0 启动 | [独立发布](../Out/G-CONFIRM-PRODUCTION-R71-20261222-01/result.json)通过。 |
| F1 第一关 | [r70 私有窗口流程](../Out/FirstLevelWindowR70-20261222-01/result.json)通过，r71 未重跑整条路线。 |
| F2 运动 | [r70 连续路线](../Out/G-FIRST-LEVEL-ROUTE-R70-20261222-01/audit.json)通过。完整玩家总装与 Unity 动态轨迹未签收。 |
| F3 | 完整范围含本助手无法协助实现或核验的武器相关内容，未签收。 |
| F4 界面 | [确认弹窗窗口检查](../Out/G-CONFIRM-WINDOW-R71-20261222-02/captures/results.json)通过，全页视觉仍有差异。 |
| F5 渲染 | [r70 渲染回归](../Out/FirstVersionAssessmentR70-20261222-01/README.md)通过，首关定量对照未完成。 |
| F6 输入 | 合成窗口消息通过，物理键鼠未验证。 |
| F7 音频与发布 | r71 独立包通过，设备听感与正式发布未签收。 |
| F8 说明 | [r71 指南](../Out/FirstVersionDemoR71-20261222-01/README.md)已生成。 |

## r70 历史状态

<!-- r70-historical -->
> 当时的候选为 [r70 独立预览](../Out/FirstVersionDemoR70-20261222-01/README.md)。[完整评估](../Out/FirstVersionAssessmentR70-20261222-01/README.md)列出证据及未签收项。完整第一版尚未签收，未执行关机。

| 范围 | r70 状态 |
| --- | --- |
| F0 启动 | [中文路径启动](../Out/LauncherCleanR70-20261222-01/integration.json)与[错误恢复](../Out/DirectRecoveryR70-20261222-01/result.json)通过。 |
| F1 第一关 | [私有窗口流程](../Out/FirstLevelWindowR70-20261222-01/result.json)通过，使用合成输入。 |
| F2 运动 | [六组探针](../Out/MovementCandidateR70-20261222-01/result.json)与[连续路线](../Out/G-FIRST-LEVEL-ROUTE-R70-20261222-01/audit.json)通过。完整玩家总装与 Unity 动态轨迹未签收。 |
| F3 | 完整范围包含本助手无法协助实现或核验的武器相关内容，未签收。 |
| F4 界面 | [主菜单释放取消](../Out/I-HOME-RELEASE-PRODUCTION-20261222-01/applied.json)已合入，[设置与滚动](../Out/UiStateCandidateR70-20261222-01/result.json)通过，全页视觉仍有差异。 |
| F5 渲染 | [六个固定机位](../Out/ReleaseR70FixedGraphics-20261222-01/fixed-6-unity-compare.log)与[抗锯齿和延迟渲染](../Out/ReleaseR70AADeferred-20261222-01/run.json)通过。首关定量对照未完成。 |
| F6 输入 | 私有窗口合成消息通过，物理键鼠未验证。 |
| F7 音频与发布 | [音频回环](../Out/LandingAudioR70-20261222-01/result.json)与[包校验](../Out/PreviewPackageR70-20261222-01/result.json)通过。设备听感与正式发布未签收。 |
| F8 说明 | [r70 指南](../Out/FirstVersionDemoR70-20261222-01/README.md)已生成。 |

## r68 历史状态

<!-- r68-current -->
<!-- r68-final-evidence -->
[评估补充](../Out/FirstVersionAssessmentR68-20261222-01/ADDENDUM.md)记录自然路线、会话和地面来源审计。
[字体回归](../Out/R-SDF-PRODUCTION-R68-20261222-01/result.json)通过，标题位置[诊断](../Out/G-HOME-CAPTION-ALIGN-R68-20261222-01/audit.json)未发现整体整数位移。
[完整评估](../Out/FirstVersionAssessmentR68-20261222-01/README.md)汇总已验证与未签收项。
> 当前候选为 [r68 独立预览](../Out/FirstVersionDemoR68-20261222-01/README.md)。完整首版尚未签收，自动关机条件尚未满足。后续保留历史记录。

| 范围 | r68 状态 |
| --- | --- |
| F0 启动与项目 | [独立启动](../Out/LauncherCleanR68-20261222-01/integration.json)、[错误恢复](../Out/DirectRecoveryR68-20261222-01/result.json)通过。 |
| F1 第一关 | [私有窗口](../Out/FirstLevelWindowR68-20261222-02/result.json)通过入口、移动、暂停与重试。 |
| F2 移动与碰撞 | [六组探针](../Out/MovementCandidateR68-20261222-02/result.json)通过。完整玩家总装与 Unity 动态轨迹未签收。 |
| F3 | 完整门槛尚未签收，包含本助手无法协助实现或核验的武器相关内容。 |
| F4 菜单与设置 | [游戏回归](../Out/G-R68-GAME-RECHECK-20261222-01/audit.json)通过，固定滑块一致，设置全页有差异。 |
| F5 渲染 | [固定机位与图形汇总](../Out/R-DEFERRED-HOST-R68-20261222-01/graphics-summary.json)及[抗锯齿与 Deferred](../Out/ReleaseR68AADeferred-20261222-01/run.json)通过。首关定量对照本轮未完成，旧主机基线仍有差异。 |
| F6 输入与恢复 | 私有窗口合成输入通过，物理键鼠和 Unity 动态对照未验证。 |
| F7 音频与发布 | [音频回环](../Out/LandingAudioR68-20261222-01/result.json)通过。实际听感与正式发布未签收。 |
| F8 演示说明 | [r68 指南](../Out/FirstVersionDemoR68-20261222-01/README.md)及证据索引已生成。 |

## 历史记录
> 当前进度见下表。后续章节保留各轮历史记录。
>
> r66 [独立预览](../Out/FirstVersionDemoR66-20261222-01/README.md)已生成，正式发布尚未替换。完整首版尚未签收，关机条件未满足。

| 范围 | r66 状态 |
| --- | --- |
| F0 启动与项目 | [中文路径独立启动](../Out/LauncherCleanR66-20261222-01/integration.json)通过，使用包内运行库。 |
| F1 首关 | [私有窗口](../Out/G-R66-GAME-ACCEPTANCE-20261222-01/audit.json)通过目录进入、移动、暂停与重开，使用合成输入。 |
| F2 移动与碰撞 | [六组探针](../Out/MovementCandidateR66-20261222-01/result.json)通过。[Source 数值对照](../Out/SourceParityInputsR66-20261222-01/result.json)通过。玩家总装完整行为与 Unity 动态轨迹仍未签收。 |
| F3 | 完整门槛尚未签收，范围包含本助手无法协助核验的武器相关内容。 |
| F4 菜单与设置 | [保存和滚动](../Out/UiStateCandidateR66-20261222-01/result.json)通过，滑块区域固定参考一致。设置全页仍有差异。 |
| F5 渲染 | [四组检查](../Out/ReleaseR66Rendering-20261222-01/evidence-summary.json)通过。首关固定参考平均绝对 sRGB 差 0.008193，旧主机基线仍有差异。 |
| F6 输入与恢复 | 私有窗口合成消息通过。物理键鼠与 Unity 动态对照待验证。 |
| F7 音频与发布 | [候选文件](../Out/PreviewPackageR66-20261222-01/result.json)、独立启动和[音频回环](../Out/LandingAudioR66-20261222-01/result.json)通过。实际听感与正式发布尚未签收。 |
| F8 演示说明 | [r66 预览说明](../Out/FirstVersionDemoR66-20261222-01/README.md)与证据索引已生成。 |


<!-- r65-status-20261222 -->
<!-- audio-loopback-r65-20261222 -->
- [落地音进程回环](../Out/AudioClipLoopbackR65-20261222-01/result.json)检测到实际音频流，峰值 0.090485。静音与超长音频的[拒绝测试](../Out/AudioClipLoopbackR65-20261222-01/negative-tests.json)符合预期。实际听感仍待验证。

## 2026-12-22 源码与验证状态

最新已发布独立预览仍为 [r64](../Out/FirstVersionDemo-20261221-preview-r64/README.md)。下列新改动已在源码中，尚未组成新的完整发布包。

- [固定步长契约](../Out/FixedTickContractR65-20261222-01/result.json)验证项目频率与运动步长。
- [层碰撞矩阵](../Out/G-LAYER-MATRIX-LIVE-20261222-01/result.json)已交还，完整原生库与六组通用契约的[联合构建](../Out/NativeManagedIntegrationR65-20261222-01/result.json)通过。
- [视角标定](../Out/G-LOOK-CALIBRATION-20261222-01/result.json)完成模拟输入回读。桌面像素与 Unity 原始轴增量的对应仍待实机测量。
- [落地音](../Out/G-LANDING-AUDIO-20261222-01/result.json)通过事件回归，[完整原生库解码](../Out/LandingNativeAuditR65-20261222-01/result.json)通过。实际听感仍待验证。

完整游戏发布、动态 Unity 对照、物理键鼠与完整首版签收均未完成。F3 仍未签收，关机条件未满足。


最新独立预览为 [r64](../Out/FirstVersionDemo-20261221-preview-r64/README.md)。[发布](../Out/PreviewR64Publish-20261221-01/result.json)和[源码差异](../Out/PreviewR64Publish-20261221-01/source-delta.json)通过。完整首版尚未签收，关机条件尚未满足。

## r64 当前证据

| 范围 | 状态 | 证据与边界 |
| --- | --- | --- |
| F0 启动与项目 | 项目打开通过 | [项目打开](../Out/ProjectOpenValidationR64-20261221-01/result.json)通过。异目录与精简环境启动的历史证据见 r62。 |
| F1 第一关 | 运行探针通过 | [第一关](../Out/FirstLevelSessionR64-20261221-01/result.json)和[蹲起](../Out/FirstLevelCrouchSealedR64-20261221-01/result.json)通过。 |
| F2 玩家与运动 | 部分验证 | [36 字段审计](../Out/SceneProfileStateR64-20261221-01/coverage.json)通过，4 个字段仅保存数值。[配置往返](../Out/SceneProfileFieldsR64-20261221-01/result.json)、[玩家设置](../Out/PlayerFeatureSettingsR64-20261221-01/result.json)和[涂鸦](../Out/ScenePaintSealedR64-20261221-01/result.json)通过。完整总装和复杂场景逐 tick 对照未签收。 |
| F3 | 未签收 | 完整范围含本助手无法协助实现或核验的武器相关内容。 |
| F4 界面与设置 | 自动回归通过 | [界面](../Out/UiReleaseR64-20261221-01/result.json)通过。物理输入与 Unity 动态对照待验证。 |
| F5 渲染 | 第一关静态回读通过 | [第一关画面](../Out/FirstLevelRenderR64-20261221-01/result.json)与 r63 的 PNG、RGBA 一致。其他图形审计的历史证据见 r62。 |
| F6 输入与恢复 | 部分验证 | r62 的私有窗口模拟消息通过。物理键鼠与输入法待验证。 |
| F7 音频与发布 | 发布通过 | [发布](../Out/PreviewR64Publish-20261221-01/result.json)通过。音频流测试的历史证据见 r62，实际听感待确认。 |
| F8 演示页 | 预览可用 | [r64 指南](../Out/FirstVersionDemo-20261221-preview-r64/README.md)列出启动方式与限制。 |

[本轮回归汇总](../Out/PreviewR64Publish-20261221-01/regressions.json)包含七组通过结果。自动探针与静态审计均不能证明完整原版运行一致。

## r63 历史状态

当时的独立预览为 [r63](../Out/FirstVersionDemo-20261221-preview-r63/README.md)。[发布](../Out/PreviewR63Publish-20261221-01/result.json)与[源码差异](../Out/PreviewR63Publish-20261221-01/source-delta.json)通过。完整首版尚未签收，关机条件尚未满足。

## r63 当前证据

| 范围 | 状态 | 证据与边界 |
| --- | --- | --- |
| F0 启动与项目 | 项目打开通过 | [项目打开](../Out/ProjectOpenValidationR63-20261221-01/result.json)通过。异目录与精简环境启动的历史证据见 r62。 |
| F1 第一关 | 运行探针通过 | [第一关](../Out/FirstLevelSessionR63-20261221-01/result.json)和[蹲起](../Out/FirstLevelCrouchSealedR63-20261221-01/result.json)通过。 |
| F2 玩家与运动 | 部分验证 | [涂鸦与配置封包](../Out/ScenePaintSealedR63-20261221-01/result.json)、[玩家设置](../Out/PlayerFeatureSettingsR63-20261221-01/result.json)、[场景配置](../Out/SceneProfileFieldsR63-20261221-01/result.json)通过。[静态字段审计](../Out/ScenePaintProfileR63-20261221-01/result.json)发现 36 个原字段中 4 个未映射。完整总装和复杂场景逐 tick 对照未签收。 |
| F3 | 未签收 | 完整范围含本助手无法协助实现或核验的武器相关内容。 |
| F4 界面与设置 | 自动回归通过 | [界面](../Out/UiReleaseR63-20261221-01/result.json)通过。物理输入与 Unity 动态对照待验证。 |
| F5 渲染 | 第一关静态回读通过 | [第一关画面](../Out/FirstLevelRenderR63-20261221-02/result.json)与 r62 的 PNG、RGBA 一致。其他图形审计的历史证据见 r62。 |
| F6 输入与恢复 | 部分验证 | r62 的私有窗口模拟消息通过。物理键鼠与输入法待验证。 |
| F7 音频与发布 | 发布通过 | [发布](../Out/PreviewR63Publish-20261221-01/result.json)通过。音频流测试的历史证据见 r62，实际听感待确认。 |
| F8 演示页 | 预览可用 | [r63 指南](../Out/FirstVersionDemo-20261221-preview-r63/README.md)列出启动方式与限制。 |

[本轮回归汇总](../Out/PreviewR63Publish-20261221-01/regressions.json)包含六组通过结果。自动探针与静态审计均不能证明完整原版运行一致。

## r62 历史状态

当时的独立预览为 [r62](../Out/FirstVersionDemo-20261221-preview-r62/README.md)。[发布](../Out/PreviewR62Publish-20261221-01/result.json)与[源码差异](../Out/PreviewR62Publish-20261221-01/source-delta.json)通过。r62 修正允许站起时的碰撞体切换时序。完整首版尚未签收，关机条件尚未满足。

### r62 证据

[首关蹲起封包复核](../Out/FirstLevelCrouchSealedR62-20261221-01/result.json)通过。[复验脚本](../Tests/FirstLevelCrouch/Run.py)校验发布包和源码快照，覆盖低顶与正反重力。

| 范围 | 状态 | 证据与边界 |
| --- | --- | --- |
| F0 启动与项目 | 主要路径通过 | [项目打开](../Out/ProjectOpenValidationR62-20261221-01/result.json)、[异目录](../Out/PortabilityR62-20261221-01/result.json)和[精简环境启动](../Out/LauncherRelocatedCleanR62-20261221-01/result.json)通过。 |
| F1 第一关 | 运行探针通过 | [第一关](../Out/FirstLevelSessionR62-20261221-01/result.json)、[墙面](../Out/FirstLevelWallR62-20261221-01/batch.json)、[斜坡](../Out/FirstLevelSlopeR62-20261221-01/batch.json)、[跳跃](../Out/FirstLevelJumpR62-20261221-01/batch.json)和[Jolt 位置保存](../Out/LevelSavedLocationR62-20261221-01/result.json)通过。 |
| F2 玩家与运动 | 部分验证 | [蹲起](../Out/FirstLevelCrouchR62-20261221-01/batch.json)、[台阶](../Out/SourceStepSelectionR62-20261221-01/result.json)、[裁剪](../Out/SourceClipParityR62-20261221-01/result.json)和[运动回归](../Out/MovementReleaseR62-20261221-01/result.json)通过。完整总装和复杂场景逐 tick 对照未签收。 |
| F3 | 未签收 | 完整范围含我无法协助实现或核验的武器相关内容。 |
| F4 界面与设置 | 主要路径通过 | [界面](../Out/UiReleaseR62-20261221-01/result.json)、[语言](../Out/PrivateR62-language-only-20261221-01/result.json)和[设置输入](../Out/PrivateR62-settings-pointer-only-20261221-01/result.json)通过。Unity 动态画面对照待验证。 |
| F5 渲染 | 静态审计通过 | [图形审计](../Out/ReleaseRenderingR62-20261221-01/run.json)四组通过，[静态回读文件](../Out/ReleaseRenderingR62-20261221-01/readback-vs-r61.json)与 r61 一致。Unity 动态同输入对照待验证。 |
| F6 输入与恢复 | 部分验证 | [私有输入](../Out/PrivateR62-first-input-20261221-01/result.json)、[焦点](../Out/PrivateR62-focus-process-only-20261221-01/result.json)和[恢复](../Out/PrivateR62-scene-recovery-only-20261221-01/result.json)使用模拟消息。物理键鼠和输入法待验证。 |
| F7 音频与发布 | 主要路径通过 | [发布](../Out/PreviewR62Publish-20261221-01/result.json)、[C++ 和 C# 扩展](../Out/ModulesReleaseR62-20261221-01/result.json)、[音频](../Out/AudioReleaseR62-20261221-01/result.json)、[失败恢复](../Out/AudioFailureReleaseR62-20261221-01/result.json)、[检查点音频](../Out/CheckpointAudioReleaseR62-20261221-01/result.json)与[流回读](../Out/AudioLoopbackR62-20261221-01/result.json)通过。实际听感待确认。 |
| F8 演示页 | 预览可用 | [r62 指南](../Out/FirstVersionDemo-20261221-preview-r62/README.md)列出启动方式、证据与限制。 |


## 2026-12-22 · 源码候选更新

最新已发布预览仍为 r64。此后源码增加了[运行时层碰撞矩阵](../Out/G-LAYER-MATRIX-LIVE-20261222-01/result.json)、[视角模拟标定](../Out/G-LOOK-CALIBRATION-20261222-01/result.json)与[落地音](../Out/G-LANDING-AUDIO-20261222-01/result.json)修正。相关定向测试通过。完整发布尚未包含这些变更。

视角实际设备与 Unity 帧采样的对应、音频实际听感仍待验证。完整首版未签收，关机条件未满足。

### 2026-12-22 · 落地音设备验证

[隔离回环](../Out/LandingDeviceBridgeR65-20261222-01/result.json)验证 KzTimer 角色落地标记连接音频后，Windows 进程流检测到一次声音。初始站地和无跳跃跌落保持静音。探针使用等价的单行连接，完整游戏模块和实际听感仍待验证。首版签收条件不变。

## 2026-12-22 · 落地音进程流补充

[游戏模块端到端测试](../Out/GameplayLandingDevice-20261222-01/audit.json)通过。盒体场景的跳跃与落地经游戏模块调用音频系统，当前进程流峰值 0.158356，跳跃前峰值 0.000031。测试使用现有 r64 原生音频库，物理听感未验证。发布候选仍需在冻结的原生库上复验。完整首版未签收，关机条件尚未满足。

### 2026-12-22 · 发布文件完整性

[现有发布包文件校验](../Out/PublishIntegrityR65-20261222-01/real-package-file-integrity.json)通过，未启动游戏。新增 Publish.ps1 -VerifyFilesOnly 可单独检查清单和文件。该检查不证明游戏运行、来源真实性或完整首版签收。

### 2026-12-22 · r65 源码候选

[源码快照](../Out/FirstVersionCandidateR65-20261222-01/result.json)与当前生产输入核对通过。快照已冻结并留存哈希。尚未生成或验证新游戏发布包，最新发布仍为 r64。完整首版未签收。


## G-LANDING-DEVICE-R65-20261222-01 · 已交还

[复验](../Out/GameplayLandingDeviceR65-20261222-01/audit.json)通过。使用 r65 冻结候选的原生库，游戏模块在盒体场景中跳跃落地后，当前进程流峰值为 0.158386，均方根为 0.008551。跳跃前峰值为 0.000031。构建零警告、零错误，源码和发布输入核对均通过。

[源码核对日志](../Out/GameplayLandingDeviceR65-20261222-01/source-check.log)覆盖 1,898 个快照文件和 1,588 个发布输入。物理听感未验证，r65 完整游戏发布包尚未由本测试验证。

### 2026-12-22 · r65 通用宿主

[自包含宿主](../Out/EngineHostPortableR65-20261222-01/result.json)从 r65 源码快照构建，含原生库、着色器和 VC 运行库。[静态依赖审计](../Out/EngineHostPortableR65-20261222-01/native-dependency-audit.json)通过。[空场景模块测试](../Out/HostPortableContractR65-20261222-01/result.json)验证宿主加载、四次固定步进、更新与退出。宿主不含 LUO 游戏模块，未验证游戏发布、GPU 或真实输入。


## G-UI-SMOKE-R65-20261222-01 · 已交还

[r65 界面回归](../Out/G-UI-SMOKE-R65-20261222-01/audit.json)通过。目录与画布 5 项、关于页与确认导航 1 项、音频设置 1 项均通过，构建零警告、零错误。源码与发布输入在前后均与 r65 快照一致。

测试覆盖托管画布状态、输入和盒体场景。没有打开窗口或采集 GPU 画面，原 Unity 的像素与动态一致性仍需独立对照。右侧备用栏的隐藏条件已由源码核对，实际窗口仍待冻结游戏包验证。

### 2026-12-22 · r65 托管程序集来源

[已有游戏程序集](../Out/ManagedSourceAuditR65-20261222-01/source-report.json)的 99 个源码文档与 r65 快照匹配，PDB 与 PE 标识匹配。[10 个显式嵌入资源](../Out/ManagedSourceAuditR65-20261222-01/resource-report.json)也匹配。引擎契约和音频程序集的[来源核对](../Out/ManagedSourceAuditR65-20261222-01/engine-report-final.json)与[音频核对](../Out/ManagedSourceAuditR65-20261222-01/audio-report-final.json)通过。此项仅证明静态匹配，不证明完整游戏运行或首版签收。


## G-UI-CAPTURE-R65-20261222-01 · 采集交还

[采集与对照审计](../Out/G-UI-CAPTURE-R65-20261222-01/audit.json)通过，六张 1280×720 菜单图见[隐藏窗口回读](../Out/UiMenuCaptureMatchedR65-20261222-01/images/manifest.json)。[设置页](../Out/UiMenuCaptureMatchedR65-20261222-01/images/settings.png)的记录输入与 Unity 固定参考一致，全图平均绝对 sRGB 差为 0.004278，25,473 个像素的最大通道差超过 8。[章节页](../Out/UiMenuCaptureMatchedR65-20261222-01/images/chapters.png)目录数据不同，仅比较共有页眉，平均差为 0.003577。

采集只运行菜单路径，生产源码未改。测试程序新增仅菜单模式，设置参考输入为抗锯齿关闭、多重采样 2×。画面仍有文字与按键框差异，不能签收逐像素一致。窗口边框、动态输入和其他分辨率尚未验证。采集冻结已解除，渲染侧可继续。

### 2026-12-22 · r65 独立预览候选

[r65 预览候选](../Out/FirstVersionPreviewR65-20261222-01/README.txt)已包含宿主、现有游戏程序集和快照项目数据。其[文件与资源校验](../Out/PreviewPackageR65-20261222-01/result.json)及[中文空格路径复验](../Out/PreviewRelocationR65-20261222-01/result.json)通过。异目录复验启动空场景宿主。完整 LUO 游戏运行、GPU 画面和物理输入尚未签收。当前正式发布未替换。


## G-UI-SIDEBAR-WINDOW-R65-20261222-01 · 已交还

[私有窗口复验](../Out/G-UI-SIDEBAR-WINDOW-R65-20261222-01/audit.json)通过。首页和设置页均启用游戏画布，备用侧栏及 HUD 不可见，视口宽度与窗口客户区同为 1280。合成滚轮的列表与选项滚动测试通过，窗口正常关闭。

[首次运行](../Out/SidebarWindowR65-20261222-01/result.json)在状态文件替换时遇到共享锁冲突，读取方式修正后唯一一次复验成功。生产源码与候选清单哈希核对一致。物理输入和窗口边框像素未验证。

### 2026-12-22 · r65 项目与画面验收

[项目打开](../Out/ProjectOpenR65-20261222-01/result.json)的 36 项检查通过。真实项目检查覆盖 .luoproject 元数据，关卡读取负例使用合成数据。未启动游戏。

[渲染四组验收](../Out/ReleaseR65Rendering-20261222-02/evidence-summary.json)均返回 0，源码核对通过。首关 Unity 对照平均绝对 sRGB 差 0.008193，14,019 个像素的最大通道差超过 8。抗锯齿回读 6/6 与 r17 相同，Deferred 回读 18/19 相同。画面存在差异，完整首版尚未签收。

### 2026-12-22 · r65 首关私有窗口

[首关私有窗口](../Out/FirstLevelWindowR65-20261222-01/audit.json)通过目录进入、出生、前进、停止、暂停和重开测试。源码及候选包前后核对通过。输入由测试发送，物理键鼠及 Unity 运行时一致性仍待验证。该项不代表完整首版签收。

## I-FIRST-LEVEL-GEOMETRY-R65-20261222-01 · 已交还

[首关几何与隔离碰撞](../Out/FirstLevelGeometryR65-20261222-01/result.json)通过。9 个静态碰撞体通过顶面射线，出生点地面命中 y=0.5。5 项审计回归和构建通过，源码前后核对一致。未验证角色交互或真实输入。

### 2026-12-22 · r65 实际关卡文件读取

[六个登记关卡](../Out/ProjectLevelReadR65-20261222-01/audit.json)均通过运行时读取校验。该检查未执行关卡行为；其他演示目录条目的运行仍需独立证据。

### 2026-12-22 · 设置滑块修正

[滑块画面对照](../Out/G-SETTINGS-SLIDER-PARITY-R65-20261222-01/audit.json)通过，固定 1280×720 滑块区域与 Unity 参考像素一致。其他区域仍有差异。生产源码已更新，现有 r65 候选包未包含此修正，需下一快照纳入。

## G-UNITY-SCENE-COVERAGE-20261222-01 · 已交还

[只读路径统计](../Out/G-UNITY-SCENE-COVERAGE-20261222-01/result.json)显示原目录 851 个关卡条目中 848 个未填写场景路径，3 个已填写路径的文件均存在。原 Assets 下共 20 个已保存场景，17 个未被目录引用。恢复的第一关单独存在并已登记。

未引用场景可能是工具、示例或其他内容，本次未读取场景内容，不能据此认定它们是可玩关卡。目录条目数量不能作为已实现关卡数量。

### 2026-12-22 · r66 游戏与菜单验收

[r66 游戏审计](../Out/G-R66-GAME-ACCEPTANCE-20261222-01/audit.json)通过。六个登记关卡读取、第一关私有窗口进入、移动、暂停、重开通过。候选程序集的滑块区域与 Unity 固定参考逐像素一致，设置全页平均绝对 sRGB 差为 0.004189。物理输入和动态 Unity 对照仍未验证。完整首版未签收。

## G-R66-WINDOW-INPUT-20261222-01 · 已交还

[首关窗口输入](../Out/G-R66-WINDOW-INPUT-20261222-01/audit.json)通过。模拟跳跃时 y=0.972369，落地 y=0.5；鼠标消息后相机四元数 Y 从 0.707107 变为 0.972422。暂停释放捕获，恢复后重新捕获，重开恢复出生朝向。源码与包前后核对通过。物理设备未验证。


## G-RUN-END-SEMANTICS-20261222-01 · 隔离候选通过

[审计](../Out/G-RUN-END-SEMANTICS-20261222-01/audit.json)与[回归](../Out/RunEndCandidateR66-20261222-01/result.json)通过，41 项通过、0 项失败。原 r66 为 37 项通过、4 项失败。原 Unity 跑图结束只结束计时，关卡完成由独立事件处理。候选移除 run-end 对关卡完成的调用，并让完美跳跃测试先经历一次落地。生产源码仍冻结，等待现有构建核对结束后应用，并在下一集成包复验。Unity 运行时事件顺序尚未对照。

### 2026-12-22 · r66 补充验收

[根构建](../Out/RootBuildR66-20261222-01/result.json)在独立副本通过，托管构建零警告、零错误。[启动初始化失败](../Out/LauncherInitR66-20261222-01/integration.json)与[无效项目恢复](../Out/DirectRecoveryR66-20261222-01/result.json)通过。

[固定门洞视图](../Out/R-PORTAL-VIEW-R66-20261222-01/handoff.json)六个离屏目标与校正目标最大通道差为 0。[Deferred 宿主](../Out/R-DEFERRED-HOST-R66-20261222-01/host-audit/run.json)13 项合成案例通过，旧场景基线仍不匹配。跑图结束语义有已通过的隔离修正，等待下个候选复验。完整首版仍未签收。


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


## G-FIRST-LEVEL-LAYERS-20261222-01 · 已交还

[第一关层与标签审计](../Out/G-FIRST-LEVEL-LAYERS-20261222-01/audit.json)通过。九个对象的层与标签对应 Unity 源场景，32 行碰撞矩阵对应原项目。玩家层为 9，场景层为 0、7、8，标签均为 Untagged。r66 Jolt 的 18 次射线及 14 次盒体玩家占用检查通过，禁用对应层后不再阻挡。可复用测试见 [FirstLevelLayers](../Tests/FirstLevelLayers/README.md)。Unity 动态碰撞轨迹尚未采集。


## G-R68-GAME-RECHECK-20261222-01 · 已交还

[r68 游戏复验](../Out/G-R68-GAME-RECHECK-20261222-01/audit.json)通过。设置草稿、取消、保存和重启恢复及菜单滚动通过，跑图、检查点和关卡流程共 41 项通过。第一关 9 个碰撞体的层与标签匹配源数据，18 次射线、14 次玩家占用检查通过。固定设置页滑块逐像素一致，全页平均绝对 sRGB 差为 0.004189。物理设备和 Unity 动态轨迹未验证。

首次菜单预检因游戏侧修改冻结测试说明停止，恢复该说明的原字节后重试通过。r68 与停止的 r69 文件清单一致，后续交接只写 Workstreams。

## r70 主菜单窗口补充

[主菜单窗口消息检查](../Out/G-HOME-ANIMATED-ROWS-R70-20261222-01/captures/results.json)九项通过，使用私有桌面合成鼠标消息。物理鼠标与 Unity 动态对照仍未验证。完整首版未签收，关机条件未满足。


## r73 补充证据

[设置指针流程](../Out/G-SETTINGS-POINTER-R73-20261222-01/audit.json)通过合成消息测试。[历史基线对照](../Out/R-BASELINE-CONTEXT-R73-20261222-01/result.json)显示六视角相对 Unity 静态参考的平均绝对差均低于 r40。旧基线严格比较仍未通过。完整第一版尚未签收，未关机。
