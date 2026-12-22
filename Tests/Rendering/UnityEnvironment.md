# Unity 天空和环境光对照

Test_A、Test_B、Test_C 的 Unity 编辑模式采样使用 Skybox/Procedural。三关六个浮点面和环境探针系数逐字节相同。场景与采样哈希见 Engine/Assets/Skies/UnityEnvironmentEquivalence.json。UnityProcedural.hdr 来自 Test_A 的 512 像素立方体面，重投影为 1024 × 512 的线性 RGBE 全景。UnityProcedural.json 记录原面哈希、坐标基、场景哈希及生成结果哈希。UnityAmbientProbe.json 由 26 个 Unity 方向采样拟合，最大采样残差见文件。

## 运行与重建

Unity 采图工具及隔离副本准备方法见 [UnityReference](UnityReference/README.md)。原始浮点面保存在隔离副本内。执行以下命令生成新的文件。

~~~powershell
python Tests/Rendering/Tools/ReprojectUnitySky.py <副本>/LuoEnvironmentOutput-Test_A Out/UnityProcedural.hdr --report Out/UnityProcedural.json
python Tests/Rendering/Tools/FitUnityAmbient.py Out/UnityProcedural.json Out/UnityAmbientProbe.json
python Tests/Rendering/Tools/test_unity_environment.py
~~~

输出文件必须不存在。重投影使用 Unity 相机记录的世界方向基，文件行从底向上。环境光拟合使用单位世界法线，系数顺序为 x、y、z、1、xy、yz、zz、zx、xx-yy。每项为线性 RGB。原生着色器对求和结果执行非负裁剪。

## 原生接线

RenderOptions.AmbientProbe 接收九个 Vector3。提供探针时，它替代常量环境光与图像漫反射。SetImageBasedLighting 仍提供镜面环境光。逐视图未提供探针时会恢复默认行为。烘焙光照图优先于探针的漫反射。

## 固定机位结果

参考图见 Captures/Unity-2026-12-20。采集使用 Unity 6000.6.8f1、High Fidelity、URP、线性色彩空间、RTX 4070 Ti SUPER。相机启用后处理、FXAA 和抖动，MSAA 为 1。方向光禁用阴影。工具采用已保存场景和相机预制体设置，并覆盖固定姿态与投影。游戏运行时脚本的动态修改尚未采样。

原始独立版误差见 Captures/Comparison-2026-12-20。带天空、探针、镜面环境光和显式材质 sRGB 解码的试验见 Captures/UnityProfile-2026-12-20 与 Captures/UnityProfileComparison-2026-12-20。该试验在截图工具内转换源材质 RGB，保留原关卡文件。请确保正式游戏数据只转换一次。

| 场景 | 出生视角 sRGB MAE | 细节视角 sRGB MAE |
| --- | ---: | ---: |
| Test_A | 0.008651 | 0.009947 |
| Test_B | 0.007970 | 0.008111 |
| Test_C | 0.007970 | 0.008111 |

表中使用关闭对象投影的独立版视图。误差范围为 0 至 1。剩余差异包括天空重投影、URP 与独立版的直接光和镜面近似、栅格边缘及后处理。单次编辑模式采图无法证明运行时相机、动态 Volume 或游戏逻辑一致。

材质诊断中，原始 RGB 直接按线性值使用时六个视角的 sRGB MAE 为 0.114309 至 0.164779。只解码材质 RGB、保留光色原值，比同时解码光色更接近。正式导出应核对颜色字段语义，避免重复解码。发光、HDR 和纹理的色彩处理需分别验证。
## 正式导出复测

游戏工作流已将材质 RGB 转换移至导出器。使用新关卡哈希、天空和探针进行固定机位复测时省略 --srgb-materials。Unity 内置网格采样和同参考图对照见 [Primitives](UnityReference/Primitives.md)。宿主逐视图探针映射及运行时画面仍需跨模块验收。
