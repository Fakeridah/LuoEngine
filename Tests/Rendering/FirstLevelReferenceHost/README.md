# 首关同机位参考

探针从冻结的游戏会话读取相机姿态，通过生产渲染桥接采集独立版画面。隔离 Unity 副本在编辑模式使用同一姿态、投影和原场景采集参考。原工程只读，脚本不进入 Play Mode。Unity 编辑模式不执行游戏运行时相机与场景更新。

在 Windows x64、.NET 8、D3D11 和 Unity 6000.6.8f1 环境下运行。Unity 安装路径、原工程路径和带标记的隔离副本路径见 `Run.py`。输出必须是 `Out` 下尚不存在的目录，每次使用新的批次编号。

~~~powershell
python -B Tests/Rendering/FirstLevelReferenceHost/Run.py --output Out/FirstLevelReference-new --task R-FIRST-LEVEL-REFERENCE-new
python -B Tests/Rendering/FirstLevelReferenceHost/Verify.py --batch Out/FirstLevelReference-new --check-current
~~~

省略 `--check-current` 可复核历史冻结来源、原生库、图像、相机与像素指标。包含该参数时还核对当前生产来源和 Unity 资源。工具或生产来源变更后，旧批次的当前来源核对会失败。

[r02 批次](../../../Out/FirstLevelReference-20261220-r02/batch.json)使用 640 × 360 参考。图像差值使用 8 位 RGB，记录各通道平均绝对差和最大通道差超过 8 的像素数。指标描述固定机位差异，画面一致性仍需检查。[地面采样](../../../Out/FirstLevelGround-20261220-r05/ground.json)记录原场景地面材质。
