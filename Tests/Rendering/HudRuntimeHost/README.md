# 首版运行时 HUD 回读

探针使用第一关的 GameSession、游戏 HUD 生成和生产 RendererBridge。模拟 32 个 128 Hz 移动 tick 后检查计时与速度变化，并在相同场景帧中分别绘制和隐藏文字。回读核对变化像素是否落在文字矩形内。窗口不显示，使用内存存储。

在 Windows x64、.NET 8 和支持 D3D11 的环境中，先准备 SpriteSlice r07 证据对应的原生库，再使用新的 Out 子目录。

~~~powershell
python -B Tests/Rendering/HudRuntimeHost/Run.py --output Out/HudRuntime-new
python -B Tests/Rendering/HudRuntimeHost/Verify.py --output Out/HudRuntime-new --source-root .
~~~

批次记录保存源码哈希、原生库哈希、命令、退出码与日志。核对器重新读取 PNG 并计算差异。该测试使用模拟输入，不能证明物理设备焦点。
