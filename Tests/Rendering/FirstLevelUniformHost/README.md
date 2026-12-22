# 首关统一材质对照

用冻结的首关相机分别采集独立引擎和 Unity 编辑模式画面，暂时把九个静态场景表面替换成相同灰色 Lit 材质。Unity GPU 读取确认线性 RGB 为 0.21404114。原工程和生产文件均不修改。

在 Windows x64、.NET 8、D3D11 和已标记的 Unity 隔离副本中，用新的输出目录运行。

~~~powershell
python -B Tests/Rendering/FirstLevelUniformHost/Run.py --output Out/FirstLevelUniform-new
python -B Tests/Rendering/FirstLevelUniformHost/Verify.py --batch Out/FirstLevelUniform-new --check-current
python -B Tests/Rendering/FirstLevelUniformHost/Analyze.py --batch Out/FirstLevelUniform-new
~~~

运行使用 r05 冻结来源与原生库。核对要求原场景、设置和已记录依赖在原工程与隔离副本中保持一致。Unity 只使用编辑模式，运行时脚本未执行。分析脚本统计统一材质图中超过阈值的连通区域，输出坐标以左上角为原点。

[r02 结果](../../../Out/FirstLevelUniform-20261220-r02/batch.json)中原材质有 47,593 个像素最大通道差超过 8。统一材质后为 671 个，RGB 平均绝对差为 0.887 / 0.922 / 0.918。此试验说明主要差异与原材质相关，无法单独区分贴图、着色器及材质参数的贡献。原材质画面仍未签收。
