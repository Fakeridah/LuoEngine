# 渲染测试与接口

## 构建和运行

在 Windows x64 的 Visual Studio 开发者命令提示符中运行下面命令。需要 CMake、Ninja、MSVC C++20、Windows SDK 和 .NET 8。

~~~powershell
cmake -S Tests/Rendering -B Out/RenderingTests -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build Out/RenderingTests
ctest --test-dir Out/RenderingTests --output-on-failure
dotnet run --project Tests/Rendering/Managed/Luo.Rendering.ManagedTests.csproj -c Release -- Engine/Shaders Out/native/Release
~~~

最后一条命令的第二个参数必须指向包含完整 LuoNative.dll 的目录。Ninja 构建通常位于 Out/native，Visual Studio 多配置构建通常位于 Out/native/Release。原生测试可以选择保存画面并短暂显示窗口。

~~~powershell
Out/RenderingTests/LuoRenderingTests.exe Engine/Shaders Out/RenderingTests/demo.bmp --show
~~~

测试读取 GPU 颜色缓冲并检查深度遮挡、Lit、透明、Alpha Clip、纹理、世界裁剪、投影贴花、独立视图、方向光阴影、后处理、离屏采样、读写冲突、MSAA 边缘覆盖与 SSAO 接触遮蔽。托管测试覆盖窗口创建、缩放、内置网格、OBJ、GDI+ 图片解码、渲染目标、视图与销毁。原生测试直接包含渲染实现以读取私有缓冲，不增加公开的回读接口。

## 使用约定

- 渲染器的创建、操作、销毁均在窗口线程执行。所有尺寸是像素，世界坐标使用 +Z 向前、+Y 向上。
- 矩阵按 System.Numerics 行向量顺序传递，着色器使用 row_major。相机使用垂直视场角，单位为度，近平面和远平面使用世界单位。
- 基础色与发光贴图按 sRGB 解码。法线、金属光滑度和遮蔽贴图按线性数据读取。金属度取 R，光滑度取 A 并乘以材质光滑度，遮蔽取 G。法线贴图的绿色通道指向切线空间 +Y。
- cube 边长为 1，sphere 半径为 0.5，cylinder 半径为 0.5、高为 2，plane 在 XZ 平面上为 10 × 10。外部网格支持 OBJ 的顶点、法线、UV 和多边形扇形三角化，材质由场景数据提供。
- Render 结束后调用 Present。多视图先用 CreateTarget、BindTarget 和 RenderView 生成离屏图，再用绑定名称作为材质 BaseTexture 渲染主视图。RenderView 不执行 Present。
- RenderOptions 提供世界空间投影贴花、独立相机的三维叠加对象以及无光照和不投影对象集合。贴花的 WorldToLocal 将投影盒映射到 [-0.5, 0.5]。
- SetPostProcess 可启用曝光、泛光、暗角和 ACES 近似色调映射。设置影响后续所有视图，离屏视图需要不同设置时可在两次 RenderView 之间切换。
- SetSamples 接收 1、2、4 或 8。设备不支持时抛出异常，调用方可保留原设置并回退。
- SetAmbientOcclusion 接收半径、强度、偏移和采样数。半径与偏移使用世界单位，采样数为 8、16 或 32。传 null 关闭。
- HLSL 运行时从 Lit.hlsl 所在目录同时加载 Post.hlsl、Decal.hlsl 和 SSAO.hlsl。所有文件应随程序发布。

## 前前边界

方向光使用单张 2048² 阴影图和 3 × 3 PCF，投影范围由前前视图的网格包围盒确定。透明物体按包围盒中心深度排序。贴花投射到不透明深度，尚无法线角度过滤。MSAA 解析使用每像素最小深度供贴花采样，SSAO 使用单样本深度与法线，边缘覆盖可能不同。SSAO 不含时间滤波，透明物体不参与预通道。前前没有骼骼动画、点光源或聚光灯。复杂的 URP 后处理、传送门递归规则和遮挡边缘仍需结合游戏场景逐项验证。

## 运行记录

2026-12-19 在 Windows x64、MSVC 19.44、NVIDIA GeForce RTX 4070 Ti SUPER 上运行。原生 GPU 回读测试和托管测试通过，HLSL 各入口通过编译。640 × 480 示例已实际显示，GPU 缓冲图见 [Reference.png](Reference.png)。图片来自渲染目标回读，未使用桌面截图。测试使用独立构建的渲染 DLL，根 CMake 的 LuoNative 已通过 Ninja Release 构建，托管测试使用该完整 DLL 通过。游戏场景仍需验收。

本次执行环境的 Visual Studio CMake 生成器在 MSBuild FileTracker 处返回 E_ACCESSDENIED。使用 VS 开发者环境和 Ninja 成功构建根原生目标。根 Build.ps1 的 Visual Studio 生成器路径尚需在常规终端验证。

## 第二轮验证

GPU 回读验证了 4× MSAA 的边缘覆盖、SSAO 的接触遮蔽、直接光保持，以及 MSAA、SSAO、贴花和后处理组合。托管测试覆盖设置开关与非法参数。设备不支持 4× 时测试会提示并跳过对应的 MSAA 检查。

~~~powershell
Out/RenderingTests/LuoRenderingTests.exe Engine/Shaders Out/RenderingTests/reference.bmp --quality-capture Out/RenderingTests/quality.bmp
~~~

[QualityReference.png](QualityReference.png) 来自启用 4× MSAA 和 SSAO 的 640 × 480 GPU 缓冲回读。验证设备为 NVIDIA GeForce RTX 4070 Ti SUPER。完整游戏画面的对照仍待完成。

### 第二轮集成验证

2026-12-19 从引擎根目录以 Ninja Release 构建完整 LuoNative 成功。仓库内 RenderingReadback CTest 通过，托管测试使用完整 LuoNative.dll 通过。托管构建为 0 警告、0 错误。验证设备为 RTX 4070 Ti SUPER。

## 第三轮验证

GPU 回读检查点光颜色、多个局部光源叠加、距离范围和聚光锥排除。拒绝无效输入后保留上一组光源。托管测试覆盖设置、清除和非法范围。局部光源使用线性颜色，最多 32 个，暂不生成局部阴影。


### 第三轮集成验证

2026-12-20 从引擎根目录以 Ninja Release 构建完整 LuoNative 成功。仓库内 RenderingReadback CTest 通过，托管测试使用完整 LuoNative.dll 通过，.NET 构建为 0 警告、0 错误。验证设备为 RTX 4070 Ti SUPER。

## 第四轮验证

GPU 回读检查经纬度方向、相机旋转与平移、天空旋转、线性着色和曝光。测试还覆盖离屏目标、MSAA、后处理、纹理销毁及非法设置。托管测试覆盖图片加载与关闭。


### 第四轮集成验证

2026-12-20 从引擎根目录以 Ninja Release 构建完整 LuoNative 成功。仓库内 RenderingReadback CTest 通过，托管测试使用完整 LuoNative.dll 通过，.NET 构建为 0 警告、0 错误。验证设备为 RTX 4070 Ti SUPER。

## 第五轮验证

原生回读使用浮点 HDR 纹理检查天空曝光、环境漫反射、镜面方向与旋转、色调和强度。非法输入保留先前设置，销毁源纹理关闭对应效果。托管测试覆盖 Radiance RGBE 游程、轴向、损坏文件和环境设置。

## 第六轮验证

GPU 回读验证双骼权重变形、无效姿态拒绝，以及蒙皮物体的阴影与 SSAO 法线结果和静态变换一致。托管测试覆盖骼架矩阵、关键帧插值、循环、注册和注销。骼骼矩阵使用网格局部空间，最多 128 骼。

### 第六轮完整引擎验证

Ninja Release 完整 LuoNative、RenderingReadback CTest 和使用该 DLL 的托管测试通过。设备为 RTX 4070 Ti SUPER。蒙皮回读覆盖双骨权重和静态阴影对照。

### 第七轮烘焙光照与 EXR

GPU 测试覆盖 UV2、图集偏移、方向光照、RGBM 和错误绑定。CPU 往返覆盖 NONE、ZIPS、ZIP、PIZ，包含半精度和浮点通道。托管测试通过生成的 EXR 文件验证加载及光照图接线。原菜单场景引用的 128 × 128 PIZ 和另一份 1024 × 1024 ZIP EXR 已在本机单独解码。测试不依赖原 Unity 目录。

### 第七轮完整引擎验证

完整 LuoNative 的 Ninja Release 构建、RenderingReadback 和托管测试通过。原菜单实际引用的 PIZ 光照图和另一个 ZIP 光照图已单独解码。

### 第八轮屏幕投影

GPU 回读检查偏心门面、三个输出尺寸、普通 UV、前景遮挡、裁剪、MSAA 和 SSAO。托管测试检查 SceneObject.Properties 的 screen 设置、缺失纹理和目标反馈。

### 第八轮完整引擎验证

完整 LuoNative 和托管 Release 构建通过。GPU CTest 验证屏幕投影、目标反馈、裁剪、MSAA 与 SSAO。


### 第九轮　辉光回读

独立 GPU 测试覆盖逐通道提取、源 alpha 遮罩、阈值和合成结果。使用饱和蓝色验证低于亮度阈值时仍可产生辉光。完整构建复核结果见协调日志。

### 第九轮完整引擎验证

完整 LuoNative 的 Ninja Release、GPU CTest 和托管 Release 检查均通过。


### 第十轮　天空资源

ProceduralSkyTests.py 校验球形大气、太阳方向、天空和地面响应，以及实际 RGBE 文件的尺寸、编码和选点。托管渲染测试经生产解码路径加载该 HDR，设置天空与环境光并绘制离屏视图。生成命令见 Engine/Assets/Skies/README.md。固定机位原版画面对照尚未完成。


### 第十一轮　URP Lit 数值回读

GPU 回读按线性光计算期望值，再转换到 sRGB 目标字节。覆盖介电体与金属的直射响应、桌面极光滑高光和固定 HDR 环境下的粗糙度响应。光照系数依据原工程本机 URP 包的 BRDF.hlsl、Lighting.hlsl 与 GlobalIllumination.hlsl。完整场景的材质输入色彩和固定机位像素仍待对照。

### 第十一轮完整引擎验证

完整 LuoNative Ninja Release、GPU CTest 和托管渲染测试通过。


### 固定机位截图

Tests/Rendering/Capture/README.md 说明可选的测试 DLL、托管截图工具与 PNG 和输入哈希校验。2026-12-20 的三关输出位于 Tests/Rendering/Captures/2026-12-20。截图包含默认投影和无投影变体。Unity 同机位参考图尚未取得。


### 屏幕贴图

ScreenSprites.md 说明屏幕贴图的托管与原生调用。RenderingReadback 覆盖纹理方向、翻转、直通 alpha、顺序、裁剪、后处理与 MSAA。Managed 测试覆盖资源加载和非法输入恢复。

## 辉光模式

[辉光来源与滤波说明](Bloom.md)记录 URP Gaussian 路径、默认行为和待验证范围。

## 离屏投影比例

[ViewportProjection](ViewportProjection/README.md) 使用 GPU 回读验证不同主视口比例下的双层屏幕投影，并记录共享契约接线要求。

## 正交和生产桥接检查

[正交投影](Orthographic/README.md)验证相机、平行视线着色和遮蔽。[生产桥接回读](BridgeParity/README.md)编译实际宿主桥接，对主视图和离屏视图进行 GPU 比较。共享契约缺失时返回 3。
