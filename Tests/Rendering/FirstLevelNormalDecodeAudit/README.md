# 首关法线贴图解码核对

使用 r33 冻结的 ImageDecoder.cs 解码发布包内两张唯一法线 PNG，并与独立 PNG 解码逐字节比较。输出原始 RGBA、尺寸、哈希、行翻转对照和构建日志。

```powershell
python -B -m unittest discover -s Tests/Rendering/FirstLevelNormalDecodeAudit -p 'Test*.py' -v
python -B Tests/Rendering/FirstLevelNormalDecodeAudit/Analyze.py Out/NormalDecode-new
```

需要 Windows 和 .NET 8。使用新的输出目录。测试覆盖 CPU 解码，GPU 采样、mipmap 与 Unity 导入行为仍需单独验证。
