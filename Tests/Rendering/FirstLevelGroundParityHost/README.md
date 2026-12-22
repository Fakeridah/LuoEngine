# 首关地面颜色对照

在 r02 冻结场景中运行生产渲染桥接。探针仅暂时替换地面基础色，采集替换前、替换后和恢复后的图像。颜色来自 [Unity 地面采样](../../../Out/FirstLevelGround-20261220-r05/ground.json)的线性 RGB。原场景与生产代码保持不变。

在 Windows x64、.NET 8 和 D3D11 环境下，用新的输出目录运行。

~~~powershell
python -B Tests/Rendering/FirstLevelGroundParityHost/Run.py --output Out/FirstLevelGroundParity-new
python -B Tests/Rendering/FirstLevelGroundParityHost/Verify.py --batch Out/FirstLevelGroundParity-new
~~~

[归档结果](../../../Out/FirstLevelGroundParity-20261220-r01/batch.json)记录构建与回读命令、输入哈希和像素指标。核验脚本只读取归档与冻结来源并重新计算指标。此试验使用旧固定机位，不能代替生产导出与最新出生配置的验证。
