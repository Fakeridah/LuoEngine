# 正交投影回读

`RenderOptions.OrthographicSize` 为垂直可见范围的一半，单位为世界单位。空值使用透视投影。视图比例与普通投影共用目标尺寸或 MatchMainViewportAspect。叠加对象可用各自的正交尺寸。

检查通过测试版原生库读取 GPU 画面，验证不同深度的等尺寸物体、近远裁剪、目标比例、旋转相机、平行视线着色、环境遮蔽和非法尺寸。画面平移测试允许少量浮点及边缘差异。

按 [渲染测试](../README.md) 构建 LuoCaptureNative 后，在 Windows x64 的 Visual Studio 开发者命令提示符中运行。

~~~powershell
dotnet build .\Tests\Rendering\Orthographic\Luo.Rendering.Orthographic.csproj -c Release --artifacts-path "$env:TEMP\LuoOrtho\artifacts" -o "$env:TEMP\LuoOrtho\bin"
$captureDll = (Resolve-Path .\Out\RenderingTests\LuoCaptureNative.dll).Path
& "$env:TEMP\LuoOrtho\bin\Luo.Rendering.Orthographic.exe" .\Engine\Shaders $captureDll
~~~

Test1 的保存相机为正交模式。共享相机契约和宿主映射仍需集成确认。该测试使用合成场景，不代表 Test1 已可启动。

[回读记录](Evidence-2026-12-20-r01.json)含源码哈希和两个临时着色器错误注入结果。离轴遮蔽测试比较中心画面的一部分，实际平均字节差为 0.000171，错误透视比较为 0.025004。
