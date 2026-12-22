# F5 渲染证据与差异

本页汇总 r24 发布包的渲染证据。首关动态画面仍未与 Unity 运行时对照。历史批次和差异保留在下文。

| 项目 | 已验证 | 剩余差异或边界 |
| --- | --- | --- |
| 材质 | [r24 Deferred 合成比较](../Out/RenderingReleaseR24-20261221-r01/deferred/png/comparison.json)覆盖底色、法线、金属光滑度、遮蔽、发光及裁剪。[静态导入核对](../Out/FirstLevelImportAuditR24-20261221-r01/report.json)通过。 | [首关静态画面](../Out/RenderingReleaseR24-20261221-r01/first-level/run.json)仍与 Unity 有表面差异，具体成因尚未确认。 |
| 天空 | [r24 GPU 回归](../Out/RenderingReleaseR24-20261221-r01/deferred/gpu-test.log)包含天空方向响应。[19 张回读](../Out/RenderingReleaseR24-20261221-r01/deferred/all-readbacks.json)与 r17 一致。 | 首关序列化天空为内置 10304。运行时相机和环境覆盖尚未确认。 |
| 间接光与 IBL | [r24 合成比较](../Out/RenderingReleaseR24-20261221-r01/deferred/png/comparison.json)分别覆盖光照贴图、探针和环境贴图，最大 RGB 色值差均为 1。 | 此比较使用归档独立渲染参考。首关运行时探针与反射环境的来源和顺序尚未验证。 |
| SSAO | 合成 `ao` 案例最大 RGB 色值差为 1，[r24 日志](../Out/RenderingReleaseR24-20261221-r01/deferred/gpu-test.log)记录接触响应。[原版默认值核对](../Out/FirstLevelGraphicsDefaults-20261221-r01/results.json)记录高质量默认渲染器的 SSAO 功能关闭。 | 原版运行时覆盖未验证。合成开启案例不代表首关默认开启。 |
| 阴影 | [r24 GPU 回归](../Out/RenderingReleaseR24-20261221-r01/deferred/gpu-test.log)记录方向光阴影响应。原版高质量主光阴影图为 4096 像素。 | 首关动态阴影覆盖仍未验证。此前停止的诊断保持停止。 |
| 抗锯齿 | [r24 发布 DLL 回归](../Out/RenderingReleaseR24-20261221-r01/aa/run.json)验证关闭、FXAA、SMAA 的合成回读和切换。内部 GBuffer 精度断言来自独立测试。 | r24 发布回读与 r17 相同，GBuffer 内部读数未在 r24 发布库直接读取。 |
| 固定机位 | [r24 六机位](../Out/RenderingReleaseR24-20261221-r01/fixed/run.json)与 r18 默认 PNG 逐字节一致。Unity 参考比较的 sRGB MAE 为 0.003486 至 0.004689。 | 固定机位使用存档的 Unity 编辑模式参考。旧宿主基线在 B/C 四机位的差异保留。 |

[r15 至 r17 来源核对](../Out/RenderingF5Evidence-20261221-r16/results.json)和[r16 至 r17 来源核对](../Out/RenderingF5Evidence-20261221-r17/results.json)记录具体范围。来源一致可用于追溯测试适用性，运行证据以各批次为准。

## r17 发布 DLL 补充

[发布 DLL 对照](../Out/ProductionDeferred-R17-20261221-r02/png/comparison.json)覆盖 13 个合成案例，均与归档的改动前参考相差最多 1 个 RGB 色值。[GPU 日志](../Out/ProductionDeferred-R17-20261221-r02/gpu-test.log)记录方向光阴影和 SSAO 接触响应。天空方向随相机旋转的断言通过。此处仍缺首关动态画面的运行证据。

## r18 固定机位差异

[r18 旧宿主基线比较](../Out/DeferredR18Scene-20261221-r01/comparison.log)在 B/C 四机位失败。实际 MSAA 由 2×变为单样本，FXAA 保持启用。[同一 Unity 参考的逐机位报告](../Out/UnityParityR18-20261221-r01/release-delta.json)显示 B/C 的 sRGB MAE 和超过 8 色值差的像素占比均降低。其他游戏改动的独立影响尚未隔离。旧基线失败保留，首关动态画面仍待验证。

[r18 受控采样实验](../Out/DeferredR18ControlledSamples-20261221-r01/run.json)将测试宿主设为 2× 后，六张图与 r17 完全一致。r18 默认单样本图仍使用其自身的 Unity 比较结果。旧宿主基线的失败记录保留。

## r18 首关

[r18 主路径](../Out/FirstLevelPathR18-20261221-r02/run.json)提交 9 个网格，主 GBuffer 为 640 × 360、单样本、全精度。生产与读数库单帧逐字节一致。[Unity 离线比较](../Out/FirstLevelUnityR18-20261221-r02/comparison/comparison.json)确认机位一致，sRGB MAE 为 0.008607，超过 8 色值差的像素占 6.839%。参考是编辑模式画面，首帧事件顺序和动态运行仍待验证。

[残差分布](../Out/FirstLevelResidualR18-20261221-r01/residual.json)显示，r18 的 15,758 个显著差异像素中有 15,240 个也出现在历史静态表面转换帧。超过 32 色值差的像素由历史的 283 个降至 109 个。两张原生图的 RGB 平均绝对差为 0.137 色值。区块分布供定位使用，具体成因尚未确认。首关逐像素一致性和动态运行均未签收。

## r19 发布包

[实际发布包首关捕获](../Out/FirstLevelReleaseR19-20261221-r01/run.json)与 r18 RGBA 逐字节一致。所用发布输入 31 项哈希通过，Unity 参考指标保持 sRGB MAE 0.008607、15,758 个像素超过 8 色值差。测试使用隐藏窗口，覆盖初始化静态帧。r19 内部 GBuffer 和动态事件顺序尚未读取。

[来源核对](../Out/FirstLevelReleaseR19-20261221-r01/source-comparison.json)显示 r18 至 r19 的原生渲染、托管渲染与宿主、首关资源和固定场景数据均一致。游戏代码有变化。

[r19 固定机位](../Out/FixedReleaseR19-20261221-r01/run.json)六张图与 r18 默认图逐字节一致。测试使用发布游戏程序集、物理库和冻结源码构建的读数库。对 Unity 编辑模式参考的 sRGB MAE 为 0.003486 至 0.004689。旧宿主基线在 B/C 四机位的差异保留。首关实际发布库的主路径画面见上文。

[r19 发布库抗锯齿测试](../Out/ProductionAAR19-20261221-r01/run.json)六张 RGBA 与 r17 一致。FXAA 与 SMAA 的边缘响应、平面保持、模式切换与关闭恢复均通过。高精度 GBuffer 内部读数来自此前独立测试，渲染源码与 r19 一致。

[r19 发布库 Deferred 合成回归](../Out/ProductionDeferredR19-20261221-r01/png/comparison.json)13 项案例与归档参考的最大 RGB 色值差为 1。[全部 19 张回读](../Out/ProductionDeferredR19-20261221-r01/all-readbacks.json)与 r17 逐字节一致。GPU 日志记录阴影响应 2,262 像素、SSAO 响应 8,419 像素。

F5 的发布库合成、固定机位和首关静态画面证据已归档，供集成侧审阅。旧宿主基线差异和首关与 Unity 的表面差异均已记录。运行时动态画面尚未与 Unity 对照。

[首关静态材质导入审计](../Out/FirstLevelImportAudit-20261221-r01/report.json)核对九个对象的材质因子、16 个贴图引用、UV 变换和转换贴图哈希，未发现导入字段差异。原始贴图采样与着色计算仍需分别判断，现有画面差异的成因尚未确认。

## r20 发布核对

[四组 r20 回归](../Out/RenderingReleaseR20-20261221-r01/run.json)通过。首关单帧与 r18 相同，六个固定机位与 r18 相同，抗锯齿六张和 Deferred 19 张回读与 r17 相同。[来源核对](../Out/RenderingReleaseR20-20261221-r01/source-comparison.json)显示原生渲染、托管渲染与宿主、首关及固定场景资源均无变化。首关、抗锯齿和合成测试使用发布原生库，固定机位使用同源码构建的离屏读数库。首关 Unity 参考为编辑模式，动态顺序和表面残差成因尚未确认。

[r20 静态材质审计](../Out/FirstLevelImportAuditR20-20261221-r01/report.json)覆盖九个对象和 16 个贴图引用，逐项结果与 r19 相同。原始采样和着色器计算的限制保持不变。


## r21 发布核对

[四组回归](../Out/RenderingReleaseR21-20261221-r01/run.json)全部通过。[来源比较](../Out/RenderingReleaseR21-20261221-r01/source-comparison.json)显示原生渲染 48 项、托管渲染与宿主 85 项、场景资源 11 项与 r20 一致。游戏代码 96 项中 9 项有变化。

[首关](../Out/RenderingReleaseR21-20261221-r01/first-level/run.json)发布库静态帧与 r18 相同，Unity 编辑模式参考的 sRGB MAE 为 0.008607，15,758 个像素超过 8 色值差。[六固定机位](../Out/RenderingReleaseR21-20261221-r01/fixed/run.json)与 r18 相同。[抗锯齿](../Out/RenderingReleaseR21-20261221-r01/aa/run.json)六张及 [Deferred](../Out/RenderingReleaseR21-20261221-r01/deferred/all-readbacks.json) 19 张回读与 r17 相同。固定机位使用同源码构建的离屏读数库，其余使用发布原生库。

[静态材质审计](../Out/FirstLevelImportAuditR21-20261221-r01/report.json)核对九个对象及 16 个贴图引用，与 r20 逐项一致。原始贴图采样、着色计算及首关动态顺序仍待验证，表面残差成因尚未确认。[渲染归档](../Out/RenderingReleaseR21-20261221-r01/manifest.json)包含 113 项，SHA-256 为 0CBEFA0BA61D6F4FC4F73D18EEFACDA9EFFF5D9B5AC3F13DA70505B0F852AF53。[材质归档](../Out/FirstLevelImportAuditR21-20261221-r01/manifest.json) SHA-256 为 E8738FCE49F17794735A554D842A3A1A0AB5CBD85DAC8597A9220713496AC1DB。


## r21 发布主视图核对

[主视图对照](../Out/MainViewReleaseR21-20261221-r02/comparison.json)通过发布原生库与托管程序集，使用生产宿主桥接和帧捕获队列，读取六个固定机位的主视图。与同源码离屏图相比，RGB 最大色值差为 0 至 3，六张图均无超过 8 色值差的像素。主视图对 Unity 编辑模式参考的 sRGB MAE 为 0.003478 至 0.004689。

[运行记录](../Out/MainViewReleaseR21-20261221-r02/run.json)确认来源前后核对、构建、捕获和比较均退出 0，发布包 584 个文件哈希通过。隐藏窗口在 Present 前读取画面。动态顺序和首关表面残差成因仍待确认。[归档](../Out/MainViewReleaseR21-20261221-r02/manifest.json) SHA-256 为 0F40BD1262ECF833926C48E533DBF837F47145A5ABB41ED252B7503FE0759E94。


## r21 运行中图形设置

[运行记录](../Out/GraphicsSettingsReleaseR21-20261221-r02/run.json)通过来源前后核对及 584 个发布文件哈希核对。通过游戏设置提交方法依次应用 Off、FXAA、SMAA、50% 时域和 100% 时域，最后恢复 Off。每档读取第 8 帧。计划中的阴影档位、内部比例、升频模式和抗锯齿模式均符合预期，内存存储重载通过。

[逐档结果与画面](../Out/GraphicsSettingsReleaseR21-20261221-r02/capture/results.json)显示恢复帧与初始 Off 帧的 RGB 完全一致。其他各档与初始帧的 sRGB MAE 为 0.002585 至 0.003656。该测试直接调用设置提交方法，未模拟菜单点击或磁盘写入。内部渲染尺寸和阴影图尺寸未从发布库直接读回。[归档](../Out/GraphicsSettingsReleaseR21-20261221-r02/manifest.json) SHA-256 为 EB188C1708B0C32C317E019A533F4B9898499CF985144E105BF6BA73F8283BE6。


## r22 发布核对

[r22 四组回归](../Out/RenderingReleaseR22-20261221-r01/run.json)通过。[来源比较](../Out/RenderingReleaseR22-20261221-r01/source-comparison.json)中原生渲染 48 项、托管渲染与宿主 85 项、场景资源 11 项与 r21 一致。游戏代码 96 项中 2 项变化。首关静态帧、六固定机位、六张抗锯齿与 19 张 Deferred 回读均保持历史结果。

[发布主视图](../Out/MainViewReleaseR22-20261221-r01/comparison.json)六张与 r21 相同，与离屏图的最大 RGB 色值差为 0 至 3。[运行中设置](../Out/GraphicsSettingsReleaseR22-20261221-r01/capture/results.json)六档画面与 r21 相同，恢复与内存重载通过。[静态材质](../Out/FirstLevelImportAuditR22-20261221-r01/report.json)九个对象及 16 个贴图引用与 r21 一致。

[回归归档](../Out/RenderingReleaseR22-20261221-r01/manifest.json) SHA-256 为 87C8EACF87829ADB140B1E7C4B9B010A10309033EB4BD2476728D58D0EB846B9。[主视图归档](../Out/MainViewReleaseR22-20261221-r01/manifest.json)为 B52A1173133BDBE2528A28F223B2F1E4F8F45D8D83C9A6ADE8837AEB94F12D6F。[设置归档](../Out/GraphicsSettingsReleaseR22-20261221-r01/manifest.json)为 13FE7DD17981887D3CB92D904BDD422CC88734303FCCC8D58FB1DCFE7A9131B0。[材质归档](../Out/FirstLevelImportAuditR22-20261221-r01/manifest.json)为 CAA88E37B3B25C16447A810102FC9C651EFEADACD2842BCD8DA5C821FF754888。

首关动态顺序、表面残差成因和原版运行时覆盖仍待确认。设置测试直接调用提交方法，未覆盖菜单点击与磁盘保存。


## r22 时域相机切换

[首关相机序列](../Out/TemporalSceneReleaseR22-20261221-r02/capture/results.json)在 50% 时域升频下比较保留历史、切换时显式重置及全新历史。切换前两组一致，切换首帧有 991 个像素相差超过 8 色值，最大通道差 114。重置与全新历史在三个采样点一致。差异包含抖动序列变化，真实游戏事件的接线与观感仍需核对。建议见[接口交接](Rendering-Requests.md)。


## r23 发布核对

[r23 四组回归](../Out/RenderingReleaseR23-20261221-r01/run.json)通过。[来源比较](../Out/RenderingReleaseR23-20261221-r01/source-comparison.json)确认原生渲染 48 项、托管渲染与宿主 85 项、场景资源 11 项与 r22 一致。游戏代码 96 项中 1 项变化。

[主视图](../Out/MainViewReleaseR23-20261221-r01/comparison.json)和[图形设置画面](../Out/GraphicsSettingsReleaseR23-20261221-r01/capture/results.json)各六张与 r22 一致。[静态材质](../Out/FirstLevelImportAuditR23-20261221-r01/report.json)九个对象、16 个贴图引用与 r22 一致。时域相机切换的 r22 证据和待接线事项保留在[接口交接](Rendering-Requests.md)。


## r24 发布与相机历史联动

[r24 四组回归](../Out/RenderingReleaseR24-20261221-r01/run.json)通过。[来源比较](../Out/RenderingReleaseR24-20261221-r01/source-comparison.json)中原生渲染 48 项、场景资源 11 项与 r23 一致。托管渲染与宿主 85 项中有 2 项变化，涉及相机历史契约和桥接。[主视图](../Out/MainViewReleaseR24-20261221-r01/comparison.json)及[图形设置](../Out/GraphicsSettingsReleaseR24-20261221-r01/capture/results.json)各六张与 r23 一致。

[实际首关联动测试](../Out/GameplayTemporalReleaseR24-20261221-r02/capture/results.json)使用 50% 时域升频和发布库。失败的位置恢复、连续移动保持版本，移动 0.662859 米后成功恢复使版本由 0 增至 1。恢复帧与全新历史 RGB 逐字节一致。测试覆盖位置恢复，其余游戏事件的 GPU 画面未逐一核对。

[渲染归档](../Out/RenderingReleaseR24-20261221-r01/manifest.json) SHA-256 为 0CF88D589BD105315E01CD7240FB023ABD3DAA677CE9E7F937629AB2116F87CF。[联动归档](../Out/GameplayTemporalReleaseR24-20261221-r02/manifest.json)为 A770111F3780B8A1889DCBC78E0A615B4400C40BD868A6B127F22E2897F6EFCA。[设置归档](../Out/GraphicsSettingsReleaseR24-20261221-r01/manifest.json)为 7D8C93083C31A3BB2CA5E6F112A3FA3E9EADF9211463BC61E08A02EFA9D1F4F3。[主视图归档](../Out/MainViewReleaseR24-20261221-r01/manifest.json)为 1850DF99BB5F5DBFC9D4805BB81233440E0CB162C598917DF40568A6E6101163。[材质归档](../Out/FirstLevelImportAuditR24-20261221-r01/manifest.json)为 995C3FA3BC822038243678F32DC22200A149703D72C6E02B6F1111DDF54CDE50。

首轮联动运行因手工输入包哈希错误在预检停止，[失败记录](../Out/GameplayTemporalReleaseR24-20261221-r01/run.json)保留。修正输入后的 r02 通过。


## r24 命名验收检查与旧基线

[冻结来源回归](../Out/FrozenDeferredAuditR24-20261221-r01/run.json)运行 LuoRenderingTests、LuoDeferredParity 及 DeferredHost 参考比较，均退出 0。12 个合成案例最大 RGB 色值差为 1。[原始比较](../Out/FrozenDeferredAuditR24-20261221-r01/parity.log)保留逐项结果。原生检查由 r24 冻结源码构建，发布 DLL 的回归见 r24 四组回归。

[DeferredSceneHost 旧基线比较](../Out/FrozenDeferredAuditR24-20261221-r01/legacy-scene-baseline.log)退出 1。A 两机位最大差为 1，B/C 四机位最大差为 55 至 91，超过 1 的像素为 3,589 至 4,713。候选图使用 r24 发布固定机位，旧参考使用历史宿主基线。该差异应写入演示指南。[归档](../Out/FrozenDeferredAuditR24-20261221-r01/manifest.json) SHA-256 为 CEE4650695D3C924E26BBDC92F31B84563A0063467840E9072316F7FB82B332B。

## r24 旧场景基线的采样差异

[离线追踪](../Out/SceneImageDifferenceR24-20261221-r03/sample-evidence.json)确认 r24 六图与 r18 默认图一致。r24 B/C 为单样本，此前宿主为 2×。r18 的 2× 受控图与此前宿主六图逐张一致。该证据支持采样数差异的解释。r24 未重新执行强制采样，旧基线失败记录保留。 [差异分布](../Out/SceneImageDifferenceR24-20261221-r03/results.json)与[分析入口](../Tests/Rendering/SceneImageDifference/README.md)提供离线核对。
## 首关残差的区域分布

[离线分析](../Out/FirstLevelResidualRegions-20261221-r02/results.json)将 r24 与 Unity 编辑模式参考间的 15,758 个显著差异像素分为 135 组，前三组共 14,785 个。与历史静态表面及统一材质残差重合的像素分别为 15,240 和 286。历史试验改变多项因素，区域重合无法确定单个材质或物体成因。见[重合图](../Out/FirstLevelResidualRegions-20261221-r02/overlap-mask.png)与[分析入口](../Tests/Rendering/FirstLevelResidualRegions/README.md)。

## R-F5-GUIDE-GAP-R31-20261221-01 · 演示指南缺项

[r31 演示指南](../Out/FirstVersionDemo-20261221-preview-r31/README.md)尚未说明 F5 要求披露的旧宿主逐像素差异。最近实测为 [r24 DeferredSceneHost](../Out/FrozenDeferredAuditR24-20261221-r01/legacy-scene-baseline.log)，退出 1。A 两机位最大差 1，B/C 四机位最大差 55 至 91，超过 1 的像素为 3,589 至 4,713。历史采样对照支持采样数差异的解释，见[离线证据](../Out/SceneImageDifferenceR24-20261221-r03/sample-evidence.json)。r31 未重新执行旧基线比较。

[核对记录](../Out/RenderingGuideGapR31-20261221-01/result.json)保存指南、范围与基线日志 SHA-256。请集成侧在后续演示指南说明实测版本、差异范围和采样对照限制。指南与发布文件由集成侧维护。


## R-F5-RELEASE-R31-20261221-01 · 发布复核

[r31 四组回归](../Out/RenderingReleaseR31-20261221-r01/run.json)全部通过。首关发布库 RGBA 与 r18 一致，Unity 编辑模式参考的 sRGB MAE 为 0.008607，15,758 个像素超过 8 色值差，峰值 103。六固定机位与 r18 一致，六张抗锯齿与 r17 一致，19 张 Deferred 回读逐字节匹配封存的 r17 数据。

[来源比较](../Out/RenderingReleaseR31-20261221-r01/source-comparison.json)中原生渲染 48 项未变，托管渲染与宿主 85 项中 1 项为显示契约变更。固定机位使用同源码离屏读数库，首关、抗锯齿与 Deferred 使用发布原生库。旧宿主基线失败仍以 r24 实测记录为准，r31 未重新执行该比较。

Deferred 摘要中六项的 `sameAsR17` 为空，完整 19 项比较见[逐项结果](../Out/RenderingReleaseR31-20261221-r01/deferred/all-readbacks.json)。[封存修订](../Out/RenderingReleaseR31-20261221-r01/seal-correction.json)记录了首次封存断言的误判与修正。

[归档](../Out/RenderingReleaseR31-20261221-r01/manifest.json)共 114 项，SHA-256 为 69F08BD8FCEBB8CC6D84D67F8832E8682A2E79F1FC3CEDADEDC336F540F54D50。来源 SHA-256 为 7A2BBE7CCDC15CCEBEE18D09996690A3FE02964EE8D8EB3C61B5583FAC59D118，包清单为 4DB79ACFA7A55A9F3CE95EAC3E835111E49E1067F60F71FA3FF1FF94B2CB5D4B。


## R-F5-EVIDENCE-VERIFY-R31-20261221-01 · 独立证据校验

现有发布汇总会记录部分历史哈希差异，退出码不一定反映该差异。新增[离线校验器](../Tests/Rendering/ReleaseAudit/VerifyEvidence.py)，核对两批已封存画面的哈希、集合与发布检查状态。默认报告变化。显式使用 `--require-identical` 时，画面变化返回非零。该选项适合预期渲染画面不变的批次。

[r31 对 r24 校验](../Out/RenderingEvidenceVerificationR31-20261221-01/result.json)覆盖首关 1 张、固定机位 6 张、抗锯齿 6 张及 Deferred 19 张，32 张全部一致。4 项单测通过，包含已封存变化、清单不一致和缺失画面。该检查未验证动态画面或 Unity 运行时。

[归档](../Out/RenderingEvidenceVerificationR31-20261221-01/manifest.json)共 6 项，SHA-256 为 95DB29F08497B344EDAB25370A462E8BF034CFC55DD9BD79CB81D3F7E06FDC2B。生产源码与历史审计脚本未修改。


## R-F5-GUIDE-GAP-R31-20261221-01 · 指南补充复核

[更新后的 r31 指南](../Out/FirstVersionDemo-20261221-preview-r31/README.md)已说明 r24 旧基线失败、差异范围、历史采样对照与 r31 未重跑的限制。指南当前 SHA-256 为 10D023A9ECBC5D917E5B3E72BAFC839C57146AB5B5AF78A992F4B703C1F36629。[链接审计](../Out/DemoGuideAuditR31-20261221-02/result.json)通过。此前缺项记录保留为修订前证据。

## R-FIRSTLEVEL-SURFACE-ATTRIBUTION-R32-20261221-01 · 首关残差表面范围

[离线投影](../Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01/priorities.json)将 15,758 个显著差异像素按理想静态几何的最近表面分配。Cube (4) 和 Cube (1) 分别估算覆盖 9,673 和 5,100 个，合计约 93.75%。Plane (1) 覆盖 803 个，含最大通道差 103。边界邻域分别为 382、132、219 个。

关卡哈希与[历史导入审计](../Out/FirstLevelImportAuditR24-20261221-r01/report.json)一致。投影使用像素中心，无法复现 GPU 边缘规则、阴影和后处理，也未确认 Unity 原始几何逐像素一致。表面归属仅提供后续着色与贴图核对的范围。

[单测与重复计算](../Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01/run.json)退出 0。命令与证据入口见[说明](../Tests/Rendering/FirstLevelSurfaceAttribution/README.md)。[归档](../Out/FirstLevelSurfaceAttributionEvidenceR32-20261221-01/manifest.json) SHA-256 为 77E518DB868E41C2E89F5AF308E012E03E02954CE70FCE48F620B004806AC7A6。

## R-FIRSTLEVEL-NORMAL-FACES-R32-20261221-01 · 局部法线对照

[分面统计](../Out/FirstLevelNormalEvidenceR32-20261221-01/face-summary.json)显示历史 flip-normal 在 Cube (4)、Cube (1) 的 −X 面将超过 8 色值差的数量分别从 9,085 降到 230、从 1,854 降到 687。Cube (1) 的 −Z 面平均 RGB 绝对差由 6.24 增至 11.12。Plane (1) 的平均差由 4.14 增至 12.34。

当前测试代码中 flip-normal 翻转 Y，原批次未单独冻结测试宿主源码。变体全场景生效，面标签为理想几何估算。结果支持进一步核对面向相关的切线和采样，具体成因待验证。未更改生产方向。

[运行与源码核对](../Out/FirstLevelNormalEvidenceR32-20261221-01/run.json)通过，重复计算一致。[归档](../Out/FirstLevelNormalEvidenceR32-20261221-01/manifest.json) SHA-256 为 D06A171907AB604F771EA8F6500859EF44805280C3EB74F5FE7001FDCD8EE741。

## R-FIRSTLEVEL-NORMAL-GRAPH-R32-20261221-01 · 法线源图复核

[源码报告](../Out/FirstLevelNormalGraphEvidenceR32-20261221-01/report.json)记录锁定材质图、Unity 解包节点及 Core 分支、Luo 转换与采样源码的哈希和行号。Unity 使用 UnpackNormal，转换使用 RGorAG 并翻转 Y。平台宏与实际纹理编码仍需运行证据。

[复跑](../Out/FirstLevelNormalGraphEvidenceR32-20261221-01/run.json)通过，[归档](../Out/FirstLevelNormalGraphEvidenceR32-20261221-01/manifest.json) SHA-256 为 510B4E79944CF68433AE0C86FDF6418C3CEE2625B0AF81245B20FF6EF1BE7497。

## R-F5-DEFERRED-HOST-R40-20261221-01 · 命名验收与旧基线

[r40 检查](../Out/DeferredHostR40-20261221-01/run.json)完成冻结来源前后核验。DeferredHost 的 13 个合成案例通过，最大 RGB 色值差为 1。[逐项结果](../Out/DeferredHostR40-20261221-01/host-parity.log)无超过 8 的像素。构建使用 r40 冻结渲染源码。

[DeferredSceneHost 旧基线](../Out/DeferredHostR40-20261221-01/scene-parity.log)退出 1。候选来自 [r40 固定机位](../Out/RenderingReleaseR40-20261221-r01/fixed/run.json)。A 两机位最大差 1，超过 1 的像素为 0。B 出生与细节机位最大差 91、55，超过 1 的像素为 3,594、4,713。C 两机位最大差 90、55，超过 1 的像素为 3,589、4,694。旧基线失败保留，固定画面与 r39 一致的结果另见 [32 张封存对照](../Out/ReleaseR40FixedRegistration-20261221-01/seal.json)。

[历史采样对照](../Out/SceneImageDifferenceR24-20261221-r03/sample-evidence.json)支持单样本与旧宿主 2× 采样的差异解释，r40 本轮未重新强制 2×。原版动态画面仍未验证。结果 SHA-256 为 7F34A37BF41E996A3EBFCBA6F9B4D7D0751172EA3E9CEFB5190A88FBB51FD4A7。

请集成侧在下次演示指南明确写入上述 B/C 旧基线失败范围、采样解释的证据边界及链接。[r40 指南](../Out/FirstVersionDemo-20261221-preview-r40/README.md)目前仅说明首关与 Unity 参考存在差异，尚未列出 B/C 旧宿主基线数据。


## R-F5-GBUFFER-PRECISION-FIX-R40-20261221-01 · 测试修正

[原始原生测试](../Out/RenderingPrecisionR40-20261221-01/run.json)在精度断言之后的精灵测试失败。[像素诊断](../Out/RenderingPrecisionR40-20261221-01/diagnostic/gpu.log)显示四个采样点均为黑色。测试在同一帧拒绝目标反馈后继续排队，原生结束帧按反馈契约取消了执行。

[测试修正](../Out/RenderingPrecisionFixR40-20261221-01/change.patch)将反馈拒绝与有效精灵分成两帧，并断言拒绝后目标保持原样。已更新 Tests/Rendering/RenderingTests.cpp，生产渲染源码未变。[当前源码完整 GPU 测试](../Out/RenderingPrecisionFixR40-20261221-01/current-result.json)构建与运行退出 0，包含关闭空间抗锯齿时的紧凑缓冲、FXAA 与 SMAA 的高精度缓冲断言。设备为 RTX 4070 Ti SUPER。

候选结果及当前源码结果 SHA-256 分别为 58A50087270CF112B5ED226EFC54CB2BFDE995917BC128703640A33723F52611、41FED7BED28902EB2FF9135A49902595CA7694B4865766479E813305F9BAA0A2。r40 发布包仍保留原冻结测试记录，请集成下次冻结纳入修正后的测试。此测试不证明 Unity 动态画面一致。


## R-F5-GUIDE-R40-20261221-01 · 指南交接完成

复核 [r40 演示指南](../Out/FirstVersionDemo-20261221-preview-r40/README.md)已列出 B/C 四机位旧基线失败数值、历史采样证据及 r40 未强制采样的限制。先前的指南缺项请求已处理。完整首版仍未签收。


## R-SDF-FONT-20261221-01 · 静态 SDF 文字路径

已在托管渲染层加入可选 .luofont 支持，原有 TTF、OTF 和系统字体继续使用 GDI+。实现见 [SdfFont.cs](../Engine/Managed/Luo.Rendering/SdfFont.cs) 与 [TextRasterizer.cs](../Engine/Managed/Luo.Rendering/TextRasterizer.cs)。[导出器](../Tests/Rendering/Tools/ExportTmpFont.py)从原项目静态 TMP Alpha8 图集生成 [测试字体](../Tests/Rendering/Fixtures/LuoApprovedSans.luofont)，许可随字体保存在同目录。

[当前 GPU 对照](../Out/SdfFontVerification-20261221-03/report.json)覆盖 18 个常规单行样本，平均字形掩码 IoU 为 0.999791，灰度 MAE 为 0.009011。归档 GDI+ 样本平均 IoU 为 0.790337。测量、缩放、换行、缺字替换、合成粗体、空文本和损坏文件检查通过，旧 GDI+ 冒烟测试通过。报告 SHA-256 为 15D63036489CF6C302CC797A7E5545A5E1A3AE59D159EBE9B12012CF90584864。

[使用方式与限制](../Tests/Rendering/SdfFonts.md)记录字体只有 938 个字符，独立粗体、完整 TMP 排版和富文本尚未验证。游戏尚未选用此字体，r40 发布包保持原状。游戏工作流可按需选择静态标签，迁移字体及许可并将对应基线偏移设为 0；集成工作流下次冻结时需纳入新渲染来源。无需改菜单布局或公共接口。


## R-SDF-STANDALONE-20261221-01 · 无原项目验证

[独立验证](../Out/SdfFontVerification-20261221-04/report.json)仅使用仓库内字体夹具和参考图，18 个样本及冒烟检查通过。报告 SHA-256 为 5938A0BB447DB71D5D811709D57484C9F35C315A49DB9592A053C407DA3DD16E。带原项目资源的重新导出验证见上一节。首次验证的 Windows 默认代码页无法解码损坏字体的错误输出，已显式使用 UTF-8，后续两次运行无此警告。


## R-F5-SAMPLE-LINEAGE-R40-20261221-01 · 固定画面来源链

[逐张复核](../Out/RenderSampleLineageR40-20261221-02.json)确认 r40 六张固定图与 r24 及 r18 默认图逐字节相同。r40 记录的 A/B/C 采样数为 2/1/1。r18 受控实验将三关设为 2，六张图与此前宿主归档逐字节相同。此前宿主归档与 r40 比较所用参考的最大通道差均为 1。

脚本重新计算了 r40 与参考的像素差，复现旧基线失败的四张 B/C 图，超过 1 的像素分别为 3,594、4,713、3,589、4,694。报告 SHA-256 为 D7BD3224EBD4035A1DC489632CF4601BAECD71BF8B59974E5E211A6FE5674AB3。相机和关卡记录已核对，受控与默认 r18 的原生库、桥接、着色器等来源一致。

这条来源链支持采样数解释。r40 尚未执行强制 2× 的直接 GPU 实验，动态画面仍待验证。首次复核误选此前宿主归档作为比较参考，已修正为 r40 实际使用的参考，[失败记录](../Out/RenderSampleLineageR40-20261221-01-attempt1.json)保留。生产源码未修改。


## R-SDF-GAME-COVERAGE-20261221-01 · 游戏接入与发布核对

游戏源码已为覆盖范围内的常规标签选择 SDF，粗体和缺字保留原字体。[游戏固定窗口对照](../Out/MenuSdfIntegration-20261221-01/comparison.json)中，1280 × 720 设置页平均 sRGB 绝对差从 0.017824 降至 0.016845，章节参考输入不同。此处记录游戏侧已有结果。

[当前字符表检查](../Out/MenuFontCoverageCurrent-20261221-01.json)确认 938 个字符与字体清单一致。[r41 快照](../Out/MenuFontCoverageR41-20261221-01.json)冻结早于游戏接入，包内未选择该字体，符合冻结源码。请集成下次冻结纳入游戏映射、字体和许可，并运行 [发布核对](../Tests/Rendering/Tools/VerifyMenuFontCoverage.py)。检查器验证源码清单与发布清单关联、字符覆盖和包内文件哈希，五项单测通过。

[混用快照负例](../Out/MenuFontCoverageMixedSnapshot-20261221-01.json)按预期拒绝。此项静态检查不证明菜单运行交互，渲染路径的 GPU 结果见 [SDF 字体](../Tests/Rendering/SdfFonts.md)。


## R-SDF-R42-PACKAGE-20261221-01 · 发布字体核对

[r42 核对](../Out/RenderMenuFontR42Audit-20261221-01.json)确认发布清单关联的源码包含游戏字体映射和字符表，包内字体与许可的哈希均匹配。检查器确认 938 个字符完全一致。[检查报告](../Out/MenuFontCoverageR42-20261221-01.json)已由集成侧生成，未覆盖原有输出。核对报告 SHA-256 为 D7AE7731E95466B286151A7E8AB6EAA914D592847998FF081EE37E511AC3DF2E。

[发布侧选择测试](../Out/MenuSdfReleaseR42-20261221-01/result.json)通过全部 BMP 字符、粗体与混合文本回退检查。此项不覆盖实际窗口交互或所有字重画面。r42 固定画面与交互验收各见对应发布记录。


## R-R42-FIXED-RELEASE-20261221-01 · 固定画面发布复核

[r42 渲染验收](../Out/ReleaseR42Rendering-20261221-01/run.json)的首关、固定机位、抗锯齿与 Deferred 四组通过。[32 张对照](../Out/ReleaseR42Rendering-20261221-01/evidence-vs-r41.json)与 r41 逐字节一致。发布清单核对 586 个文件，渲染来源中 48 项原生和 86 项托管文件与 r41 相同。

[首关记录](../Out/ReleaseR42Rendering-20261221-01/first-level.log)与 Unity 编辑参考的 sRGB MAE 仍为 0.008607，15,758 个像素最大通道差超过 8，峰值为 103。固定机位回归不覆盖真实动态时序。r42 验收 SHA-256 为 F1CE3B1865560FEB38E910EF9DECE5A600EC64667B3A57DF2167A784954DEA07。


## R-TEMPORAL-VIEW-ISOLATION-20261221-01 · 时域视图隔离

[合成回归](../Out/TemporalTargetIsolation-20261221-01/run.json)验证主视图比例和尺寸变化后，离屏第五帧与连续渲染逐像素一致。显式重置离屏历史改变 118 个像素。原生测试也确认主视图历史在变化时失效。修复覆盖原生历史和托管视图记录，r42 未包含这两处修改。

此项使用隐藏窗口与合成几何。首关动态画面与 Unity 运行时的逐帧对照仍待验证。下次冻结应重新运行上述测试。

生产 LuoNative Release 构建及[生产库托管回归](../Out/TemporalTargetIsolation-20261221-01/production-managed.json)也已通过，像素结果与测试库一致。[运行记录](../Out/TemporalTargetIsolation-20261221-01/run.json)已纳入生产库哈希。

## R-TEMPORAL-VIEW-ISOLATION-R43-20261221-01 · 发布复核

r43 冻结源码已包含原生和托管修复。[发布包回归](../Out/TemporalViewIsolationR43-20261221-01/result-verified.json)使用包内原生库、托管程序集和着色器。主比例变化和窗口调整后，离屏第五帧均与连续参考一致，显式重置改变 118 个像素。

[来源核对](../Out/TemporalViewIsolationR43-20261221-01/audit-verified.json)验证相关文件哈希及测试实际加载的库和着色器。混用原生库哈希的负例被拒绝。测试工具在冻结后更新，未纳入 r43 源码快照。真实场景动态时序仍待验证。

## R-R43-AA-DEFERRED-20261221-01 · 发布图形回归

[r43 GPU 回归](../Out/ReleaseR43Graphics-20261221-01/run.json)使用发布包原生库和着色器。抗锯齿 6 张、Deferred 19 张合成回读均与 r42 逐字节一致。AA 边缘测试中 FXAA、SMAA 各改变 1,240 个像素，Deferred 阴影和 SSAO 均有有效响应。测试程序使用当前工作区源码，未纳入 r43 冻结快照。

此项不覆盖真实关卡动态时序。时域视图隔离的发布验证另见 [r43 专项](../Out/TemporalViewIsolationR43-20261221-01/audit-verified.json)。

## R-SKY-TEMPORAL-REPROJECTION-20261221-01 · 天空时域重投影

原时域着色器将远平面上的世界点投回上一帧，导致相机平移影响无限远天空。现按世界方向重投影，保留相机旋转和亚像素抖动。正交投影无法得到有效透视方向时直接使用当前颜色。改动仅涉及 Engine/Shaders/Temporal.hlsl。

[发布库专项](../Out/TemporalSkyReleaseR43-20261221-01/audit.json)使用 r43 原生与托管库，基线复现平移误差。旋转和平移组合的 TAA 平均 RGB 字节差由 0.5111 降至 0.000734，时域升频由 1.1403 降至 0.001289，候选最大通道差均为 1。候选只替换 Temporal.hlsl，发布包保持不变。

[原生回归](../Out/TemporalSkyParity-20261221-01/regression-upscale.log)也通过。测试使用合成天空，尚未验证真实关卡动态画面。请集成下次冻结纳入着色器与渲染测试，候选着色器 SHA-256 为 E5B3D86AC77A7382375158408D92085A36441CEC0DBA2D59D303515A8FEFA5C8。

## R-SKY-SETTINGS-HISTORY-20261221-01 · 天空设置变化

天空纹理、旋转、曝光或色调变化后，旧背景历史会造成残影。原生层为天空设置记录版本，每个视图在下一帧拒绝旧天空历史，几何运动历史继续保留。相同设置不更新版本。禁用天空和销毁天空纹理也会更新版本。

[发布基线与生产候选](../Out/TemporalSkySettingsAuditR43-20261221-01/audit.json)对照中，天空旋转后 TAA 平均 RGB 字节差从 2.3235 降至 0，时域升频从 4.6079 降至 0。重复设置与连续渲染一致。[原生回归](../Out/TemporalSkyParity-20261221-01/final.log)还验证了各视图独立失效、前景运动历史保留、禁用和销毁纹理。

测试使用 r43 托管程序集，候选原生库由当前生产目标构建。脚本核对 1,332 个相关冻结来源，生产来源变化仅为 Engine/Native/src/renderer.cpp 和 Engine/Shaders/Temporal.hlsl。r43 发布包尚未包含这两处改动，请下次冻结纳入并复跑专项。真实关卡动态时序仍待验证。

## R-SKY-R44-FREEZE-20261221-01 · 冻结来源核对

[r44 冻结来源](../Out/TemporalSkyR44Freeze-20261221-01.json)中的原生渲染、Temporal.hlsl 和原生回归测试与当前工作区一致。天空曝光、色调和纹理替换的额外[原生回归](../Out/TemporalSkyParity-20261221-01/variants.log)通过。生产候选专项见 [r43 基线对照](../Out/TemporalSkySettingsAuditR43-20261221-01/audit.json)。

集成侧正在发布。r44 包内验证需等发布完成，冻结来源匹配不能证明发布运行成功。当前保持生产源码和冻结测试稳定。

## R-SKY-R44-RELEASE-20261221-01 · 天空发布验证

[r44 发布包专项](../Out/TemporalSkyR44-20261221-01/audit.json)通过。包内原生库、托管程序集和着色器哈希与清单一致，冻结的原生渲染、Temporal.hlsl 和原生测试与工作区一致。

合成天空旋转和平移的 TAA、时域升频平均 RGB 字节差分别为 0.000734、0.001289，最大通道差均为 1。天空设置变化与显式重置逐像素一致，重复设置保留历史。测试程序使用工作区源码编译。真实关卡动态时序仍待验证。

## R-R44-DEFERRED-FIX-20261221-01 · 无天空时域回归修复

r44 的四个差异像素来自无天空背景的时域重投影。使用 r44 原生库换回 r43 着色器，19 张 Deferred 回读恢复 r43。单独采集当前抖动画面确认四个位置均为背景色，r44 有一个残留前景色，r43 有三个。

现将无限远方向重投影限定在启用天空盒时。无天空场景保留原有路径。原生常量缓冲区传递天空状态，公共 ABI 未改变。[候选专项](../Out/TemporalSkyDeferredFix-20261221-01/audit.json)中 19 张 Deferred 回读与 r43 逐字节一致，原归档比较通过。天空平移、旋转、设置变化的生产库专项与原生回归也通过。

请集成下次冻结纳入 Engine/Native/src/renderer.cpp 和 Engine/Shaders/Temporal.hlsl。r44 发布包仍保留四像素差异，修复尚未进入发布包。真实关卡动态时序仍待验证。

## R-DEFERRED-EVIDENCE-VERIFY-20261221-01 · 候选证据核验

新增[核验入口](../Tests/Rendering/TemporalSkyDeferredAudit/README.md)，验证冻结来源、候选库哈希、19 张 Deferred 回读和天空两种时域模式。[独立核验](../Out/TemporalSkyDeferredFix-20261221-01/audit-verified-v2.json)通过，修改一张回读的[负例](../Out/TemporalSkyDeferredFix-20261221-01/verifier-negative.json)被拒绝。生产源码未新增改动。

## R-R45-DEFERRED-SKY-RELEASE-20261221-01 · 发布复核

[r45 发布专项](../Out/TemporalSkyR45-20261221-01/audit.json)通过。19 张 Deferred 回读与 r43 逐字节一致，归档参考比较通过。天空重投影与设置历史专项使用 r45 包内原生库、托管程序集和着色器，TAA 与升频均通过。

冻结的原生渲染、Temporal.hlsl 和原生测试与当前工作区一致。包清单及源码清单哈希、加载库与着色器哈希均已核对。真实关卡动态时序与 Unity 同输入画面对照仍待验证。

## R-R45-INDEPENDENT-VERIFY-20261221-01 · 发布证据独立复核

[复核入口](../Tests/Rendering/TemporalSkyDeferredAudit/README.md)新增 VerifyPublished.py。[r45 复核](../Out/TemporalSkyR45-20261221-01/audit-independent-v2.json)退出码 0，核对冻结来源与包清单、19 张 Deferred 原始回读、13 项归档比较及天空时域图像。天空设置历史检查使用已保存的专项结果。错误包清单哈希的[负例](../Out/TemporalSkyR45-20261221-01/verifier-negative.json)退出码 1，未生成输出。

源码清单 SHA-256 为 5C51AF20AD0343ACC0F4EEEAE0ABF79F29ADFB59580974B01CB2123CC8D8A426，包清单 SHA-256 为 7F5E9757018CBFCEC5888CDF197BAA8B6259BE3D3B9E27CC198E66E22CCA19CD。命令见复核入口。此批次仅新增证据核验和说明，生产源码保持冻结。真实关卡动态画面仍待 Unity 同输入对照。

## R-F5-NAMED-HOSTS-R45-20261221-01 · 命名宿主发布复核

[r45 命名宿主审计](../Out/DeferredHostR45-20261221-02/run.json)完成冻结来源前后校验、Release 构建与隐藏窗口采集。DeferredHost 的 13 个合成案例通过，最大 RGB 色值差为 1。实际运行命令、退出码与输入哈希保存在运行记录。

DeferredSceneHost 对 r45 已封存的六张固定机位执行旧宿主基线比较，退出 1。A 两张最大差为 1，超过 1 的像素为 0。B 出生、细节最大差为 91、55，超过 1 的像素为 3,594、4,713。C 对应为 90、55 和 3,589、4,694。六张指标与 r40 完全相同。旧基线失败继续保留，历史受控采样对照支持采样数差异的解释。

来源清单 SHA-256 为 5C51AF20AD0343ACC0F4EEEAE0ABF79F29ADFB59580974B01CB2123CC8D8A426，包清单 SHA-256 为 7F5E9757018CBFCEC5888CDF197BAA8B6259BE3D3B9E27CC198E66E22CCA19CD。命令见[复核说明](../Tests/Rendering/DeferredHost/README.md)。此批次只新增审计工具与记录，生产源码未改。真实 Unity 动态画面对照仍待验证。

## R-NATIVE-F5-R45-20261221-01 · 原生验收

[冻结来源原生回归](../Out/NativeF5R45-20261221-01/run.json)构建、GPU 测试、13 项合成比较和来源复核通过。旧六机位基线比较退出 1，B/C 四张差异与此前一致。源清单与包清单哈希见[批次登记](../Out/NativeR45Registration-20261221-01.json)。[F5 汇总](Rendering-F5-R45.md)列出证据和剩余边界。

## R-FIRSTLEVEL-GBUFFER-R45-20261221-02 · 直接测量暂缓

第一关 GBuffer 检查[首次](../Out/FirstLevelGBufferR45-20261221-01/run.json)选错采集库，检查导出缺失。[第二次](../Out/FirstLevelGBufferR45-20261221-02/run.json)的专用测试目标链接缺少 LuoMediaFoundation 定义，CMake 尚未加入冻结来源的 media_foundation.cpp。两次均保留日志，生产源码和发布包未改。

按 D28 停止本批。后续渲染批次可审查测试目标的媒体实现链接依赖，重新构建后测量第一关缓冲并与发布帧逐字节比较。当前第一关直接测量未通过。完整记录见 [F5 汇总](Rendering-F5-R45.md)和[检查说明](../Tests/Rendering/FirstLevelPathAudit/README.md)。

## R-GBUFFER-CAPTURE-REPAIR-20261221-01 · 第一关直接检查通过

测试目标补入冻结的 media_foundation.cpp，检查脚本将 CMake 路径转为正斜杠。第三次运行因路径转义失败，日志已保留。[第四次检查](../Out/FirstLevelGBufferR45-20261221-04/run.json)全部步骤退出 0，测得第一关主 GBuffer 为 640×360、单样本、高精度，网格提交数为 9。专用采集库与包内原生库的帧 RGBA 逐字节一致。

来源清单、包清单和 31 项发布输入前后核对通过。检查脚本、命令、哈希和历次失败见 [F5 汇总](Rendering-F5-R45.md)及[运行说明](../Tests/Rendering/FirstLevelPathAudit/README.md)。本批只改测试目标与检查脚本，生产源码和发布包未改。请集成据此更新 F5 证据。Unity 同输入动态画面对照仍待验证。

## R-FIXED-SAMPLES-R45-20261221-01 · 固定采样受控复核

[r45 受控检查](../Out/ControlledSamplesR45-20261221-02/run.json)通过。默认 Test_A/B/C 采样为 2/1/1。测试宿主将三关都设为 2× 后，六张图与 r17 逐字节一致，与旧宿主参考的最大通道差均为 1，超过 1 的像素均为 0。

测试复用 r45 默认采集库、场景和着色器，发布生产配置保持原值。首次清单查询错误与修正登记见[失败记录](../Out/ControlledSamplesR45-20261221-01/run.json)和[修正登记](../Out/ControlledSamplesR45RepairRegistration-20261221-01.json)。命令见 [DeferredSceneHost 说明](../Tests/Rendering/DeferredSceneHost/README.md)。

默认图的 B/C 四张旧基线比较仍失败。请集成在演示说明中保留默认差异范围，并加入本次受控采样证据。详见 [F5 汇总](Rendering-F5-R45.md)。生产源码和发布包未改。

## R-SKY-PUBLISHED-R46-20261221-01 · r46 渲染复核

[r46 天空专项](../Out/TemporalSkyR46-20261221-01/run.json)全部步骤退出 0，核对发布原生库、托管程序集与着色器。TAA 和时域升频平均 RGB 字节差为 0.000734、0.001289，峰值均为 1。天空设置变化与显式历史重置逐像素一致，重复设置保留历史。

[r46 发布画面](../Out/ReleaseR46Rendering-20261221-01/run.json)四组通过。48 项原生渲染、86 项托管渲染与宿主、11 项场景资源与 r45 一致。默认 B/C 旧基线差异保留，[r45 受控 2× 采样](../Out/ControlledSamplesR45-20261221-02/run.json)六张图与 r17 一致。

源码清单为 8732E5A501ECE760267DCA6298E2757DFDE58E732593EACAD644204F3ED8074C，包清单为 F7E0B78BCAB6F4CF5EFD0F46FB4E5058FD425F2662A9F150CD94B8A96EEE4D7F。见 [r46 F5 交接](Rendering-F5-R46.md)和[天空复跑命令](../Tests/Rendering/TemporalSkyDeferredAudit/README.md)。生产源码与发布包未改，真实 Unity 同输入动态画面对照仍待验证。

## R-F5-PUBLISHED-R47-20261221-01 · r47 渲染交接

[r47 F5 交接](Rendering-F5-R47.md)汇总发布画面、[天空](../Out/TemporalSkyR47-20261221-01/run.json)、[第一关缓冲](../Out/FirstLevelGBufferR47-20261221-01/run.json)和[固定采样](../Out/ControlledSamplesR47-rendering-20261221-01/run.json)。天空与缓冲结果复用已完成的检查。受控 2× 的六张图与 r17 逐字节一致，旧参考最大通道差为 1。

r47 的 48 项原生渲染、86 项托管渲染与宿主、11 项场景资源与 r45 一致。默认 B/C 旧基线差异继续披露。源码清单 9F7C7A6D1EE797C7FF8F000F098EC75E21E2117366F152CF7552CF01253A3A56，包清单 4E399341D5AD91F8F71DBB8BCCC21FFFC514A80AF5E655EC6FDFE6AC13CC38B3。真实 Unity 同输入动态画面对照仍待验证。生产源码和发布包未改。

## R-F5-NATIVE-R47-20261221-01 · 原生回归

[r47 冻结源码原生回归](../Out/NativeF5R47-rendering-20261221-01/run.json)通过原生测试、Deferred 回读和源码核验。旧场景默认采样基线仍有 B/C 差异。复跑见[说明](../Tests/Rendering/FrozenDeferredAudit/README.md)。

## R-F5-TIMING-R47-20261221-01 · 第一关耗时

[r47 测量](../Out/FirstLevelRenderTimingR47-rendering-20261221-01/run.json)通过来源、发布包核验和四档采集。CPU 提交与回读数据见[r47 交接](Rendering-F5-R47.md)。隐藏窗口不提供独立 GPU 时间戳和可见窗口帧率。

## R-F5-R49-GATES-20261221-01 · 首版画面门槛

[r49 发布回归](../Out/ReleaseR49Rendering-20261221-01/run.json)的首关、固定机位、AA、Deferred 四组通过，[32 张回读](../Out/ReleaseR49Rendering-20261221-01/verification-vs-r48.json)与 r48 一致。[来源对照](../Out/F5SourceDeltaR47R49-rendering-20261221-01.json)确认 r47 与 r49 的 48 项原生渲染、86 项托管渲染与宿主、3 份固定场景数据一致。两份源码各核验 1,894 项。r49 原生发布库与 r47 哈希不同，以下发布库专项采用 r49 实测。

| 门槛 | r49 证据 | 剩余边界 |
| --- | --- | --- |
| Deferred 默认、首关 | [首关发布](../Out/ReleaseR49Rendering-20261221-01/first-level/run.json)通过。 [GBuffer 专项](../Out/FirstLevelGBufferR49-20261221-01/run.json)测得 640×360、单样本、高精度、9 次提交，检查与发布 RGBA 一致。 | Unity 编辑参考 sRGB MAE 0.008607，15,758 像素最大通道差超过 8，峰值 103。真实 Unity 同输入动态对照未验证。 |
| Test_A/B/C 固定机位 | [六张发布图](../Out/ReleaseR49Rendering-20261221-01/fixed/run.json)通过并封存。默认采样为 2/1/1。 | [旧基线](../Out/DeferredHostR49-rendering-20261221-01/scene-parity.log)的 B/C 四张峰值差为 91、55、90、55，超阈值。 [受控 2×](../Out/ControlledSamplesR49-rendering-20261221-01/run.json)六张与 r17 一致，旧参考峰值差均为 1。 |
| 材质、天空、IBL、SSAO、阴影 | [发布 Deferred](../Out/ReleaseR49Rendering-20261221-01/deferred/run.json)包含光照、透明、光照贴图、环境、AO、阴影开关与天空读回。 [天空专项](../Out/TemporalSkyR49-20261221-01/run.json)TAA 和升频平均 RGB 字节差为 0.000734、0.001289，峰值均为 1。 [命名宿主](../Out/DeferredHostR49-rendering-20261221-01/run.json)13 个合成案例通过，峰值均不超过 1。 | 合成案例覆盖各自配置，不能证明所有 Unity 场景设置逐项一致。 |
| 高精度 GBuffer、FXAA/SMAA | [发布 AA](../Out/ReleaseR49Rendering-20261221-01/aa/run.json)及首关缓冲检查通过。 | 旧宿主场景基线仍超阈值，见上方。 |

[命名宿主](../Out/DeferredHostR49-rendering-20261221-01/run.json)总退出码为 1，原因是旧场景基线。编译、合成比较与源码前后核验均通过。演示说明应继续披露默认采样差异和受控结果。源码清单 C2C2AD7984DEED1583F891DD0AFD9DDC04F22FB4A48CD54728DA689F1ADFAE4B，包清单 D5A9BBD6514D8BB6215B6755B4362269628F5E9C1F42058766FFA1CEDB054BE3。生产源码和发布包未改。

### R-F5-R49-FEATURES-20261221-01 · 画面功能差异

[发布回读明细](../Out/ReleaseR49Rendering-20261221-01/deferred/all-readbacks.json)中 19 张均与封存 r17 相同。[GPU 日志](../Out/ReleaseR49Rendering-20261221-01/deferred/gpu-test.log)记录阴影开关影响 2,262 像素，SSAO 影响 8,419 像素。

| 功能 | 已验证范围 | 与 Unity 对照的限制 |
| --- | --- | --- |
| 材质 | lit、cutout、transparent、skin 回读一致，命名宿主对归档参考的峰值通道差为 1。 | 首关整体图有差异，尚未独立量化各材质项。 |
| 天空 | sky-forward、sky-rotated 回读一致。时域天空设置和历史检查见[专项](../Out/TemporalSkyR49-20261221-01/run.json)。 | Unity 天空重投影和动态相机组合尚无同输入运行参考。 |
| IBL 与探针 | environment、probe、lightmap 回读一致。 | 编辑参考的探针拟合及天空近似见[环境光说明](../Tests/Rendering/UnityEnvironment.md)，运行时逐项误差待验证。 |
| SSAO | ao 回读一致，开关影响像素见上方日志。 | 未取得首关 Unity 同输入的独立 SSAO 差值。 |
| 阴影 | shadow-on、shadow-off 回读一致，开关影响像素见上方日志。 | 编辑模式参考的方向光禁用阴影，动态场景阴影对照待验证。 |

以上回读一致均指封存的独立渲染参考。首关 Unity 编辑参考的整体误差及默认固定机位的旧基线差异见上方门槛表。

## R-F5-UNITY-FIXED-R49-20261221-01 · Unity 固定机位对照

[r49 六图对照](../Out/UnityFixedR49-rendering-20261221-01/comparison/comparison.json)使用归档 Unity 编辑模式原图和 r49 默认发布机位。导出文件已变化，原场景哈希、相机和投影保持一致。脚本核对原始导出及图片哈希，仅将参考元数据的 sourceSha256 改为当前导出值，[来源记录](../Out/UnityFixedR49-rendering-20261221-01/run.json)保留新旧哈希。六张 r49 候选图的哈希也与 r18 比较记录一致。

| 机位 | sRGB MAE | 最大通道差 | 通道差超过 8 的像素 |
| --- | --- | --- | --- |
| A 出生 | 0.004689 | 91 | 2,678 |
| A 细节 | 0.003879 | 79 | 2,589 |
| B 出生 | 0.004401 | 30 | 217 |
| B 细节 | 0.003486 | 38 | 204 |
| C 出生 | 0.004406 | 28 | 218 |
| C 细节 | 0.003496 | 38 | 201 |

Unity 参考 MSAA 为 1，r49 默认 A/B/C 为 2/1/1。误差含材质、天空、光照、后处理与栅格差异，现有对照无法分离各项贡献。编辑模式未执行运行时相机和 Volume 修改。脚本成功表示数据核验与计算完成，视觉签收仍开放。六张差异图见[输出目录](../Out/UnityFixedR49-rendering-20261221-01/comparison/)。生产源码和发布包未改。

## R-F5-UNITY-SAMPLE-ONE-R49-20261221-01 · 采样数实验

[隔离实验](../Out/UnitySampleOneR49-rendering-20261221-01/run.json)仅在测试宿主将采样数设为 1。A 出生和细节的 sRGB MAE 分别从 0.004689、0.003879 降至 0.004349、0.003639，通道差超过 8 的像素从 2,678、2,589 降至 266、258。B/C 六项中的四张图逐字节不变。

原 Unity 的 LuoGameCatalog.asset 第 51、62–63 行将 Test_A 设为强制 2×。LuoProgressAndSettings.cs 第 758–762、788–791 行在运行时选择该值并应用到 URP。独立版 MsaaPolicy.RenderSamples 保留该设置。归档 Unity 编辑模式参考使用 MSAA 1，未执行上述运行时覆盖。实验说明采样数会影响差异，无法据此确认运行时画面一致性。生产设置保持不变。

来源 SHA-256 见下方登记及本页对应的运行记录。原 Unity 资源 9FE883DB16EBBD78BD49DFEF18DB28F4731D0E486642D83AA5A7936F62A458B1，设置代码 69EA1ED1664B84F561BCAA99E5F2B20E29B2369E71AEBFF7F080FD891D6BD671。独立版 catalog 1F0CBD9B5685B5278C8EF4B3E5226F74C71F33D2D404605B7E259DFA89EBFF76，MsaaPolicy 051411AD762322815D2FF625F7E17A7D8C58B4DB1D1EE6804EAF87C8102811B0。

## R-F5-UNITY-LINEAGE-R50-20261221-01 · r50 固定机位来源核验

[核验结果](../Out/UnityLineageR50-rendering-20261221-01.json)验证 r50 发布包全部 586 个文件、冻结源码和封存证据。六张 r50 固定机位 PNG 的 SHA-256 与 r49 Unity 对照的候选图一致，可沿用本页 r49 表格的指标。该结论仅覆盖这六张图。Unity 编辑模式参考未执行运行时覆盖，动态画面仍待验证。

核验工具为 Tests/Rendering/SceneImageDifference/VerifyPublishedUnityLineage.py，输入见[登记](../Out/UnityLineageR50Registration-rendering-20261221-01.json)。运行时指定登记文件和一个尚不存在的输出文件。没有修改生产源码或发布包。

## R-F5-HOST-R50-20261221-01 · r50 宿主与受控采样

[命名宿主](../Out/DeferredHostR50-rendering-20261221-01/run.json)13 个合成案例通过。默认固定图的旧基线比较退出码为 1，A 两张最大通道差为 1，B/C 四张最大差为 91、55、90、55，超过 1 的像素数为 3,594、4,713、3,589、4,694。源码复核和比较输入稳定性检查通过。此失败保留在首版记录中。

[受控实验](../Out/ControlledSamplesR50-rendering-20261221-01/run.json)仅在测试宿主将 A/B/C 全部设为 2×，六张图与归档 r17 逐字节一致。默认发布图的采样数为 2/1/1，配置来源见前文。受控实验不覆盖 Unity 动态运行验证。两项运行记录包含命令、退出码与日志路径，输入登记见[此处](../Out/HostR50Registration-rendering-20261221-01.json)。生产源码和发布包未改。

### r50 来源核验执行记录

首次运行 VerifyPublishedUnityLineage.py 退出码为 1。verification-vs-r49.json 在封存清单之外，已由登记文件单独固定。修正重复查找后重跑退出码为 0。核验脚本 SHA-256 为 AF8B4AD6A9FD0C9943A4D95A4C32FCA5530A7D628FB7BAB6EADE9BD9AC9BA9DC。执行命令为 `python -B Tests/Rendering/SceneImageDifference/VerifyPublishedUnityLineage.py --registration Out/UnityLineageR50Registration-rendering-20261221-01.json --output Out/UnityLineageR50-rendering-20261221-01.json`。重跑需使用新的输出文件。

## R-F5-GAMEPLAY-TEMPORAL-R50-20261221-01 · 首关移动与恢复

[运行记录](../Out/GameplayTemporalReleaseR50-20261221-01/run.json)核对 586 个发布文件，源码前后核验、构建与采集均退出 0。[画面结果](../Out/GameplayTemporalReleaseR50-20261221-01/capture/results.json)使用 r50 发布库、首关、50% 渲染比例、TAA 和时域升频。模拟移动 32 tick，位移 0.662859 米。失败恢复保留历史，连续移动保留历史，成功恢复递增历史版本。恢复画面与新建视图的最大通道差为 0。

测试使用隐藏窗口与模拟输入，验证独立版自身的动态历史行为。Unity 同输入运行画面仍待对照。命令与来源见[登记](../Out/GameplayTemporalR50Registration-rendering-20261221-01.json)和运行记录。运行入口为 Tests/Rendering/GameplayTemporalReleaseAudit/Run.py，输出目录须为新目录。生产源码和发布包未改。

## R-F5-OUT-OF-WORLD-R50-20261221-01 · 首关越界返回

[r50 回归](../Out/OutOfWorldTemporalReleaseR50-20261221-01/run.json)的源码核验、构建和采集均退出 0，586 个包文件通过。隐藏窗口中模拟移动并触发首关越界返回，历史版本从 0 增至 1，下一 tick 不再重置。[画面指标](../Out/OutOfWorldTemporalReleaseR50-20261221-01/capture/results.json)显示返回帧与全新历史的最大通道差为 0。正对照有 922 个像素超过 8，峰值为 117。

测试在 50% 比例下关闭抖动，覆盖独立版的时域恢复。实际输入设备与 Unity 同输入动态画面对照仍待验证。[登记](../Out/OutOfWorldTemporalR50Registration-rendering-20261221-01.json)固定来源。入口为 Tests/Rendering/OutOfWorldTemporalReleaseAudit/Run.py，输出须为新目录。生产源码与发布包未改。

## R-F5-TEMPORAL-RESIZE-R50-20261221-01 · 尺寸与比例变化

[r50 时域尺寸回归](../Out/TemporalResizeReleaseR50-20261221-01/run.json)通过，586 个包文件和冻结来源核验通过。[逐帧指标](../Out/TemporalResizeReleaseR50-20261221-01/capture/results.json)覆盖 640×360 至 800×450、比例 50% 至 75%、75% 至 50% 和无变化调用。四组随后三帧与各自参考的最大通道差均为 0。无变化调用保留历史，与新建历史的正对照有 992 个像素超过 8。

测试使用隐藏窗口和受控相机姿态。可见窗口延迟及 Unity 动态画面对照仍待验证。来源见[登记](../Out/TemporalResizeR50Registration-rendering-20261221-01.json)，入口为 Tests/Rendering/TemporalResizeReleaseAudit/Run.py。生产文件未改。

## R-F5-CAMERA-CUT-R50-20261221-01 · 相机切换

[r50 采集](../Out/TemporalSceneReleaseR50-20261221-01/run.json)完成源码与 586 个包文件核验、构建和 GPU 采集。[逐帧指标](../Out/TemporalSceneReleaseR50-20261221-01/capture/results.json)显示第 16 帧切换时，不重置与显式重置相差 992 个超过 8 的像素，峰值 114。第 23、31 帧对应为 178、2 个像素。显式重置后的三帧与新建历史最大通道差均为 0。

测试使用 50% 比例、隐藏窗口与受控相机。切换时由探针显式重置，未验证自动识别切换。Unity 动态对照仍待验证。[登记](../Out/TemporalSceneR50Registration-rendering-20261221-01.json)记录输入，入口为 Tests/Rendering/TemporalSceneReleaseAudit/Run.py。生产文件未改。

## R-F5-TEMPORAL-HANDOFF-R50-20261221-01 · 时域证据复核

[独立复核](../Out/TemporalHandoffR50-rendering-20261221-01.json)验证 r50 冻结源码、586 个发布文件及四组探针的来源。重新解码 PNG，独立计算 13 对图的 RGB 差，与探针指标一致。移动恢复、越界返回、尺寸与比例变化的参考帧一致。相机切换显式重置后的画面与新建历史一致，未重置时存在历史残留。

逐帧细节见本页前四项对应记录。尺寸组仅对保存的首帧 PNG 重算，其余帧依赖探针结果。隐藏窗口和受控输入的证据不覆盖 Unity 动态运行、可见窗口延迟或自动相机切换识别。[输入登记](../Out/TemporalHandoffR50Registration-rendering-20261221-01.json)固定文件哈希。执行 `python -B Tests/Rendering/ReleaseAudit/VerifyTemporalHandoff.py --registration Out/TemporalHandoffR50Registration-rendering-20261221-01.json --output Out/TemporalHandoffR50-new.json` 可重跑，输出路径须不存在。

复核器负例通过。测试在内存中将登记的首个输入哈希改为全零，核验在写输出前拒绝该输入。未修改登记文件或发布文件。

## R-F5-GPU-TIMING-R50-20261221-01-STOP · GPU 时间戳批次停止

[第一次](../Out/GpuTimingR50-rendering-20261221-01/run.json)在 CMake 配置失败，Windows 路径反斜杠被解释为转义。[第二次](../Out/GpuTimingR50-rendering-20261221-02/run.json)原生与托管构建通过，参考采集失败。探针提前注册物理程序集解析器，随后与该程序集自身的注册冲突。按 D28 停止本批，未采集 GPU 耗时。失败日志与输入见[停止登记](../Out/GpuTimingR50Stop-rendering-20261221-01.json)。生产文件未改。

## R-F5-GPU-TIMING-RESOLVER-REPAIR-R50-20261221-01 · 首关 GPU 时间

[修复登记](../Out/GpuTimingResolverRepairRegistration-rendering-20261221-01.json)后，[r50 隔离测量](../Out/GpuTimingR50-rendering-20261221-03/run.json)全部步骤退出 0。探针使用物理程序集自身的解析器。带时间戳与无时间戳的首帧 RGBA 均与 r50 发布捕获哈希一致。[独立核对](../Out/GpuTimingR50-rendering-20261221-03/validation.json)重算四档统计。

RTX 4070 Ti SUPER 上每档预热 30 帧，测量 120 帧。GPU 中位数和 P95 依次为 720p 100% 的 0.1475 / 0.3625 毫秒，720p 50% 时域的 0.2314 / 1.0035 毫秒，1080p 100% 的 0.2990 / 0.3205 毫秒，1080p 50% 时域的 0.1659 / 0.3891 毫秒。[原始数据](../Out/GpuTimingR50-rendering-20261221-03/timed/results.json)保留每帧 CPU 与 GPU 时间。

时间戳包围渲染器 End 的 GPU 命令执行区间，排除 Present 和回读。测试用隐藏窗口，关闭 VSync。GPU 队列调度和提交间隙可能影响时间。此测量不证明可见窗口帧率、端到端延迟或其他设备性能。首次两次失败见上方停止记录。入口为 Tests/Rendering/GpuTimingAudit/Run.py，生产文件未改。

## R-F5-GPU-TIMING-R51-20261221-01 · 最新发布来源计时

[r51 计时](../Out/GpuTimingR51-rendering-20261221-01/run.json)通过冻结源码和发布包核验、构建及采集。[独立复核](../Out/GpuTimingR51-rendering-20261221-01/validation.json)重算四档统计。另用 r51 发布原生库直接采集首关，和隔离的带时间戳、无时间戳库首帧 RGBA 哈希一致。

RTX 4070 Ti SUPER 上 GPU 中位数 / P95 分别为 720p 100% 的 0.1495 / 0.1761 毫秒，720p 50% 时域的 0.2345 / 1.0342 毫秒，1080p 100% 的 0.3011 / 0.6068 毫秒，1080p 50% 时域的 0.1666 / 0.3942 毫秒。每档预热 30 帧并测量 120 帧。[逐帧数据](../Out/GpuTimingR51-rendering-20261221-01/timed/results.json)保留 CPU 与 GPU 时间。

计时覆盖渲染器 End 的 GPU 命令区间。隐藏窗口关闭 VSync，排除 Present 和回读，队列调度与提交间隙可能影响结果。实际窗口帧率、输入延迟和 Unity 动态对照仍未验证。来源见[登记](../Out/GpuTimingR51Registration-rendering-20261221-01.json)。生产文件未改。

## R-F5-RELEASE-R51-20261221-01 · r51 发布画面回归

[r51 四组回归](../Out/ReleaseR51Rendering-20261221-01/run.json)通过。[来源比较](../Out/ReleaseR51Rendering-20261221-01/source-comparison.json)显示 48 项原生渲染、86 项托管渲染与宿主、11 项场景资源与 r50 一致。游戏源码有两项菜单文件变化。

[独立图像核验](../Out/ReleaseR51Rendering-20261221-01/independent-verification.json)确认首关 1 张、固定机位 6 张、抗锯齿 6 张、Deferred 19 张与 r50 逐字节一致。首关、抗锯齿及 Deferred 使用发布原生库，固定机位使用同源码离屏读数库。[封存清单](../Out/ReleaseR51Rendering-20261221-01/manifest.json)记录证据。首关 Unity 编辑参考误差仍为 sRGB MAE 0.008607、15,758 个像素超过 8，峰值 103。Unity 动态对照未验证，旧宿主 B/C 基线差异保留。生产文件未改。

## R-F5-HOST-R51-20261221-01 · r51 宿主回归

[r51 命名宿主](../Out/DeferredHostR51-rendering-20261221-01/run.json)13 个合成案例通过，来源复核通过。默认固定图旧基线比较退出 1。A 两图最大差为 1，B/C 四图最大差为 91、55、90、55，超过 1 的像素为 3,594、4,713、3,589、4,694。

[2× 受控实验](../Out/ControlledSamplesR51-rendering-20261221-01/run.json)通过，六张图与 r17 一致。默认采样保持 2/1/1。来源见[登记](../Out/HostR51Registration-rendering-20261221-01.json)。旧基线差异仍需在演示中披露，Unity 动态对照仍待验证。生产源码未改。

## R-F5-SKY-R51-20261221-01 · 发布天空时域

[r51 天空专项](../Out/TemporalSkyR51-rendering-20261221-01/run.json)通过。冻结源码与发布包核验、两组测试构建和运行均退出 0。测试实际加载 r51 原生库、渲染程序集、引擎程序集与对应着色器，哈希见结果。合成天空的 TAA 与放大比较最大通道差均为 1，超过 8 的像素均为 0。设置无变化与设置变更的历史检查最大差均为 0。

[批次登记](../Out/SkyR51Registration-rendering-20261221-01.json)记录来源、命令和回滚边界。生产文件未改。真实关卡与 Unity 的动态同输入对照仍待验证，旧宿主 B/C 基线差异仍保留。
## R-F5-GBUFFER-R51-20261221-01 · 首关内部读数

[r51 GBuffer 检查](../Out/FirstLevelGBufferR51-rendering-20261221-01/run.json)通过。冻结来源、发布包与回读清单核验通过，配置、原生与托管构建和采集均退出 0。内部读数为 640×360、单样本、全精度，提交 9 个网格。检查帧与 r51 发布帧 RGBA SHA-256 一致。内部读数使用同源码构建的专用采集库，发布帧来自发布原生库。

[登记](../Out/GBufferR51Registration-rendering-20261221-01.json)保存命令与输入哈希。生产文件未改。Unity 动态同输入对照与首关表面残差成因仍待验证。
## R-F5-TEMPORAL-MSAA-R51-20261221-01 · 时域与多重采样

[发布库专项](../Out/TemporalMsaaR51-rendering-20261221-01/run.json)覆盖设备支持的 1、2、4、8 样本和 TAA、50% 时域升频，共 8 组。天空仅平移的最大通道差为 1，超过 8 的像素为 0。切换采样数后的首帧与显式重置结果最大差为 0。旋转正对照有 66,030 个像素超过 8。

[登记](../Out/TemporalMsaaR51Registration-rendering-20261221-01.json)保存来源与边界。首次启动因测试脚本路径转义语法错误退出 1，[失败记录](../Out/TemporalMsaaR51Attempt1-rendering-20261221-01.json)保留。修正后源码核验、构建与运行均退出 0。测试使用合成天空和隐藏窗口，未覆盖真实关卡的动态画面对照。生产文件未改。
## R-F5-GAMEPLAY-TEMPORAL-R52-20261221-01 · 首关移动后恢复

[r52 发布库复验](../Out/GameplayTemporalR52-rendering-20261221-01/run.json)通过，586 个包文件与冻结来源核验通过，构建和采集退出 0。[画面指标](../Out/GameplayTemporalR52-rendering-20261221-01/capture/results.json)记录 128Hz 模拟移动 0.663 米后恢复。连续移动保留历史版本，失败恢复保持版本，成功恢复更新版本。恢复帧与新建视图最大通道差为 0。

[登记](../Out/GameplayTemporalR52Registration-rendering-20261221-01.json)固定输入与命令。测试使用发布原生库、生产桥接和隐藏窗口。Unity 同输入动态画面对照与实际显示延迟仍待验证。生产文件未改。
## R-F5-RELEASE-R52-20261221-01-STOP · 发布回归封存停止

[r52 四组 GPU 回归](../Out/ReleaseR52Rendering-20261221-01/run.json)均通过。封存工具两次失败，按 D28 停止本批封存。[停止记录](../Out/ReleaseR52SealStop-rendering-20261221-01.json)保留失败与部分输出。第二次发现旧清单的历史对照报告被当成新批次必需文件。当前目录尚无完整封存清单。生产文件未改。后续按独立批次修复工具并复核已有画面。
## R-F5-SEAL-REPAIR-R52-20261221-01 · 封存工具修复

独立登记后新增 SealReleaseV2.py，保留旧工具及其历史哈希。新版排除前一批的历史比较报告，保留当前回归画面与运行记录。两项选择规则单测通过。已按[登记](../Out/ReleaseR52SealRepairRegistration-20261221-01.json)的 569 项哈希复制已有采集，原失败目录保留。

[r52 修复后封存](../Out/ReleaseR52SealRepair-20261221-01/manifest.json)通过，清单 SHA-256 为 58F5F13F855A919C0134B5E7455B892F0EC9A54B64C84FCFF14F62220AEEE395。[独立图像复核](../Out/ReleaseR52SealRepairVerification-20261221-01.json)确认 32 张与 r51 相同。r51 与 r52 两份清单共 235 项文件哈希均核对通过。来源比较显示 48 项原生渲染、86 项托管渲染与宿主、11 项场景资源一致，游戏源码 1 项变化。

首关与 Unity 编辑参考仍有差异，动态同输入对照未验证。生产文件未改。
## R-F5-TEMPORAL-R52-20261221-01 · 发布库时域专项

[r52 多重采样与时域](../Out/TemporalMsaaR52-rendering-20261221-01/run.json)和[r52 天空时域](../Out/TemporalSkyR52-rendering-20261221-01/run.json)均通过。8 组合成天空测试覆盖 1、2、4、8 样本与 TAA、50% 时域升频。平移最大通道差为 1，切换采样后的首帧与显式重置最大差为 0。天空重投影与设置历史检查通过。

[登记](../Out/TemporalR52Registration-rendering-20261221-01.json)固定来源和测试源码。测试实际加载 r52 发布库与着色器。真实关卡的 Unity 动态对照仍待验证，生产文件未改。
## R-F5-GAMEPLAY-TEMPORAL-R53-20261221-01 · 首关恢复复验

[r53 首关时域恢复](../Out/GameplayTemporalR53-rendering-20261221-01/run.json)通过，586 个发布文件与冻结来源核验通过，构建和采集退出 0。[恢复画面指标](../Out/GameplayTemporalR53-rendering-20261221-01/capture/results.json)记录移动与恢复结果。生产文件未改。Unity 同输入动态对照仍待验证。
## R-F5-RELEASE-R53-20261221-01 · r53 发布画面

[r53 封存清单](../Out/ReleaseR53Rendering-20261221-01/manifest.json)覆盖四组发布回归。首关 1 张、固定机位 6 张、抗锯齿 6 张、Deferred 19 张与 r52 逐字节一致。48 项原生渲染、86 项托管渲染与宿主、11 项场景资源来源一致。游戏源码有 7 项变化。[批次登记](../Out/ReleaseR53RenderingRegistration-20261221-01.json)保留输入哈希。

## R-F5-REFERENCE-MATCHED-R53-20261221-01 · 按参考配置核验

[统一核验](../Out/ReferenceMatchedR53-rendering-20261221-01/run.json)通过命名宿主合成测试、历史 2× 采样六机位和默认配置对 Unity 固定参考的比较。受控六图与 r17 一致。默认配置与 Unity 的六机位图和指标与 r49 对照一致，sRGB MAE 为 0.003486 至 0.004689。旧默认配置对历史 2× 基线仍失败，宿主退出码 1 和差异保留在报告中。新版工具分别记录两种配置的结果。

[登记](../Out/ReferenceMatchedR53Registration-rendering-20261221-01.json)固定输入与工具哈希。Unity 参考为编辑模式，画面签收仍需审阅，真实动态同输入对照仍待验证。生产文件未改。
## R-F5-NORMAL-RECONSTRUCT-R53-20261221-01 · 法线过滤实验

[隔离着色器实验](../Out/FirstLevelNormalReconstructR53-rendering-20261221-01/run.json)完成。基线 RGBA 与 r53 发布画面哈希一致。候选在采样后从 XY 重建 Z，首关 Unity 参考的 sRGB MAE 从 0.00860713 变为 0.00859936，超过 8 的像素从 15,758 变为 15,737，最大通道差从 103 变为 89。1,093 个像素改善，1,023 个变差。交替空间分块的两组平均误差均有轻微下降。

[登记](../Out/FirstLevelNormalReconstructRegistrationR53-20261221-01.json)固定源码、发布包、Unity 参考和解包源码哈希。改善幅度很小，无法解释主要表面差异，未将候选写入生产着色器。Unity 动态对照仍待验证。
## R-F5-LIGHTING-ISOLATION-REPAIR-R53-20261221-01 · 光照分量实验

[隔离实验](../Out/FirstLevelLightingIsolationR53-rendering-20261221-02/run.json)完成。基线 sRGB MAE 为 0.00860713。移除直射高光后为 0.01647233，移除环境镜面后为 0.11750261，改用恒定环境光后为 0.02044854。各分量对当前画面均有明显作用，移除分量无法解释剩余差异。

首次因测试着色器的零向量语法错误失败，记录保存在[失败目录](../Out/FirstLevelLightingIsolationR53-rendering-20261221-01/attempt-1.json)。修复后验证通过，[修复登记](../Out/FirstLevelLightingIsolationRepairRegistrationR53-20261221-01.json)保留输入哈希。生产文件未改。
## R-F5-ENVIRONMENT-LOD-R53-20261221-01 · 环境镜面预滤波与采样

[隔离实验](../Out/EnvironmentLodR53-rendering-20261221-01/run.json)完成。Unity 源码以 r × (1.7 − 0.7r) 映射感知粗糙度到反射层级。仅调整采样时首关 sRGB MAE 从 0.00860713 增至 0.010817。同步调整预滤波层级的粗糙度后，首关降至 0.00819268，差值超过 8 的像素从 15,758 降至 14,019。六个固定机位的 Unity 对照均有改善，具体数值见实验报告。

[登记](../Out/EnvironmentLodRegistrationR53-20261221-01.json)固定实验输入。结果来自隔离着色器与固定参考图，动态同输入对照仍待验证。生产源码尚未修改。
## R-F5-ENVIRONMENT-LOD-INTEGRATION-R54-20261221-01 · 停止并交还源码

[登记](../Out/EnvironmentLodIntegrationR54-20261221-01/registration.json)中的两个生产着色器已改为通过隔离实验的候选哈希。首次 GPU 回读缺少游戏程序集，补齐后第二次预检发现冻结期间 Apps/Player/Program.cs、Engine/Managed/Luo.Runtime/SaveStore.cs、Engine/Managed/Luo.Runtime/UserDataPaths.cs 与快照不同。按 D28 停止本批，[失败与变更哈希](../Out/EnvironmentLodIntegrationR54-20261221-01/stopped.json)已保存。

本批源码冻结解除。生产着色器保留，集成回归尚未通过，需在后续稳定快照上单独验证。无发布包变更。动态 Unity 同输入对照仍待验证。
## R-F5-ENVIRONMENT-LOD-MAPPING-20261221-01 · 数值核查通过

[数值结果](../Out/EnvironmentLodMapping-20261221-01/result.json)验证 4,097 个感知粗糙度样本及七个层级。采用 binary32 运算，正逆往返最大误差为 0.000000656，和 Unity Core 逆映射的最大差为 0.000000417。预滤波传入层级序号除以 6，逆映射得到感知粗糙度，再平方得到 GGX 粗糙度。采样使用 Unity Core 的正向映射。

[输入登记](../Out/EnvironmentLodMapping-20261221-01/registration.json)固定 Unity Core 文件及三个生产源码哈希。CPU 数值核查不覆盖 GPU 编译和运行时结果。生产着色器保留，完整集成回读仍待稳定快照验证。
## R-F5-RELEASE-R55-20261221-01 · 发布画面回归与环境反射

[r55 四组回归](../Out/ReleaseR55Rendering-20261221-01/run.json)全部通过。[封存比较](../Out/ReleaseR55Rendering-20261221-01/evidence-vs-r53.json)显示首关 1 张、固定机位 6 张和 Deferred 环境图 1 张有变化。抗锯齿 6 张与其余 Deferred 18 张与 r53 一致。两项生产着色器与隔离候选哈希一致。

[首关回读](../Out/ReleaseR55Rendering-20261221-01/first-level/run.json)对 Unity 编辑模式参考的 sRGB MAE 为 0.00819268，超过 8 的像素为 14,019。[固定机位对照](../Out/ReleaseR55Rendering-20261221-01/fixed/comparison/comparison.json)记录六图。Unity 动态同输入对照仍待验证。

[空间分析](../Out/EnvironmentLodSpatial-20261221-01/analysis/result.json)中七个参考画面的平均误差均下降。首关有 60,172 个像素改善，14,891 个变差，37 个分块改善，5 个变差。固定机位细节视图仍有局部误差增加。变化图以绿色表示改善，红色表示变差。

## R-F5-LEGACY-DEFAULT-R55-OFFLINE-20261221-01 · 历史画面对照

[离线对照](../Out/LegacyDefaultR55Offline-20261221-01/result.json)使用 [r55 封存画面](../Out/ReleaseR55Rendering-20261221-01/manifest.json)与旧宿主参考比较。六个默认采样视角均超过历史逐像素阈值。对照未启动 GPU，也未修改生产源码。

| 机位 | 最大通道差 | 通道差超过 1 的像素数 |
| --- | ---: | ---: |
| Test_A-spawn.png | 53 | 21,198 |
| Test_A-detail.png | 57 | 3,916 |
| Test_B-spawn.png | 91 | 24,192 |
| Test_B-detail.png | 55 | 7,653 |
| Test_C-spawn.png | 91 | 24,252 |
| Test_C-detail.png | 55 | 7,624 |

[输入登记](../Out/LegacyDefaultR55Offline-20261221-01/registration.json)固定候选图、参考图及比较工具哈希。[受控 2× 采样](../Out/ReferenceMatchedR53-rendering-20261221-01/controlled/run.json)在 r53 与历史六图匹配。r55 默认采样与历史基线存在上述差异，后续版本的六图尚未取得同范围验证。下版演示指南需明确说明两种采样条件及差异范围。


## R-F5-SOURCE-CONTINUITY-R64-20261221-01 · 审计停止

[本批记录](../Out/RenderSourceContinuityR64-20261221-01/stopped.json)记录脚本两次失败，已按 D28 停止完整复验。脚本已修正哈希大小写处理，语法及两份快照的单个头文件哈希检查通过，完整审计尚未重跑。

已读取的 r55、r64 源清单显示着色器 16/16、天空资源 6/6、SMAA 4/4、Player 宿主 8/8 相同。原生目录 31/32、托管目录 37/39 相同。该比较仅依据清单，未完成全部快照文件复验。r64 首关静态回读见 [结果](../Out/FirstLevelRenderR64-20261221-01/result.json)，固定机位的 r64 GPU 输出尚未验证。


## R-F5-DEMO-GUIDE-R64-20261221-01 · 演示指南候选

[候选补丁](../Out/RenderingDemoGuideR64-20261221-01/guide.patch)为 r64 指南补充旧宿主差异、r53 受控采样和 r64 验证边界。[隔离验证](../Out/RenderingDemoGuideR64-20261221-01/result.json)中 git apply 预检及应用均退出 0，结果字节一致。原指南未修改。请集成在下一版指南生成内容中纳入该段，避免覆盖现有指南。目标原文哈希见 [登记](../Out/RenderingDemoGuideR64-20261221-01/registration.json)。


## R-F5-FIRST-LEVEL-REFERENCE-R64-20261221-01 · 首关静态画面复算

[r64 离线复算](../Out/FirstLevelReferenceR64-20261221-01/result.json)核验 r55 封存与 r64 回读的 PNG、RGBA 逐字节一致，并直接对照 [Unity 编辑模式参考](../Out/FirstLevelReference-20261220-r05/unity.png)。640 × 360 的归一化 sRGB 平均绝对误差为 0.00819268，14,019 个像素的最大 RGB 通道差超过 8，最大通道差为 103。结果与 r55 封存指标一致。

[复算脚本](../Tests/Rendering/FirstLevelPathAudit/CompareSealedReference.py)只读取图像及证据。动态 Unity 同输入画面和 r64 六个固定机位的 GPU 回读仍未验证。此结果不关闭完整 F5 门槛。


## R-F5-RUNNER-PREFLIGHT-STOP-20261222-01 · 准备脚本停批

[停批记录](../Out/FixedSnapshotRunnerStopped-20261222-01/stopped.json)记录历史 r64 包预检两次失败，原因是快照的 Engine/Shaders 与发布包的 Shaders 路径映射。已停止该准备脚本，GPU 未启动，生产源码未修改。候选文本仅通过语法和一个着色器路径对的局部检查，完整预检未重跑。

下一稳定快照仍需集成登记冻结。可使用现有 FixedReleaseAudit 的固定机位流程，执行前配置对应源码、发布包与哈希。不要将本次准备失败记为 GPU 回归结果。

## R-F5-RELEASE-R66-20261222-01 · 当前候选

[总验收](../Out/ReleaseR66Rendering-20261222-01/run.json)四组退出码均为 0，源码和候选哈希在采集前后通过。[来源比较](../Out/ReleaseR66Rendering-20261222-01/source-comparison.json)显示原生渲染 48/48、托管渲染与宿主 88/88、场景资源 11/11 与 r65 相同。[8 张图像与回读对照](../Out/ReleaseR66Rendering-20261222-01/r65-image-comparison.json)全部相同。

[指标汇总](../Out/ReleaseR66Rendering-20261222-01/evidence-summary.json)中，首关对 Unity 固定参考平均绝对 sRGB 差为 0.008193，14,019 个像素最大通道差超过 8。六个固定机位平均差为 0.003473 至 0.004354。抗锯齿 6/6、Deferred 18/19 回读与 r17 相同，环境样本最大通道差 1。

[旧主机基线比较](../Out/ReleaseR66Rendering-20261222-01/legacy-scene-comparison.json)六张图均有差异，超过 1 的像素数为 3,916 至 24,252，比较退出码为 1。固定 Unity 参考来自编辑模式，动态运行覆盖尚未验证。渲染冻结已交还，完整首版尚未签收。

## R-DEFERRED-HOST-R66-20261222-01 · 直接宿主复核

[合成宿主](../Out/R-DEFERRED-HOST-R66-20261222-01/host-audit/run.json)13 案例通过，最大通道差 1。[六机位旧参考](../Out/R-DEFERRED-HOST-R66-20261222-01/host-audit/scene-parity.log)比较返回 1，最大通道差 53 至 91，超过 1 的像素数 3,916 至 24,252。外层 [结果](../Out/R-DEFERRED-HOST-R66-20261222-01/result.json)中的 success 仅表示宿主和来源检查成功，scenePassed 为 false。

[指南候选](../Out/RenderingDemoGuideR66-20261222-01/README.md)包含差异范围。联合补丁两次验证失败后已[停批](../Out/RenderingDemoGuideR66-20261222-01/stopped.json)，原指南和索引未改。候选文字已交集成参考。

## r68 验收证据补充

| 项目 | 结果与边界 |
| --- | --- |
| 第一关 | 集成窗口已有 1280×720 出生、移动、重启 GPU 回读。[来源审计](../Out/R-FIRST-LEVEL-WINDOW-EVIDENCE-R68-20261222-01/result.json)确认捕获库的 32 个原生源码文件与 r68 相同。捕获库含回读包装，二进制与发布库不同。未直接采集 GBuffer 计数。 |
| 固定机位 | 六张图与 Unity 固定参考的平均绝对 sRGB 差异为 0.003473–0.004354。[比较](../Out/ReleaseR68IndependentGraphics-20261222-01/fixed/comparison/comparison.json) |
| FXAA、SMAA | 六个回读与 r66 逐文件一致。[批次](../Out/ReleaseR68AADeferred-20261222-01/run.json) |
| 材质、天空、IBL、SSAO、阴影 | Deferred 合成读回覆盖材质、天空方向、环境、探针、AO 和阴影。十九项与 r66 一致。十八项与 r17 封存读回一致，environment 最大通道差 1。[读回](../Out/ReleaseR68AADeferred-20261222-01/deferred/all-readbacks.json) |
| DeferredHost | 十三项合成检查通过。[审计](../Out/R-DEFERRED-HOST-R68-20261222-01/result.json) |
| DeferredSceneHost | 旧参考比较未通过，六张图各有 3916–24252 个像素的最大通道差超过 1，最大差为 53–91。[逐图结果](../Out/R-DEFERRED-HOST-R68-20261222-01/host-audit/scene-parity.log) |
| 动态 Unity 对照 | 尚未验证。 |

专用首关探针在加载程序集前停止。集成窗口已有的独立回读提供了另一条来源证据。见[首关说明](../Out/R-FIRST-LEVEL-WINDOW-EVIDENCE-R68-20261222-01/demo-note.md)。

## r68 图形项目差异

| 项目 | 合成读回与封存参考 |
| --- | --- |
| 材质 | 6/6 逐字节一致 |
| 天空 | 2/2 逐字节一致 |
| 环境与探针 | 1/2 逐字节一致，environment 最大通道差 1 |
| 环境遮蔽 | 1/1 逐字节一致 |
| 阴影 | 4/4 逐字节一致 |

[逐项哈希与指标](../Out/R-FIRST-LEVEL-WINDOW-EVIDENCE-R68-20261222-01/feature-evidence.json)来自合成回读与 r17 的比较。Unity 固定机位误差另见上表，动态画面尚未验证。
