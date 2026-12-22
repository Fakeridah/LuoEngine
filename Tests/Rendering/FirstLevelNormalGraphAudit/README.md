# 首关法线源码核对

读取原 Unity 工程中已锁定的 GLTFUtility 材质图、Shader Graph 法线解包节点与 Core 解包函数，并核对本项目转换和采样源码。原工程保持只读。

运行 `python -B Tests/Rendering/FirstLevelNormalGraphAudit/Audit.py --unity-root D:/Unity/LUO --output <新JSON路径>`。脚本固定当前包版本，来源变化时需要重新核对。

图中法线经过属性乘法和 Normal Unpack。Unity 解包函数按平台选择分支。转换工具显式使用 RGorAG 并翻转 Y。实际纹理编码与分面残差成因仍需运行证据。
