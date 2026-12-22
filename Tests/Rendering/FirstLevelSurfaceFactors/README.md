# 首关静态表面材质因子

隔离 Unity 编辑模式读取九个已知静态场景表面的材质因子、贴图存在性和缩放。探针不输出贴图身份或内容。原工程只读。

~~~powershell
python -B Tests/Rendering/FirstLevelSurfaceFactors/Run.py --output Out/FirstLevelSurfaceFactors-new
python -B Tests/Rendering/FirstLevelSurfaceFactors/Verify.py --batch Out/FirstLevelSurfaceFactors-new --check-current
~~~

[r01 采样](../../../Out/FirstLevelSurfaceFactors-20261220-r01/materials.json)中六个 GLTF 标准表面的 `_Metallic` 和 `_Roughness` 均为 1。它们没有 `_Smoothness`。三个 URP Lit 表面的 `_Smoothness` 为 0.5。旧审计将不存在的属性读成 0，无法代表带纹理的实际光滑度。GLTF 节点计算与通道见[合成验证](../SyntheticGltfMaterialHost/README.md)。
