# 第一关层与标签回归

对照 Unity 的场景对象、标签表和层碰撞矩阵，检查候选包的第一关数据。使用候选包中的 Jolt 对九个碰撞体执行射线查询，并对盒体检查玩家占用与禁用层后的结果。

~~~powershell
python -B Tests/FirstLevelLayers/Verify.py --package Out/FirstVersionPreviewR66-20261222-01 --unity-root D:/Unity/LUO
~~~

每次在 Out 下创建独立目录，保存构建、探针日志和哈希。此检查不采集 Unity 运行时轨迹。
