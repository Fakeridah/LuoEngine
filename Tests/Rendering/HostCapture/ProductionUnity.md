# 生产场景与 Unity 画面对照

## 三个测试场景

使用真实 GameSession 和生产 RendererBridge，在隐藏 D3D11 窗口中按 Unity 记录的相机姿态和投影回读 960 × 540 画面。Test_A、Test_B、Test_C 各包含出生与细节视角。参考来自 Unity 6000.6.8f1 的 High Fidelity 编辑模式。原图启用 FXAA 和抖动，MSAA 为 1。原图采集未执行游戏运行时脚本。

[六视角证据](ProductionUnityEvidence-2026-12-20-r01/manifest.json)包含生产截图、原图差异图、逐图指标、源文件指纹与构建日志。六张图的 sRGB 平均绝对误差为 0.003649 至 0.004693。以每通道差值超过 8 计，像素比例为 0.37% 至 0.52%。像素边缘仍有可见差异。结果仅覆盖上述固定机位与当次源码。

生产测试设置回归上限为每张图的 sRGB 平均误差 0.006，超阈值像素比例 0.0075。上限根据本次测量设定，用于发现回归。它们不代表逐像素一致。来源和相机必须匹配参考记录。

本轮托管代码从独立生产快照编译。原生库复用上一轮构建，1324 项原生、着色器、物理和构建输入的指纹与该轮快照一致。源文件与二进制指纹保存在证据中。运行以下命令可以复核所有保存的图像与指标。

~~~powershell
python -B Tests/Rendering/HostCapture/VerifyProductionUnityEvidence.py Tests/Rendering/HostCapture/ProductionUnityEvidence-2026-12-20-r01 --recompute
~~~

生产视觉验收由 RunVisual.ps1 采集并执行上述对照。参考场景的导出哈希必须与当前关卡匹配。原 Unity 项目可用时可额外核对源场景文件。

## Test1 灯光

Test1 场景导出中的线性 RGB 保存在 r、g、b 字段。关卡灯光使用三维向量的 x、y、z 字段。此前导出将颜色对象直接写入关卡，向量读取后直射光为零。

[修复补丁](../CombinedParity/ProposedProductionTest1Light.patch)同时修改导出器、生成关卡和导出回归测试。游戏工作流负责将补丁合并到生产。Windows 上可使用 git -c core.autocrlf=false apply --ignore-space-change，避免生成 JSON 换行改变。也可修改导出器后用原 Unity 项目重新生成关卡。

[修复证据](ProductionTest1LightEvidence-2026-12-20-r01/manifest.json)使用同一生产渲染路径，关闭视频背景，表面时间固定在 0 秒。Unity 参考关闭后处理，动态着色器时间未与 Unity 对齐。修复前灯光区域 sRGB 平均误差为 0.020130，修复后为 0.007827。全图分别为 0.002429 和 0.002381。灯光区域为左上原点的 x 175 至 222、y 8 至 49。

生产视觉验收同时核对灯光向量、全图误差上限 0.003 和灯光区域误差上限 0.012。原版动态效果、完整后处理和运行时行为仍需单独验证。

~~~powershell
python -B Tests/Rendering/HostCapture/VerifyProductionTest1Evidence.py Tests/Rendering/HostCapture/ProductionTest1LightEvidence-2026-12-20-r01 --recompute
~~~
