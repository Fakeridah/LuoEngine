# 时域升频

主视图支持 50–100% 内部尺寸的独立时域重建。输出尺寸历史与内部尺寸运动场结合，使用抖动补偿、深度拒绝和邻域颜色限制。屏幕 UI 在输出尺寸合成。100% 时使用 TAA 路径。其他视图保留各自的抗锯齿设置。

该算法使用独立实现的三次重建和重投影。Unity STP 源码受 Unity Companion License 约束，未移植。真实动态画面、遮挡边缘、透明物体和 GPU 耗时仍需进一步验证。

## 验证

在 Windows x64、Visual Studio 2022 C++、.NET 8、Python 和 D3D11 显卡上运行。

~~~powershell
& Tests/Rendering/TemporalUpscaleHost/RunTemporalUpscale.ps1 -OutputRoot Out/TemporalUpscale-new
python -B Tests/Rendering/TemporalUpscaleHost/VerifyTemporalUpscale.py --check-current
~~~

脚本冻结生产来源，在隔离副本应用公共枚举建议，构建并运行原生 GPU 回归、固定场景采集和生产桥接探针。公共契约若已合并则直接使用。输出路径必须不存在。

[证据](Evidence-2026-12-20-r02/manifest.json)保存来源哈希、全分辨率 TAA 参考、线性与 FSR1 结果、时域结果和移动后结果。RGB 误差以 8 位 sRGB 通道计算。RTX 4070 Ti SUPER 上，50% 时域 32 帧的平均绝对误差为 2.6964，线性为 2.8567。移动后的稳定误差为 2.6837，重置历史为 2.7521。单个固定场景的结果无法代表所有内容和设备。

## 当前来源桥接与归档核验

在 Windows x64、VS 2022 C++、.NET 8、Python 和 D3D11 环境下，可使用不存在的输出目录构建当前来源。命令如下。

~~~powershell
python -B Tests/Rendering/TemporalUpscaleHost/RunCurrentBridge.py --output Out/TemporalCurrent-new
python -B Tests/Rendering/TemporalUpscaleHost/VerifyCurrentBridge.py --batch Out/TemporalCurrent-new --check-current
~~~

归档核验只读取冻结源码、构建产物、PNG 与探针日志并重算像素指标，不运行 GPU。省略 `--check-current` 可验证历史快照。包含此参数时也检查当前来源文件及文件集合。

[20261220 r01](../../../Out/TemporalCurrent-20261220-r01/batch.json)的 82 项来源和四步构建运行均通过。该批使用合成场景与生产桥接，覆盖 8 帧累积、历史重置和模式切换。场景画质、真实设备与游戏设置持久化仍需另行验证。
