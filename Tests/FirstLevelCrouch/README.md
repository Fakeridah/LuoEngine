# 第一关蹲起探针

探针加载发布包中的第一关，检查蹲伏、视点恢复和允许站起的首个 tick。另用 Jolt 构造低顶场景，分别在正向和反向重力下检查阻挡、离开低顶与恢复站立碰撞体。

使用 Windows x64、.NET 8 和 Python 3。向运行脚本传入发布结果、对应发布目录和一个尚不存在的输出目录。

```powershell
python -B Tests/FirstLevelCrouch/Run.py Out/PreviewR62Publish-20261221-01/result.json Out/release/LuoEngine-preview-20261221-r62 Out/FirstLevelCrouchSealedR62-20261221-01
```

脚本校验发布清单、源码快照与包文件，使用模拟输入运行探针并记录命令、退出码和源码哈希。物理键鼠与 Unity 逐步轨迹需要独立验证。
