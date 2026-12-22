# 通用金属粗糙度材质转换

本探针使用合成球体和合成纹理比较 GLTFUtility 金属着色器与 URP Lit。原工程只读，Unity 在隔离副本的编辑模式运行。`GraphAudit.py` 从项目锁定的通用着色器图读取节点连接。

GLTF 图使用金属贴图 B × `_Metallic`、光滑度 1 − 贴图 G × `_Roughness`，遮蔽读取 R。Luo Lit 的金属贴图读取 R、光滑度读取 A × 材质 Smoothness，遮蔽读取 G。`PackMaps.py` 提供线性 RGBA8 的参考转换。转换后设置 Smoothness 为 1，遮蔽强度为 1。数据贴图需按线性数据处理。纹理导入色彩空间、法线编码、顶点色和实际材质参数仍需各自验证。

~~~powershell
python -B Tests/Rendering/SyntheticGltfMaterialHost/GraphAudit.py --root D:/Unity/LUO
python -B -m unittest discover -s Tests/Rendering/SyntheticGltfMaterialHost -p 'test_*.py' -v
python -B Tests/Rendering/SyntheticGltfMaterialHost/Run.py --output Out/SyntheticGltfMaterial-new
python -B Tests/Rendering/SyntheticGltfMaterialHost/Verify.py --batch Out/SyntheticGltfMaterial-new --check-current
~~~

[r04](../../../Out/SyntheticGltfMaterial-20261220-r04/batch.json)的合成混合贴图红通道响应差由 0.06235 降至 0.00107。该数字是固定光照下球体中心区域的线性响应差。两种着色器仍有差异，不能据此判定真实首关画面一致。
