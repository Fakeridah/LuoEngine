# 鼠标视角标定契约

AuditSource.py 核对保存的 Unity 输入轴、玩家倍率和三个项目配置。运行时测试使用模拟桌面像素，经项目换算后驱动 SourcePlayer，覆盖最小、默认、最大灵敏度和分步输入。

从仓库根目录运行 Python 时加 -B，传入 --unity-root 和 --engine-root。构建本目录的 .NET 项目，将 LuoNative.dll 放在输出目录，运行 DLL 时传入 Games/LUO 和独立夹具目录。输出放在 Out 的新目录。

换算使用实测口径：一个原始 WM_INPUT 计数等于一个 Unity 原始鼠标轴单位。Unity 6000.6.8f1 隔离探针实测（锁光标、默认 0.1 轴灵敏度）：1000 个计数 → GetAxisRaw 累计 50.0，即 0.05°/count；5×5 与 2×200 计数同为 0.05/count，无加速曲线。证据见 Out/G-MOUSE-UNIT-PROBE-20261222-01。
