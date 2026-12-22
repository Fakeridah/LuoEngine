# 固定机位截图

可选工具通过托管 Renderer 绘制导出的 Test_A、Test_B、Test_C。测试专用 DLL 编译生产渲染器并提供离屏回读。工具创建隐藏窗口，无需启动 Unity。

在具备 MSVC x64、CMake、Ninja、.NET 8 和 Python 的开发者命令行中运行

~~~powershell
cmake -S Tests/Rendering -B Out/RenderingCapture -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/RenderingCapture --target LuoCaptureNative
dotnet run --project Tests/Rendering/Capture/Luo.Rendering.Capture.csproj -c Release -- Engine/Shaders Out/RenderingCapture/LuoCaptureNative.dll Games/LUO/Levels Out/SceneCaptures Engine/Assets/Skies/DefaultProcedural.hdr
python Tests/Rendering/Capture/VerifyCaptures.py Out/SceneCaptures Games/LUO/Levels --shaders Engine/Shaders --sky Engine/Assets/Skies/DefaultProcedural.hdr --native Engine/Native/src/renderer.cpp
~~~

省略最后的 HDR 参数可使用关卡清屏颜色。每关包含出生视角和斜向细节视角。出生相机采用出生旋转、局部向上 64 HU、垂直视场角 73.73979 度和 960 × 540 像素。capture.json 记录两个相机、光照输入、GPU 名称以及关卡、着色器、天空和原生渲染器源文件的哈希。验证命令会检查 PNG 完整性与这些输入哈希。

普通图使用当前渲染默认阴影。no-shadows 图通过 NonShadowCasters 标记全部关卡对象，模拟原场景方向光的无投影设置。三个原场景的方向光均序列化为 m_Shadows.m_Type = 0。该覆盖由截图工具手动施加，便于检查导出和宿主尚未接线的差异。

历史截图使用静态近似天空。Unity 同机位参考图和像素比较见 [UnityEnvironment](../UnityEnvironment.md)。回读接口只存在于测试 DLL。


## 单张贴图截图

截图工具也可从本地图片生成设计区域适配预览。以下命令以 1672 × 941 的设计区域输出 720 × 540 图片。

~~~powershell
dotnet run --project Tests/Rendering/Capture/Luo.Rendering.Capture.csproj -c Release -- --sprite Engine/Shaders Out/RenderingCapture/LuoCaptureNative.dll Assets/UI/menu.png Out/menu-preview.png 1672 941 720 540
~~~

最后四项依次为设计宽高和目标宽高。目标宽高上限各为 4096。输入图片可以位于独立项目的任意本地路径。

使用 --sprite-bleed 可在设计区域外延展边缘并渐变。VerifySprites.py 使用合成白图检查不同目标比例的渐变。先构建截图工具与 LuoCaptureNative，再运行

~~~powershell
python Tests/Rendering/Capture/VerifySprites.py --app <截图工具 DLL> --native Out/RenderingCapture/LuoCaptureNative.dll --shaders Engine/Shaders
~~~

## 图像对比

[固定机位图像对比](COMPARE.md)说明参考图格式、来源核对、误差指标和差异图。实际参考图保存在 Captures/Unity-2026-12-20。

## 正式导出与网格对照

[内置网格对照](../UnityReference/Primitives.md)记录正式导出数据和 Unity 圆柱网格对照。当前导出已将材质 RGB 转为线性值。生成新截图时省略 --srgb-materials。截图工具仍需显式传入天空和探针。

~~~powershell
dotnet run --project Tests/Rendering/Capture/Luo.Rendering.Capture.csproj -c Release -- Engine/Shaders <capture-native.dll> Games/LUO/Levels <新输出目录> Engine/Assets/Skies/UnityProcedural.hdr Engine/Assets/Skies/UnityAmbientProbe.json
python -B Tests/Rendering/Capture/VerifyCaptures.py Tests/Rendering/Captures/UnityGeometry-2026-12-20 Games/LUO/Levels --shaders Engine/Shaders --sky Engine/Assets/Skies/UnityProcedural.hdr --probe Engine/Assets/Skies/UnityAmbientProbe.json --geometry Engine/Managed/Luo.Rendering --material-conversion none --native Engine/Native/src/renderer.cpp
~~~

历史诊断图保留当时的关卡哈希。关卡导出改变后，使用当前关卡运行历史图校验会报告来源变化。

## FXAA 和方向光诊断

截图工具接受 --fxaa 和 --srgb-light。后者只适用于光色仍为 sRGB 的历史输入。正式光色已线性化时省略。VerifyCaptures.py 可用 --fxaa on 或 off 和 --light-conversion 校验记录。复现及限制见 [FXAA](../Fxaa.md)。

## 输出抖动

截图工具可用 --dither 启用最终输出抖动，VerifyCaptures.py 可用 --dither on 或 off 校验。与 --fxaa 可组合使用。详见 [抖动](../Dithering.md)。
