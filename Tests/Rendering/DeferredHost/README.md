# Deferred 渲染与画面对照

不透明主场景经过 GBuffer 和屏幕空间光照通道。GBuffer 保存线性底色与透明度、世界法线与光滑度、间接光与金属度。间接光阶段使用已有的光照贴图、环境探针、反射环境及遮蔽。光照阶段从深度和逆视图投影重建世界坐标，计算方向光、局部光和阴影。透明、粒子及叠加视图继续使用各自的合成通道。

多重采样时保留每个样本的覆盖，并额外记录几何着色时的像素中心深度。光照使用这个深度，以匹配像素频率的材质着色。TAA 的运动输出独立写入。GBuffer 按目标缓存，目标销毁、尺寸或采样变更时释放相应资源。

[证据](Evidence-2026-12-20-r02/manifest.json)对比改动前的渲染结果与当前 Deferred。RTX 4070 Ti SUPER 上 13 个固定场景覆盖材质贴图、局部光、阴影、SSAO、光照贴图、探针、环境光、裁剪、透明、蒙皮、正交相机、MSAA 和 TAA。每个案例最大 RGB 色值差为 1。原生 GPU 回归同时通过。参考图来自改动前的源码快照，来源哈希见证据清单。

~~~powershell
& Tests/Rendering/DeferredHost/RunDeferredParity.ps1 -OutputRoot Out/DeferredParity-new
python -B Tests/Rendering/DeferredHost/VerifyDeferredParity.py --check-current
~~~

复跑需要 Windows x64、Visual Studio 2022 C++、Python 和 D3D11 显卡。比较采用同一设备生成的参考图，阈值为平均通道差不超过 0.05、最大差不超过 4。不同驱动可能产生差异。原版 Unity 动态画面、真实场景覆盖和 GPU 性能仍需独立验证。

## 发布来源复核

`RunPublishedHostAudit.py` 从冻结来源编译命名宿主，比较合成画面和已封存的固定机位。脚本核对包清单、来源、参考图及比较输入。输出目录必须不存在。固定机位旧基线超出阈值时脚本退出 1，分别查看 `hostPassed` 和 `scenePassed`。

~~~powershell
python -B Tests/Rendering/DeferredHost/RunPublishedHostAudit.py --stage Out/PublishSource-4e8dcf2210cf4b29adc4b29e7f064e72-stage --package Out/release/LuoEngine-preview-20261221-r45 --fixed Out/ReleaseR45Rendering-20261221-01/fixed/images --fixed-manifest Out/ReleaseR45Rendering-20261221-01/manifest.json --reference-report Out/DeferredHostR40-20261221-01/run.json --manifest-sha 7F5E9757018CBFCEC5888CDF197BAA8B6259BE3D3B9E27CC198E66E22CCA19CD --output Out/DeferredHostR45-rerun
~~~

[r45 运行](../../../Out/DeferredHostR45-20261221-02/run.json)中 13 个合成案例通过。六机位旧基线比较退出 1，差异与 r40 相同。测试使用冻结来源编译的宿主和已封存画面。真实 Unity 动态画面仍待对照。
