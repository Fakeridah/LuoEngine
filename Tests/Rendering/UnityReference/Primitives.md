# Unity 内置网格对照

## 来源

Test_A、Test_B、Test_C 的可见网格共有 29 个立方体和 1 个圆柱。圆柱是 Test_A 的 Checkpoint Marker。原先独立版圆柱使用 32 段。Unity 6000.6.8f1 的内置圆柱使用 88 个顶点和 80 个三角形，对应 20 段。内置立方体有 24 个顶点和 12 个三角形。

LuoPrimitiveCapture.Run 在标记的 Unity 隔离副本中读取内置网格的位置、法线、UV 和三角形。原始采样保存在 UnityBuiltInPrimitives.json。GenerateUnityPrimitives.py 生成 Engine/Managed/Luo.Rendering/UnityPrimitiveGeometry.cs。生成器校验索引、法线、绕序和拓扑。为适配纹理寻址，UV 的 V 分量按 1 减原值转换。MeshGeometry 使用采样生成的立方体和圆柱。球体仍使用原程序生成方式，平面采样见下文。

## 固定机位验证

正式导出器已转换材质 RGB。新对照使用正式关卡和天空、探针，不传 --srgb-materials。Unity 参考图使用相同相机并重新核对场景和关卡哈希。参考图位于 [UnityGeometryReference](../Captures/UnityGeometryReference-2026-12-20)。

在相同输入和参考图下，原程序圆柱的 Test_A 出生视角 sRGB MAE 为 0.008651，细节视角为 0.009947。使用 Unity 网格后分别为 0.008580 和 0.009791。Test_B 和 Test_C 的四个视角分别为 0.007970、0.008111、0.007970、0.008111，按六位小数显示未变化。

基线截图、原网格源快照和哈希见 [UnityGeometryBaseline](../Captures/UnityGeometryBaseline-2026-12-20)。基线和新网格报告分别位于 [基线对照](../Captures/UnityGeometryBaselineComparison-2026-12-20)与[新对照](../Captures/UnityGeometryComparison-2026-12-20)。新截图及来源哈希位于 [UnityGeometry](../Captures/UnityGeometry-2026-12-20)。

截图工具仍显式启用天空和探针。游戏场景的宿主映射与运行时画面需单独验证。编辑模式不会执行运行时相机和 Volume 覆盖。

## 复现

在独立版根目录运行

~~~powershell
python -B Tests/Rendering/UnityReference/GenerateUnityPrimitives.py --input Tests/Rendering/UnityReference/UnityBuiltInPrimitives.json --output Engine/Managed/Luo.Rendering/UnityPrimitiveGeometry.cs --verify
python -B Tests/Rendering/UnityReference/test_unity_primitives.py
python -B Tests/Rendering/Capture/VerifyCaptures.py Tests/Rendering/Captures/UnityGeometry-2026-12-20 Games/LUO/Levels --shaders Engine/Shaders --sky Engine/Assets/Skies/UnityProcedural.hdr --probe Engine/Assets/Skies/UnityAmbientProbe.json --geometry Engine/Managed/Luo.Rendering --material-conversion none --native Engine/Native/src/renderer.cpp
~~~

重新采样时按 UnityReference/README.md 建立新副本，运行 LuoPrimitiveCapture.Run。输出为副本根目录的 LuoPrimitiveOutput.json。生成器写入新的文件路径，保留现有源码以便核对。

## Test1 平面

Unity 6000.6.8f1 的平面采样保存在 UnityBuiltInPlane.json，共 121 个顶点、600 个索引。GenerateUnityPlane.py 校验法线、绕序、索引和 UV 方向并生成 UnityPlaneGeometry.cs。Unity 的 U 为 (5 − x) / 10，V 为 (5 − z) / 10。渲染纹理坐标的 V 使用 1 减原值。

旧平面 U 相反，已改用原始采样。三关导出的关卡未找到 plane 基元，Test1 使用三个平面。动态对象仍需运行时核对。见 [Test1 证据](../Captures/Test1Integrated-2026-12-20-r01/README.md)。

~~~powershell
python -B Tests/Rendering/UnityReference/GenerateUnityPlane.py --input Tests/Rendering/UnityReference/UnityBuiltInPlane.json --output Engine/Managed/Luo.Rendering/UnityPlaneGeometry.cs --verify
python -B Tests/Rendering/UnityReference/test_unity_plane.py
~~~

重新采样时在新的标记副本中运行 LuoPlaneCapture.Run。平面采样可使用 -nographics，Test1 的文字、天空和光照采样须启用图形设备。LuoTest1TextCapture.Run、LuoTest1EnvironmentCapture.Run 和 LuoTest1LightingCapture.Run 仅在隔离的编辑模式批处理中运行。
