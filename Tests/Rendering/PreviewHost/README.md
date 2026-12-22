# 首版预览渲染复验

[同一快照的证据](Evidence-2026-12-20-r01/manifest.json)对应 `PublishSource-2f5c1592918c4f3695708c8ff5aa24da-stage`。包含 13 项 Deferred GPU 对照、三关六机位、场景阴影、固定门相机、运行时投影与第一关画面。所有结果均为隔离快照的固定帧检查。

Deferred 六机位最大 RGB 通道差不超过 1。第一关出生点的九个网格可见，隐藏场景对象的对照有 124,980 个像素变化超过 8。相机与门洞投影参数通过检查。原版材质逐像素一致性、动态画面质量和最终发布包仍需独立验证。

先验证证据，再按需复跑。输出目录须为 `Out` 下的新目录。

~~~powershell
python -B Tests/Rendering/PreviewHost/VerifyPreviewRendering.py --check-current
python -B Tests/Rendering/PreviewHost/VerifyDeferredPreview.py
$stage='Out/PublishSource-2f5c1592918c4f3695708c8ff5aa24da-stage'
& Tests/Rendering/PreviewHost/RunDeferredPreview.ps1 -StageRoot $stage -OutputRoot Out/DeferredPreview-new
& Tests/Rendering/ShadowSceneHost/RunShadowScene.ps1 -StageRoot $stage -OutputRoot Out/ShadowPreview-new
& Tests/Rendering/PortalSweepHost/RunPortalSweep.ps1 -StageRoot $stage -OutputRoot Out/PortalPreview-new
& Tests/Rendering/CameraProjectionHost/RunCameraProjection.ps1 -StageRoot $stage -OutputRoot Out/CameraPreview-new
& Tests/Rendering/FirstLevelCameraHost/RunFirstLevelCamera.ps1 -StageRoot $stage -CaptureBuildRoot "$stage/Out/RenderingTests" -OutputRoot Out/FirstLevelPreview-new
~~~

`--check-current` 检查渲染来源和测试输入。游戏、场景与运行时的完整版本见证据中的 `source-manifest.json`。预览包发布后若源码继续变化，需重新冻结与验收。

## 画面采集修正后的候选

[最新候选证据](Evidence-2026-12-20-r02/manifest.json)使用 1,810 项源码，包含主画面透明通道修正。根构建、13 项 Deferred 对照、六机位、阴影、固定门、相机及第一关回读均通过。完整当前来源核对发现游戏的第一关配置导出文件已在采集后变化，见 [核对日志](Evidence-2026-12-20-r02/current-verify.log)。该候选尚未完成最终发布冻结。

~~~powershell
python -B Tests/Rendering/PreviewHost/VerifyPreviewRenderingR02.py --check-current
python -B Tests/Rendering/PreviewHost/VerifyDeferredPreviewR02.py
~~~

`--check-current` 核对渲染来源与测试输入。完整源码版本见归档清单。游戏继续修改后需由集成重新冻结。
