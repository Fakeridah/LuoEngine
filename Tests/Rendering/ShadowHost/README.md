# 方向光阴影分辨率

原项目 [LuoRuntimeGraphicsOverrides.cs](D:/Unity/LUO/Assets/Ridah/GameFramework/LuoRuntimeGraphicsOverrides.cs) 将低、中、高映射到 1024、2048、4096 像素。原生后端支持这三档，切换时重建深度贴图，阴影矩阵的像素对齐和着色器 PCF 采样步长随分辨率更新。默认仍为 2048。

托管接口使用 SetShadowResolution。原生 GPU 测试覆盖非法值、低高档画面变化和恢复。隔离宿主探针使用生产桥接加建议补丁，验证切换、恢复和计划重置。实测 109 个像素的最大通道差超过 8。见 [证据](Evidence-2026-12-20-r02/manifest.json)、[低档](Evidence-2026-12-20-r02/shadow-1024.png)、[高档](Evidence-2026-12-20-r02/shadow-4096.png)和[八倍差图](Evidence-2026-12-20-r02/shadow-difference-8x.png)。

共享计划和宿主接线已合并。游戏工作流负责把原设置档位与默认管线配置写入计划，并验证设置持久化。[建议补丁](../CombinedParity/ProposedProductionShadowContract.patch)保留作历史记录。级联、阴影距离和额外光源阴影不由本接口调整。

~~~powershell
& Tests/Rendering/AnisotropyHost/RunAnisotropy.ps1 -OutputRoot Out/ShadowCheck-new
& Tests/Rendering/ShadowHost/RunShadowBridge.ps1 -OutputRoot Out/ShadowBridge-new -CaptureNative Out/ShadowCheck-new/native/Release/LuoCaptureNative.dll
python -B Tests/Rendering/ShadowHost/VerifyShadowEvidence.py --check-current
~~~
