# 屏幕元素裁剪

ScreenSprite 和 ScreenText 支持可选 ClipRect。矩形采用左上原点的归一化坐标，与元素 Rect 使用同一坐标系。指定 DesignSize 时，元素和裁剪框都按居中设计画布适配视口。宽高必须为正，坐标须有限。裁剪框可以超出画布或视口。

原生 LuoRendererDrawScreenSpriteClipped 接收目标归一化裁剪框和四角透明度。普通贴图和文字使用四角均为 1 的透明度。GPU 按像素中心应用左闭右开的裁剪范围，保留原始 UV 和三角形渐变插值。裁剪发生在场景后处理之后。文字先按原矩形排版，再裁剪绘制结果。

## 验证

2026-12-20 在 RTX 4070 Ti SUPER 上运行 800 × 600、960 × 540、900 × 900 三种视口。渐变、扩边和文字共九组裁剪结果逐像素对比未裁剪图，保留区域一致，裁剪外区域为黑色。原生 GPU 回归 1/1，托管回归通过。另测了空框、非有限坐标、屏幕外裁剪和裁剪后恢复绘制。来源哈希见 Evidence-2026-12-20.json。

在 Windows x64 MSVC 开发者命令行运行以下命令。使用新的输出目录。

~~~powershell
$native = 'Out/ScreenClip/native'
$bin = 'Out/ScreenClip/bin'
$artifacts = 'Out/ScreenClip/artifacts'
cmake -S Tests/Rendering -B $native -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build $native --target LuoRenderingTests LuoCaptureNative
ctest --test-dir $native --output-on-failure
dotnet build Tests/Rendering/ScreenClip/Luo.Rendering.ScreenClip.csproj -c Release --artifacts-path $artifacts -o $bin
dotnet "$bin/Luo.Rendering.ScreenClip.dll" Engine/Shaders "$native/LuoCaptureNative.dll"
~~~

此测试使用隐藏窗口和离屏回读。滚轮、搜索输入、焦点与真实窗口操作由宿主和游戏工作流验收。裁剪不会减少文字纹理的排版尺寸或缓存占用。

字体度量与路径修复后的复测见 Evidence-2026-12-20-r15.json。原生 GPU、托管及九组裁剪对照均通过。较早的 Evidence-2026-12-20.json 保存裁剪初次验证时的哈希。
