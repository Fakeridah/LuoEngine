# 静态 SDF 屏幕文字

## 使用

ScreenText.FontFile 指向 .luofont 文件时，渲染器读取静态 Alpha8 图集、字形度量和字偶距，生成屏幕文字纹理。相同路径也用于 MeasureTextWidth 和 MeasureText。TTF、OTF 和系统字体保留原有路径。

[常规字重测试字体](Fixtures/LuoApprovedSans.luofont)来自原项目 LuoApprovedSans.asset，附有 [Noto 字体许可](Fixtures/NotoSansCJK-LICENSE.txt)。源资源 SHA-256 为 EAC6DA37BAB6E677BCFA87204656F2B520AD1260CD42790A410648AEED6195EF，导出文件为 F99A91AA07D7BABD398FDD504E6F2596EB317B1AFDBE04EDA2C76B8157DAD73D。当前游戏源码已为覆盖范围内的常规标签选择该字体，粗体和缺字保留原字体。r41 冻结早于这次接入。r42 已包含字体、许可和游戏映射，见 [发布核对](../../Out/RenderMenuFontR42Audit-20261221-01.json)。

原项目同一字体的 GDI+ 对齐修正为 0.056 em。此 SDF 测试字体的对照使用 BaselineOffsetEm = 0。Midline 使用可见字形的边界，Typographic 使用字体上升值和下降值。

## 范围

导出器读取原项目的静态 TMP Alpha8 图集和标准白色 SDF 材质。此样本有 10 张 1024 × 1024 图集、938 个字符和 4,052 条字偶记录。未收录字符依次尝试替换字符和问号，两者均缺失时报告错误。自由输入建议保留可覆盖所需字符的字体。

Bold 使用同一图集的 SDF 字重参数，尚未验证独立粗体字体的原版外观和字距。多行与简单换行已有冒烟测试，复杂文字塑形、完整 TMP 换行、富文本、描边和材质效果尚未实现。CPU 栅格化近似 TMP 的屏幕采样，测试结果仅覆盖下列样本。

## 验证

[完整记录](../../Out/SdfFontVerification-20261221-03/report.json)包含 18 个常规单行样本。通过公开渲染接口和 GPU 回读与 Unity 参考比较，平均字形掩码 IoU 为 0.999791，8 位灰度平均绝对误差为 0.009011。归档 GDI+ 样本平均 IoU 为 0.790337。测试同时检查字距测量、缩放、换行、替换字符、粗体、空文本和损坏字体。原有 GDI+ 文字冒烟测试通过。

在 Windows x64 上构建截图工具和回读库

~~~powershell
dotnet build Tests/Rendering/Capture/Luo.Rendering.Capture.csproj -c Release --artifacts-path Out/SdfFontBuild/managed
cmake -S Tests/Rendering -B Out/SdfFontBuild/native -G "Visual Studio 17 2022" -A x64
cmake --build Out/SdfFontBuild/native --config Release --target LuoCaptureNative
python -B Tests/Rendering/Tools/VerifySdfFont.py --app Out/SdfFontBuild/managed/bin/Luo.Rendering.Capture/release/Luo.Rendering.Capture.dll --native Out/SdfFontBuild/native/Release/LuoCaptureNative.dll --shaders Engine/Shaders --reference Tests/Rendering/Captures/UnityMidlineBaseline-2026-12-20-r02 --output Out/SdfFontCheck
~~~

输出目录必须不存在。可额外传入 --asset 原始 TMP 字体资源路径，核对重新导出结果。导出单个字体使用

~~~powershell
python -B Tests/Rendering/Tools/ExportTmpFont.py <原始字体.asset> <新文件.luofont>
~~~

导出器仅支持上述标准材质，目标文件必须不存在。原 Unity 项目保持只读。

## 游戏接入与发布核对

[游戏侧固定窗口对照](../../Out/MenuSdfIntegration-20261221-01/comparison.json)记录 1280 × 720 设置页的平均 sRGB 绝对差从 0.017824 降至 0.016845。章节参考输入不同，粗体及未覆盖文字仍使用原字体。

[当前字符表检查](../../Out/MenuFontCoverageCurrent-20261221-01.json)确认游戏的 938 个字符与字体清单一致。[r41 冻结检查](../../Out/MenuFontCoverageR41-20261221-01.json)显示该快照尚未选择 SDF。每次发布可用下列命令核对同一份源码快照与包内字体、许可

~~~powershell
python -B Tests/Rendering/Tools/VerifyMenuFontCoverage.py --root <源码快照目录> --source-manifest <源码清单.json> --package <发布目录> --output <新报告.json>
~~~

该检查验证静态字符表和文件哈希。实际文字布局与窗口效果需要单独回读。五项[检查器单测](../../Out/MenuFontCoverageTests-20261221-01.log)覆盖正确包、缺失字体、字符不匹配、旧快照和混用快照。
