# C# 项目模块与 C++ 库

LuoEngine 的游戏模块实现 `Luo.Engine.IGameModule`。项目文件的 `moduleType` 使用完整类型名和程序集名，例如 `Fixture.Custom.Module, Fixture.Custom`。模块需要公开的无参构造函数。

## 可运行示例

- [C# 模块](../Tests/NativeInteropFixture/Module.cs)通过 P/Invoke 调用原生函数。
- [C++ 库](../Tests/NativeInteropFixture/Add.cpp)使用 C 导出和 `__cdecl` 调用约定。
- [测试宿主](../Tests/NativeInteropFixture/Runner.cs)从项目目录加载模块，并核对原生库的实际加载位置。
- [r40 测试结果](../Out/NativeInteropReleaseR40-20261221-01/result.json)通过。

构建 C# 模块时引用宿主的 `Luo.Engine.dll`。将模块 DLL、生成的同名 `.deps.json`、原生 DLL 及模块依赖放在项目文件所在目录。宿主共享 `Luo.Engine` 契约类型。C++ 与 C# 两侧需要保持调用约定、参数布局和内存所有权一致。

运行完整示例需要 Windows x64、.NET 8 SDK、Visual Studio C++ 工具和 CMake。以下命令使用 r40 的冻结源码及发布包，输出目录必须尚未存在。

```powershell
$stage = "Out/PublishSource-e1c90d7f93e84b89afba875f7db15836-stage"
$package = "Out/release/LuoEngine-preview-20261221-r40"
$cmake = (Get-Command cmake.exe).Source
python -B Tests/PublishPortability/Modules.py $stage $package Out/NativeInteropExample --cmake $cmake
```

测试会构建 C++ DLL、C# 模块和独立宿主，创建隔离项目并验证调用结果。若 CMake 未加入 PATH，可将 `$cmake` 设为 Visual Studio 自带 CMake 的完整路径。
