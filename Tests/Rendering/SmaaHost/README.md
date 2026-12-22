# SMAA 1x 高质量抗锯齿

原生后端支持关闭、FXAA 和 SMAA 1x 高质量模式。SMAA 在后处理合成后检测感知色彩边缘，使用面积和搜索查找表计算权重，并在线性颜色中混合。启用抖动时在抗锯齿之后应用抖动。主视图和离屏视图各按自身尺寸处理。SMAA 1x 不含时间重投影。

参考实现来自 [SMAA 官方仓库](https://github.com/iryoku/smaa/tree/71c806a838bdd7d517df19192a20f0c61b3ca29d)，MIT 许可见 [LICENSE.txt](../../../Engine/ThirdParty/SMAA/LICENSE.txt)。查找表保留上游原始头文件。着色器从 Windows-1252 转为 UTF-8 并统一换行，算法代码未改动。[来源清单](../../../Engine/ThirdParty/SMAA/UPSTREAM.json)记录 Git 对象和文件哈希。

[证据](Evidence-2026-12-20-r01/manifest.json)记录原生 GPU 测试及隔离生产宿主桥接。原生斜边测试中，616 个像素相对关闭模式的最大通道差超过 8，边缘与权重各有 737 个非零像素。宿主场景中相对关闭模式有 1,244 个像素变化，相对 FXAA 有 487 个像素变化。模式恢复、抖动和计划重置通过。见[关闭](Evidence-2026-12-20-r01/smaa-off.png)、[FXAA](Evidence-2026-12-20-r01/smaa-fxaa.png)、[SMAA](Evidence-2026-12-20-r01/smaa-1x.png)与[差图](Evidence-2026-12-20-r01/smaa-difference-8x.png)。

~~~powershell
& Tests/Rendering/AnisotropyHost/RunAnisotropy.ps1 -OutputRoot Out/SmaaCheck-new
& Tests/Rendering/SmaaHost/RunSmaaBridge.ps1 -OutputRoot Out/SmaaBridge-new -CaptureNative Out/SmaaCheck-new/native/Release/LuoCaptureNative.dll
python -B Tests/Rendering/SmaaHost/VerifySmaaEvidence.py --check-current
~~~

[公共契约建议](../CombinedParity/ProposedSmaaContract.patch)增加显式模式并保持旧 FXAA 标志兼容。[原生依赖建议](../CombinedParity/ProposedSmaaNativeDependencies.patch)登记根构建查找表依赖。游戏设置可在契约合并后映射 SMAA。TAA 及原版动态画面一致性仍需独立验证。
