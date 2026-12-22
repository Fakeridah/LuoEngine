# 生产菜单与 HUD GPU 回读

探针从真实 GameSession 调用屏幕呈现、鼠标点击、键盘回调和 RendererBridge。主菜单、返回主页、章节、设置及测试关卡 HUD 分别进行 GPU 回读。每页移除文字和精灵再回读，以检查两者确实贡献像素。进入 HUD 的场景由探针直接请求加载，章节入口交互与关卡完整流程仍需单独验证。

阶段目录需有已编译的 LuoNative 和 LuoCaptureNative。输出必须位于仓库 Out 下的全新目录。

~~~powershell
& Tests/Rendering/ProductionMenuProbe/RunProductionMenuProbe.ps1 -StageRoot . -CaptureNative .\Out\ParticleAcceptance-r01\native\Release\LuoCaptureNative.dll -OutputRoot .\Out\ProductionMenuProbe-new
python -B Tests/Rendering/ProductionMenuProbe/VerifyProductionMenuProbe.py --check-current
~~~

没有指定 CaptureNative 时使用阶段目录中的 Out/RenderingTests/Release/LuoCaptureNative.dll。脚本比较运行前后源码及库指纹，变化时要求重试。

[通过证据](Evidence-2026-12-20-r02/manifest.json)来自当前生产树的隐藏窗口。主菜单、章节、设置和 HUD 均有可见文字与精灵贡献。可见窗口交互及与原画的逐像素一致性尚未由此探针证明。[此前黑屏基线](Evidence-2026-12-20-r01/manifest.json)来自旧的隔离阶段。
