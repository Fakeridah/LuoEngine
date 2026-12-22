# 第一关路径检查

`Program.cs` 使用隐藏窗口和游戏渲染桥采集第一关。`production` 模式使用发布原生库，`inspect` 模式需要 `LuoFirstLevelDeferredCapture` 的测试导出。

`RunPublishedInspection.py` 的 [r45 检查](../../../Out/FirstLevelGBufferR45-20261221-04/run.json)通过。检查使用冻结来源编译专用采集库，核对发布输入和原始帧。

实测为 640×360、单样本、高精度 GBuffer、9 次网格提交。采集 RGBA 与 r45 发布帧逐字节一致。前两次失败按 D28 停批登记，随后修正测试链接依赖和路径传参。各次记录见[汇总](../../../Workstreams/Rendering-F5-R45.md)。

从仓库根目录复跑。输出目录必须不存在。

~~~powershell
python -B Tests/Rendering/FirstLevelPathAudit/RunPublishedInspection.py --stage Out/PublishSource-4e8dcf2210cf4b29adc4b29e7f064e72-stage --package Out/release/LuoEngine-preview-20261221-r45 --release-audit Out/ReleaseR45Rendering-20261221-01 --source-sha 5C51AF20AD0343ACC0F4EEEAE0ABF79F29ADFB59580974B01CB2123CC8D8A426 --package-sha 7F5E9757018CBFCEC5888CDF197BAA8B6259BE3D3B9E27CC198E66E22CCA19CD --release-manifest-sha E9807103A2DB0F32F024E7FADF8C27819E416EFC05FDDDAC27868F527E0F164B --output Out/FirstLevelGBuffer-rerun
~~~
