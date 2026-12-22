# 第一版场景阴影检查

使用生产 GameSession 和 RendererBridge，在三关六个固定机位检查导入的非投影标记。1024、2048、4096 三档在关闭投影时的画面差异均不超过 1。测试临时清除非投影标记以启用投影，记录开关差异和分辨率差异。主视图与同配置离屏视图、重复固定帧的差异均不超过 1。实际 PortalLab 六个视图的共享非投影标记也通过检查。

[证据](Evidence-2026-12-20-r02/manifest.json)保存场景开关图、逐机位统计及来源哈希。测试中的强制投影仅用于诊断。固定帧检查不能证明移动时无闪烁、痤疮或悬浮阴影。实际动态画面与设备性能仍待验证。

使用已完成根构建的隔离快照。输出目录必须不存在。

~~~powershell
& Tests/Rendering/ShadowSceneHost/RunShadowScene.ps1 -StageRoot Out/RenderingHandoff-20261220-r02-stage -OutputRoot Out/ShadowScene-new
python -B Tests/Rendering/ShadowSceneHost/VerifyShadowSceneR02.py --check-current
~~~

最新证据使用 2026-12-20 r02 隔离源码快照。采集后 1,781 项生产来源与当时工作区复核一致。
