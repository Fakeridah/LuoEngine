# 鼠标视角标定契约

AuditSource.py 核对保存的 Unity 输入轴、玩家倍率和三个项目配置。运行时测试使用模拟桌面像素，经项目换算后驱动 SourcePlayer，覆盖最小、默认、最大灵敏度和分步输入。

从仓库根目录运行 Python 时加 -B，传入 --unity-root 和 --engine-root。构建本目录的 .NET 项目，将 LuoNative.dll 放在输出目录，运行 DLL 时传入 Games/LUO 和独立夹具目录。输出放在 Out 的新目录。

换算假定一个桌面像素等于一个 Unity 原始鼠标轴增量。实际设备、系统加速和帧采样尚未测量，手感仍需实机验证。
