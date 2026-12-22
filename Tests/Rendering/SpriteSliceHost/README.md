# 屏幕精灵切片

`SceneScreenSprite.Slice` 通过 `SceneSpriteSlice` 指定源 UV 边距和目标像素边距。顺序为左、上、右、下。目标边距在指定设计画布时以设计像素计量，否则以目标像素计量。尺寸不足时两侧边距按比例缩小。切片支持翻转 UV、四角透明度和裁剪，不能同时启用扩边渐隐。屏幕精灵可用 `Mipmapped` 显式启用三线性采样，默认保留第 0 层采样。

## 自述背景来源

原项目的 SpeakSelfUI 引用 Unity 内置 Background（文件 ID 10907）。[元数据](UnityBackground.json)记录原预制件哈希、精灵 UV、尺寸和画布设置。[导出图](../../../Games/LUO/Content/UI/UnityBackground.png)由 Unity 6000.6.8f1 的隔离批处理工程读取。原图 32 × 32，边距各 10 像素，精灵每单位 200 像素，画布每单位 100 像素。倍率为 1 时，目标边距各 5 个设计像素。

源 UV 采用左上原点。根据元数据中的 outerUv 和 innerUv 计算边距比例。原画布采用 Expand，参考分辨率 800 × 600。可参阅 [Unity CanvasScaler 的模式说明](https://docs.unity3d.com/ScriptReference/UI.CanvasScaler.ScreenMatchMode.html)。

内置精灵来自 Unity。独立引擎对该图的发行权限尚未确认，需按适用协议核对。参见 [Unity 服务条款](https://unity.com/legal/terms-of-service)第 12.4 节。此记录不构成授权结论。

## 复跑

在 Windows x64、.NET 8 和 Visual Studio 2022 C++ 工具环境中，使用新的输出目录。

~~~powershell
& Tests/Rendering/SpriteSliceHost/RunSpriteSlice.ps1 -OutputRoot Out/SpriteSlice-new
python -B Tests/Rendering/SpriteSliceHost/VerifySpriteSlice.py --check-current
~~~

运行脚本构建生产原生库、原生捕获库、Player 桥接和测试程序，随后用隐藏窗口读取 GPU 结果。测试覆盖 800 × 600、960 × 540 和 900 × 900 视口，检查九格采样、裁剪、真实背景的圆角与中心，以及透明切片接缝及 mip 采样裁剪。几何测试另含小尺寸、翻转 UV、透明度和无效参数。

需要复核内置精灵时，可指定 Unity 6000.6.8f1 的编辑器路径运行以下命令。脚本仅使用新的隔离工程，不进入 Play Mode。

~~~powershell
& Tests/Rendering/SpriteSliceHost/RunUnityProbe.ps1 -UnityExe 'D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe' -OutputRoot Out/SpriteUnity-new
~~~

[归档证据](Evidence-2026-12-20-r07/manifest.json)包含源码哈希、GPU 图像、日志和内置精灵探针结果。动态 Unity 画面逐像素对照仍待验证。
