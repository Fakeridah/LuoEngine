# LuoEngine 网页版方案（Three.js）

> 文档用途：在家里电脑实施。  
> 适用仓库：LuoEngine 根目录。路径一律相对仓库根。  
> 配套文档：程序化建模见 [`PROC_MESH_PLAN.md`](PROC_MESH_PLAN.md)。  
> 原则：一个引擎，两个独立播放器。网页版在浏览器里本地跑完整游戏，不是投屏，也不是用 JavaScript 重写一套引擎。

---

## 1. 目标

浏览器打开即可玩，关掉桌面 `LuoPlayer.exe` 后网页仍然能玩。

必须达到：

1. 同一份 `.luoproject`、关卡 JSON、资源和玩法逻辑。
2. 运动、碰撞、传送门、菜单逻辑继续用现有 C# / C++，编成 WASM 后在浏览器本地执行。
3. Three.js 只负责画面和网页输入，不实现第二套 `SourcePlayer`。
4. 程序化网格走同一 `Luo.ProcMesh`，不在 JS 里再写一套建模器。
5. 网页第一阶段不做编辑器。
6. 画面以能玩为准，不追 D3D11 逐像素一致。

不做：

- 不把游戏逻辑改写成 JavaScript。
- 不做像素流 / 投屏。
- 不在浏览器里加载 `LuoNative.dll`、WinForms、HWND、D3D11。
- 不把 Houdini 或 Unity 运行时带进网页。
- 第一阶段不要求网页里改关卡。

---

## 2. 已定架构

```text
Games/LUO 项目数据
        |
        v
LuoEngine 共用核
  GameSession / IGameModule
  SourcePlayer / SourceBrushWorld
  Luo.ProcMesh
  SceneRenderPlan / CameraState / InputState
        |
        +-- Windows 播放器
        |     Apps/Player  WinForms
        |     Luo.Rendering + D3D11/HLSL
        |     LuoNative.dll  Jolt / 音频 / 渲染
        |
        +-- 网页播放器
              Web/  canvas + 键鼠
              C# WASM   .NET
              C++ WASM  Jolt 等原生部分
              Three.js  执行 SceneRenderPlan
```

语言分工：

| 部分 | 桌面 | 网页 |
| --- | --- | --- |
| 玩法、运动、菜单逻辑 | C# | 同一 C#，编成 WASM |
| 程序化建模 | C# `Luo.ProcMesh` | 同一核，WASM |
| Jolt | C++ DLL | 同一 C++，编成 WASM |
| 静态 brush 碰撞 | C# | 同一 C# |
| 渲染 | D3D11/HLSL | Three.js |
| 窗口和输入 | WinForms | 浏览器 canvas |
| 音频 | Media Foundation / XAudio2 | Web Audio |
| 存档 | 本地应用数据目录 | `localStorage` 或 IndexedDB |

C# 和 C++ 都可以进 WASM。不能进浏览器的是 Windows 宿主和 D3D11，不是这两种语言。

---

## 3. 当前基线（实施前先核对）

以家里电脑上的实际代码为准。

| 项 | 当前做法 |
| --- | --- |
| 桌面宿主 | `Apps/Player/`，`net8.0-windows`，WinForms |
| 模拟会话 | `Engine/Managed/Luo.Runtime/GameSession.cs` |
| 游戏模块 | `Games/LUO/LuoGameModule.cs`，实现 `IGameModule` |
| 固定步 | 项目 `tickRate` 128，`SourcePlayer.TicksPerSecond = 128` |
| 输入 | `InputState`：Move、Look、Jump、Crouch、Pressed、Held |
| 相机 | `CameraState`：位置、旋转、垂直 FOV、近远平面 |
| 绘制计划 | `GameContext.Rendering`，类型 `SceneRenderPlan` |
| 桌面渲染桥 | `Apps/Player/RendererBridge.cs` |
| 物理 | `IPhysicsWorld`；实现是 `NativePhysicsWorld`，P/Invoke `LuoNative.dll` |
| 音频 | `Luo.Audio`，同样依赖 `LuoNative.dll` |
| 原生构建 | 根 `CMakeLists.txt` 写死 Windows x64 |
| 发布 | `Publish.ps1` 只打 Windows 包 |

`Luo.Engine`、`Luo.Runtime` 已是 `net8.0`，适合作为网页共用层。  
`LuoPlayer` 和 `Luo.Rendering` 绑 Windows / D3D11，不能原样进浏览器。

---

## 4. 网页播放器职责

网页播放器是独立程序，对应桌面的 `LuoPlayer`。

每帧或每个 tick：

```text
1. 浏览器采集键盘鼠标
2. 填 InputState
3. 按 128 Hz 调用 FixedUpdate
4. 游戏写出 Camera、SceneRenderPlan、HUD
5. Three.js 按计划绘制
6. 音频按游戏事件播放
```

JS 只允许做这些事：

- 加载 WASM、项目文件、纹理
- 采集输入
- 调用导出函数：`loadProject`、`tick`、`resize`、`getHud`
- 把 `SceneRenderPlan` 翻译成 Three.js 对象
- 存档读写

JS 禁止做这些事：

- 重写移动、碰撞、跳跃、蹲
- 重写程序化建模
- 自己决定玩家位置

权威状态只在 WASM 里。

---

## 5. 仓库落点

```text
Web/
  README.md
  package.json
  index.html
  src/
    main.js                 启动、加载、主循环
    host.js                 调 WASM 的薄封装
    input.js                键鼠 -> InputState
    render/
      ThreeRenderer.js      执行 SceneRenderPlan
      MeshCache.js
      MaterialMap.js        LitMaterial -> MeshStandardMaterial
      HudOverlay.js
    audio/
      WebAudioSystem.js
    storage/
      WebSaveStore.js
  public/
    Games/LUO/              发布时复制项目数据

Engine/Managed/Luo.WebHost/
  Luo.WebHost.csproj        net8.0，浏览器宿主，无 WinForms
  WebGameHost.cs            包一层 GameSession
  WebExports.cs             给 JS 调用的导出

Engine/Native/wasm/
  CMakeLists.txt            Emscripten 构建 Jolt / 物理
  physics_wasm.cpp          与桌面同一套物理查询

Tools/PublishWeb.ps1        打网页包
```

`Luo.WebHost` 引用 `Luo.Runtime`、`Luo.Engine`、游戏模块。  
不要引用 `Luo.Rendering`、WinForms、`LuoPlayer`。

---

## 6. 必须先拆开的桌面依赖

网页开工前，这些依赖要能被替换，而不是删掉桌面实现。

| 依赖 | 桌面 | 网页替换 |
| --- | --- | --- |
| 窗口 | HWND / WinForms | canvas |
| 渲染 | `LuoRendererCreate(hwnd)` | `ThreeRenderer` |
| 物理 DLL | `LuoNative.dll` | `LuoNative.wasm` 或纯 C# 后备 |
| 音频 | Media Foundation | Web Audio；失败则静音，不崩 |
| 存档 | `SaveStore` 写磁盘 | Web 存档 |
| 鼠标捕获 | 桌面光标中心锁定 | Pointer Lock |
| 文件 | 本地路径 | `fetch` 项目相对路径 |
| 字体测量 | 桌面字体 | 网页字体或先用近似宽度 |

`GameSession` 已通过 `IPhysicsWorld`、`IAudioSystem`、`ISaveStore`、`IDisplayControl` 留了接口。网页实现这些接口，不要改游戏模块去直接调浏览器 API。

`LuoNative` 现在把物理、音频、渲染打在一个 DLL 里。网页构建必须拆开：物理可编 WASM，渲染不进 WASM。

---

## 7. 渲染方案

Three.js 是网页渲染后端，对应桌面 `Luo.Rendering.Renderer`。

### 7.1 第一期必须画出来

- 关卡物体网格，含 `proc:` 生成结果
- 主相机，使用 `CameraState` 的 FOV、近远平面、位置、旋转
- 方向光 + 环境光，能看清平台和箱子
- 基础 Lit：`baseColor`、`metallic`、`smoothness`
- 菜单、暂停、HUD 文字和可点击按钮
- 窗口缩放

### 7.2 玩法需要时再做

- 传送门离屏视图：`SceneRenderPlan.Views` 和 `Targets`
- 门洞裁剪：`ClipPlane`
- 视图模型 overlay
- 简单透明

传送门若已是第一关可玩内容，网页第一期就要能看见门洞和穿越后的视角。可以先做一层递归，不追桌面画质。

### 7.3 第一期明确不做

- D3D11 Deferred 对齐
- SMAA / TAA / SSAO / 光照贴图
- Bloom、FSR、时域历史
- 视频纹理
- 与 Unity / 桌面逐像素一致

`SceneRenderPlan` 里这些字段网页可以忽略，但不得因此改游戏逻辑。

### 7.4 坐标和单位

`CameraState` 约定：本地 `+Z` 向前，`+Y` 向上。  
Three.js 默认相机看向 `-Z`。网页渲染器必须做一次固定转换，并写进测试。  
不要在 `SourcePlayer` 里改成 Three.js 坐标。

程序化网格由 `Luo.ProcMesh` 生成后，Three.js 只创建 `BufferGeometry`。禁止网页再用 `BoxGeometry` 另做一套方块，以免和碰撞错位。

### 7.5 材质映射

```text
LitMaterial.baseColor   -> MeshStandardMaterial.color
LitMaterial.metallic    -> metalness
LitMaterial.smoothness  -> roughness = 1 - smoothness
无贴图                  -> 不加载纹理
有贴图且文件存在        -> 加载
有贴图但网页未带        -> 退回纯色，并打日志
```

---

## 8. 输入、焦点、暂停

网页输入必须填同一份 `InputState`。

| 浏览器 | InputState |
| --- | --- |
| WASD / 方向 | `Move` |
| Pointer Lock 下的鼠标位移 | `Look`，单位弧度 |
| Space | `JumpPressed` / `JumpHeld` |
| Ctrl 或现有蹲键 | `Crouch` |
| 本 tick 按下的键名 | `Pressed` |
| 持续按住 | `Held` |

规则：

- 未锁定指针时，不把鼠标位移送给视角。
- 菜单打开时，点击交给 UI，不转视角。
- 失去焦点时清空按住状态，避免角色一直走。
- Escape 走与桌面相同的暂停命令。
- 灵敏度继续用项目里的 `mouseRadiansPerPixel`。

---

## 9. 资源与本地文件

网页包只带运行需要的文件：

```text
index.html
js / wasm
Games/LUO/LUO.luoproject
Games/LUO/Levels/*.json
Games/LUO 实际引用到的纹理、音频、字体
```

程序化物体不打包网格文件。  
旧关卡若仍引用 PNG，按引用复制；没有引用的 Unity 资源不进网页包。

加载失败要在页面上显示缺了哪个文件，不能黑屏。

---

## 10. 发布

桌面继续：

```powershell
.\Publish.ps1
```

新增网页发布：

```powershell
.\Tools\PublishWeb.ps1 -OutputDirectory .\Out\web\LuoEngine
```

网页包验收：

1. 用静态服务器打开，不能只靠 `file://`。
2. 不启动 `LuoPlayer.exe`。
3. 能进主菜单和第一关。
4. 能移动、跳跃、碰撞。
5. 刷新页面后游戏仍可重新开始。

以后导出器可以增加目标：`Windows` 或 `Web`。选 Web 的意思是打网页播放器包，不是把引擎改成 JavaScript。

---

## 11. 实施顺序

在家实施时按阶段做。桌面工程必须一直能构建。

### 阶段 A  拆接口

1. 确认 `GameSession` 不直接依赖 WinForms。
2. 为物理、音频、存档、显示准备可替换实现。
3. 桌面行为不变。

完成标准：现有 `Build.ps1` 和第一关桌面运行不受影响。

### 阶段 B  C# 进 WASM

1. 建 `Luo.WebHost`。
2. 无渲染跑通：加载 `LUO.luoproject`，执行若干 `FixedUpdate`。
3. 导出玩家位置、速度、是否落地。

完成标准：同一输入下，WASM 与桌面模拟的 tick 结果一致，或差异可解释。

### 阶段 C  物理 WASM

1. Jolt / 现有物理查询编成 WASM。
2. C# 网页物理实现改调 WASM，不再找 `LuoNative.dll`。
3. 静态 brush 继续用现有 C# `SourceBrushWorld`。

完成标准：第一关能站、能挡。

### 阶段 D  Three.js 最小可玩

1. 建 `Web/`。
2. 画第一关程序化或兼容基本体。
3. 接第一人称输入。
4. 做暂停和最简 HUD。

完成标准：不启动桌面播放器，浏览器里能走完第一关基本移动。

### 阶段 E  菜单与切关

接主菜单、选关、暂停、返回。  
画面可以简，流程必须通。

### 阶段 F  传送门最小可见

若家里这份代码已能放门穿越，网页要能看见门洞和穿越。  
递归层数先做 1。

### 阶段 G  发布脚本

`PublishWeb.ps1` 产出可拷贝的静态目录。

程序化建模按 `PROC_MESH_PLAN.md` 推进。网页阶段 D 开始后，渲染器必须能画 `proc:` 网格。

---

## 12. 测试清单

| 编号 | 内容 |
| --- | --- |
| W1 | 静态服务器能打开网页包 |
| W2 | 不启动桌面进程也能进游戏 |
| W3 | 128 Hz 固定步，帧率变化不改变跳跃节奏 |
| W4 | 同一段输入，网页与桌面落地位置接近 |
| W5 | 第一关地面可站，箱子能挡 |
| W6 | Pointer Lock 丢失后角色停止转向 |
| W7 | 菜单可点，游戏中鼠标不穿透去转视角 |
| W8 | 缺文件时页面报出路径 |
| W9 | `proc:box` 与碰撞盒对齐 |
| W10 | 刷新后可重新开始 |

移动对照记录 tick、位置、速度。不要只写“手感差不多”。

---

## 13. 家里电脑环境

桌面原有环境之外，网页还需要：

- Node.js LTS，用于 Three.js 和本地静态服务
- .NET 8 SDK，并安装 WASM / browser 工作负载
- Emscripten，用于 C++ 物理
- 现代 Chrome 或 Edge

建议本地预览：

```powershell
.\Tools\PublishWeb.ps1 -OutputDirectory .\Out\web\LuoEngine
npx --yes serve .\Out\web\LuoEngine
```

具体命令以家里实现后的脚本为准。

实施时：

1. 先读本文件、`PROC_MESH_PLAN.md`、`README.md`。
2. 以家里代码为准，路径不对先改文档。
3. 一次只做第 11 节的一个阶段。
4. 不改原 Unity 工程。
5. 不在 JS 里重写运动和建模。

---

## 14. 完成定义

网页第一期同时满足才算完成：

1. 独立网页包可打开，不依赖桌面播放器。
2. 共用同一份 LUO 项目和关卡。
3. 移动和碰撞由 WASM 中的现有逻辑计算。
4. Three.js 能画出第一关并完成基本操作。
5. 菜单或至少暂停 / 重开可用。
6. 测试 W1～W10 有记录。
7. 桌面 D3D11 版本仍可构建运行。

高级渲染、网页编辑器、完整传送门画质属于后续期，不阻塞第一期。第一期的核心是：浏览器里独立玩到同一套 LuoEngine 规则。

---

## 15. 给实施者的最短指令

```text
一个引擎，两个播放器。
C# / C++ 进 WASM，不改写成 JS。
Three.js 只画画和采集输入。
程序化网格走 Luo.ProcMesh。
先无渲染对 tick，再接画面。
先第一关能走，再补菜单和传送门。
桌面版本始终保持能玩。
```
