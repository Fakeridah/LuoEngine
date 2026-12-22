# Unity 屏幕背景静态对照

隔离 Unity 工程在 6000.6.8f1 中使用内置 Background 和 uGUI 切片图像。相机将画面写入线性项目的 sRGB 渲染目标。测试覆盖自述背景的原始矩形和一个合成矩形，各在 800 × 600、960 × 540、900 × 900 下采集。原始矩形由预制件的中心锚点、位置和尺寸换算。画布按 Expand 比例缩放。

原生侧使用相同的纹理、UV、着色、边距和视口。对照包含关闭切片的原生画面，用于确认测试能检测错误。屏幕坐标与 Unity 网格信息保存在 JSON 中。Unity 输出的 mip0 图使用纹理偏置，供分析采样差异。

## 结果

[归档证据](Evidence-2026-12-20-r01/manifest.json)保留六组图像、差异图、指标、日志和源码哈希。开启三线性 mip 采样后，自述背景三种视口的最大 RGB 通道误差分别为 2、3、2。合成矩形最大误差为 1、4、3。六组关闭切片的对照均被检测。误差按 8 位 sRGB 通道计算。

当前判定阈值为全图 RGB 平均绝对误差不超过 0.03、最大通道误差不超过 16、误差超过 8 的像素不超过 32。图像没有做平移或缩放配准。该测试覆盖静态背景，动态文字与完整 Unity 场景仍需另行核验。

## 复跑

先按[切片测试说明](../SpriteSliceHost/README.md)构建原生捕获库，再使用新的 Out 子目录。

~~~powershell
& Tests/Rendering/UnityCanvasReference/RunUnityCanvasReference.ps1 -UnityExe 'D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe' -OutputRoot Out/CanvasUnity-new
& Tests/Rendering/UnityCanvasReference/RunComparison.ps1 -UnityResults Out/CanvasUnity-new/result -CaptureDll Out/SpriteSliceVerified-new/native/Release/LuoCaptureNative.dll -OutputRoot Out/CanvasComparison-new
python -B Tests/Rendering/UnityCanvasReference/VerifyUnityCanvasReference.py --check-current --recompute
~~~

原生对照使用带捕获导出的 `LuoCaptureNative.dll`。Unity 脚本使用独立批处理工程和隐藏窗口，不进入 Play Mode。内置图像的发行权限见[切片来源说明](../SpriteSliceHost/README.md)。
