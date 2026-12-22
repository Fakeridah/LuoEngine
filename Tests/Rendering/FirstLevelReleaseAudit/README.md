# 首关发布包核对

在 Windows x64、.NET 8 和 D3D11 环境中，针对脚本内固定的 r19 发布包运行。

~~~powershell
python -B Tests/Rendering/FirstLevelReleaseAudit/Run.py Out/FirstLevelReleaseR19-new
python -B Tests/Rendering/FirstLevelReleaseAudit/CompareSources.py Out/FirstLevelReleaseR19-new/source-comparison.json
~~~

输出目录必须尚不存在。宿主使用冻结源码的渲染桥，加载发布包的运行程序集、原生库、着色器和首关资源。脚本核对所用发布文件与清单、冻结来源，并对初始化后的单帧进行比较。Unity 参考来自编辑模式。此测试没有测量运行时事件顺序或动态画面，也没有读取发布库的内部 GBuffer。
