# 材质各向异性过滤

原项目的 [设置代码](D:/Unity/LUO/Assets/Ridah/GameFramework/LuoProgressAndSettings.cs)将开关映射到 Unity 的 Enable 或 Disable。Enable 使用纹理自身导入级别。原 Test1 三张平面纹理的 Unity 导入元数据均为 1。三个 Test_A/B/C 导出场景没有材质纹理引用。

原生材质采样支持每张纹理 1 至 16 的过滤级别。1 为三线性。全局上限 1 关闭各向异性，上限 16 保留纹理的设置。未登记的纹理使用 1。屏幕图像、天空和光照贴图维持各自的采样方式。托管接口通过 SetTextureAnisotropy 登记纹理路径与级别，SetMaterialAnisotropy 控制上限。

[共享接线建议](../CombinedParity/ProposedProductionAnisotropyContract.patch)增加渲染计划的开关与纹理级别表，并由宿主同步设置。游戏工作流负责将原配置与导入数据填入计划。缺少导入级别时维持 1。

GPU 测试使用倾斜条纹，验证 1、4、16 的输出变化、纹理独立设置、加载前后登记、非法参数及恢复。现有原生渲染测试也通过。[证据](Evidence-2026-12-20-r01/manifest.json)记录当次源码与图片哈希。

~~~powershell
.\Tests\Rendering\AnisotropyHost\RunAnisotropy.ps1 -OutputRoot Out/AnisotropyCheck-new
python -B Tests/Rendering/AnisotropyHost/VerifyAnisotropy.py Tests/Rendering/AnisotropyHost/Evidence-2026-12-20-r01 --check-current
~~~

### 宿主接线复测

[桥接证据](BridgeEvidence-2026-12-20-r01/manifest.json)来自生产快照加共享补丁。GPU 回读中 9,434 个像素的最大通道变化超过 8，开关、元数据清除和计划重置均通过。构建为零警告、零错误。此结果包含建议接线，生产游戏设置和纹理导入元数据仍需游戏工作流接入。

~~~powershell
.\Tests\Rendering\AnisotropyHost\RunAnisotropyBridge.ps1 -OutputRoot Out/AnisotropyBridge-new -CaptureNative Out/AnisotropyRun-r03/native/Release/LuoCaptureNative.dll -Fixture Out/AnisotropyRun-r03/images/stripes.png
~~~
