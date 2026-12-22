# 第一关通用 Lit 材质来源

[来源记录](SourceAudit.json)核对原场景中的一项材质引用。该 GUID 和文件 ID 对应原工程锁定的 URP 17.6.0 包缓存内 `Runtime/Materials/Lit.mat`。材质序列化的基础色为 (0.5, 0.5, 0.5, 1)，金属度为 0，光滑度为 0.5，表面为不透明，主要贴图为空。

此记录只确认这一项来源。隔离 Unity 工程以相同 Color 属性类型读取 GPU 浮点目标，线性项目中的基础色从 CPU 的 0.5 转换为 GPU 的 0.21404114，透明度为 1。完整 URP 场景画面仍需验证。

在原 Unity 项目及其包缓存可用时运行

~~~powershell
python -B Tests/Rendering/FirstLevelLitMaterial/VerifySource.py --source-root 'D:\Unity\LUO'
~~~

[运行证据](Evidence-2026-12-20-r01/manifest.json)保留 Unity 读取结果、日志和来源哈希。可运行以下检查。

~~~powershell
python -B Tests/Rendering/FirstLevelLitMaterial/VerifyRuntime.py --check-current
~~~

需要重新采集时，指定 Unity 6000.6.8f1 的编辑器路径和新的输出目录。探针使用隔离工程，不进入 Play Mode。

~~~powershell
& Tests/Rendering/FirstLevelLitMaterial/RunUnityLitProbe.ps1 -UnityExe 'D:\WeGameApps\Unity\Editor\6000.6.8f1\Editor\Unity.exe' -OutputRoot Out/LitProbe-new
~~~
