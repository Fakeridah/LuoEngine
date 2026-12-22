# 第一关运行时相机与画面检查

使用第一关隔离源码快照，通过生产 GameSession 与 RendererBridge 在隐藏窗口采集第一关出生点。相机视野为 73.73979°，近平面 0.01 米，远平面 1000 米。九个静态网格对象参与渲染，临时隐藏场景对象后有 124,980 个像素的最大通道差超过 8。重复固定帧没有超过 1 的色值差。

[证据](Evidence-2026-12-20-r01/manifest.json)保存画面、隐藏对象对照、运行来源和构建日志。场景材质与原版逐像素一致性尚未验证。游戏入口与场景来源以归档清单为准，`--check-current` 核对渲染来源和探针。

~~~powershell
& Tests/Rendering/FirstLevelCameraHost/RunFirstLevelCamera.ps1 -StageRoot Out/FirstLevelCapture-20261220-r02-stage -CaptureBuildRoot Out/FirstLevelCapture-20261220-r02/native -OutputRoot Out/FirstLevelCamera-new
python -B Tests/Rendering/FirstLevelCameraHost/VerifyFirstLevelCamera.py --check-current
~~~

源码快照须已构建原生物理库。捕获库的 CMake 源目录必须指向同一快照。探针会从快照重新构建游戏与托管桥接。
