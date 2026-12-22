# r47 F5 渲染交接

源码清单 `9F7C7A6D1EE797C7FF8F000F098EC75E21E2117366F152CF7552CF01253A3A56`，包清单 `4E399341D5AD91F8F71DBB8BCCC21FFFC514A80AF5E655EC6FDFE6AC13CC38B3`。

- [发布画面](../Out/ReleaseR47Rendering-20261221-01/run.json)的第一关、固定机位、AA、Deferred 四组通过。[来源对照](../Out/ReleaseR47Rendering-20261221-01/source-comparison.json)中 48 项原生渲染、86 项托管渲染与宿主、11 项场景资源与 r45 一致。
- [第一关缓冲](../Out/FirstLevelGBufferR47-20261221-01/run.json)实测 640×360、单样本、高精度、9 次网格提交。采集 RGBA 与发布帧逐字节一致。第一关与 Unity 编辑参考的 sRGB MAE 为 0.008607，15,758 像素最大通道差超过 8，峰值为 103。
- [天空专项](../Out/TemporalSkyR47-20261221-01/run.json)使用包内原生库、托管程序集和着色器。TAA、时域升频平均 RGB 字节差为 0.000734、0.001289，峰值均为 1。设置历史检查通过。
- [固定采样受控复核](../Out/ControlledSamplesR47-rendering-20261221-01/run.json)将三关测试宿主设为 2×。六张图与 r17 逐字节一致，旧参考最大通道差为 1。默认 A/B/C 为 2/1/1，B/C 四张默认图对旧基线的差异仍须披露。r45 的[默认基线记录](../Out/NativeF5R45-20261221-01/run.json)列出差异范围。

命令见 [天空](../Tests/Rendering/TemporalSkyDeferredAudit/README.md)、[第一关缓冲](../Tests/Rendering/FirstLevelPathAudit/README.md)和[固定采样](../Tests/Rendering/DeferredSceneHost/README.md)说明。真实 Unity 同输入动态画面对照仍待验证。生产源码和发布包未改。

## R-F5-NATIVE-R47-20261221-01 · 冻结源码原生回归

[原生回归](../Out/NativeF5R47-rendering-20261221-01/run.json)在 r47 冻结源码上编译并通过原生图形测试、Deferred 回读和前后源码核验。设备为 RTX 4070 Ti SUPER，原生测试尺寸为 640×480。[测试日志](../Out/NativeF5R47-rendering-20261221-01/native-test.log)记录天空时域、抗锯齿等检查。此项从冻结源码编译，发布库检查见上方专项。

旧场景基线仍未通过。A 两图峰值差为 1，B/C 四图峰值差分别为 91、55、90、55。受控 2× 采样见上方记录。源码清单为 9F7C7A6D1EE797C7FF8F000F098EC75E21E2117366F152CF7552CF01253A3A56，结果 SHA-256 为 504C6BB2F18BF63D9E76612EEFE4489E14AEC6A9CC05F334EFBDC89DC6A3EE89。生产源码和发布包未改。真实 Unity 同输入动态对照仍待验证。

## R-F5-TIMING-R47-20261221-01 · 第一关渲染耗时

[发布包测量](../Out/FirstLevelRenderTimingR47-rendering-20261221-01/run.json)核验 586 个包文件和冻结源码，构建及采集通过。[原始数据](../Out/FirstLevelRenderTimingR47-rendering-20261221-01/capture/results.json)记录 720p、1080p 各 100% 线性输出与 50% 时域升频。每档预热 30 帧，测量 120 帧。

四档 CPU 提交中位数依次为 0.138、0.123、0.296、0.121 毫秒，P95 为 0.258、0.205、0.633、0.233 毫秒。托管线程分配为每帧 20,160 字节。隐藏窗口关闭 VSync，提交包含 Present，GPU 命令可异步执行。回读耗时另列于原始数据，尚无 GPU 时间戳和可见窗口帧率结论。生产源码与发布包未改。

## R-F5-BRIDGE-ALLOC-R47-20261221-01 · 宿主分配候选

[隔离对照](../Out/BridgeAllocR47-rendering-20261221-01/run.json)通过两套构建和四档采集。空计划集合跳过临时分配后，每帧托管线程分配从 20,160 降至 18,672 字节，减少约 7.4%。四张回读图逐字节一致。CPU P95 有波动，暂不据此判断帧率提升。

[候选补丁](../Out/BridgeAllocR47-rendering-20261221-01/RendererBridge.patch)基于 r47 冻结宿主，SHA-256 为 1BA544842F4005996A77C31C04CE82967339695E5EA1E27789AEDDCC60033871。调用方、生命周期和交还条件见[登记](../Out/BridgeAllocR47Registration-rendering-20261221-01.json)。候选只测了第一关空计划。非空纹理、视图、视频与清理分支仍需专项回归。宿主由集成维护，冻结期间未合并生产文件。

## R-F5-BRIDGE-PARITY-R47-20261221-03 · 宿主候选专项回归

[隔离回归](../Out/BridgeParityR47-rendering-20261221-03/run.json)全部步骤退出 0。23 组[主视图与离屏视图比较](../Out/BridgeParityR47-rendering-20261221-03/views-probe.log)与直接渲染一致。[视频与表面效果](../Out/BridgeParityR47-rendering-20261221-03/video-probe.log)通过时钟、循环、非阻塞追帧和清理。[纹理采样](../Out/BridgeParityR47-rendering-20261221-03/filter-capture/results.json)通过过滤、各向异性和清理恢复。来源前后核验通过。

[首次失败](../Out/BridgeParityR47-rendering-20261221-01/run.json)来自发布快照未包含测试目录。[第二次失败](../Out/BridgeParityR47-rendering-20261221-02/views-build.log)来自旧探针缺少 IPhysicsWorld.SetLayerCollisionMatrix。按 D28 停批并[登记修复](../Out/BridgeParityR47StopAndRepairRegistration-rendering-20261221-01.json)，仅在隔离探针补齐未使用的接口，未修改冻结源码。测试使用冻结源码编译的采集库，覆盖合成用例，真实完整场景与动态输入仍待验证。

复跑脚本为 Tests/Rendering/FirstLevelRenderTiming/ValidateBridgeCandidate.py，输入包括[候选结果](../Out/BridgeAllocR47-rendering-20261221-01/run.json)、冻结来源和[测试输入清单](../Out/BridgeParityR47RepairRegistration-rendering-20261221-01.json)。候选补丁仍待集成审查与解冻合并。

## R-F5-BRIDGE-PRECHECK-R47-20261221-01 · 补丁预检

[预检](../Out/BridgeParityR47-rendering-20261221-03/patch-precheck.json)确认候选补丁可应用到当前宿主。源文件 SHA-256 与 r47 冻结版本一致。集成解冻后可再次运行 `git apply --check --whitespace=nowarn Out/BridgeAllocR47-rendering-20261221-01/RendererBridge.patch`。合并后需重新构建并验证完整发布包。
