# 冻结源码原生渲染检查

从仓库根目录运行，选择尚不存在的输出目录。以下命令使用 r47 冻结源码和发布证据。

```powershell
python -B Tests/Rendering/FrozenDeferredAudit/Run.py Out/NativeF5R47-recheck --stage Out/PublishSource-4832195ac8c141f4a9c1599bd493ffbf-stage --release-audit Out/ReleaseR47Rendering-20261221-01 --source-sha 9F7C7A6D1EE797C7FF8F000F098EC75E21E2117366F152CF7552CF01253A3A56 --release-manifest-sha C57979D9FE64B5120A7EE2714294C3BAFE2571DDDD970D970485DEB74D3A3AEB
```

检查需要 Visual Studio 2022 C++ 工具链和可用的图形设备。脚本先核验源码与发布证据，再编译原生测试并执行图形回归和 Deferred 回读，最后重新核验输入。旧场景基线单独报告，默认采样有差异时 `legacySceneBaselinePassed` 为 false。发布库检查见同级各专项说明。

[r47 结果](../../../Out/NativeF5R47-rendering-20261221-01/run.json)中原生回归和回读通过，默认旧场景基线仍有差异。
