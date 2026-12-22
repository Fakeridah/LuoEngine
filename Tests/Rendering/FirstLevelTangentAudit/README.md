# 首关切线基离线核对

用封存的首关网格、变换和渲染源码，比较像素着色器按 UV 导数构建的切线基与从网格 UV 推导、再按 Unity URP 变换规则构建的切线基。计算包含 UV 的 V 翻转和法线贴图的 Y 翻转。

运行 `python -B Tests/Rendering/FirstLevelTangentAudit/Audit.py --output <新JSON路径>`，运行 `python -B -m unittest discover -s Tests/Rendering/FirstLevelTangentAudit -p "Test*.py"` 进行单元测试。

完整封存使用 `python -B Tests/Rendering/FirstLevelTangentAudit/RunEvidence.py Out/<新目录>`。脚本执行单测与两次独立计算，核对输出一致后记录文件哈希。已有目录不会被覆盖。

网格采样未保存 Unity 顶点切线。参考切线由三角形 UV 推导，无法证明 Unity 实际顶点切线、纹理编码或 GPU 插值与模型一致。该检查不修改生产代码，也不替代画面回读。
