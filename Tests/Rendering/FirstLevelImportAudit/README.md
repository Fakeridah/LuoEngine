# 首关静态材质导入核对

~~~powershell
python -B Tests/Rendering/FirstLevelImportAudit/Audit.py Out/FirstLevelImportAudit-new.json
python -B -m unittest discover -s Tests/Rendering/FirstLevelImportAudit -p 'test_*.py' -v
~~~

读取固定 r19 发布包、存档 Unity 材质采样和静态表面转换结果。核对九个静态对象的线性基础色、金属与粗糙度因子、导出光滑度、法线强度、贴图存在性、UV 变换和贴图字节哈希。测试使用临时副本验证错误输入会被识别。

此项不启动 Unity 或 GPU，不验证原始贴图的采样结果、着色器计算或动态画面。转换贴图的来源与转换规则见[静态表面记录](../FirstLevelStaticSurfaceHost/README.md)。
