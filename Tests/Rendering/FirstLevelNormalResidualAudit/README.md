# 首关历史法线变体的表面统计

使用 r05 已封存的全场景法线变体与 Unity 编辑模式参考，按 r32 离线静态表面投影统计局部误差。脚本先核对历史图片、参考相机与九个对象的几何字段，再统计 RGB 平均绝对差、阈值像素数和相对转换基线的改善与变差数量。

运行 `python -B Tests/Rendering/FirstLevelNormalResidualAudit/TestAnalyze.py` 检查指标。运行 `python -B Tests/Rendering/FirstLevelNormalResidualAudit/Analyze.py <新输出目录>` 执行离线分析。

变体同时修改所有带法线贴图的表面。历史渲染器与 r32 有差异，像素中心掩码在边缘可能偏移。局部误差变化用于筛选需要核对的表面和参数。

按立方体局部面细分使用 `AnalyzeFaces.py <新输出目录>`。完整复核使用 `python -B Tests/Rendering/FirstLevelNormalResidualAudit/RunEvidence.py <Out 下的新目录>`，会重复计算、核对既有输出并记录着色源码差异。面标签按理想几何估算。
