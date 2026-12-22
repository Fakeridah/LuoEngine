# 落地音进程流测试

测试以盒体物理运行 LUO 游戏模块，通过实际跳跃和落地触发音频。Windows 回环探针只采集当前测试进程，记录跳跃前的静音与落地后的音频峰值和均方根。测试不修改系统音量，无法确认听感。

使用 Run.ps1 传入 LuoNative.dll、LuoAudioLoopbackProbe.dll 和一个尚不存在的输出目录。探针源码位于 Tests/AudioDeviceHost/Native。使用现有发布库时，结果只覆盖该库的音频路径。构建和运行日志以及库哈希保存在输出目录。
