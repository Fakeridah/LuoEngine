# 视频纹理与相机背景

## 来源

原版 Test1 的视频为 `Assets/Ridah/RidahRendering/PostProcessing/Test/cp1.mp4`。场景配置为 CameraFarPlane、FitHorizontally、UnscaledGameTime、Direct 音频、自动播放和循环，相机透明度为 1。视频导入器设置水平翻转。Unity 的配置和参考画面见 [Test1 核查](../UnityReference/Test1.md)，源文件哈希见 [证据](../VideoSurfaceEvidence-2026-12-20-r01.json)。

原视频解码尺寸为 1920 × 1080，时长 10 秒。音频检查得到 480256 帧、双声道、48000 Hz，约 10.0053 秒。原视频及场景资源仍需由游戏工作流决定是否纳入独立版内容。

## 实现

`Engine/Native/src/renderer_video.inc` 使用 Windows Media Foundation 读取首个视频流，处理显示裁剪区域并将 RGB32 转成紧密排列的左上原点 RGBA8。原生读取器在创建它的线程上使用和销毁。D3D11 动态纹理可用于材质、屏幕贴图及相机背景。

`Renderer.OpenVideo` 返回 `VideoTexture`。解码线程预取最多三张待用帧，另保留当前帧与正在解码的缓冲。渲染线程调用 `Update` 传入从开始时计的绝对秒数，按时间戳选择帧并上传变化的纹理。循环或时间回退触发重定位。未预取的跳转可能等待解码。非循环播放结束后保留最后一帧。释放视频或渲染器会停止解码线程并释放纹理。

`CameraBackground` 在天空之后、几何之前、后处理之前绘制。矩形与 UV 使用左上原点。FitHorizontally 等比例适配目标宽度，超出部分居中裁剪，留白区域保持透明。未指定视频纹理时，非 Stretch 布局需提供 SourceSize。Test1 的导入翻转对应 UV (1, 0, -1, 1)。

视频解码器只提供画面。若纳入 Test1，宿主需通过现有音频系统加载并循环播放随项目发布的媒体音轨，按同一开始时钟管理停止和重启。当前音频与视频没有采样级同步，也未验证实际设备输出。暂停、场景切换和播放重启策略需要游戏及宿主共同确认。

## 验证

使用 [表面效果回读](../SurfaceEffects/README.md) 的原生构建步骤，再运行以下命令。夹具文件须为新路径。可选的第四个参数为原版视频路径。

~~~powershell
dotnet build Tests/Rendering/VideoTexture/Luo.Rendering.VideoTexture.csproj -c Release --artifacts-path Out/RenderingVideo/video-artifacts -o Out/RenderingVideo/video-bin
& Out/RenderingVideo/LuoVideoFixture.exe Out/RenderingVideo/fixture-new.mp4
$capture = (Resolve-Path Out/RenderingVideo/LuoCaptureNative.dll).Path
& Out/RenderingVideo/video-bin/Luo.Rendering.VideoTexture.exe Engine/Shaders $capture Out/RenderingVideo/fixture-new.mp4
~~~

96 × 64、10 fps 的八帧 H.264 夹具覆盖方向、透明度、裁剪、翻转、适配、循环、重复跳转、末帧保持、缺失文件和释放。原视频附加测试验证帧变化。此次 60 次按 60 Hz 节奏调用 Update 的中位数为 0.01 ms，95 百分位为 3.53 ms，最大为 4.26 ms。耗时受机器和调度影响。完整输出见 [证据](../VideoSurfaceEvidence-2026-12-20-r01.json)。

当前验证覆盖解码与画面合成。Test1 的实际场景启动、动态特性切换、视频音频同步与设备输出仍待验证。

## Test1 时钟核查

[视频时钟诊断](../VideoClock/README.md)比较真实媒体的顺序解码与跳转帧，并模拟音轨采样驱动的暂停和循环。大跨度跳时可能阻塞，实际音频设备同步仍待验证。

## 非阻塞播放

UpdateAvailable 提供可选的渐进取帧。后台丢弃过期队列帧，渲染线程可继续绘制上一帧。同步 Update 保持原有精确语义。真实 Test1 视频的时间戳、像素、快速回跳与后台追帧见 [视频时钟诊断](../VideoClock/README.md)。首次打开视频仍需等待首帧。
