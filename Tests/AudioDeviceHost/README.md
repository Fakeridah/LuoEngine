# 音频输出流检查

此检查通过 LuoEngine 播放一段 0.75 秒的低音量测试音，并读取当前测试进程的 Windows 音频流。不会录制其他进程的声音。采样只用于计算峰值和均方根，不写入录音文件。

```powershell
.\Tests\AudioDeviceHost\Run.ps1 -Package .\Out\release\LuoEngine -OutputDirectory .\Out\AudioDeviceCheck-20261220-r01
```

需要 Windows 10 build 20348 或更新版本、Visual Studio C++ 工具和 Windows SDK。运行期间可能听到短促的低音量测试音。输出流通过检查后，扬声器或耳机的实际听感仍需人工确认。

Windows 进程回环接口说明见 [Microsoft Learn](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/)。

传入 -Clip 可检查指定音频。探针会将音频复制到隔离目录，以 0.4 音量播放，仅检测当前进程的音频流。音频长度不得超过 10 秒。系统音量保持不变。

~~~powershell
.\Tests\AudioDeviceHost\Run.ps1 -Package <package-directory> -OutputDirectory <new-directory> -Clip .\Games\LUO\Audio\landing.wav
~~~
