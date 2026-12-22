# Unity 方向光颜色对照

## 实测

LuoLightingCapture.Run 在隔离 Unity 副本的 URP 相机请求中读取 CullingResults.visibleLights 的 finalColor。三关均使用 Linear 色彩空间，方向光颜色为 (0.82, 0.91, 1)，强度为 1.15，未启用色温。实际提交的 RGB 约为 (0.7340257, 0.9284480, 1.14999998)，与 Light.color.linear 乘强度相符。原始记录见 [UnityVisibleLights](UnityVisibleLights-2026-12-20.json)。

当前导出曾把原始光色直接传给线性着色器。三个关卡的最终光色最大绝对误差约为 0.208974。逐通道解码一次后，使用原强度计算的误差约为 0.000000024。色温关闭的事实已从三个场景读取。其他色温或 HDR 配置需单独核查。

在相同关卡、相机、天空、探针和 Unity 参考图下，截图工具对方向光 RGB 做一次 sRGB 解码。六个视角的 sRGB MAE 从 0.007970 至 0.009791 降到 0.003422 至 0.004410。实验代码、输入关卡和导出报告快照保存在 [诊断截图](../Captures/UnityLightLinear-2026-12-20)，结果见 [对照报告](../Captures/UnityLightLinearComparison-2026-12-20)。早期环境光试验保留原光色的建议已由本次 URP 提交值和完整配置复测修正。

## 正式接线

游戏工作流请在 export_unity.py 读取方向光颜色时将 RGB 转为线性值一次，保持强度和方向。当前三关未启用色温。请记录 lightColorEncoding，重新导出关卡，并运行以下检查。原生渲染的光色契约使用线性 RGB，宿主无需再转换。

~~~powershell
python -B Tests/Rendering/Lighting/CompareUnityLights.py --unity Tests/Rendering/Lighting/UnityVisibleLights-2026-12-20.json --levels Games/LUO/Levels --check
python -B Tests/Rendering/Lighting/test_unity_lights.py
~~~

[LightExportBefore](LightExportBefore-2026-12-20.json)保留转换前的实测误差。正式导出更新后，请渲染工作流用新关卡哈希重新采集参考图和截图。Unity 编辑模式仍未执行游戏运行时的相机和 Volume 覆盖。

## 重新采样

按 [UnityReference](../UnityReference/README.md) 准备隔离副本，运行 LuoLightingCapture.Run。传入 -luoLightingReference 和一个 Unity 参考图的 reference.json 路径。输出为副本根目录的 LuoLightingOutput.json。需要图形设备。原工程保持只读。

## 正式导出复测

游戏导出器已对方向光 RGB 解码一次。CompareUnityLights.py --check 在三关均通过，最大提交 RGB 误差约 0.000000226。新关卡哈希、Unity 编辑模式参考和原生截图见 [正式 FXAA 对照](../Captures/UnityFormalFxaa-2026-12-20)。截图未使用 --srgb-light。六视角无阴影误差与先前诊断结果一致。
