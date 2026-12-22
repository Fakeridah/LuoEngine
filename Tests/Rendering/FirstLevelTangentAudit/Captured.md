# Unity 实际顶点切线核对

无图形批处理在新建的隔离项目中读取 Unity 6000.6.8f1 内置立方体和平面的顶点、法线、UV、切线及索引。项目不加载原工程。采样入口和项目准备脚本位于本目录。

使用新的输出目录运行

```powershell
.\Tests\Rendering\FirstLevelTangentAudit\RunCapture.ps1 -Project 'D:\Unity\LuoEngine\Out\TangentSandbox-new'
```

现有封存采样的复核使用

```powershell
python -B Tests/Rendering/FirstLevelTangentAudit/CapturedAudit.py --unity-root D:/Unity/LUO --output Out/tangent-comparison-new.json
python -B -m unittest discover -s Tests/Rendering/FirstLevelTangentAudit -p 'Test*.py' -v
```

分析检查采样与原网格的顶点、UV、法线和索引完全相同，按 URP 规则变换实际顶点切线及其符号，并与着色器导数模型比较。新采样需要单独核对来源并更新分析脚本中固定的采样路径和哈希。

结果仅覆盖首关平面三角形的正面和顶点切线。纹理解码、GPU 插值与实际画面差异原因仍待验证。
