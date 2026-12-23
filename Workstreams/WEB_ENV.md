# Web 构建环境核对（T-W0）

探测时间：2026-12-23（只读命令，未安装任何组件）。

## 已安装

| 工具 | 探测结果 |
| --- | --- |
| .NET SDK | **9.0.305**（`C:\Program Files\dotnet\sdk`）；`dotnet --list-sdks` **无** 8.x |
| dotnet workload | **无**已安装工作负载（含 `wasm-tools`） |
| Node.js | **v24.18.0**（`node -v`） |
| Python | **3.10.6**（脚本/发布辅助，非 WASM 必需） |
| Emscripten (`emcc`) | **未安装**（PATH 无；`%USERPROFILE%\emsdk`、`C:\emsdk` 未发现） |

桌面工程目标多为 **net8.0**；当前仅 SDK 9 时，日常 `dotnet build` 仍可用（SDK 9 可编 net8.0），但 **browser-wasm / wasm-tools** 与 **net8.0** 的组合见下文风险。

## 缺失项（W2 / W3 前需补齐）

1. **.NET 8 SDK**（推荐与 wasm 目标 net8.0 对齐）或接受仅 `Luo.WebHost` 用 net9.0 的折中（见 § 决策）。
2. **`wasm-tools` 工作负载**（`Luo.WebHost` 的 `browser-wasm` 发布）。
3. **Emscripten (emsdk)**（`Engine/Native/wasm` Jolt 物理 WASM，W3）。

## 推荐安装命令（用户本机执行；agent 不自动下载）

### A. .NET 8 SDK（Windows x64）

从 [.NET 8 下载页](https://dotnet.microsoft.com/download/dotnet/8.0) 安装 **SDK 8.0.x**（非仅 Runtime）。安装后验证：

```powershell
dotnet --list-sdks
```

应同时看到 `8.0.xxx` 与现有的 `9.0.305` 可并存。

### B. wasm-tools 工作负载

在已安装 **与将要编 browser-wasm 的目标框架匹配的 SDK** 上安装：

**若 `Luo.WebHost` 保持 `net8.0`（推荐与仓库一致）：**

```powershell
dotnet workload install wasm-tools --sdk-version 8.0.4xx
```

将 `8.0.4xx` 换成 `dotnet --list-sdks` 里实际的 8.0 补丁号。若只用 SDK 9 安装：

```powershell
dotnet workload install wasm-tools
```

可能对 `net8.0` 的 browser-wasm 输出工具链版本不匹配，见下节。

验证：

```powershell
dotnet workload list
```

应出现 `wasm-tools`。

### C. Emscripten (emsdk) — W3 物理 WASM

```powershell
git clone https://github.com/emscripten-core/emsdk.git %USERPROFILE%\emsdk
cd %USERPROFILE%\emsdk
.\emsdk install latest
.\emsdk activate latest
.\emsdk_env.ps1
emcc -v
```

将 `emsdk_env.ps1` 或 `emsdk activate` 后的 PATH 写入日常 shell 配置（PowerShell profile / 系统环境变量），否则新开终端找不到 `emcc`。

## SDK 9 vs net8.0 browser-wasm（MASTER_PLAN §11）

| 情况 | 说明 |
| --- | --- |
| 风险 | 仅 **SDK 9 + wasm-tools** 时，对 **`TargetFramework=net8.0`** 的 browser-wasm 项目可能遇到 workload/运行时包版本与目标框架不一致。 |
| 方案 1（推荐） | 安装 **.NET 8 SDK**，在 8.x 上装 `wasm-tools`，`Luo.WebHost` 保持 **net8.0**。 |
| 方案 2 | 核心库仍为 **net8.0**，仅 **`Luo.WebHost` → net9.0**，用 SDK 9 的 wasm-tools；需在 W2 审查清单中确认引用链无 net8.0 browser-wasm 冲突。 |
| W2 阻塞 | 在 **wasm-tools 未装** 且 **未选定方案 1/2** 前，`dotnet publish` browser-wasm 预期失败；可先完成 W1 接口拆分，W2 实现与 WEB_ENV 决策并行。 |

## W3 额外阻塞

无 **emsdk / emcc** 时无法编译 `Engine/Native/wasm`；与 wasm-tools 独立，可 W2 与 W3 并行准备工具链。

## 探测命令存档

```powershell
dotnet --list-sdks
dotnet workload list
dotnet --version
node -v
python --version
where emcc
```