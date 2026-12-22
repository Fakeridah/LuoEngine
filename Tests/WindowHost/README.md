# 启动器窗口检查

在 Windows x64 上对已生成的发布目录运行以下命令。

```powershell
dotnet run --project .\Tests\WindowHost\Luo.WindowHost.csproj -c Release -- .\Out\release\LuoEngine
```

检查程序创建独立的 Windows 桌面，不将其切换为用户当前桌面。它验证启动器默认项目、无效路径提示、项目初始化失败后的错误提示与启动器恢复、启动游戏、窗口大小变化、菜单鼠标点击和键盘确认，以及进程退出。测试结束后关闭所创建的窗口和进程。

检查使用定向窗口消息，真实设备输入、输入焦点切换和可听音频仍需分别验收。剪贴板检查见 Tests/ClipboardHost，角色移动与固定门的窗口消息检查见 Tests/WindowInputProbe。

