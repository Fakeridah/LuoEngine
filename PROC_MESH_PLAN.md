# LuoEngine 程序化建模方案

> 文档用途：在家里电脑实施。  
> 适用仓库：LuoEngine 根目录。路径一律相对仓库根，不依赖某一台机器的盘符。  
> 当前基线：关卡仍临时使用 Unity 内置网格名（`cube` / `plane` / `cylinder` / `sphere`）。本方案把程序化建模做成引擎正式功能，Unity 网格只保留过渡兼容。  
> 原则：参数驱动，不靠笔刷建模；视觉网格和碰撞分离；桌面与网页共用同一生成核；本地文件以脚本和参数为主。

---

## 1. 目标

LuoEngine 自己生成模型，运行时不依赖 Unity 网格，也不依赖 FBX / GLB。

必须达到：

1. 作者只改参数，不拉顶点、不刷模。
2. 每个程序化物体同时产出视觉网格和简化碰撞。
3. Windows D3D11 与后续网页 Three.js 使用同一套生成结果。
4. 相同参数只生成一份网格，其余实例化。
5. 默认 Lit 纯色材质；贴图可选。
6. 现有关卡里的 Unity 基本体自动映射到新生成器，第一关手感和碰撞不变。
7. 生成失败必须报错，禁止静默换成别的形状。

不做：

- 不把 Houdini 源码、节点或资产拷进仓库。
- 不在游戏主循环里对整个世界做 raymarch。
- 不让 SDF 高模直接进入玩家 Source hull 碰撞。
- 第一阶段不做可视化建模器界面；参数以 JSON 为准。
- 不把游戏逻辑改写成 JavaScript。

---

## 2. 当前基线（实施前先核对）

以家里电脑上的实际代码为准。若与下文路径不一致，先改文档中的路径，再改代码。

| 项 | 当前做法 |
| --- | --- |
| 关卡物体 | `Engine/Managed/Luo.Engine/Contracts.cs` 的 `SceneObject.Mesh` |
| 内置网格 | `cube` / `plane` / `cylinder` / `sphere` |
| 网格生成 | `Engine/Managed/Luo.Rendering/MeshGeometry.cs`、`UnityPrimitiveGeometry.cs` |
| 渲染入口 | `Luo.Rendering.Renderer` 遇到内置名就生成单位网格，再乘 `Scale` |
| 外部网格 | 目前只支持 OBJ |
| Unity 导出 | `Games/LUO/Tools/export_unity.py` 把内置网格 ID 写成 `cube` 等 |
| 第一关 | `Games/LUO/Levels/FirstLevel.json` 中 `Cube`～`Cube (6)`、`Plane`、`Plane (1)` |
| 静态碰撞 | `Games/LUO/Movement/SourceBrushWorld.cs`：Box 变 6 平面；Mesh 变三角薄板 |
| 玩家碰撞 | Source hull，128 Hz |
| 动态物体 | Jolt |
| 材质 | `LitMaterial`：颜色、金属度、光滑度、可选贴图 |

第一关那些正方形，是 Unity 内置 Cube 导出后，由引擎按固定顶点生成单位立方体，再用 `scale` 拉大。新系统必须先能 1:1 复现这些物体。

---

## 3. 总体架构

```text
Levels/*.json
    SceneObject.mesh = "proc:<generator>"
    SceneObject.proc  = 参数
            |
            v
    Luo.ProcMesh  程序化建模核（共用，无渲染依赖）
            |
            +--> VisualMesh   顶点 / 索引 / 法线 / UV
            +--> Collision    Box / 斜面 / 组合 brush / 低模
            +--> Bounds       包围盒，供剔除和调试
            |
            +--> 桌面：Luo.Rendering -> D3D11
            +--> 网页：Three.js
            |
            v
    SourceBrushWorld / Jolt
```

分层：

| 层 | 职责 | 禁止 |
| --- | --- | --- |
| `Luo.Engine` | 关卡契约、参数结构 | 不生成网格 |
| `Luo.ProcMesh` | 生成视觉网格和碰撞描述 | 不引用 D3D11、HWND、Three.js |
| `Luo.Rendering` | 上传并绘制已生成网格 | 不内含建模规则 |
| `Games/LUO` | 关卡参数、积木选用 | 不复制一份生成器 |
| 宿主 | 桌面或网页加载关卡 | 不改生成算法 |

生成核必须能在无窗口条件下运行，便于测试和以后编 WASM。

---

## 4. 仓库落点

建议新增，不把生成逻辑继续堆进 `Luo.Rendering`：

```text
Engine/Managed/Luo.ProcMesh/
    Luo.ProcMesh.csproj
    ProcMesh.cs                 入口：Generate(request) -> result
    ProcMeshRequest.cs
    ProcMeshResult.cs
    ProcMeshCache.cs
    ProcMeshBudget.cs
    Generators/
        BoxGenerator.cs
        PlaneGenerator.cs
        CylinderGenerator.cs
        SphereGenerator.cs
        RoundedBoxGenerator.cs
        WedgeGenerator.cs
        RampGenerator.cs
        FrameGenerator.cs
        ExtrudeGenerator.cs
        LatheGenerator.cs
        Sdf/
            SdfNodes.cs
            Sdf mesher  SurfaceNets 或 MarchingCubes
    Collision/
        CollisionBuilder.cs
    Materials/
        ProcMaterial.cs
    Compat/
        LegacyPrimitiveMap.cs   cube -> proc:box 等

Tests/ProcMesh/
    Luo.ProcMesh.Tests.csproj
    PrimitiveParityTests.cs
    CacheTests.cs
    CollisionProxyTests.cs
    BudgetTests.cs
    FirstLevelCompatTests.cs
```

`Luo.Engine` 增加参数类型。`Luo.Rendering` 与未来网页渲染器都引用 `Luo.ProcMesh`。

`Luo.ProcMesh.csproj` 只引用 `Luo.Engine`，目标框架 `net8.0`，打开 nullable。不要设 `PlatformTarget=x64`，以便以后进网页。

---

## 5. 数据契约

### 5.1 物体字段

在 `SceneObject` 上增加可选字段，保持旧关卡可读：

```csharp
public ProcMeshSpec? Proc { get; set; }
```

`ProcMeshSpec` 最少包含：

| 字段 | 含义 |
| --- | --- |
| `Generator` | 生成器名，例如 `box`、`roundedBox`、`sdf` |
| `Version` | 生成器版本，算法变了必须加一 |
| `Seed` | 随机种子，默认可为 0 |
| `Params` | 键值参数，全部可 JSON 序列化 |
| `Collision` | `auto` / `brush` / `compound` / `convex` / `mesh` / `none` |
| `Budget` | 可选，覆盖默认三角数和 SDF 分辨率 |
| `MaterialId` | 可选，程序化材质名 |

`mesh` 规则：

- 旧值：`cube`、`plane`、`cylinder`、`sphere` 继续有效。
- 新值：`proc:box`、`proc:roundedBox`、`proc:sdf`。
- 其他值：仍按资源路径处理，过渡期可继续 OBJ。

加载时规范化：

```text
mesh=cube          -> generator=box,        单位尺寸 1x1x1，再乘 Scale
mesh=plane         -> generator=plane
mesh=cylinder      -> generator=cylinder
mesh=sphere        -> generator=sphere
mesh=proc:roundedBox -> 读取 Proc
```

第一关现有 Cube 的视觉尺寸继续由 `Scale` 决定。生成器输出单位网格，物体变换仍走现在的 position / rotation / scale。这样碰撞和渲染的变换链不用重写。

### 5.2 示例

现有地面，过渡后等价写法：

```json
{
  "name": "Cube",
  "mesh": "proc:box",
  "scale": { "x": 100.0, "y": 1.0, "z": 100.0 },
  "proc": {
    "generator": "box",
    "version": 1,
    "collision": "brush"
  },
  "collider": {
    "kind": "Box",
    "halfExtents": { "x": 0.5, "y": 0.5, "z": 0.5 }
  }
}
```

圆角平台只改外观、碰撞仍是盒子：

```json
{
  "name": "Start Platform",
  "mesh": "proc:roundedBox",
  "proc": {
    "generator": "roundedBox",
    "version": 1,
    "seed": 1,
    "collision": "brush",
    "params": {
      "size": [1, 1, 1],
      "radius": 0.06,
      "segments": 3
    }
  }
}
```

### 5.3 生成结果

```text
ProcMeshResult
  Visual
    Positions, Normals, UVs, Indices
    LocalBounds
  Collision
    Kind
    Boxes / Planes / ConvexHull / LowMesh
  CacheKey
  TriangleCount
  Warnings
```

渲染器只消费 `Visual`。`SourceBrushWorld` 只消费 `Collision`。禁止渲染网格自动变成碰撞网格。

---

## 6. 生成器目录

按优先级实现。未列出的生成器不得提前做。

### 6.1 P0 基本体

| 生成器 | 替换 | 默认碰撞 |
| --- | --- | --- |
| `box` | `cube` | 单 Box brush |
| `plane` | `plane` | 薄盒或双面平面 brush，行为与现在一致 |
| `cylinder` | `cylinder` | 优先凸包或胶囊近似，站立面另给盒子 |
| `sphere` | `sphere` | 球或凸包 |

P0 验收：同一 `Scale` 下，新 `box` 与当前 `UnityPrimitiveGeometry.Cube()` 的包围盒、碰撞盒一致。允许顶点绕序或 UV 在文档记录后微调，但脚底高度和墙面位置不能变。

### 6.2 P1 KZ 积木

| 生成器 | 用途 | 碰撞 |
| --- | --- | --- |
| `roundedBox` | 圆角平台外观 | 仍用 Box brush |
| `ramp` | 斜坡 | 斜面凸 brush |
| `wedge` | 楔形 | 凸 brush |
| `stairs` | 台阶组 | 每级一个 Box |
| `frame` | 门洞框 | 多 Box 组合，洞口尺寸写进参数 |
| `pillar` | 柱 | Box 或凸包 |

门洞参数必须同时驱动视觉开洞和碰撞开洞。禁止只挖视觉、碰撞仍是实心。

### 6.3 P2 构造

| 生成器 | 用途 |
| --- | --- |
| `extrude` | 2D 轮廓挤出 |
| `lathe` | 旋转体 |
| `array` | 线性 / 环形阵列，输出多实例，不合并成独特大网格 |

阵列默认实例化，不把 100 根栏杆焊成一份 mesh。

### 6.4 P3 SDF

节点最少集：

- 基本体：`sdBox`、`sdRoundBox`、`sdSphere`、`sdCylinder`、`sdPlane`
- 运算：`union`、`subtract`、`intersect`、`smoothUnion`、`smoothSubtract`
- 变换：平移、旋转、缩放

抽网格默认 **Surface Nets**，备选 Marching Cubes。  
默认分辨率 32～64。超过 96 必须在参数里显式写出，并受预算拒绝。

SDF 只负责视觉。碰撞按第 8 节生成代理。

---

## 7. 网格质量规则

每个生成器必须输出：

- 右手或与当前引擎一致的绕序，并在测试里固定
- 单位法线
- UV，基本体 UV 与当前 Unity 基本体对齐，避免第一关材质突然转向
- 无 NaN、无零面积三角
- 局部空间以物体原点为中心，单位尺寸与现在内置网格一致

禁止：

- 每个实例重新生成一份相同网格
- 运行时无上限细分
- 用渲染网格的平滑法线去做碰撞平面

---

## 8. 碰撞方案

玩家移动继续使用 Source hull + `SourceBrushWorld`。程序化系统只负责提供稳定碰撞代理。

| `collision` | 何时用 | 生成结果 |
| --- | --- | --- |
| `auto` | 默认 | 按生成器表选择 |
| `brush` | 平台、箱子、坡、地面 | Box 或斜面 brush |
| `compound` | 门洞、台阶、框 | 多个 brush |
| `convex` | 柱、简单道具 | 凸包，供 Jolt 或后续扩展 |
| `mesh` | 必须贴外形的静态道具 | 低模三角，走现有 Mesh brush 路径 |
| `none` | 纯装饰 | 无碰撞 |

硬规则：

1. 玩家可站立、可贴墙、可跳的表面，优先 `brush` / `compound`。
2. 圆角、倒角默认只影响视觉。
3. 门洞、传送门可贴的墙，碰撞必须是平面，不用 SDF 碎三角。
4. `mesh` 碰撞必须单独限面数，默认不超过 256 三角。
5. 动态碎块走 Jolt 凸包，不走玩家 brush 世界。

`auto` 映射写进 `CollisionBuilder`，不要散落在各个生成器里各写一套。

---

## 9. 材质

继续使用现有 `LitMaterial`。

默认：

- 只用 `baseColor`、`metallic`、`smoothness`、`emission`
- 贴图路径为空

程序化材质作为可选层，不替换 Lit：

| ID | 效果 | 实现 |
| --- | --- | --- |
| `lit.solid` | 纯色 | 现有 Lit |
| `lit.checker` | 格子 | 着色器或生成小图 |
| `lit.noise` | 噪声 | 同上 |
| `lit.brick` | 砖缝 | 同上 |

网页 Three.js 用 `MeshStandardMaterial` 对齐这组参数。  
高级贴图、4K PBR 不进本方案默认路径。

---

## 10. 缓存、预算、效率

### 10.1 缓存键

```text
cacheKey = generator + version + seed + canonical(params) + budget
```

`Scale` 不进网格缓存。单位网格生成一次，实例用变换。  
同一关 7 个 Cube 只保留 1 份单位盒网格。

缓存分两级：

- 进程内字典
- 可选磁盘缓存：`Out/proccache/<cacheKey>.meshbin`，仅加速，不是源数据

源数据永远是 JSON 参数。删掉缓存必须能重建出同样结果。

### 10.2 预算默认值

| 项 | 默认上限 |
| --- | --- |
| 单个视觉网格三角 | 8000 |
| 单个碰撞 mesh 三角 | 256 |
| SDF 分辨率 | 64 |
| 单关程序化视觉三角 | 250000 |
| 单关生成耗时（开发机） | 记录，不在第一阶段卡死，但测试要打印 |

超预算：降 `segments` 或 SDF 分辨率；仍超则失败并指出物体名。

### 10.3 效率要求

- 生成在加载关卡时完成，不在 128 Hz 移动 tick 里做 SDF。
- 热路径只做变换和绘制。
- 生成器无 LINQ 热路径要求，但加载期可用清晰代码，先正确后优化。
- 网页与桌面共用生成核，禁止网页另写一套 JS 建模器。

---

## 11. 渲染接入

`Luo.Rendering.Renderer` 当前逻辑：内置名走 `MeshGeometry.BuiltIn`，否则当 OBJ。

改为：

```text
解析 mesh
  若是旧基本体或 proc:* 
      -> Luo.ProcMesh.Generate
      -> 用返回的 Visual 创建 GPU mesh
  否则
      -> 现有 OBJ 路径
```

注意：

- GPU 缓存键改为 `cacheKey`，不要再用 `"primitive:cube"` 这种旧键和新键混用而不清理。
- `Scale` 仍在绘制矩阵里乘，不烘焙进缓存网格。
- 网页渲染器以后走同一 `Generate`，只换上传 API。

---

## 12. 关卡与导出

### 12.1 新关卡

新内容只写 `proc:`。  
`Games/LUO/Levels/` 仍是运行时关卡源。

### 12.2 旧关卡

加载器兼容 `cube` 等旧名。  
可另做一次性转换工具：

```text
Tools/ConvertLegacyMeshes
  读 Levels/*.json
  把 cube/plane/cylinder/sphere 写成 proc:* 
  不改 position / rotation / scale / collider
```

转换前后第一关必须能通过同一套站立、碰撞、出生点检查。

### 12.3 Unity 导出

`export_unity.py` 过渡期继续导出旧名。  
兼容层负责映射。等新关卡全面改用 `proc:` 后，再改导出器。  
原 Unity 工程保持只读。

---

## 13. 调试与预览

第一阶段用命令，不做完整编辑器：

```text
LuoPlayer --project Games/LUO/LUO.luoproject --dump-proc FirstLevel
```

输出每个物体的生成器、三角数、碰撞类型、缓存键。

另做无窗口测试入口：

```text
dotnet test Tests/ProcMesh
```

以后若做预览，只做“改参数立刻重生成并显示”，仍然不是笔刷建模器。

---

## 14. 实施顺序

在家实施时严格按阶段。上一阶段验收通过再做下一阶段。

### 阶段 A  建模核与兼容

1. 建 `Luo.ProcMesh` 工程并接入解决方案 / 构建脚本。
2. 实现 `box` / `plane` / `cylinder` / `sphere`。
3. 实现旧名映射。
4. 渲染器改为向建模核要网格。
5. 测试：单位盒包围盒、第一关物体数量、出生点、地面高度。

完成标准：不改 `FirstLevel.json` 也能进第一关，地面和箱子位置不变。

### 阶段 B  碰撞代理

1. 实现 `CollisionBuilder`。
2. Box 类物体继续向 `SourceBrushWorld` 提供 Box。
3. 测试：贴墙、上台阶、落地，与改前同一输入对比。

完成标准：玩家移动不因换生成器而改变。

### 阶段 C  KZ 积木

实现 `roundedBox`、`ramp`、`stairs`、`frame`、`pillar`。  
做一张只含这些积木的测试关 `Levels/ProcLab.json`。

完成标准：改 JSON 参数，视觉和碰撞一起变；门洞能穿过。

### 阶段 D  预算与缓存

实现缓存键、实例共享、超预算失败。  
测试：7 个相同盒子只生成一次。

### 阶段 E  SDF

实现 SDF 节点和抽网格。  
测试关放 1～2 个圆角融合道具。  
碰撞仍用代理。

完成标准：视觉可复杂，脚底和墙面仍稳定。

### 阶段 F  程序化材质

实现 `lit.checker` / `lit.noise`。  
默认关卡仍可用纯色。

### 阶段 G  网页共用

网页宿主出现后，直接引用同一 `Luo.ProcMesh`。  
本阶段不在网页里重写生成器。

---

## 15. 测试清单

每阶段至少留下可重复命令和结果。

| 编号 | 内容 |
| --- | --- |
| T1 | `box` 单位网格包围盒为 `[-0.5,0.5]^3` |
| T2 | 旧名 `cube` 与 `proc:box` 结果一致 |
| T3 | 相同参数第二次生成命中缓存 |
| T4 | 不同 seed 的噪声类生成器结果不同；无噪声生成器忽略 seed |
| T5 | `roundedBox` 视觉有圆角，碰撞仍是 Box |
| T6 | `frame` 洞口视觉与碰撞一致 |
| T7 | 超预算失败，错误含物体名 |
| T8 | 第一关加载成功，物体数与现在一致 |
| T9 | 第一关地面可站，箱子能挡 |
| T10 | 生成结果无 NaN |

移动对照：固定输入序列，记录若干 tick 的位置和速度。阶段 A/B 前后差异必须能解释，不能 silently 漂。

---

## 16. 家里电脑环境

按仓库现有 README：

- Windows x64
- Visual Studio 2022 C++ 工具
- Windows SDK
- CMake
- .NET 8 SDK
- Python 3（若跑现有导出或审计脚本）

构建仍用仓库根目录：

```powershell
.\Build.ps1 -RunTests
.\Build.ps1 -RunGpuTests -RequireGame -RequireRenderer
```

启动：

```powershell
.\Out\player\LuoPlayer.exe --project .\Games\LUO\LUO.luoproject
```

新增 `Luo.ProcMesh` 后，把它加入现有托管构建，不要另做一套启动流程。

实施时：

1. 先读本文件和当前 `Contracts.cs`、`Renderer.cs`、`FirstLevel.json`。
2. 以家里这份代码为准，路径不对就先改文档。
3. 一次只做第 14 节的一个阶段。
4. 不改原 Unity 工程。
5. 不把生成逻辑写进 D3D11 或 Three.js。

---

## 17. 完成定义

同时满足才算本方案第一期完成：

1. 引擎能在不使用 Unity 网格生成器的情况下画出并碰撞第一关基本体。
2. 新关卡可以用 `proc:` 参数创建盒子、坡、门洞。
3. 视觉网格和碰撞代理分离，玩家可走表面稳定。
4. 相同参数共享网格。
5. 超预算会失败。
6. 测试 T1～T10 有记录。
7. 本地新增一个积木，只增加生成器代码和 JSON 参数，不增加模型文件。

SDF、程序化材质、网页接入属于后续期，不阻塞第一期签收。第一期的核心是：用自己的参数化建模核替换临时 Unity 网格，并且手感不变。

---

## 18. 给实施者的最短指令

```text
先做 Luo.ProcMesh。
先复现 cube/plane/cylinder/sphere。
先保证第一关能玩、碰撞不变。
再做 KZ 积木。
最后才做 SDF 和花纹。
渲染器只吃生成结果。
碰撞只用代理。
参数是唯一源数据。
```
