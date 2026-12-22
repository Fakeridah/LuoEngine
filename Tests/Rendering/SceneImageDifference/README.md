# 场景图像差异分析

`Analyze.py` 读取已归档的 r24、此前宿主与历史参考图。输入图像先按归档清单核验。输出通道误差、差异范围、分区统计、少量平移采样及 B/C 相同坐标的有符号变化比较。红色差异图仅显示最大通道差超过 8 的像素，强度按差值放大四倍。脚本不启动渲染器。

`SampleEvidence.py` 核对 r24、r18 受控采样和此前宿主的归档清单，比较六张 PNG 哈希及记录的采样数。该脚本只读取历史证据。执行时传入一个尚不存在的输出 JSON 路径。

结果见[差异数据](../../../Out/SceneImageDifferenceR24-20261221-r03/results.json)和[采样证据](../../../Out/SceneImageDifferenceR24-20261221-r03/sample-evidence.json)。r24 没有执行新的强制采样实验。r18 的受控结果支持采样数解释，r24 与 r18 默认图的哈希一致。

## r40 来源链

VerifySampleLineageR40.py 核对 r40、r24、r18 默认与受控采样的图像和元数据，并重新计算 r40 与旧参考的像素差。受控图与此前宿主归档相同，后者与比较参考的最大通道差为 1。此检查支持采样数解释，r40 强制 2× 的画面尚未直接采集。

运行时传入一个尚不存在的输出 JSON 路径。[结果](../../../Out/RenderSampleLineageR40-20261221-02.json)保留逐图指标。脚本仅处理归档图像。

## R-F5-UNITY-FIXED-R49-20261221-01 · 发布图与 Unity 原图

[运行记录](../../../Out/UnityFixedR49-rendering-20261221-01/run.json)保留原始与当前导出哈希。工具只重建参考元数据的 sourceSha256，核对原场景、机位、原始导出与图像来源，再调用 CompareCaptures。Unity 编辑模式参考未执行运行时修改。

运行 RunPublishedUnityComparison.py --help 查看参数。r49 输入及 SHA-256 见[登记](../../../Out/UnityFixedR49Registration-rendering-20261221-01.json)。输出须为新目录。成功退出表示核验和指标计算完成，视觉门槛需单独审阅。

## R-F5-UNITY-SAMPLE-ONE-R49-20261221-01 · 采样数实验

RunUnitySampleExperiment.py 在隔离的测试宿主中将采样数设为 1，并与归档 Unity 编辑图比较。运行 `python -B Tests/Rendering/SceneImageDifference/RunUnitySampleExperiment.py --help` 查看参数。固定输入见[登记](../../../Out/UnitySampleOneR49Registration-rendering-20261221-01.json)，[结果](../../../Out/UnitySampleOneR49-rendering-20261221-01/run.json)保留逐图指标。原 Test_A 在 Unity 运行时强制 2×，编辑参考使用 1×。实验不修改生产设置。

## R-F5-UNITY-LINEAGE-R50-20261221-01 · 发布图来源核验

VerifyPublishedUnityLineage.py 验证 r50 冻结源码、发布包、封存的六张 PNG，并将图像哈希与 r49 Unity 比较记录核对。运行 `python -B Tests/Rendering/SceneImageDifference/VerifyPublishedUnityLineage.py --help` 查看参数。[登记](../../../Out/UnityLineageR50Registration-rendering-20261221-01.json)固定输入，[结果](../../../Out/UnityLineageR50-rendering-20261221-01.json)保留逐图哈希和指标。输出文件必须尚不存在。
