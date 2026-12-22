# 天空设置历史回归

使用合成天空和隐藏窗口，对照连续历史与显式重置。测试 TAA、时域升频、重复设置和天空旋转。原生回归另检查禁用、纹理销毁和几何历史。

从仓库根目录运行，输出目录需不存在。需要 Windows x64、Visual Studio C++、CMake 和 .NET 8。

~~~powershell
python -B Tests/Rendering/TemporalSkySettingsAudit/Run.py Out/TemporalSkySettings-new --package <发布目录> --stage <冻结源码目录> --source-manifest <源码清单> --manifest-sha <发布清单SHA256> --cmake <cmake路径>
~~~

脚本核对冻结源码、发布库和着色器。当前源码相对冻结版本只能修改 renderer.cpp 与 Temporal.hlsl。脚本构建生产原生库，要求发布基线复现偏差，候选通过。

[r43 对照](../../../Out/TemporalSkySettingsAuditR43-20261221-01/audit.json)使用发布托管程序集。测试仅覆盖合成天空。
