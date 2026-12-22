# LuoEngine

Windows x64 独立游戏引擎与 LUO 项目。游戏运行时不依赖 Unity。当前使用 C++ 原生模块、C# .NET 8、D3D11/HLSL 和 Jolt。Unity 编辑器对接留待后续阶段。

## 当前状态

- Jolt 原生物理桥接与 C# 封装支持碰撞体、射线、扫掠、重叠及动态刚体。
- .NET 宿主支持项目加载、场景生命周期、固定步更新、窗口输入、HUD、菜单与独立存档。
- XAudio2 播放和 Media Foundation 文件解码已接入。
- D3D11/HLSL Lit、方向光阴影、离屏视图、裁剪、贴花、后处理、MSAA、SSAO、局部光、天空贴图和 HDR 图像环境光已经实现，并接入公共接口与游戏渲染计划。当前游戏关卡是否需要这些扩展仍在功能清单中核对。
- `Games/LUO` 已含独立游戏模块、主菜单、第一关及 Test_A、Test_B、Test_C 导出场景。当前仍在对照原项目盘点并补齐功能。

本期总目标、范围、分工、验收门及自动关机条件见 [总体实施计划](PROJECT_PLAN.md)。三个对话的最新接口交接与测试记录见 [协调日志](Workstreams/COORDINATION.md)。

当前第一版签收状态见 [首版状态](Workstreams/FIRST_VERSION_STATUS.md)。独立预览可从 [r64 指南](Out/FirstVersionDemo-20261221-preview-r64/README.md) 启动。首版尚未签收，关机条件尚未满足。

## 构建与测试

需要 Windows x64、Visual Studio 2022 C++ 工具、Windows SDK、CMake 和 .NET 8 SDK。

在 PowerShell 中运行：

```powershell
.\Build.ps1 -RunTests
.\Build.ps1 -RunGpuTests -RequireGame -RequireRenderer
```

启动器位于 `Out/player/LuoPlayer.exe`。可打开项目选择界面，也可直接指定：

```powershell
.\Out\player\LuoPlayer.exe --project .\Games\LUO\LUO.luoproject
```

场景加载检查使用 `--verify`。隐藏窗口渲染调用检查使用 `--render-check`。这些自动检查不替代可见窗口操作、画面核对与行为对照。

## 独立发布

在安装了上述构建工具和 Python 3 的 PowerShell 中运行以下命令。默认输出目录必须尚未存在，也可以用 `-OutputDirectory` 指定新目录。

```powershell
.\Publish.ps1
.\Publish.ps1 -VerifyOnly -OutputDirectory .\Out\release\LuoEngine
```

发布包包含自带的 .NET 运行时、原生库、着色器和 LUO 项目数据。将整个目录复制到 Windows x64 电脑后，运行 `LuoPlayer.exe` 即可打开启动器。运行环境需要支持 Direct3D 11。音视频文件解码需要 Windows Media Foundation，组件不可用时相应功能会返回错误。存档和日志写入用户本地应用数据目录。

发布脚本验证文件哈希、三个项目的加载和主项目各关卡的隐藏渲染检查。证据保存在 `Out/PublishEvidence-*`。来源变化或检查失败时脚本不会覆盖已有发布目录，并保留临时文件供排查。可见窗口和实际音频设备仍需另行验收。

发布指南的本地链接、源码与包清单哈希可用以下命令核对。

```powershell
python -B Tools/audit_demo_guide.py Out/FirstVersionDemo-20261221-preview-r40/README.md
```

C# 项目模块调用自定义 C++ 库的示例见 [扩展模块说明](Guides/CPP_CS_EXTENSIONS.md)。

已有默认发布包时，可先生成新的同级目录，再验证并提升。旧包会保存在指定的归档目录。

```powershell
.\Publish.ps1 -OutputDirectory .\Out\release\LuoEngine-next
.\Tools\PromoteRelease.ps1 -Candidate .\Out\release\LuoEngine-next -ArchiveName LuoEngine-previous
```

可使用 [窗口检查](Tests/WindowHost/README.md)在独立 Windows 桌面验证启动器、项目路径提示、窗口缩放与退出流程。

可使用 [音频输出流检查](Tests/AudioDeviceHost/README.md)验证引擎音频进入 Windows 进程音频流。检查会播放短促的低音量测试音。

集成验收可运行 `Tools/RunReleaseAudit.ps1`，传入发布证据记录中的源码快照目录和一个新的 `Out` 子目录。脚本保留每项退出码、图像及来源核验结果。来源变化或图像检查失败时不会签收。

## 工作流文档

- [总体计划](PROJECT_PLAN.md) 定义三方统一目标和全局完成条件。
- [集成](Workstreams/00-Integration.md) 记录公共接口、宿主和平台状态。
- [渲染](Workstreams/01-Rendering.md) 与 [渲染后续](Workstreams/03-Rendering-Next.md) 记录实现及待办。
- [游戏](Workstreams/02-Gameplay.md) 记录 LUO 逻辑与内容迁移。
- [协调日志](Workstreams/COORDINATION.md) 用于三方跨对话交接。

原 Unity 工程 `D:\Unity\LUO` 保持只读，当前独立游戏文件位于 `Games/LUO`。第三方依赖和许可证见 `ThirdParty`。



