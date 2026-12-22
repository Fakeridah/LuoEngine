# 宿主 Unicode 剪贴板测试

构建 `Luo.ClipboardHost.csproj` 后运行输出的 `Luo.ClipboardHost.exe`，参数为 LUO 的 `.luoproject` 路径。测试创建名称唯一的窗口站和桌面，再启动子进程。子进程核对窗口站与桌面名称后才访问剪贴板。隔离失败时测试直接报错，不访问当前剪贴板。

测试覆盖 Unicode 和换行往返、替换、空文本拒绝、错误线程单元的失败报告与数据保留。测试使用生产 `PlayerForm` 的快捷键处理和剪贴板接线，通过游戏目录搜索界面验证复制、剪切、粘贴、换行过滤及剪切失败时的文本保留。快捷键事件由测试构造，物理键鼠焦点仍需实际设备验证。

发布审计会构建并运行该测试。创建命名窗口站需要 Windows 权限，权限不足时测试失败。测试不切换输入桌面，也不修改用户桌面的剪贴板。Windows 文档参见 [CreateWindowStationW](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-createwindowstationw) 和 [CreateProcessW](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-createprocessw)。
