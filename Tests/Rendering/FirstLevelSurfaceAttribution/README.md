# 首关静态表面残差投影

使用 r32 发布场景的七个立方体和两个平面，在 CPU 上按像素中心估算最近表面。与封存的 Unity 编辑模式参考比较，统计每个场景对象覆盖范围内的 RGB 残差。黑色代表未命中静态表面，颜色对应结果中从 0 开始的对象序号。

运行 `python -B Tests/Rendering/FirstLevelSurfaceAttribution/TestAnalyze.py` 检查几何运算。运行 `python -B Tests/Rendering/FirstLevelSurfaceAttribution/Analyze.py <新输出目录>` 执行离线分析。脚本核对 r32 来源、发布清单、相机配置、参考图和画面哈希。

结果使用理想几何和像素中心，忽略 GPU 边缘规则、阴影、纹理过滤和后处理。归属表示估算的接收表面，无法据此认定材质或着色是差异原因。Unity 原始几何与发布几何的逐像素一致性仍待验证。

完整离线复核使用 `python -B Tests/Rendering/FirstLevelSurfaceAttribution/RunEvidence.py <Out 下的新目录>`。该入口运行单测、重复计算并核对 r02 输出。
