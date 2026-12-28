# LuoEngine

LuoEngine 是一个自研的游戏引擎 + 玩法工程，当前主要目标是让 LUO（KZ 跑酷）游戏完全脱离 Unity 运行：
桌面端用 .NET 8 + WinForms 启动器 + 自研 C++/D3D11 渲染与物理原生库，后续再提供 Three.js 网页版。

## 马上玩（Windows x64）

- 下载最新精简包：https://github.com/Fakeridah/LuoEngine/releases/tag/d33-preview-20261223
  附件 `LuoEngine-D33-Preview-20261223-01-win-x64.zip`（约 18 MB，解压后 23 MB）。
- 或直接运行本机已有预览包：`Out\D33-Preview-20261223-01\LuoPlayer.exe`。
- 环境要求：Windows 10/11 x64、Direct3D 11、**.NET 8 Desktop Runtime (x64)**（framework-dependent 发布，不自带运行时）。
- 双击 `LuoPlayer.exe` 会自动打开 LUO 工程；主菜单选“第一关”，或选“传送门实验场”体验固定门对。
- 基本操作：WASD/方向键移动、鼠标视角、Space 跳、Ctrl 或 C 蹲、Shift 加速、Esc 暂停/返回、Tab 切换焦点。

## 从源码构建

完整打包步骤（含 `Luo.Game.dll`、字体裁剪、清单）见 `MASTER_PLAN.md` §5“桌面预览打包”，摘要：

```powershell
# 1) 原生库（改过 C++ 时才需要；本机 VS2022 CMake）
& "D:\WeGameApps\VisualStudio\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe" -S . -B Out/native -G "Visual Studio 17 2022" -A x64
& "D:\WeGameApps\VisualStudio\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe" --build Out/native --config Release --target LuoNative

# 2) 托管播放器 + 游戏程序集
dotnet publish Apps\Player\LuoPlayer.csproj -c Release -r win-x64 --self-contained false -p:DebugType=none -o <新目录>
dotnet build Games\LUO\LUO.Game.csproj -c Release
```

然后把 `Out/native/Release/LuoNative.dll`、`Games/LUO/bin/Release/net8.0/LUO.Game.dll`、
`Engine/Shaders`、`Games/LUO/{LUO.luoproject,PortalLab.luoproject,Levels,Audio,Content}` 放进输出目录即可运行。
`Out/` 是构建产物目录（已被 `.gitignore` 忽略），仓库只跟踪源码与素材。

## 文档（按用途读）

| 文档 | 用途 |
| --- | --- |
| `MASTER_PLAN.md` | 唯一总方案：当前范围、架构边界、多窗口 lane 分工、里程碑任务、需求池 |
| `AGENTS.md` | 给协作 agent 的硬规则（短，≤100 行） |
| `Workstreams/TASKS.md` | 任务板（按 lane 分节，开工先认领本条） |
| `Workstreams/FIXES.md` | 实机缺陷修复记录（根因、修复步骤、验证口径，按日期倒序） |
| `Workstreams/PORTAL_CONTRACT_INDEX.md` | 传送门契约索引（Unity 文件:行号 → 桌面文件:行号、一致状态与 MCP 读序） |
| `Workstreams/PARTICLE_SYSTEM_PLAN.md` | 通用 GPU 粒子系统方案（R1–R6 铁律、T-P0..T-P4） |
| `Workstreams/EDITOR_PLAN.md` | 引擎编辑器界面方案（E0–E4、零新增依赖、复用现有宿主与渲染桥） |
| `Games/LUO/README.md` | 游戏关卡、操作、模块入口、导出脚本与已知差异 |
| `ThirdParty/README.md` | 第三方源码（Jolt Physics 5.7.0）来源与使用方式 |
| `Engine/Assets/Skies/README.md` | 天空/环境资源的来源说明 |

历史旧文档已从仓库删除；未在当前方案中重述的旧需求状态见 `MASTER_PLAN.md` §1.1。
