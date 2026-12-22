# 首关通用表面参数

隔离 Unity 编辑模式探针读取九个静态对象的材质族、线性基础色、金属度、光滑度与通用贴图槽状态。输出不包含资源路径、GUID 或本地编号。场景与项目设置在原工程和副本之间核对，贴图资源身份未验证。

~~~powershell
python -B Tests/Rendering/FirstLevelMaterialAudit/Run.py --output Out/FirstLevelMaterialAudit-new
~~~

输出须为新的 Out 子目录。使用已有带标记的隔离副本，原工程只读。见[匿名采样](../../../Out/FirstLevelMaterialAudit-20261220-r03/batch.json)。完整画面与资源导入保持未签收。
