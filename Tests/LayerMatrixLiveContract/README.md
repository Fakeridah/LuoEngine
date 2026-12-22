# 运行时层碰撞矩阵契约

测试动态物体休眠后禁用碰撞、其他层保持接触、恢复碰撞，以及场景切换后的矩阵同步。原生测试库只编译生产 physics.cpp，使用项目的 Jolt 配置。完整发布仍须构建 LuoNative。

在仓库根目录使用 Visual Studio 2022 的 CMake 生成器配置 Tests/LayerMatrixLiveContract/Native，构建 LuoPhysicsTestNative。将生成的 LuoNative.dll 复制到托管测试输出目录。构建 Luo.LayerMatrixLiveContract.csproj 后运行生成的 DLL，参数为独立的测试夹具目录。构建产物与夹具应放在 Out/ 的新目录。
