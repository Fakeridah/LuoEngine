# 游戏菜单隐藏窗口采集

采集程序通过真实 GameSession、游戏屏幕呈现和 RendererBridge 读取 GPU 输出。它会打开隐藏的 LuoEngine 测试窗口，不控制桌面。

先构建 LuoNative，再运行以下命令。输出目录必须不存在，且位于仓库的 Out 下。

```powershell
& Tests/Gameplay/ScreenCapture/RunTaaPreviewCapture.ps1 -OutputRoot Out/TaaPreviewCapture-new
```

可用 PhysicsNativeDirectory 指定已构建的 LuoNative.dll 所在目录。脚本创建隔离源码快照，编译匹配的渲染采集库，执行菜单输入回调，检查预览分界移动后的 GPU 像素差异，并复核来源哈希。真实鼠标拖动、窗口焦点和原版动态画面的对照需要单独验收。

[2026-12-20 证据](../Evidence/TaaPreview-2026-12-20-r01/manifest.json)包含初始和移动后的图像、构建日志、测试结果与来源清单。

采集程序也会输出关于页和确认弹窗。确认弹窗的来源、输入回调测试和图像见 [确认弹窗证据](../Evidence/ConfirmationMenu-2026-12-20-r01/manifest.json)。

采集程序还会触发一次缺失关卡并输出加载失败页面。恢复流程与图像见 [加载失败证据](../Evidence/LoadRecovery-2026-12-20-r01/manifest.json)。

第一关与传送门演示也由该程序采集。第一关菜单、出生、移动和暂停画面见[第一关证据](../Evidence/FirstLevelFromMenu-2026-12-20-r01/manifest.json)。采集使用隐藏渲染窗口和程序输入，实际桌面输入由窗口探针单独验证。
自述对话布局也会输出一张隐藏 GPU 回读图。示例文字仅用于布局验证，触发与语音切换由自动测试覆盖。见 [自述对话证据](../Evidence/SelfDialogue-2026-12-20-r01/manifest.json)。