# 屏幕文字

Luo.Rendering 的 ScreenText 在场景后处理及屏幕贴图之后绘制。RenderOptions.ScreenTexts 按列表顺序提交。TTF、OTF 和系统字体使用 Windows GDI+ 栅格化。FontFile 以 .luofont 结尾时使用可选的静态 SDF 字形路径。两条路径均生成白色直通 alpha 纹理，再用线性 RGBA 颜色着色。

Rect 使用左上角归一化坐标。FontSize 使用目标像素，设置 DesignSize 时使用设计区域像素并随等比适配缩放。Horizontal 与 Vertical 支持 Near、Center 和 Far。默认使用系统 Segoe UI，FontFile 可指定项目内的 TTF 或 OTF，路径相对于传给 RenderView 的内容根目录。Bold 应与字体文件的样式一致。

文字纹理按内容、尺寸、字体、对齐和基线偏移缓存。每个渲染器保留最多 128 项且总计不超过 64 MiB。单项纹理尺寸和像素数有上限。文字变化或视口尺寸变化会重新栅格化。字体与 GPU 资源随渲染器释放。

原菜单的 LuoApprovedMenuView.prefab 将 homeBoldFont 引到 LuoApprovedSansBold.asset，将 regularFont 引到 Resources/Menu/LuoApprovedSans.asset。两者的源字体分别为 Approved/NotoSansCJKsc-Bold.otf 和 NotoSansCJKsc-Regular.otf。原目录包含 NotoSansCJK-LICENSE.txt。源字体与授权文件的迁移由游戏工作流负责。

源项目使用 TMP。GDI+ 的字距、基线、换行和边缘可能有差异。批准菜单字体的 GDI+ 居中对照支持显式使用 0.056 em。静态 SDF 路径的范围、零基线偏移和验证见 [SDF 字体](SdfFonts.md)。ScreenText.BaselineOffsetEm 使用字号为单位，正值向下，默认 0。复杂 TMP 样式与富文本未实现。样本与历史限制见 [Unity 文字对照](UnityReference/Text.md)。

## 验证

先构建截图工具与 LuoCaptureNative，再运行

~~~powershell
python Tests/Rendering/Capture/VerifyText.py --app <截图工具 DLL> --native <LuoCaptureNative.dll> --shaders Engine/Shaders
~~~

可用 --font、--sample 和 --bold 检查项目字体。截图工具也支持 --text 模式。测试覆盖文字居中、抗锯齿、空文本、缺失字体和两种目标尺寸。托管测试覆盖非法参数及纹理缓存上限。
