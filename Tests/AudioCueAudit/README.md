# 音频字幕接线静态核对

运行以下命令会读取原版四个目标场景及独立游戏 C# 源码，并写入指定报告。

```powershell
python -B Tests/AudioCueAudit/TestVerify.py
python -B Tests/AudioCueAudit/Verify.py --unity-root D:/Unity/LUO --game-root Games/LUO --output Out/AudioCueWiringAudit-20261221-01/report.json
```

报告统计场景直接序列化的 `PlayCueAction` 组件和游戏侧 `PlaySubtitledCue` 的词法引用。嵌套预制件、反射、动态加载与运行时调度需要另行验证。报告包含来源哈希，不代表完整音频验收。
