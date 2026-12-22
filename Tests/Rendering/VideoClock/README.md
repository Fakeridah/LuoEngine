# Test1 视频时钟与音轨

测试以真实 Test1 视频运行原生解码和托管视频纹理。顺序原生解码作为独立参考，17 个时间采样的 RGBA 哈希逐一一致。另用模拟的音频采样计数验证尾帧保持、循环、暂停与 100 次循环后的相位。未播放到音频设备。

[报告](Evidence-2026-12-20-r10.json)中视频为 1920×1080，视频时长 10.000000 秒，原生音频解码为 480256 帧、双声道、48000 Hz，时长 10.005333 秒。当前音视频各自循环时，每轮时长相差约 5.333 毫秒。此数值适用于当前解码结果与独立循环模型。设备延迟和实际播放相位尚未测量。

宿主当前限制每帧更新间隔为 0.1 秒，失焦或最小化时跳过游戏更新。Test1 游戏补丁用更新间隔推进视频，音频由独立语音播放。若一次实际耗时 0.5 秒且音频继续运行，视频时钟只推进 0.1 秒。实际设备行为和 Unity 的失焦行为仍需验证，见 [渲染请求](../../../Workstreams/Rendering-Requests.md)。

模拟方案使用音频采样位置对音轨帧数取模。视频以非循环方式播放，超过 10 秒时保持最后一帧，音轨到达循环边界时视频回到开头。该方案已通过像素参考，宿主仍需提供可靠的播放位置、暂停和恢复，并校准输出延迟。

## 复现

在 Windows x64 的 Visual Studio CMake 环境构建 LuoNative，使用尚不存在的输出目录。媒体路径指向 Test1 导出的 mp4。

~~~powershell
cmake -S . -B Out/VideoClockNative -G "Visual Studio 17 2022" -A x64
cmake --build Out/VideoClockNative --config Release --target LuoNative --parallel 8
dotnet build Tests/Rendering/VideoClock/Luo.Rendering.VideoClock.csproj -c Release --artifacts-path Out/VideoClockBuild -o Out/VideoClockBin
dotnet Out/VideoClockBin/Luo.Rendering.VideoClock.dll Engine/Shaders Out/VideoClockNative/Release/LuoNative.dll <Test1视频路径> Out/VideoClockReport.json
python -B Tests/Rendering/VideoClock/VerifyEvidence.py
~~~

[来源清单](SourceEvidence-2026-12-20-r10.json)固定本次代码与报告哈希。复核时可传入 `--media` 和 `--native` 检查对应输入。报告内更新耗时随设备与调度变化。大跨度跳时可能阻塞渲染线程，10 秒附近的跳转在此次机器上约需 1.8 至 2.4 秒。Test1 视频的 Media Foundation 寻址在所测位置均从 0 秒关键帧开始。

## 非阻塞取帧

VideoTexture.Update 保持同步精确取帧。UpdateAvailable 在渲染线程返回当前已解码纹理，后台丢弃目标时间之前的过期帧。调用方每次渲染传入当前绝对秒数。返回值表示纹理是否更新。首次 OpenVideo 仍会等待首帧和预取，初始化耗时需单独评估。

[最终报告](Evidence-2026-12-20-r10.json)中，首次 9.99 秒非阻塞调用约 2.25 毫秒，后台在约 3.65 秒内追到尾帧。测试期间没有持续轮询。同步切换、快速回跳与循环均匹配顺序解码的像素哈希。耗时随机器负载变化。

[隔离桥接证据](BridgeEvidence-2026-12-20-r01/manifest.json)记录九份补丁顺序与日志。新增共享属性默认为 false，Test1 游戏补丁显式启用。主视图和离屏同步回读、非阻塞画面、Test1 探针与宿主构建通过。静态和视频截图与此前同步版本的 PNG 逐字节相同。视频截图测试主动等待目标帧，运行时可暂时显示上一帧。

~~~powershell
python -B Tests/Rendering/VideoClock/VerifyEvidence.py
python -B Tests/Rendering/VideoClock/VerifyBridgeEvidence.py
~~~

隔离副本先应用 [合并清单](../../../Workstreams/Rendering-Merge-Checklist.md)中的九份补丁。准备原生采集库和视频夹具后，可运行 RunBridgeChecks.ps1。输出目录须为新路径。完整设备声画同步和可见窗口仍待验收。

## 三关与门洞严格复测

[严格验收证据](HostEvidence-2026-12-20-r01/manifest.json)使用九份补丁的隔离副本。三关六个固定机位与六个门洞视图通过严格检查。12 张 PNG 与 [此前宿主证据](../Captures/RenderHostProposed-2026-12-20-r01/README.md)逐字节一致。门洞实际图与校正图最大通道差为 0。

~~~powershell
python -B Tests/Rendering/VideoClock/VerifyHostEvidence.py
~~~

严格采图需要隔离副本包含 Engine/Shaders、Tests/Rendering/CaptureNative.cpp 和游戏资源。宿主与游戏程序集使用隔离源码，物理调用需要完整 LuoNative。传给采图程序的着色器目录须位于隔离根下，来源审计据此定位桥接与契约。真实窗口和设备声音仍待验收。

## 源语音采样时钟建议

[组合接线](../CombinedParity/Evidence-2026-12-20-r05/manifest.json)使用 XAudio2 源语音累计采样帧驱动 Test1。帧数对音轨长度取模，视频以非循环方式保持尾帧，直至音频循环。位置查询不可用时回退到未缩放时钟。

真实立体声音轨的静音设备测试记录了 480256 帧、48000 Hz，跨循环采样为 485760 帧。该测试验证源语音计数与经过时间的关系。可听输出延迟与窗口恢复仍待测量。采样状态语义见 [Microsoft XAudio2 文档](https://learn.microsoft.com/en-us/windows/win32/api/xaudio2/ns-xaudio2-xaudio2_voice_state)。
