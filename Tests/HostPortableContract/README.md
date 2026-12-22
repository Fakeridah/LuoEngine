# 自包含宿主运行检查

此测试用空场景和独立测试模块启动指定的 LuoPlayer。检查模块初始化、四次固定步进、四次更新与退出。进程使用隐藏的验证模式，不加载 LUO 游戏模块。

运行 `Tests/HostPortableContract/Run.ps1 -HostDirectory <宿主目录> -OutputDirectory <新的输出目录>`。

需要 .NET 8 SDK 构建测试模块。宿主使用自身的运行库与原生库。测试结果和进程日志写入输出目录。此项不验证完整游戏、窗口输入或 GPU 画面。

