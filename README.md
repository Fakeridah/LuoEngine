# LuoEngine

LuoEngine 是一个自研的游戏引擎 + 玩法工程，当前主要目标是让 LUO（KZ 跑酷）游戏完全脱离 Unity 运行：
桌面端为 **NativeAOT** 原生 `LuoPlayer.exe` + 自研 C++/D3D11 渲染与物理原生库（**玩家机不需要安装 .NET**），后续再提供 Three.js 网页版。

## 马上玩（Windows x64）

- 下载当前可玩包：https://github.com/Fakeridah/LuoEngine/releases/tag/luo-preview-20261224
  附件 `LuoEngine-LUO-Preview-20261224-win-x64.zip`（约 21 MB 压缩）。
- 或本机预览目录：仓库根目录 `EXE\LuoPlayer.exe`（`dotnet publish` 输出）。
- 环境要求：Windows 10/11 x64、Direct3D 11（系统自带 D3D11，**无需 .NET Runtime**）。
- 双击 `LuoPlayer.exe` 会自动打开 LUO 工程；主菜单选“第一关”，或选“传送门实验场”体验固定门对。
- 基本操作：WASD/方向键移动、鼠标视角、Space 跳、Ctrl 或 C 蹲、Shift 加速、Esc 暂停/返回、Tab 切换焦点。

## 从源码构建

开发机需要 **.NET SDK**（仓库工程目标 `net8.0`，SDK 9 也可编）。打包步骤见 `MASTER_PLAN.md` §5；当前桌面播放器为 NativeAOT，摘要：

```powershell
# 1) 原生库（改过 C++ 时才需要；本机 VS2022 CMake）
cmake -S . -B build-native -G "Visual Studio 17 2022" -A x64
cmake --build build-native --config Release --target LuoNative

# 2) NativeAOT 播放器（游戏逻辑已静态编进 exe，不再需要旁挂 LUO.Game.dll）
dotnet publish Apps\Player\LuoPlayer.csproj -c Release -r win-x64 --self-contained -o EXE
```

把 `build-native/Release/LuoNative.dll`、`Engine/Shaders` 复制到 `EXE\`，并带上 `Games/LUO/{LUO.luoproject,PortalLab.luoproject,Levels,Audio,Content}`（`dotnet publish` 脚本或手工复制）即可运行。
`Out/` 是构建产物目录（已被 `.gitignore` 忽略），仓库只跟踪源码与素材。

## 文档（按用途读）

| 文档 | 用途 |
| --- | --- |
| `MASTER_PLAN.md` | 唯一总方案：当前范围、架构边界、多窗口 lane 分工、里程碑任务、需求池 |
| `AGENTS.md` | 给协作 agent 的硬规则（短，≤100 行） |
| `Workstreams/TASKS.md` | 任务板（按 lane 分节，开工先认领本条） |
| `Games/LUO/README.md` | 游戏关卡、操作、模块入口、导出脚本与已知差异 |
| `ThirdParty/README.md` | 第三方源码（Jolt Physics 5.7.0）来源与使用方式 |
| `Engine/Assets/Skies/README.md` | 天空/环境资源的来源说明 |

历史旧文档已从仓库删除；未在当前方案中重述的旧需求状态见 `MASTER_PLAN.md` §1.1。
