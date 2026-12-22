# Deferred 实际场景对照

使用生产 GameSession 和 RendererBridge，在隐藏窗口采集三关的出生与细节机位。采集目标与原宿主基线均为 960×540。参考图保留原始像素。场景默认层和标签的迁移由 RebindVisualReference 验证，移除新增默认字段后必须恢复原场景哈希。

~~~powershell
& Tests/Rendering/DeferredSceneHost/RunDeferredScene.ps1 -OutputRoot Out/DeferredScene-new
python -B Tests/Rendering/DeferredSceneHost/VerifyDeferredScene.py --check-current
~~~

脚本冻结生产来源并运行根构建和 GPU 回归，验证场景来源，再采集六机位并检查最大通道差。输出路径必须不存在。

[证据](Evidence-2026-12-20-r01/manifest.json)中六机位最大 RGB 色值差均不超过 1。此前 FXAA 会放大半精度缓冲的小误差，精度修复后通过严格检查。原版 Unity 动态画面和目标设备性能仍需独立验证。

## 发布采样对照

`RunControlledPublished.py` 生成仅用于测试的 2× 采样宿主，复用发布复核中经过哈希核对的采集库。生产配置保持原值。脚本核对六张图与历史 r17 图的哈希，并比较旧宿主基线。

[r45 结果](../../../Out/ControlledSamplesR45-20261221-02/run.json)中六张图与 r17 逐字节一致，旧基线最大通道差为 1。默认 A/B/C 样本数为 2/1/1。首次运行的清单读取错误见[失败记录](../../../Out/ControlledSamplesR45-20261221-01/run.json)。

从仓库根目录复跑，输出目录必须不存在。

~~~powershell
python -B Tests/Rendering/DeferredSceneHost/RunControlledPublished.py --stage Out/PublishSource-4e8dcf2210cf4b29adc4b29e7f064e72-stage --package Out/release/LuoEngine-preview-20261221-r45 --release-audit Out/ReleaseR45Rendering-20261221-01 --historical-audit Out/DeferredR18ControlledSamples-20261221-r01 --source-sha 5C51AF20AD0343ACC0F4EEEAE0ABF79F29ADFB59580974B01CB2123CC8D8A426 --package-sha 7F5E9757018CBFCEC5888CDF197BAA8B6259BE3D3B9E27CC198E66E22CCA19CD --release-manifest-sha E9807103A2DB0F32F024E7FADF8C27819E416EFC05FDDDAC27868F527E0F164B --historical-manifest-sha 81D63D165931201DDEFAAE813A64C10F565543F8F1B771FCCF22136D46CF126E --output Out/ControlledSamplesR45-rerun
~~~
