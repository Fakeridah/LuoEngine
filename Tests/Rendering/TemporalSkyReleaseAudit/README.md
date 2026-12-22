# 天空时域重投影回归

使用隐藏窗口和合成天空。固定相机旋转序列，比较有无相机平移的第八帧。分别验证 TAA 和时域升频。基线必须复现偏差，候选必须通过。误差单位为 RGB 字节值。

从仓库根目录运行，输出目录必须不存在。

~~~powershell
python -B Tests/Rendering/TemporalSkyReleaseAudit/Run.py Out/TemporalSky-new --package <发布目录> --manifest-sha <发布清单SHA256> --source-manifest <源码清单路径>
~~~

脚本核对发布库和着色器哈希，复制发布着色器后仅替换 Temporal.hlsl。候选默认取工作区版本，可用 --candidate 指定。结果保存到输出目录，包含两组画面、指标和实际加载的库哈希。

[r43 专项](../../../Out/TemporalSkyReleaseR43-20261221-01/audit.json)通过。测试不覆盖真实关卡动态画面。
