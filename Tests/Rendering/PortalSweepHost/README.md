# 固定传送门相机检查

使用生产 GameSession、PortalViews 和 RendererBridge，在 PortalLab 的固定门对前采集 3、1.5、0.6、0.2 米处的画面，再将越过门面的相机位置与朝向映射到出口侧。每个门各 6 个机位，主图为 640×360，阴影图为 1024。六个门洞视图均执行 GPU 回读，重复固定帧的 RGB 通道差均不超过 1。

[证据](Evidence-2026-12-20-r02/manifest.json)包含每个机位的画面，以及门面临时隐藏时的对照图。8 个门前机位均有超过 100 个像素发生大于 8 的色值变化。门面隐藏仅用于测量。测试验证相机映射和渲染，玩家运动、实际碰撞及窗口输入由对应工作流另行验证。此证据使用归档源码快照，游戏入口与运行时在之后有并行改动，最终发布仍需重新验证。

复跑需要已完成根构建的隔离快照，输出目录须不存在。

~~~powershell
& Tests/Rendering/PortalSweepHost/RunPortalSweep.ps1 -StageRoot Out/RenderingHandoff-20261220-r02-stage -OutputRoot Out/PortalSweep-new
python -B Tests/Rendering/PortalSweepHost/VerifyPortalSweepR02.py --check-current
~~~

`--check-current` 核对渲染、固定门对及探针输入。完整运行时和游戏版本以证据中的源码清单为准。
