# 主视图渲染比例与升频

原项目 [LuoRuntimeRenderSettings](D:/Unity/LUO/Assets/Ridah/GameFramework/LuoProgressAndSettings.cs)将屏幕比例限制在 50–100%，并选择自动、FSR 或 STP。主视图按该比例分配颜色和深度，后处理在内部尺寸运行，屏幕精灵与文字在输出尺寸合成。显式离屏目标维持自身尺寸。

线性模式使用双线性采样。FSR1 使用 AMD MIT 许可的 EASU 与 RCAS。原始头文件来自本地 SRP Core 17.6.0 的 ffx 目录，版权和许可保留在文件开头。EASU 输入使用 gamma 2.0，输出转换回线性供 RCAS 使用。默认锐化对应原 URP 的 0.2 stops。STP 尚未实现，未验证与原 Unity 升频的像素一致性。

[证据](Evidence-2026-12-20-r01/manifest.json)记录原生 GPU 测试及隔离宿主桥接。50% 比例下线性和 FSR1 的 2,646 个像素变化超过 8，恢复和计划重置通过。见[线性](Evidence-2026-12-20-r01/scale-linear.png)、[FSR1](Evidence-2026-12-20-r01/scale-fsr1.png)、[100%](Evidence-2026-12-20-r01/scale-full.png)和[八倍差图](Evidence-2026-12-20-r01/scale-difference-8x.png)。

[共享接线建议](../CombinedParity/ProposedProductionScaleContract.patch)基于已合并的 RenderScalePercent。集成合并后，游戏负责设置值、原版选项和持久化。

~~~powershell
& Tests/Rendering/AnisotropyHost/RunAnisotropy.ps1 -OutputRoot Out/FsrCheck-new
& Tests/Rendering/ScaleHost/RunScaleBridge.ps1 -OutputRoot Out/ScaleBridge-new -CaptureNative Out/FsrCheck-new/native/Release/LuoCaptureNative.dll
python -B Tests/Rendering/ScaleHost/VerifyScaleEvidence.py --check-current
~~~
