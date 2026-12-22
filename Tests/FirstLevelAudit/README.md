# 第一关核验

参考数据从原项目的 `Assets/_Recovery/0.unity` 和 Player 预制件只读提取。参考中保存两个文件的 SHA-256、对象根变换、网格、碰撞、层与标签、方向光及玩家出生点和模式。引擎运行不需要原项目。

审计同时核对导出对象层号与碰撞体层号。项目加载会使用对象层号，源数据出现分歧时应在导出阶段发现。

~~~powershell
python -B Tests/FirstLevelAudit/TestVerify.py
python -B Tests/FirstLevelAudit/Verify.py --project Games/LUO/LUO.luoproject
python -B Tests/FirstLevelAudit/Verify.py --project Games/LUO/LUO.luoproject --check-source D:\Unity\LUO
~~~

源数据变化时，先核对变更再使用 `--create-reference` 重新生成参考。此命令会覆盖 reference.json。

[碰撞宿主](../FirstLevelHost/Program.cs)通过原生 Jolt 查询每个导入碰撞体的顶面，并检查出生点下方地面。窗口探针另行核验菜单入口、运动模式、移动与重试。几何比对不会证明材质或完整预制件行为与 Unity 一致。
