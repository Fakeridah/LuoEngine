# 场景粒子模拟

`SceneParticleEmitter` 为通用 CPU 发射器，输出 `SceneParticleBatch`。宿主将批次放入对应视图的 `SceneRenderFeatures.ParticleBatches`，再由渲染桥接转换为原生公告板。每帧调用 `Advance` 后通过 `BuildBatch` 获取当前粒子。场景卸载时丢弃发射器和批次。每个视图的批次随帧清除。

时间、寿命和启动延迟以秒为单位。位置和速度使用场景单位及场景单位每秒，重力使用场景单位每秒平方，旋转使用弧度，角速度使用弧度每秒。发射率为每秒粒子数。世界空间粒子在出生时转换位置与方向，本地空间粒子随发射器变换。移动世界空间发射器可通过起止变换插值采样出生位置。种子控制随机序列，寿命曲线和颜色梯度在归一化寿命上分段线性插值。图集按寿命逐格推进。

支持点、盒、球和锥形采样、定时突发、循环、停止后自然消亡或立即清空、粒子数量上限、重力、旋转、颜色和尺寸变化。当前仅实现这些通用模块。碰撞、子发射器、湍流、曲线切线和 Unity 特有渐变模式仍需按实际资源核对。真实项目资源导出、场景绑定和完整逐帧画面对照尚未完成。

[证据](Evidence-2026-12-20-r02/manifest.json)包含 8 项模拟测试、隔离生产宿主桥接、两张 GPU 回读及差图。合成场景首帧有 1,717 个可见像素，0.75 秒后有 5,253 个像素的最大通道差超过 8。过期和计划重置通过。共享桥接是在隔离快照应用建议补丁后验证。

~~~powershell
dotnet build Tests/Rendering/ParticleSimulation/Luo.ParticleSimulation.Tests.csproj -c Release -o Out/ParticleSimulation-new
dotnet Out/ParticleSimulation-new/Luo.ParticleSimulation.Tests.dll
& Tests/Rendering/ParticleSimulation/RunParticleBridge.ps1 -OutputRoot Out/ParticleBridge-new -CaptureNative Out/FsrCheck-r02/native/Release/LuoCaptureNative.dll
python -B Tests/Rendering/ParticleSimulation/VerifyParticleEvidence.py --check-current
~~~

[共享契约建议](../CombinedParity/ProposedProductionParticleContract.patch)添加视图批次和宿主映射。[构建建议](../CombinedParity/ProposedParticleSimulationBuild.patch)将模拟测试纳入根构建。合并后由游戏侧连接实际场景资源、变换和生命周期，渲染侧提供图像验证。
