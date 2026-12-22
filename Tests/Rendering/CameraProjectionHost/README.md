# 运行时相机投影检查

使用生产 GameSession 读取 PortalLab 的相机，核对垂直视野 73.73979°、远平面 1000 米及门激活时的近平面 0.01905 米。随后分别设置 0.01 和 0.01905 米，检查六个递归视图接收相同投影参数。

GPU 固定几何检查覆盖两种近平面、远平面内外、视野边缘、离屏视图按主窗口比例投影，以及世界裁剪平面。结果与图像见[证据](Evidence-2026-12-20-r01/manifest.json)。运行时游戏和关卡版本保存在来源清单中，游戏工作流继续修改时可重新采集。

~~~powershell
& Tests/Rendering/CameraProjectionHost/RunCameraProjection.ps1 -StageRoot Out/RenderingHandoff-20261220-r02-stage -OutputRoot Out/CameraProjection-new
python -B Tests/Rendering/CameraProjectionHost/VerifyCameraProjection.py --check-current
~~~

复跑使用已完成根构建及原生捕获库构建的隔离快照。`--check-current` 核对渲染来源与探针，完整游戏来源以归档清单为准。测试使用隐藏窗口和合成几何，实际窗口的操作由窗口探针验证。
