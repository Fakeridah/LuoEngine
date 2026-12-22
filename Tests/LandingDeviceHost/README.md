# 落地音设备回环

此探针用现有角色程序集、盒体物理测试世界和原生音频库运行一次 KzTimer 跳跃。角色产生落地标记后，探针按游戏中的一行调用方式播放落地音。Windows 回环仅捕获探针自身进程。

使用 PowerShell 运行

```powershell
.\Tests\LandingDeviceHost\Run.ps1 -ManagedDirectory <包含LUO.Game.dll的已构建目录> -NativeLibrary <LuoNative.dll路径> -OutputDirectory <新的输出目录>
```

需要 .NET 8、Visual Studio 2022 C++ 工具和支持进程回环的 Windows 音频环境。探针会播放一次落地音，效果总线音量为 0.4，不更改系统音量。运行前应确认传入的程序集来自需要核验的构建。

测试检查初始站地、无跳跃跌落、跳跃、落地与站立后的重复播放。结果保存输入哈希、构建日志与回环数据。此测试直接调用角色与音频，并按相同条件连接两者。完整游戏模块、实际扬声器听感和 Unity 帧时序仍需另外验证。

