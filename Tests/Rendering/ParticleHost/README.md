# 通用世界空间粒子绘制

原生接口位于 [luo_particles.h](../../../Engine/Native/include/luo_particles.h)，托管接口位于 [Particles.cs](../../../Engine/Managed/Luo.Rendering/Particles.cs)。

通过 `RenderOptions.ParticleBatches` 提交世界空间公告板。每个粒子使用完整宽高、弧度旋转、线性直通透明色和左上原点 UV。支持透明及加法混合、场景深度测试和世界裁剪平面。粒子与透明网格按视图深度排序。同一纹理及混合方式的连续粒子使用实例化绘制。单视图上限为 262144 个粒子。

运行独立的 GPU 验收，输出目录必须是仓库 Out 下的新目录。

~~~powershell
& Tests/Rendering/ParticleHost/RunParticles.ps1 -OutputRoot .\Out\ParticleAcceptance-new
python -B Tests/Rendering/ParticleHost/VerifyParticles.py --check-current
~~~

[证据](Evidence-2026-12-20-r01/evidence.json)记录现有渲染回归和十项粒子 GPU 检查通过。测试覆盖相机朝向、旋转、透明排序、加法、遮挡、裁剪、光照状态、图集、非法输入和 8192 个实例。使用合成场景与 RTX 4070 Ti SUPER。场景配置、发射、生命周期、资源导出及宿主映射仍需独立验证。

生产桥接请求见 [Rendering-Requests](../../../Workstreams/Rendering-Requests.md)。
