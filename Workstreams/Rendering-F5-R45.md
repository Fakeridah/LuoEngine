# r45 F5 渲染验收记录

来源清单 `5C51AF20AD0343ACC0F4EEEAE0ABF79F29ADFB59580974B01CB2123CC8D8A426`，包清单 `7F5E9757018CBFCEC5888CDF197BAA8B6259BE3D3B9E27CC198E66E22CCA19CD`。

| 范围 | 当前证据 | 边界 |
| --- | --- | --- |
| 第一关 Deferred | [发布主路径](../Out/ReleaseR45Rendering-20261221-01/first-level/run.json)通过，第一关画面与 r18 逐字节一致。[直接检查](../Out/FirstLevelGBufferR45-20261221-04/run.json)测得 640×360、单样本、高精度 GBuffer、9 次网格提交，回读与发布帧逐字节一致。 | 检查使用同一冻结来源的专用采集库，发布帧使用包内原生库。动态运行仍待验证。 |
| 固定机位 | [六机位](../Out/ReleaseR45Rendering-20261221-01/fixed/run.json)通过，Test_A/B/C 与 r43 一致。[r45 受控 2× 采样](../Out/ControlledSamplesR45-20261221-02/run.json)使六张图与 r17 逐字节一致，旧基线最大通道差为 1。 | 默认配置 A/B/C 为 2/1/1。默认图的[B/C 四张旧基线](../Out/NativeF5R45-20261221-01/run.json)最大通道差 55 至 91，超过 1 的像素为 3,589 至 4,713。受控检查未改变生产配置。 |
| 材质、天空、间接光、SSAO、阴影 | [命名宿主及原生测试](../Out/NativeF5R45-20261221-01/run.json)通过合成案例和响应检查。[发布库回读](../Out/TemporalSkyR45-20261221-01/audit-independent-v2.json)核对 19 张 Deferred 图，13 项归档比较通过。 | 这些检查覆盖合成案例。第一关的真实运行时环境覆盖仍待验证。 |
| FXAA、SMAA、GBuffer 精度 | [原生 GPU 回归](../Out/NativeF5R45-20261221-01/native-test.log)检查关闭空间 AA 时的紧凑缓冲和 FXAA/SMAA 的高精度缓冲。[发布 AA 回读](../Out/ReleaseR45Rendering-20261221-01/aa.log)通过。 | 原生测试使用冻结来源编译，发布 AA 使用包内库。 |
| 画面差异 | [第一关 Unity 编辑参考](../Out/ReleaseR45Rendering-20261221-01/first-level/run.json)的 sRGB MAE 为 0.008607，15,758 像素最大通道差超过 8，峰值 103。 | [动态探针](../Out/FirstLevelMotionTemporalR45-20261221-01/analysis.md)覆盖模拟轨迹和历史重置。Unity 同输入动态画面对照仍待验证。 |

## 第一关 GBuffer 检查修复记录

[首次尝试](../Out/FirstLevelGBufferR45-20261221-01/run.json)加载的通用采集库缺少检查导出。[第二次尝试](../Out/FirstLevelGBufferR45-20261221-02/run.json)使用专用采集目标，链接时缺少 `LuoMediaFoundation` 定义。该目标未加入冻结来源的 `media_foundation.cpp`。按 D28 停止并登记。

后续批次将冻结的媒体实现加入测试目标。[第三次尝试](../Out/FirstLevelGBufferR45-20261221-03/run.json)发现 CMake 路径反斜杠转义错误。修正路径传参后，[第四次检查](../Out/FirstLevelGBufferR45-20261221-04/run.json)全部步骤退出 0。31 项发布输入和冻结来源在运行前后核对，采集与发布 RGBA 的 SHA-256 均为 `75E6BEF88452D82EE230405A7A3F70BFAAAD8D90EFD01E40A898FEC11BA981FD`。

修正仅涉及测试目标及检查脚本。生产源码和发布包均未改动。登记见 [链接依赖](../Out/FirstLevelGBufferR45LinkRepairRegistration-20261221-01.json)和[路径传参](../Out/FirstLevelGBufferR45PathRepairRegistration-20261221-01.json)。

## 固定机位采样复核

[r45 受控结果](../Out/ControlledSamplesR45-20261221-02/run.json)复用默认采集的原生库、场景和着色器，仅在测试宿主将采样数设为 2。六张图均与 r17 一致，旧基线比较通过。默认配置仍为 A/B/C 2/1/1，旧基线差异保留。首次清单读取失败及修正登记见 [首次结果](../Out/ControlledSamplesR45-20261221-01/run.json)和[修正登记](../Out/ControlledSamplesR45RepairRegistration-20261221-01.json)。复跑命令见 [DeferredSceneHost](../Tests/Rendering/DeferredSceneHost/README.md)。
