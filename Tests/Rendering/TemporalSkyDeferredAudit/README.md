# 天空与无天空 Deferred 证据核验

核对 r44 冻结来源、发布库、候选原生库、19 张 Deferred 回读及天空专项。候选相对冻结来源只允许变更原生渲染和 Temporal.hlsl。测试使用合成画面。

从仓库根目录运行，输出文件必须不存在。

~~~powershell
python -B Tests/Rendering/TemporalSkyDeferredAudit/Verify.py --candidate Out/TemporalSkyDeferredFix-20261221-01 --stage Out/PublishSource-9325c7e2589e40ea8f0a6e0a3cb271d1-stage --package Out/release/LuoEngine-preview-20261221-r44 --baseline-graphics Out/ReleaseR43Graphics-20261221-01 --output Out/TemporalSkyDeferredFix-20261221-01/audit-new.json
~~~

[候选核验](../../../Out/TemporalSkyDeferredFix-20261221-01/audit-verified-v2.json)通过。[修改一张回读的负例](../../../Out/TemporalSkyDeferredFix-20261221-01/verifier-negative.json)被拒绝。核验依赖候选构建和测试输出，不能替代重新构建或发布运行。

## r45 发布包复核

`VerifyPublished.py` 核对发布清单、冻结来源、原生库和着色器，比较 19 张原始回读，并从归档图像复算 13 项比较和天空重投影指标。天空设置历史使用已保存的专项结果。此核验覆盖合成画面。

从仓库根目录执行。输出文件必须不存在。

~~~powershell
python -B Tests/Rendering/TemporalSkyDeferredAudit/VerifyPublished.py --results Out/TemporalSkyR45-20261221-01 --stage Out/PublishSource-4e8dcf2210cf4b29adc4b29e7f064e72-stage --package Out/release/LuoEngine-preview-20261221-r45 --baseline-graphics Out/ReleaseR43Graphics-20261221-01 --manifest-sha 7F5E9757018CBFCEC5888CDF197BAA8B6259BE3D3B9E27CC198E66E22CCA19CD --output Out/TemporalSkyR45-20261221-01/audit-rerun.json
~~~

[独立复核](../../../Out/TemporalSkyR45-20261221-01/audit-independent-v2.json)通过。错误包清单哈希的[负例](../../../Out/TemporalSkyR45-20261221-01/verifier-negative.json)以退出码 1 拒绝。真实关卡动态画面仍需与 Unity 同输入对照。

## 发布天空专项

`RunPublishedSky.py` 在指定发布包上运行天空重投影和设置历史检查，核对源码、包文件及实际加载的库与着色器。输出目录必须不存在。

~~~powershell
python -B Tests/Rendering/TemporalSkyDeferredAudit/RunPublishedSky.py --stage Out/PublishSource-973df73318a44e9da67b6eb0b487090b-stage --package Out/release/LuoEngine-preview-20261221-r46 --source-sha 8732E5A501ECE760267DCA6298E2757DFDE58E732593EACAD644204F3ED8074C --package-sha F7E0B78BCAB6F4CF5EFD0F46FB4E5058FD425F2662A9F150CD94B8A96EEE4D7F --output Out/TemporalSkyR46-rerun
~~~

[r46 结果](../../../Out/TemporalSkyR46-20261221-01/run.json)通过。测试使用合成天空，真实场景的动态 Unity 对照仍待验证。
