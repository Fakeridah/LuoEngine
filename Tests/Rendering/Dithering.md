# 8 位输出抖动

原 RidahFPS 主相机启用 dithering，Unity URP 的 Common.hlsl 在 sRGB 码值空间加入三角分布噪声。FinalPostProcessPass 使用蓝噪声纹理和随机偏移。原生实现用独立生成的 64 × 64 周期蓝噪声，按确定性序列移动采样位置。纹理与 Unity 的噪声图及随机序列不同。

DitherColor 在最终合成或 FXAA 后执行，噪声幅度为 1/255 个 sRGB 单位。RGB 共用同一个噪声值，alpha 保持不变。目标纹理通过 sRGB 视图编码。屏幕精灵与文字在此之后绘制。禁用后处理会关闭抖动和 FXAA。

LuoRendererSetDithering 接受 0 或 1，限所属线程帧外调用。托管入口为 PostSettings.Dithering。公共接口和逐视图映射请求见 Workstreams/Rendering-Requests.md。

## 验证

GPU 回读覆盖平坦色的分数码值均值、单码值范围、帧间变化、通道与 alpha、FXAA 组合和非法调用。生成器测试覆盖直方图、低频能量及生成结果。运行

~~~powershell
python -B Tests/Rendering/Tools/GenerateBlueNoise.py --output Engine/Native/src/renderer_blue_noise.h --verify
python -B Tests/Rendering/Tools/test_blue_noise.py
~~~

[正式对照](Captures/UnityDither-2026-12-20)使用相同关卡、天空、探针及 FXAA，比较抖动开关。参考图和源关卡见 [UnityFormalFxaa](Captures/UnityFormalFxaa-2026-12-20)。六视角无阴影 sRGB MAE 在开启抖动后为 0.003493 至 0.004408，关闭时为 0.003199 至 0.004209。两边独立噪声会影响逐像素误差。GPU 分数码值测试用于检查抖动的量化效果。实际运行时相机覆盖仍待验证。
